"""部署 GeZi 到测试目录（工作区外运行用）。

⚠️ **绝对不能用 `cp -r bin/Release/net48/. 目标/`** ——
   那会把用户自己的 `GeZi.config.xml`（含 DPAPI 加密的登录态）和
   `GeZi.state.json`（未完成任务/历史）**覆盖成构建输出的空默认值**，
   等于把用户的登录状态和设置清空。（2026-10-03 我犯过这个错，靠备份的
   cookie.txt 才恢复回来。）

所以这里**白名单复制**：只搬二进制 + 配置模板，绝不碰用户数据文件。

用法：
    python tools/deploy.py --dst C:/Users/dove/GeZiTest/GeZiRelease
    python tools/deploy.py --dst ... --config Debug
    GEZI_DEPLOY_DIR=C:/Users/dove/GeZiTest/GeZiRelease python tools/deploy.py

（2026-12-20 收进仓库：原来这份脚本只存在于 C:\\Users\\dove\\GeZiTest\\deploy.py，
  备份和换机器都带不走，等于部署流程不在版本控制里。）
"""
import argparse
import os
import shutil
import sys

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DEFAULT_SRC_ROOT = os.path.join(REPO_ROOT, "src", "GeZi", "bin")

# 只复制这些后缀（白名单）
COPY_EXT = {".exe", ".dll", ".pdb", ".config", ".xml", ".json"}
# 但用户数据文件即使后缀命中也不许覆盖 —— 显式拉黑
NEVER_OVERWRITE = {"gezi.config.xml", "gezi.state.json"}
# 旧版 OpenSSL 的 DLL 已被 BoringSSL（ssl.dll / crypto.dll）取代，部署时顺手清掉
OBSOLETE = {"libssl-3-x64.dll", "libcrypto-3-x64.dll"}


def deploy(src_root, dst, cfg):
    src = os.path.join(src_root, cfg, "net48")
    if not os.path.isdir(src):
        print("!! 找不到构建输出: " + src)
        return False
    os.makedirs(dst, exist_ok=True)

    copied = skipped = removed = 0
    for name in os.listdir(src):
        low = name.lower()
        s = os.path.join(src, name)
        d = os.path.join(dst, name)
        if os.path.isdir(s):
            continue
        if low in NEVER_OVERWRITE:
            print("   跳过用户数据文件: " + name)
            skipped += 1
            continue
        if os.path.splitext(low)[1] not in COPY_EXT:
            continue
        shutil.copy2(s, d)
        copied += 1

    for name in sorted(OBSOLETE):
        d = os.path.join(dst, name)
        if os.path.exists(d):
            os.remove(d)
            removed += 1
            print("   已删除过期库: " + name)

    # 部署后自检：用户数据文件必须还在
    cfg_file = os.path.join(dst, "GeZi.config.xml")
    ok = True
    if os.path.exists(cfg_file):
        txt = open(cfg_file, encoding="utf-8", errors="replace").read()
        has = "<Cookie>" in txt and len(txt.split("<Cookie>")[1].split("<")[0].strip()) > 10
        print("   自检 GeZi.config.xml 的 Cookie 是否还在: " + ("是" if has else "**否 —— 被清空了！**"))
        ok = has
    else:
        print("   自检 GeZi.config.xml: 不存在（用户还没登录过，正常）")

    print("   %s: 复制 %d 个文件，跳过 %d 个用户数据文件，清除 %d 个过期库"
          % (dst, copied, skipped, removed))
    return ok


def main():
    ap = argparse.ArgumentParser(description="部署 GeZi 构建产物到测试目录（白名单复制）")
    ap.add_argument("--src-root", default=DEFAULT_SRC_ROOT, help="bin 根目录，默认 src/GeZi/bin")
    ap.add_argument("--dst", default=os.environ.get("GEZI_DEPLOY_DIR", ""),
                    help="目标目录，也可用环境变量 GEZI_DEPLOY_DIR")
    ap.add_argument("--config", default="Release", help="构建配置，默认 Release")
    a = ap.parse_args()

    if not a.dst:
        print("!! 必须指定 --dst 或设置 GEZI_DEPLOY_DIR")
        return 2

    print("== 部署 " + a.config + " -> " + a.dst + " ==")
    return 0 if deploy(a.src_root, a.dst, a.config) else 1


if __name__ == "__main__":
    sys.exit(main())
