# BoringSSL 构建与导出裁剪

`src/GeZi.Core/lib/OpenSSL/ssl.dll`、`crypto.dll` 是在本机自行构建的，不是从别处下载的二进制。
本目录保存**让它可复现**的东西：精确导出清单（`.def`）、生成脚本、构建参数。

## 为什么要自建

`pan.quark.cn` / `pc-api.uc.cn` 的 ALB 按 TLS ClientHello 指纹过滤，.NET 的 SChannel 一律被 RST。
BoringSSL 的 ClientHello 能过（四网盘实测），而且比 OpenSSL 3.5.7 小得多（3.0 MB vs 9.6 MB）。

## 版本

| 项 | 值 |
|---|---|
| 上游 | BoringSSL `f825229`（2026-12-18 快照） |
| 许可 | Apache-2.0 |
| 产物 | `ssl.dll`（575 KB）+ `crypto.dll`（1.92 MB），x64 |

## 构建参数（一个都不能少）

```
CMAKE_BUILD_TYPE=Release
BUILD_SHARED_LIBS=1
BUILD_TESTING=OFF
CMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded   # 静态 CRT：产物只依赖 KERNEL32/WS2_32
```

工具链：VS 2022 Build Tools（MSVC 14.44）+ CMake 3.22+ + Ninja + NASM。

## 关键：不要用 EXPORT_ALL_SYMBOLS

BoringSSL 在 Windows 上没有官方 DLL 构建，社区做法是
`-DCMAKE_WINDOWS_EXPORT_ALL_SYMBOLS=ON`。但那样 `ssl.dll` 会导出 **3,728** 个符号、
`crypto.dll` 导出 **6,283** 个，链接器的 `/OPT:REF` 一个函数都裁不掉。

改用显式 `.def` 后：ssl 导 16 个、crypto 导 351 个，两个 DLL 合计
**3.34 MB → 2.59 MB（-22.7%）**。

CMake 侧用一个包装工程给两个 target 分别挂 `.def`：

```cmake
cmake_minimum_required(VERSION 3.22)
project(boringssl_def C CXX ASM)

add_subdirectory(<boringssl 源码目录> boringssl)

set_target_properties(crypto PROPERTIES LINK_FLAGS "/DEF:<本目录>/crypto.def")
set_target_properties(ssl    PROPERTIES LINK_FLAGS "/DEF:<本目录>/ssl.def")
```

## 导出清单从哪来

| 文件 | 内容 |
|---|---|
| `ssl.def` | `OpenSslTls.cs` 里 `DllImport(SslDll, ...)` 声明的 16 个函数 |
| `crypto.def` | `DllImport(CryptoDll, ...)` 的 5 个 + 全导出版 `ssl.dll` 导入表里从 `crypto.dll` 取的 346 个 |

重新生成（改了 P/Invoke 或升级 BoringSSL 时）：

```powershell
python tools/boringssl/gen-defs.py `
  --dumpbin "D:/VSBuildTools/VC/Tools/MSVC/<版本>/bin/Hostx64/x64/dumpbin.exe" `
  --ssl-dll "<全导出构建的 ssl.dll>"
```

`--ssl-dll` 必须是 **EXPORT_ALL_SYMBOLS 构建出来的**那一份，否则导入表被裁过，提取不全。

## 构建完必须验四家网盘

漏导一个符号不会在编译期报错，只会在运行时抛 `EntryPointNotFoundException` 或握手失败。
最小验证：用 `GeZi.Core` 的 `OpenSslTls.Get` 打四家 + 一个 CDN 域名，
夸克/UC 应返回 `401 require login`、阿里/迅雷返回 404/501（都是 HTTP 层应答，说明 TLS 已通）。

## 历史

| 日期 | 变更 |
|---|---|
| 2026-12-20 | 从 OpenSSL 3.5.7 换成 BoringSSL；同日改静态 CRT（去掉 VC 运行库依赖）；同日加 `.def` 精确导出（-0.75 MB） |
