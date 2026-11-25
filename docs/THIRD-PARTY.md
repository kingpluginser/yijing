# Third-party components

This software is based in part on the work of the Independent JPEG Group.

| Component | Version / source | License files |
| --- | --- | --- |
| .NET / Windows Desktop | 10.0.15, official Microsoft runtime NuGet packs | Licenses/Dotnet-MIT.txt, Dotnet-ThirdPartyNotices.txt, WindowsDesktop-MIT.txt |
| Tesseract .NET wrapper | NuGet Tesseract 5.2.0; https://github.com/charlesw/tesseract/tree/5.2.0 | Licenses/Tesseract-NET-Apache-2.0.txt |
| Tesseract native engine | 5.2.0, native binaries from the same NuGet package | Licenses/Tesseract-Apache-2.0.txt |
| InteropDotNet | embedded in Tesseract; Copyright 2014 Andrey Akinshin | Licenses/InteropDotNet-MIT.txt |
| Leptonica | 1.82.0, native binary from Tesseract 5.2.0 NuGet | Licenses/Leptonica.txt |
| tessdata_fast | commit 87416418657359cb625c412a48b6e1d6d41c29bd; https://github.com/tesseract-ocr/tessdata_fast | Licenses/Tessdata-Apache-2.0.txt |
| Everything portable | 1.4.1.1032 x64, David Carpenter / voidtools | Everything-License.txt, Everything-NOTICE.txt (also includes PCRE) |
| Everything SDK | official SDK source, Copyright 2022 David Carpenter; https://www.voidtools.com/Everything-SDK.zip | Licenses/Everything-SDK-MIT.txt |
| Microsoft VC++ runtime | x64 14.51.36247.0, VS Build Tools redistributable directory 14.51.36231 | Licenses/Visual-C-Runtime.txt, Visual-Studio-Redist.txt |

The SDK is rebuilt with a small wrapper targeting only the Yijing named instance;
the upstream SDK sources and reproducible build script are in tools/EverythingSdk
and scripts/Build-EverythingSdk.ps1. It does not query the default instance.

Leptonica's statically linked image codecs are covered by Licenses/Libpng.txt,
Zlib.txt, Libtiff.txt, Libjpeg-turbo.txt, Libjpeg-IJG.txt, Libjpeg-SIMD.txt,
Giflib.txt, and Liblzma.txt. The upstream wrapper's build instructions list
giflib, libjpeg-turbo, liblzma, libpng, tiff, and zlib as native dependencies.
Binary version strings identify libjpeg-turbo 2.1.4, libpng 1.6.37, zlib 1.2.13,
and libtiff 4.4.0; giflib/liblzma exact versions are not exposed by that package.

DEPENDENCIES.json pins distributed non-runtime assets with SHA-256 hashes.
The NuGet lock file pins managed/native package acquisition. Model files use the
LSTM format and are used with EngineMode.LstmOnly. OCR requires no online download.

Redistributed runtime DLLs are maintained by the application distributor. On updates,
review Microsoft/.NET and native OCR security releases, refresh the appropriate
binaries, licenses and hashes together, and rerun the full release validation.
Do not replace DLLs using arbitrary copies from System32.
