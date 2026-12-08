# 第三方组件声明

**四叶工坊 · Clover Workshop**（技术模块名 `DeltaCrafter`）直接使用以下 NuGet 软件包、开源 OCR 模型与 Windows 安装打包工具。其版权与许可证归各自权利人所有。

| 组件 | 版本 | 许可证 | 项目 |
|---|---:|---|---|
| Microsoft.WindowsAppSDK | 1.7.250606001 | Microsoft Windows App SDK License Terms | <https://github.com/microsoft/WindowsAppSDK> |
| CommunityToolkit.Mvvm | 8.4.0 | MIT | <https://github.com/CommunityToolkit/dotnet> |
| H.NotifyIcon.WinUI | 2.3.0 | MIT | <https://github.com/HavenDV/H.NotifyIcon> |
| Serilog | 4.2.0 | Apache-2.0 | <https://github.com/serilog/serilog> |
| Serilog.Sinks.File | 6.0.0 | Apache-2.0 | <https://github.com/serilog/serilog-sinks-file> |
| System.Text.Encoding.CodePages | 8.0.0 | MIT | <https://github.com/dotnet/runtime> |
| RapidOcrNet | 4.2.0 | Apache-2.0 | <https://github.com/BobLd/RapidOcrNet> |
| Microsoft.ML.OnnxRuntime | 1.29.0 | MIT | <https://github.com/microsoft/onnxruntime> |
| SkiaSharp / SkiaSharp.NativeAssets.Win32 | 3.119.1 | MIT | <https://github.com/mono/SkiaSharp> |
| Clipper2 | 2.0.0 | BSL-1.0 | <https://github.com/AngusJohnson/Clipper2> |
| RapidOCR / PaddleOCR PP-OCRv5 中文移动版 ONNX 模型 | v3.10.0 | Apache-2.0 | <https://github.com/RapidAI/RapidOCR> |
| Inno Setup（Windows 图形安装包构建引擎） | 6.7.3 | Inno Setup License | <https://jrsoftware.org/isinfo.php> |

测试工程还使用：

| 组件 | 版本 | 许可证 |
|---|---:|---|
| Microsoft.NET.Test.Sdk | 17.11.1 | MIT |
| xunit | 2.9.2 | Apache-2.0 |
| xunit.runner.visualstudio | 2.8.2 | Apache-2.0 |

Windows 图形安装包（`CloverWorkshop-*-win-x64-Setup.exe`）由 **Inno Setup 6.7.3** 本地构建，其中简体中文向导文本 `installer/ChineseSimplified.isl` 为本项目原创 MIT 许可译文；Inno Setup 原版许可正文已完整收录在 `licenses/InnoSetup-6.7.3-LICENSE.txt`。

自包含运行包与安装包还携带 .NET 8.0.32 运行时、部分 9.0.1 系列 .NET 库、WebView2 1.0.2903.40 原生加载组件、ONNX Runtime 与 SkiaSharp 原生组件，以及官方 `RapidAI/RapidOCR v3.10.0` 发布的 PP-OCRv5 中文移动版 ONNX 模型（位于 `Data/ocr/`）。对应官方许可和通知正文原样收录在 `licenses/`；不包含 WebView2 浏览器运行时安装器。NuGet 的完整直接/传递依赖版本见各项目 `packages.lock.json`，测试依赖不进入运行包。

自包含发布目录中会包含 Windows App SDK 运行组件及其上游依赖。对应的许可证正文和上游声明位于发布包的 `licenses/` 目录；本文件不替代这些正文。
