# Image decoding library review (commercial project)

| Library | Licence | Commercial obligation | Decision |
|---|---|---|---|
| **SkiaSharp 3.119.4** (+ `SkiaSharp.NativeAssets.Linux.NoDependencies`) | MIT (wrapper); Skia engine BSD-3-Clause | None beyond keeping the notice | **ADOPTED** — decode validation only; no Owner licence approval needed |
| Magick.NET (ImageMagick) | Apache-2.0 | Notice only; very large native footprint, wide attack surface | Not needed |
| SixLabors.ImageSharp 3.x | Six Labors Split License (commercial use needs a paid licence above thresholds) | **Yes — paid licence** | **NOT used** (would need Owner approval) |
| System.Drawing.Common | MIT | None, but Windows-only on .NET 6+ | Rejected (host OS unknown) |

Implementation: `UploadSecurity.DecodeCheck` runs after the existing signature/structure/dimension checks for PNG, JPEG, WebP, GIF — it creates a codec, rejects > 50 megapixels, and fully decodes the pixels; any failure → upload rejected with a clear message. ICO and sanitised SVG keep their dedicated checks (SVG is never rasterised). Applies to every endpoint because all uploads go through `UploadSecurity`.

Tests: 47 in `UploadSecurityTests`, incl. real encoded PNG/JPEG/WebP accepted, structurally-valid-but-corrupt PNG rejected (mutation check: disabling `DecodeCheck` makes it fail). 
Deployment note: the Linux native asset is included; Windows asset ships with SkiaSharp. Re-verify on the real host OS before go-live.
