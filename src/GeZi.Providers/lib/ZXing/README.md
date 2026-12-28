# ZXing.Net（本地固化引用，QR 裁剪版）

本目录的 `zxing.dll` 是从上游源码**自行裁剪编译**的产物，只保留二维码解码能力：
体积 532 KB → **134 KB**。它不是 NuGet 包依赖，而是以普通程序集随仓库分发，
这样本项目依然满足「零 NuGet、可完全离线构建」的约束 —— 任何机器 clone 下来直接 build 即可。

## 来源

| 项 | 值 |
|---|---|
| 上游 | ZXing.Net **0.16.11**（tag `v0.16.11.0`） |
| 作者 | Michael Jahn / The ZXing Authors |
| 许可 | **Apache-2.0**（https://licenses.nuget.org/Apache-2.0） |
| 项目地址 | https://github.com/micjahn/ZXing.Net/ |
| 产物 | `zxing.dll`（约 134 KB，程序集名 `ZXing`，版本 0.16.11.0） |
| 裁剪源码 | `tools/ZXingTrimmed/src/`（上游 `Source/lib/` 的子集，`MultiFormatReader.cs` 已改写） |

> ⚠️ **文件名一律小写**。`GeZi.exe` 经 ProjectReference 传递复制时 MSBuild 会按程序集名
> 规范化成小写 `zxing.dll`；源文件跟着写小写，才能保证各平台/打包工具下名字完全一致
> （Windows 大小写不敏感，大小写不一致的坑在本机看不出来）。

## 裁剪范围

保留：`BarcodeReaderGeneric` / `BarcodeReader`（Bitmap）、`BitmapLuminanceSource`、
`common/`（BitMatrix、HybridBinarizer、Reed-Solomon 等）、`qrcode/decoder`、
`qrcode/detector`、`multi/`（`QRCodeMultiReader`）。

移除：Aztec / DataMatrix / MaxiCode / PDF417 / IMB / 全部一维码（`oned/`）、
全部 Writer 与 Encoder、Silverlight / UWP / Xamarin / NetStandard 平台文件、
`BitMatrix.ToBitmap`（渲染用，依赖已删的 OneD）。

> `MultiFormatReader` 被改写成只调用 `QRCodeReader`（上游版本会构造所有码制的 reader）。
> 因此 `QrDecoder.Formats` 只能包含 `QR_CODE` —— 加别的码制会让识别直接返回 null。
> 分享若只给一维条码图，现在解不出来（这是裁剪换来的体积，属已知取舍）。

## 重新构建

```powershell
dotnet build tools/ZXingTrimmed/ZXingTrimmed.csproj -c Release
copy tools\ZXingTrimmed\bin\Release\net48\ZXing.dll src\GeZi.Providers\lib\ZXing\zxing.dll
```

构建后跑一遍 `GeZi.SelfTest.exe`，并用真实分享二维码截图验一次 `QrDecoder.DecodeFile`。

## 历史

2026-12-20 之前是直接取 NuGet 包 `lib/net48/zxing.dll`（532 KB，全码制）。
