#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""生成 BoringSSL 的精确导出清单（ssl.def / crypto.def）。

为什么需要：BoringSSL 的 CMake 在 Windows 上只能靠
`CMAKE_WINDOWS_EXPORT_ALL_SYMBOLS=ON` 才会导出符号，而那样会把**全部**函数都导出
（实测 ssl.dll 3728 个、crypto.dll 6283 个），链接器的 /OPT:REF 一个函数都裁不掉。
改成显式 .def 后：ssl.dll 导 16 个、crypto.dll 导 351 个，体积 3.34 MB → 2.59 MB。

用法（需要 VS 的 dumpbin 和一份**全导出**版的 ssl.dll）：
    python tools/boringssl/gen-defs.py --dumpbin "<VS>/VC/Tools/MSVC/*/bin/Hostx64/x64/dumpbin.exe" \
                                       --ssl-dll <全导出构建的 ssl.dll>

只改 P/Invoke 声明、没换 BoringSSL 版本时，不用跑本脚本 —— 直接手工在 .def 里加一行。
"""

import argparse
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
TRANSPORT = os.path.join(REPO, "src", "GeZi.Core", "Support", "OpenSslTls.cs")

# ssl.dll 依赖的 DLL（导入表分段用）。改 BoringSSL 版本时若多了别的系统 DLL，
# 这里要跟着加，否则会把系统导入误当成 crypto 的。
CRYPTO = "crypto.dll"
STOP = ("KERNEL32.dll", "WS2_32.dll", "ADVAPI32.dll", "USER32.dll")


def pinvoke_names(macro):
    """从 OpenSslTls.cs 里抽出用某个 DllImport 宏声明的函数名。"""
    with open(TRANSPORT, encoding="utf-8") as f:
        src = f.read()
    pattern = r"DllImport\(" + macro + r"[^\]]*\][^;]*?extern\s+[^(]*?(\w+)\s*\("
    return {m.group(1) for m in re.finditer(pattern, src, re.S)}


def crypto_imports(dumpbin, ssl_dll):
    """读全导出版 ssl.dll 的导入表，取它从 crypto.dll 里要的函数。"""
    proc = subprocess.run(
        [dumpbin, "-nologo", "-imports", ssl_dll],
        stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
    )
    text = proc.stdout.decode("utf-8", "replace")
    if CRYPTO not in text:
        raise SystemExit("导入表里没找到 %s：%s" % (CRYPTO, ssl_dll))
    seg = text.split(CRYPTO, 1)[1]
    for stop in STOP:
        if stop in seg:
            seg = seg.split(stop, 1)[0]
    return set(re.findall(r"^\s+[0-9A-F]{1,8}\s+([A-Za-z_]\w*)\s*$", seg, re.M))


def write_def(name, syms):
    path = os.path.join(HERE, name + ".def")
    with open(path, "w", encoding="utf-8", newline="\r\n") as f:
        f.write("LIBRARY %s\r\nEXPORTS\r\n" % name)
        for s in sorted(syms):
            f.write("    %s\r\n" % s)
    print("%-12s %d 个符号" % (name + ".def", len(syms)))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dumpbin", required=True, help="dumpbin.exe 的完整路径")
    ap.add_argument("--ssl-dll", required=True, help="全导出（EXPORT_ALL_SYMBOLS）构建出的 ssl.dll")
    args = ap.parse_args()

    ssl_syms = pinvoke_names("SslDll")
    crypto_syms = pinvoke_names("CryptoDll") | crypto_imports(args.dumpbin, args.ssl_dll)
    if len(ssl_syms) < 10 or len(crypto_syms) < 100:
        raise SystemExit("提取结果异常（ssl=%d crypto=%d），检查 OpenSslTls.cs 与 dumpbin 输出"
                         % (len(ssl_syms), len(crypto_syms)))
    write_def("ssl", ssl_syms)
    write_def("crypto", crypto_syms)


if __name__ == "__main__":
    sys.exit(main())
