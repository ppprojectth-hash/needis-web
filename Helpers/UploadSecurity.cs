using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Needis.Web.Helpers;

public enum UploadKind { Image, Pdf, Video, Document }

public sealed record UploadResult(bool Ok, string Error, string Extension, byte[]? SanitizedContent = null)
{
    public static UploadResult Fail(string error) => new(false, error, string.Empty);
}

/// <summary>
/// Central server-side validation for every admin file upload (BUG-003 / BUG-011).
/// Checks, in order: file name, extension allow-list, size, declared content type, real file signature,
/// file structure + dimensions (images) and SVG sanitisation (XML parser + element/attribute allow-list,
/// DTDs prohibited). Files are always stored under a server-generated GUID name; the original name is
/// never used as a path. No full pixel decode is performed (that needs an imaging library - see
/// docs/qa/admin-audit/ADMIN_BUG_REGISTER.md BUG-011 limitations).
/// </summary>
public static class UploadSecurity
{
    public const int MaxImageDimension = 12_000;

    // ── Public API ─────────────────────────────────────────────────────────

    /// <summary>Validate + store under webRoot/uploads/... with a GUID name. Returns the public URL path.</summary>
    public static async Task<(bool Ok, string Error, string Path)> SaveAsync(
        IFormFile file, UploadKind kind, string[] allowedExtensions, long maxBytes,
        string webRootPath, string urlFolder, string label = "File", CancellationToken ct = default)
    {
        var r = await InspectAsync(file, kind, allowedExtensions, maxBytes, label, ct);
        if (!r.Ok) return (false, r.Error, string.Empty);

        var folder = urlFolder.Trim('/');
        var dir = System.IO.Path.Combine(webRootPath, folder.Replace('/', System.IO.Path.DirectorySeparatorChar));
        Directory.CreateDirectory(dir);
        var name = $"{Guid.NewGuid():N}{r.Extension}";
        await WriteAsync(file, r, System.IO.Path.Combine(dir, name), ct);
        return (true, string.Empty, "/" + folder + "/" + name);
    }

    public static async Task<UploadResult> InspectAsync(
        IFormFile? file, UploadKind kind, string[] allowedExtensions, long maxBytes,
        string label = "File", CancellationToken ct = default)
    {
        if (file is null || file.Length == 0) return UploadResult.Fail($"{label}: no file provided.");

        var name = file.FileName ?? string.Empty;
        if (name.Length == 0 || name.Length > 255 || name.Any(char.IsControl))
            return UploadResult.Fail($"{label}: invalid file name.");

        var ext = System.IO.Path.GetExtension(name).ToLowerInvariant();
        if (!allowedExtensions.Contains(ext))
            return UploadResult.Fail($"{label}: file type '{ext}' is not allowed. Accepted: {string.Join(", ", allowedExtensions.Select(e => e.TrimStart('.')))}.");

        if (file.Length > maxBytes)
            return UploadResult.Fail($"{label} must not exceed {maxBytes / (1024 * 1024)} MB.");

        if (!ContentTypeAcceptable(file.ContentType, kind, ext))
            return UploadResult.Fail($"{label}: content type '{file.ContentType}' does not match a {kind.ToString().ToLowerInvariant()} file.");

        // Images and PDFs are fully buffered (bounded by maxBytes); video/documents only need the header.
        var full = kind is UploadKind.Image or UploadKind.Pdf;
        var need = full ? (int)file.Length : (int)Math.Min(file.Length, 64);
        var buf = new byte[need];
        await using (var s = file.OpenReadStream())
        {
            var read = 0;
            while (read < need) { var n = await s.ReadAsync(buf.AsMemory(read, need - read), ct); if (n == 0) break; read += n; }
            if (read < need) return UploadResult.Fail($"{label}: file could not be read completely.");
        }

        string? problem; byte[]? sanitized = null;
        switch (ext)
        {
            case ".png":  problem = CheckPng(buf); break;
            case ".jpg" or ".jpeg": problem = CheckJpeg(buf); break;
            case ".webp": problem = CheckWebp(buf); break;
            case ".gif":  problem = CheckGif(buf); break;
            case ".ico":  problem = CheckIco(buf); break;
            case ".svg":  problem = SanitizeSvg(buf, out sanitized); break;
            case ".pdf":  problem = CheckPdf(buf); break;
            case ".mp4" or ".mov": problem = StartsWithFtyp(buf) ? null : "not a valid MP4/MOV container"; break;
            case ".webm": problem = buf.Length >= 4 && buf[0] == 0x1A && buf[1] == 0x45 && buf[2] == 0xDF && buf[3] == 0xA3 ? null : "not a valid WebM container"; break;
            case ".docx" or ".xlsx" or ".pptx": problem = buf.Length >= 4 && buf[0] == 'P' && buf[1] == 'K' && buf[2] == 3 && buf[3] == 4 ? null : "not a valid Office Open XML document"; break;
            case ".doc" or ".xls" or ".ppt": problem = buf.Length >= 8 && buf[0] == 0xD0 && buf[1] == 0xCF && buf[2] == 0x11 && buf[3] == 0xE0 && buf[4] == 0xA1 && buf[5] == 0xB1 && buf[6] == 0x1A && buf[7] == 0xE1 ? null : "not a valid legacy Office document"; break;
            default: problem = "unsupported file type"; break;
        }
        if (problem is null && ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif") problem = DecodeCheck(buf);
        if (problem is not null) return UploadResult.Fail($"{label}: the file content is not a valid {ext.TrimStart('.').ToUpperInvariant()} ({problem}).");
        return new UploadResult(true, string.Empty, ext == ".jpeg" ? ".jpeg" : ext, sanitized);
    }

    /// <summary>Writes the (possibly sanitised) content; removes a partial file if anything fails.</summary>
    public static async Task WriteAsync(IFormFile file, UploadResult inspected, string physicalPath, CancellationToken ct = default)
    {
        try
        {
            await using var fs = new FileStream(physicalPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            if (inspected.SanitizedContent is { } bytes) await fs.WriteAsync(bytes, ct);
            else await file.CopyToAsync(fs, ct);
        }
        catch
        {
            try { if (File.Exists(physicalPath)) File.Delete(physicalPath); } catch { /* best effort */ }
            throw;
        }
    }

    // ── Content type ───────────────────────────────────────────────────────

    private static bool ContentTypeAcceptable(string? contentType, UploadKind kind, string ext)
    {
        if (string.IsNullOrWhiteSpace(contentType)) return true;                 // some clients omit it; the signature check is authoritative
        var ct = contentType.Split(';')[0].Trim().ToLowerInvariant();
        if (ct == "application/octet-stream" || ct == "binary/octet-stream") return true;
        return kind switch
        {
            UploadKind.Image => ct.StartsWith("image/"),
            UploadKind.Pdf => ct is "application/pdf" or "application/x-pdf",
            UploadKind.Video => ct.StartsWith("video/"),
            UploadKind.Document => ct is "application/pdf" or "application/msword" or "application/vnd.ms-excel" or "application/vnd.ms-powerpoint"
                || ct.StartsWith("application/vnd.openxmlformats-officedocument.") || ct == "application/zip" || ct == "application/x-zip-compressed",
            _ => false,
        };
    }

    // ── Real decode (defence in depth after the structural checks) ─────────
    private const long MaxDecodePixels = 50_000_000;

    /// <summary>Fully decodes PNG/JPEG/WebP/GIF with Skia; rejects files that look valid but cannot be decoded.</summary>
    private static string? DecodeCheck(byte[] b)
    {
        try
        {
            using var codec = SkiaSharp.SKCodec.Create(new SkiaSharp.SKMemoryStream(b));
            if (codec is null) return "cannot be decoded as an image";
            var info = codec.Info;
            if (info.Width < 1 || info.Height < 1) return "zero-sized image";
            if ((long)info.Width * info.Height > MaxDecodePixels) return $"image too large to process ({info.Width}x{info.Height})";
            using var bmp = new SkiaSharp.SKBitmap(info);
            var result = codec.GetPixels(info, bmp.GetPixels());
            return result == SkiaSharp.SKCodecResult.Success
                ? null
                : $"image data is corrupt ({result})";
        }
        catch (Exception) { return "image data could not be decoded"; }
    }

    // ── Image structure + dimensions ───────────────────────────────────────

    private static string? Dim(long w, long h) =>
        w < 1 || h < 1 ? "zero-sized image" : w > MaxImageDimension || h > MaxImageDimension ? $"dimensions {w}x{h} exceed {MaxImageDimension}px" : null;

    private static string? CheckPng(byte[] b)
    {
        byte[] sig = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (b.Length < 33 || !b.AsSpan(0, 8).SequenceEqual(sig)) return "bad PNG signature";
        if (Encoding.ASCII.GetString(b, 12, 4) != "IHDR" || BE32(b, 8) != 13) return "missing IHDR";
        var bad = Dim(BE32(b, 16), BE32(b, 20)); if (bad is not null) return bad;
        long p = 8; var sawIend = false;
        while (p + 12 <= b.Length)
        {
            long len = BE32(b, (int)p); var type = Encoding.ASCII.GetString(b, (int)p + 4, 4);
            if (len < 0 || p + 12 + len > b.Length) return "truncated chunk";
            p += 12 + len; if (type == "IEND") { sawIend = true; break; }
        }
        return sawIend ? null : "missing IEND (truncated/corrupt)";
    }

    private static string? CheckJpeg(byte[] b)
    {
        if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8 || b[2] != 0xFF) return "bad JPEG signature";
        var p = 2; long w = 0, h = 0;
        while (p + 4 <= b.Length)
        {
            if (b[p] != 0xFF) { p++; continue; }
            var m = b[p + 1];
            if (m == 0xFF) { p++; continue; }
            if (m == 0xD9) break;
            if (m is 0x01 or (>= 0xD0 and <= 0xD8)) { p += 2; continue; }
            var len = (b[p + 2] << 8) | b[p + 3];
            if (len < 2 || p + 2 + len > b.Length) return "truncated segment";
            if (m is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC && len >= 8) { h = (b[p + 5] << 8) | b[p + 6]; w = (b[p + 7] << 8) | b[p + 8]; break; }
            if (m == 0xDA) break;
            p += 2 + len;
        }
        var bad = Dim(w, h); if (bad is not null) return bad == "zero-sized image" ? "no frame header" : bad;
        for (var i = b.Length - 1; i > Math.Max(1, b.Length - 64); i--) if (b[i] == 0xD9 && b[i - 1] == 0xFF) return null;
        return "missing end-of-image marker (truncated/corrupt)";
    }

    private static string? CheckWebp(byte[] b)
    {
        if (b.Length < 30 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WEBP") return "bad WebP signature";
        var riff = (long)(b[4] | b[5] << 8 | b[6] << 16 | (uint)b[7] << 24);
        if (riff + 8 > b.Length + 1 || riff + 8 < b.Length - 1) return "RIFF size mismatch (truncated/corrupt)";
        var fourcc = Encoding.ASCII.GetString(b, 12, 4); long w, h;
        switch (fourcc)
        {
            case "VP8 ": if (b[23] != 0x9D || b[24] != 0x01 || b[25] != 0x2A) return "bad VP8 frame"; w = (b[26] | b[27] << 8) & 0x3FFF; h = (b[28] | b[29] << 8) & 0x3FFF; break;
            case "VP8L": if (b[20] != 0x2F) return "bad VP8L frame"; w = 1 + (((b[22] & 0x3F) << 8) | b[21]); h = 1 + (((b[24] & 0x0F) << 10) | (b[23] << 2) | ((b[22] & 0xC0) >> 6)); break;
            case "VP8X": w = 1 + (b[24] | b[25] << 8 | b[26] << 16); h = 1 + (b[27] | b[28] << 8 | b[29] << 16); break;
            default: return "unknown WebP chunk";
        }
        return Dim(w, h);
    }

    private static string? CheckGif(byte[] b)
    {
        if (b.Length < 14) return "too short";
        var head = Encoding.ASCII.GetString(b, 0, 6); if (head != "GIF87a" && head != "GIF89a") return "bad GIF signature";
        var bad = Dim(b[6] | b[7] << 8, b[8] | b[9] << 8); if (bad is not null) return bad;
        return b[^1] == 0x3B ? null : "missing GIF trailer (truncated/corrupt)";
    }

    private static string? CheckIco(byte[] b)
    {
        if (b.Length < 22 || b[0] != 0 || b[1] != 0 || b[2] != 1 || b[3] != 0) return "bad ICO header";
        var count = b[4] | b[5] << 8; if (count < 1 || count > 64) return "bad icon count";
        var size = BitConverter.ToUInt32(b, 14); var off = BitConverter.ToUInt32(b, 18);
        return off + size <= b.Length ? null : "icon data out of range";
    }

    private static string? CheckPdf(byte[] b)
    {
        var head = Encoding.ASCII.GetString(b, 0, Math.Min(b.Length, 1024));
        if (!head.Contains("%PDF-", StringComparison.Ordinal)) return "missing %PDF header";
        var tail = Encoding.ASCII.GetString(b, Math.Max(0, b.Length - 2048), Math.Min(b.Length, 2048));
        return tail.Contains("%%EOF", StringComparison.Ordinal) ? null : "missing %%EOF (truncated/corrupt)";
    }

    private static bool StartsWithFtyp(byte[] b) => b.Length >= 12 && b[4] == 'f' && b[5] == 't' && b[6] == 'y' && b[7] == 'p';

    private static long BE32(byte[] b, int o) => (long)((uint)b[o] << 24 | (uint)b[o + 1] << 16 | (uint)b[o + 2] << 8 | b[o + 3]);

    // ── SVG sanitiser (parser based, allow-list) ───────────────────────────

    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XNamespace XLink = "http://www.w3.org/1999/xlink";

    private static readonly HashSet<string> AllowedElements = new(StringComparer.Ordinal)
    {
        "svg","g","defs","symbol","use","path","rect","circle","ellipse","line","polyline","polygon","text","tspan","textPath",
        "linearGradient","radialGradient","stop","clipPath","mask","pattern","title","desc","image","marker","style","filter",
        "feGaussianBlur","feOffset","feBlend","feColorMatrix","feFlood","feComposite","feMerge","feMergeNode","feDropShadow",
    };

    private static readonly HashSet<string> AllowedAttributes = new(StringComparer.Ordinal)
    {
        "id","class","style","viewBox","width","height","x","y","x1","x2","y1","y2","cx","cy","r","rx","ry","d","points","transform",
        "fill","fill-opacity","fill-rule","stroke","stroke-width","stroke-linecap","stroke-linejoin","stroke-miterlimit","stroke-dasharray",
        "stroke-dashoffset","stroke-opacity","opacity","offset","stop-color","stop-opacity","gradientUnits","gradientTransform","spreadMethod",
        "fx","fy","patternUnits","patternContentUnits","patternTransform","clip-path","clip-rule","mask","maskUnits","maskContentUnits","filter",
        "preserveAspectRatio","version","font-family","font-size","font-weight","font-style","text-anchor","dominant-baseline","letter-spacing",
        "dx","dy","rotate","textLength","lengthAdjust","startOffset","markerWidth","markerHeight","refX","refY","orient","markerUnits",
        "marker-start","marker-mid","marker-end","display","visibility","overflow","color","stdDeviation","in","in2","result","mode","type",
        "values","flood-color","flood-opacity","operator","k1","k2","k3","k4","href","media",
    };

    private static bool SafeRef(string v, bool allowDataImage) =>
        v.StartsWith('#') || (allowDataImage && System.Text.RegularExpressions.Regex.IsMatch(v, @"^data:image/(png|jpeg|gif|webp);base64,[A-Za-z0-9+/=\s]+$"));

    private static bool SafeCss(string css)
    {
        var c = css.ToLowerInvariant();
        if (c.Contains("@import") || c.Contains("javascript:") || c.Contains("expression(") || c.Contains("behavior") || c.Contains("-moz-binding") || c.Contains("</") || c.Contains("<!"))
            return false;
        // every url(...) must be an in-document fragment reference
        var i = 0;
        while ((i = c.IndexOf("url(", i, StringComparison.Ordinal)) >= 0)
        {
            var end = c.IndexOf(')', i); if (end < 0) return false;
            var arg = c[(i + 4)..end].Trim().Trim('\'', '"').Trim();
            if (!arg.StartsWith('#')) return false;
            i = end;
        }
        return true;
    }

    /// <summary>Returns null on success (sanitised bytes in <paramref name="clean"/>), otherwise a reason.</summary>
    public static string? SanitizeSvg(byte[] input, out byte[]? clean)
    {
        clean = null;
        if (input.Length > 1_000_000) return "SVG too large";
        XDocument doc;
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersFromEntities = 0, MaxCharactersInDocument = 1_000_000 };
            using var reader = XmlReader.Create(new MemoryStream(input), settings);
            doc = XDocument.Load(reader, LoadOptions.None);
        }
        catch (Exception) { return "not well-formed XML (DTD/entities are not allowed)"; }

        var root = doc.Root;
        if (root is null || root.Name != Svg + "svg") return "root element is not <svg> in the SVG namespace";

        Clean(root, depth: 0);
        var outDoc = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
        using var ms = new MemoryStream();
        using (var xw = XmlWriter.Create(ms, new XmlWriterSettings { Encoding = new UTF8Encoding(false), OmitXmlDeclaration = false, Indent = false }))
            outDoc.Save(xw);
        clean = ms.ToArray();
        return null;
    }

    private static void Clean(XElement el, int depth)
    {
        if (depth > 64) { el.RemoveNodes(); return; }
        foreach (var child in el.Elements().ToList())
        {
            var allowed = child.Name.Namespace == Svg && AllowedElements.Contains(child.Name.LocalName);
            if (!allowed) { child.Remove(); continue; }
            if (child.Name.LocalName == "style" && !SafeCss(child.Value)) { child.Remove(); continue; }
            Clean(child, depth + 1);
        }
        // keep only text nodes that are legitimate (text/tspan/style/title/desc content); drop CDATA elsewhere
        foreach (var node in el.Nodes().Where(n => n is XComment or XProcessingInstruction).ToList()) node.Remove();

        var isImage = el.Name.LocalName == "image";
        foreach (var attr in el.Attributes().ToList())
        {
            var local = attr.Name.LocalName; var ns = attr.Name.Namespace;
            if (attr.IsNamespaceDeclaration) { if (attr.Value != Svg.NamespaceName && attr.Value != XLink.NamespaceName) attr.Remove(); continue; }
            var isHref = local == "href" && (ns == XNamespace.None || ns == XLink);
            if (ns != XNamespace.None && !isHref) { attr.Remove(); continue; }
            if (local.StartsWith("on", StringComparison.OrdinalIgnoreCase)) { attr.Remove(); continue; }
            if (!AllowedAttributes.Contains(local)) { attr.Remove(); continue; }
            if (isHref && !SafeRef(attr.Value.Trim(), isImage)) { attr.Remove(); continue; }
            if (local == "style" && !SafeCss(attr.Value)) { attr.Remove(); continue; }
            if (attr.Value.Contains("javascript:", StringComparison.OrdinalIgnoreCase) || attr.Value.Contains("data:text", StringComparison.OrdinalIgnoreCase)) attr.Remove();
            else if ((local is "fill" or "stroke" or "filter" or "mask" or "clip-path" or "marker-start" or "marker-mid" or "marker-end") && attr.Value.Contains("url(", StringComparison.OrdinalIgnoreCase) && !SafeCss(attr.Value)) attr.Remove();
        }
    }
}
