using System.Text;
using Microsoft.AspNetCore.Http;
using Needis.Web.Helpers;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>BUG-003 / BUG-011: content-based upload validation + SVG sanitising.</summary>
public class UploadSecurityTests
{
    private static readonly byte[] Png1x1 = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");
    private static readonly byte[] Gif1x1 = Convert.FromBase64String("R0lGODlhAQABAAAAACH5BAEKAAEALAAAAAABAAEAAAICTAEAOw==");

    private static IFormFile F(byte[] data, string name, string type = "application/octet-stream")
    {
        var ms = new MemoryStream(data);
        return new FormFile(ms, 0, data.Length, "f", name) { Headers = new HeaderDictionary(), ContentType = type };
    }

    private static Task<UploadResult> Img(byte[] d, string name, string type = "image/png", long max = 5_000_000) =>
        UploadSecurity.InspectAsync(F(d, name, type), UploadKind.Image, [".jpg", ".jpeg", ".png", ".webp", ".gif", ".svg", ".ico"], max);

    // ── valid ──
    [Fact] public async Task Valid_png_is_accepted() => Assert.True((await Img(Png1x1, "a.png")).Ok);
    [Fact] public async Task Valid_gif_is_accepted() => Assert.True((await Img(Gif1x1, "a.gif", "image/gif")).Ok);
    [Fact] public async Task Octet_stream_content_type_is_tolerated_when_signature_valid() => Assert.True((await Img(Png1x1, "a.png", "application/octet-stream")).Ok);

    // ── extension / signature mismatch ──
    [Theory]
    [InlineData("MZ this is an executable")]
    [InlineData("<?php system($_GET['c']); ?>")]
    [InlineData("<html><script>alert(1)</script></html>")]
    public async Task Non_image_bytes_with_image_extension_are_rejected(string content)
    {
        foreach (var n in new[] { "x.png", "x.jpg", "x.webp", "x.gif", "x.ico" })
            Assert.False((await Img(Encoding.UTF8.GetBytes(content), n)).Ok, n);
    }

    [Fact] public async Task Png_content_named_jpg_is_rejected() => Assert.False((await Img(Png1x1, "a.jpg")).Ok);
    [Fact] public async Task Gif_content_named_png_is_rejected() => Assert.False((await Img(Gif1x1, "a.png")).Ok);
    [Fact] public async Task Truncated_png_is_rejected() => Assert.False((await Img(Png1x1[..40], "a.png")).Ok);

    // ── real decode validation (SkiaSharp) ──
    private static byte[] Encode(SkiaSharp.SKEncodedImageFormat fmt)
    {
        using var bmp = new SkiaSharp.SKBitmap(64, 48);
        using (var c = new SkiaSharp.SKCanvas(bmp)) c.Clear(SkiaSharp.SKColors.SteelBlue);
        using var img = SkiaSharp.SKImage.FromBitmap(bmp);
        return img.Encode(fmt, 90).ToArray();
    }

    [Theory]
    [InlineData(SkiaSharp.SKEncodedImageFormat.Png, "a.png", "image/png")]
    [InlineData(SkiaSharp.SKEncodedImageFormat.Jpeg, "a.jpg", "image/jpeg")]
    [InlineData(SkiaSharp.SKEncodedImageFormat.Webp, "a.webp", "image/webp")]
    public async Task Real_encoded_images_decode_and_are_accepted(SkiaSharp.SKEncodedImageFormat fmt, string name, string type) =>
        Assert.True((await Img(Encode(fmt), name, type)).Ok);

    [Fact]
    public async Task Structurally_valid_png_with_corrupt_pixel_data_is_rejected()
    {
        var d = Encode(SkiaSharp.SKEncodedImageFormat.Png);
        var idat = System.Text.Encoding.ASCII.GetString(d).IndexOf("IDAT", StringComparison.Ordinal);
        for (var i = idat + 6; i < idat + 26 && i < d.Length - 20; i++) d[i] ^= 0xFF;   // chunk lengths/IEND untouched
        var r = await Img(d, "a.png");
        Assert.False(r.Ok);
    }

    [Fact]
    public async Task Jpeg_with_corrupt_scan_data_is_rejected_or_decodes_cleanly_never_throws()
    {
        var d = Encode(SkiaSharp.SKEncodedImageFormat.Jpeg);
        for (var i = 200; i < 260 && i < d.Length - 4; i++) d[i] = 0xFF;
        var ex = await Record.ExceptionAsync(() => Img(d, "a.jpg", "image/jpeg"));
        Assert.Null(ex);
    }
    [Fact] public async Task Corrupt_png_header_is_rejected() { var d = (byte[])Png1x1.Clone(); d[1] = 0; Assert.False((await Img(d, "a.png")).Ok); }

    [Fact]
    public async Task Png_with_huge_dimensions_is_rejected()
    {
        var d = (byte[])Png1x1.Clone(); d[18] = 0xFF; d[19] = 0xFF; // width 65535+
        var r = await Img(d, "a.png"); Assert.False(r.Ok); Assert.Contains("exceed", r.Error);
    }

    [Fact] public async Task Disallowed_extension_is_rejected() => Assert.False((await Img(Png1x1, "a.exe")).Ok);
    [Fact] public async Task Double_extension_uses_last_extension_and_validates_content() => Assert.False((await Img(Encoding.UTF8.GetBytes("MZ"), "evil.php.png")).Ok);
    [Fact] public async Task Oversized_file_is_rejected() => Assert.False((await Img(Png1x1, "a.png", max: 10)).Ok);
    [Fact] public async Task Empty_file_is_rejected() => Assert.False((await Img([], "a.png")).Ok);
    [Fact] public async Task Wrong_content_type_is_rejected() => Assert.False((await Img(Png1x1, "a.png", "text/html")).Ok);
    [Theory]
    [InlineData("a\0.png")]
    [InlineData("a\n.png")]
    public async Task Control_characters_in_file_name_are_rejected(string name) => Assert.False((await Img(Png1x1, name)).Ok);

    [Fact]
    public async Task Path_traversal_in_filename_never_reaches_storage_path()
    {
        var root = Path.Combine(Path.GetTempPath(), "up_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var r = await UploadSecurity.SaveAsync(F(Png1x1, "..\\..\\..\\evil.png", "image/png"), UploadKind.Image, [".png"], 1_000_000, root, "uploads/t");
            Assert.True(r.Ok);
            Assert.StartsWith("/uploads/t/", r.Path);
            var name = Path.GetFileName(r.Path);
            Assert.DoesNotContain("evil", name);
            Assert.True(File.Exists(Path.Combine(root, "uploads", "t", name)));
            Assert.Empty(Directory.GetFiles(root, "evil*", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task Rejected_upload_leaves_no_file_behind()
    {
        var root = Path.Combine(Path.GetTempPath(), "up_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var r = await UploadSecurity.SaveAsync(F(Encoding.UTF8.GetBytes("MZ"), "a.png", "image/png"), UploadKind.Image, [".png"], 1_000_000, root, "uploads/t");
            Assert.False(r.Ok);
            Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(root, true); }
    }

    // ── PDF / video / office ──
    [Fact] public async Task Pdf_valid_and_fake()
    {
        var ok = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF");
        Assert.True((await UploadSecurity.InspectAsync(F(ok, "a.pdf", "application/pdf"), UploadKind.Pdf, [".pdf"], 1_000_000)).Ok);
        Assert.False((await UploadSecurity.InspectAsync(F(Encoding.ASCII.GetBytes("MZ not pdf"), "a.pdf", "application/pdf"), UploadKind.Pdf, [".pdf"], 1_000_000)).Ok);
        Assert.False((await UploadSecurity.InspectAsync(F(Encoding.ASCII.GetBytes("%PDF-1.4 truncated"), "a.pdf", "application/pdf"), UploadKind.Pdf, [".pdf"], 1_000_000)).Ok);
    }

    [Fact] public async Task Video_signature_is_checked()
    {
        var mp4 = new byte[] { 0, 0, 0, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2', 0, 0, 0, 0 };
        Assert.True((await UploadSecurity.InspectAsync(F(mp4, "a.mp4", "video/mp4"), UploadKind.Video, [".mp4"], 1_000_000)).Ok);
        Assert.False((await UploadSecurity.InspectAsync(F(Encoding.ASCII.GetBytes("MZ......not a video"), "a.mp4", "video/mp4"), UploadKind.Video, [".mp4"], 1_000_000)).Ok);
    }

    // ── SVG ──
    private static async Task<(UploadResult r, string text)> Svg(string svg)
    {
        var r = await Img(Encoding.UTF8.GetBytes(svg), "a.svg", "image/svg+xml");
        return (r, r.SanitizedContent is null ? "" : Encoding.UTF8.GetString(r.SanitizedContent));
    }

    private const string Ok = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\">";

    [Fact]
    public async Task Legitimate_svg_is_preserved()
    {
        var (r, t) = await Svg(Ok + "<defs><linearGradient id=\"g\"><stop offset=\"0\" stop-color=\"#f00\"/></linearGradient></defs><g><path d=\"M0 0L10 10\" fill=\"url(#g)\" stroke=\"#000\"/><circle cx=\"5\" cy=\"5\" r=\"2\"/><title>Logo</title></g></svg>");
        Assert.True(r.Ok); Assert.Contains("<path", t); Assert.Contains("<circle", t); Assert.Contains("linearGradient", t); Assert.Contains("url(#g)", t);
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<g onload=\"alert(1)\"><path d=\"M0 0\"/></g>")]
    [InlineData("<path d=\"M0 0\" onclick=\"alert(1)\"/>")]
    [InlineData("<a href=\"javascript:alert(1)\"><path d=\"M0 0\"/></a>")]
    [InlineData("<foreignObject><body xmlns=\"http://www.w3.org/1999/xhtml\"><script>alert(1)</script></body></foreignObject>")]
    [InlineData("<use href=\"https://evil.example/x.svg#a\"/>")]
    [InlineData("<use xlink:href=\"data:image/svg+xml;base64,PHN2Zz48L3N2Zz4=\" xmlns:xlink=\"http://www.w3.org/1999/xlink\"/>")]
    [InlineData("<image href=\"https://evil.example/track.png\"/>")]
    [InlineData("<animate attributeName=\"href\" values=\"javascript:alert(1)\"/>")]
    [InlineData("<set attributeName=\"onmouseover\" to=\"alert(1)\"/>")]
    [InlineData("<style>@import url(https://evil.example/x.css);</style>")]
    [InlineData("<style>rect{fill:url(https://evil.example/x)}</style>")]
    [InlineData("<path d=\"M0 0\" style=\"fill:url(javascript:alert(1))\"/>")]
    [InlineData("<iframe src=\"https://evil.example\"/>")]
    [InlineData("<script xmlns=\"http://www.w3.org/2000/svg\">alert(1)</script>")]
    public async Task Active_content_is_stripped_from_svg(string payload)
    {
        var (r, t) = await Svg(Ok + payload + "</svg>");
        Assert.True(r.Ok, r.Error);                       // sanitised, not rejected
        var l = t.ToLowerInvariant();
        foreach (var bad in new[] { "<script", "onload", "onclick", "javascript:", "foreignobject", "evil.example", "<iframe", "<animate", "<set", "@import", "<a " })
            Assert.DoesNotContain(bad, l);
    }

    [Fact] public async Task Svg_with_doctype_entities_is_rejected()
    {
        var (r, _) = await Svg("<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><svg xmlns=\"http://www.w3.org/2000/svg\"><text>&x;</text></svg>");
        Assert.False(r.Ok);
    }

    [Fact] public async Task Billion_laughs_is_rejected()
    {
        var (r, _) = await Svg("<?xml version=\"1.0\"?><!DOCTYPE svg [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;\">]><svg xmlns=\"http://www.w3.org/2000/svg\"><text>&b;</text></svg>");
        Assert.False(r.Ok);
    }

    [Fact] public async Task Non_svg_xml_or_html_named_svg_is_rejected()
    {
        Assert.False((await Svg("<html><body>hi</body></html>")).r.Ok);
        Assert.False((await Svg("<svg>no namespace</svg>")).r.Ok);
        Assert.False((await Svg("not xml at all")).r.Ok);
        Assert.False((await Svg("<svg xmlns=\"http://www.w3.org/2000/svg\"><unclosed></svg>")).r.Ok);
    }

    [Fact]
    public async Task Sanitised_svg_is_what_gets_written()
    {
        var root = Path.Combine(Path.GetTempPath(), "up_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var raw = Encoding.UTF8.GetBytes(Ok + "<script>alert(1)</script><rect width=\"5\" height=\"5\"/></svg>");
            var r = await UploadSecurity.SaveAsync(F(raw, "a.svg", "image/svg+xml"), UploadKind.Image, [".svg"], 1_000_000, root, "uploads/t");
            Assert.True(r.Ok);
            var stored = File.ReadAllText(Path.Combine(root, "uploads", "t", Path.GetFileName(r.Path)));
            Assert.DoesNotContain("script", stored); Assert.Contains("<rect", stored);
        }
        finally { Directory.Delete(root, true); }
    }
}
