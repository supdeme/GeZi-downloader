# 八家网盘扩展计划（定稿 2026-12-20，无 BT 版）

> 唯一权威：本文件是「四家新网盘接入」的计划定稿；逐轮进度看 `ROUNDS.md`，任务状态看 `LEDGER.md`。
> 用户拍板记录（2026-12-20）：
> 1. **先不做 BT**（本地磁力=BT 协议，一并推迟）；**磁链也先不做**；ED2K 不做。
> 2. 不做 BT 就**不引入 Gopeed**：不捆绑、不加进程、包体不变；将来加 BT 再引入，**现在不写任何 P2P 占位代码**。
> 3. 凡默认限速/并发值**必须允许用户调整**（上传限速随 BT 推迟，本期不涉及）。
> 4. 设置页八家并发用**两行 chips** 布局。
> 5. 天翼首期只做 **WebView2 Cookie 导入**登录；账密+手势验证码后期。
> 6. 保留 **AGPL-3.0** 许可证（关于页现状即 AGPL-3.0）。
> 7. UI 必须贴合现有设计语言；代码必须适配现有架构，**不写垃圾代码/空壳/投机抽象**。
> 8. 流程：先落本文档 → 备份 → 从移动 139 第一家开工。

## 一、本期范围

| 做 | 不做（推迟） |
|---|---|
| 移动 139 全链接入 | 本地 BT / 磁力 / ED2K |
| 城通网盘全链接入 | Gopeed 子进程 / P2P 设置卡 / 种子弹窗 / 任务行 P2P 列 |
| 天翼云盘全链接入（Cookie 登录） | BT 边下边播（网盘边下边播现状不动） |
| PikPak 全链接入 | PikPak 磁链离线（随磁链一起推迟） |
| 登录页 8 卡 / 设置页 8 家并发两行 chips / 下载页新域名识别 / 关于页文案 | 侧栏新导航项（不加） |
| 八家等价能力矩阵 + 逐家自检断言 | 任何 P2P 路由/接口/枚举占位 |

「全链」= 登录、自有盘浏览、分享解析、直链下载、转存清理（如需）、多账号、续传、错误三态、日志/诊断。

## 二、架构落点（不动分层、不动自研引擎）

分层不变：`Core ← DownloadEngine ← Providers ← Application ← GeZi`。
自研 FusionDownloader 一行不动；四家新网盘都是 HTTP 直链，走现有取链/调度/存储/校验链路。

| 接入点 | 改动 |
|---|---|
| `GeZi.Core` PanKind | 扩 4 值：C139 / Ctfile / Tianyi / PikPak（一次到位，本期需要） |
| `GeZi.Core.Support.LinkRoutePolicy` | 四家的通道/免转存能力判据进纯函数 |
| `GeZi.Providers/Shared/ShareUrlParser`、`PanUrlParser`、`PanEntryMapper` | 新域名识别与入口映射 |
| `GeZi.Providers/PanProviderRegistry` | 注册四家适配器 |
| `GeZi.Providers/{C139,Ctfile,Tianyi,PikPak}/` | 照 Quark/Aliyun 三件套模式：Constants / Client / Login |
| `GeZi.Providers/Shared/PanLoginGuard`、`PanLoginClassifier` | 四家登录态校验统一接入（Expired 才提示重登） |
| `AccountStore` | `accounts/{kind}/` 天然支持；DPAPI 沿用 |
| `LinkCache` Scope | 按账号指纹隔离沿用，新键入注册 |
| `PanHealPolicy` | 四家掉速下限/换链判据入表 |
| UI | 复用现有 Style/Brush/弹窗骨架，不引新设计体系 |

## 三、四家协议事实（三份独立参考互证；只参考接口事实与同证代码移植，保留署名）

参考源：`refs/wenxi/lib/data/providers/c139.dart`（AGPL）、`refs/LinkSwift/（改）网盘直链下载助手.user.js`（AGPL）、
`refs/YunX/app/src/main/kotlin/com/yunx/app/data/network/C139Api.kt`+`C139Constants.kt`（AGPL）。
GeZi 为 AGPL-3.0，同证移植兼容，**移植处保留原作者署名注释**。

### 移动 139（P0）
- 登录：WebView2 加载 yun.139.com（PC UA）取 Cookie：`authorization`（Basic base64）+ `skey`；YunX 另有 `Os_SSo_Sid`+`RMKEY` 双路径兜底。
- 自有直链：POST `https://personal-kd-njs.yun.139.com/hcy/file/getDownloadUrl`，头 `Authorization: <cookie authorization>`。
- 分享：解析走 `share-kd-njs.yun.139.com`；取链 `https://caiyun.139.com/stapi/outlink/content/download`（linkId+contentIds）或转存路径（以真机抓包定稿）。
- 风险：接口字段以真机响应为准，参考只作起点。

### 城通（P1）
- 登录：邮箱+账密 POST `rest.ctfile.com/p8/public/login/login` → Set-Cookie。
- 自有：`rest.ctfile.com/v1` `public/file/fetch_url`（session）；分享：`webapi.ctfile.com/get_down_url.php`（uid/fid/file_chk/wait_seconds）。
- 分享免转存；游客等待倒计时如实显示；免费档服务端限速如实提示。

### 天翼（P2）
- 首期登录：WebView2 Cookie 导入（`COOKIE_LOGIN_USER` 等）；accessToken 可从 `api.cloud.189.cn/open/oauth2/ssoH5.action` 重定向提取（LinkSwift 印证）。
- 直链：`api.cloud.189.cn/open/file/getFileDownloadUrl`，头 `AccessToken/Timestamp/Sign-Type:1/Signature`（MD5 排序参数串）。
- 分享需临时转存：建临时目录→saveShare→下载后清理（复用阿里模式与 StoredCleanupService）。

### PikPak（P3）
- 登录：账密 + `X-Device-Id` + `captcha_sign`（MD5）换 captcha token（`user.mypikpak.com/v1/shield/captcha/init`），OAuth refresh 续期；风控回退网页登录。
- 直链：GET `api-drive.mypikpak.com/drive/v1/files/{id}` → `links["application/octet-stream"].url`，兜底 `web_content_link`。
- 分享必须临时转存（restore+轮询就绪+清理）。
- 境外接口：网络不可达时如实提示（用户自备代理），不判死。

## 四、UI 适配清单（贴现有设计语言：浅灰蓝底/白圆角卡/深色主按钮/分段胶囊/绿徽标/每家彩点）

| 页面 | 改动 |
|---|---|
| 下载页 | 输入框识别四家新域名；「我的网盘」切换器 4→8（彩点+名字 chips，超宽换行） |
| 登录页 | 账号卡 4→8 两行×4，结构不变；天翼/移动=WebView2 登录窗复用；城通/PikPak=账密表单小窗（同 WebLoginWindow 风格）；当前状态 8 行；新彩点：天翼天蓝/移动绿/城通紫/PikPak 琥珀 |
| 设置页 | 单文件并发分段改两行 chips（夸克 UC 阿里 迅雷 / 天翼 移动 城通 PikPak），每 chip 内嵌步进，**全部可调**；存储卡补「八家同目录」说明 |
| 任务页 | 不加 tab/列；新网盘任务行走现有行结构，来源彩点区分 |
| 关于页 | 副标题改八家；教程/注意事项补新网盘说明；**不加 Gopeed 声明（本期不捆绑）**；AGPL-3.0 不动 |
| 侧栏/托盘/小窗 | 不动 |

## 五、代码纪律（回应「不写垃圾代码、代码适配」）

1. 只写本期需要的代码：无 P2P 接口/空枚举/注释占位/投机抽象。
2. 新 Provider 照现有三件套模式与命名；判据进 Core 纯函数并补自检断言（每加一条判据至少一条断言）。
3. UI 全部复用现有 Style/Brush/弹窗骨架；新控件先找现有同款。
4. 八家等价：节流/5xx429 退避/401 刷新一次/网络重试/取链失败隔离/TTL 判据/转存清理/完成校验，逐家矩阵核对，缺一项=bug。
5. 同证移植保留署名；接口字段以真机抓包定稿，参考只作起点。
6. 每轮收尾：backup tag+bundle → 编译 0 警告 → SELFTEST_OK → STATE/ROUNDS → 本地提交不推送 → 部署核哈希。

## 六、分期与验收

| 期 | 内容 | 真机验收 |
|---|---|---|
| P0 | 移动 139 全链 | 登录→自有下载→分享下载→续传→清理 各一次 |
| P1 | 城通全链 | 同上 + 游客倒计时显示 |
| P2 | 天翼全链（Cookie 登录） | 同上 + 签名头抓包核对 |
| P3 | PikPak 全链 | 同上 + 风控提示路径 |
| 每期内 | UI 适配随该家落地 | 目视 + 现有断言不回归 |

## 七、风险与未验证

- 四家接口字段/风控均**未真机验证**；参考互证只作起点，逐家以抓包定稿。
- 天翼 Cookie 有效期短，需续期/重导提示路径。
- PikPak 境外网络与 captcha 军备竞赛：失败三态化，不判死。
- 城通免费档限速为服务端行为，如实提示不承诺提速。
- 本轮（计划+139 协议层）全部行为改动只到编译+自检，真机复测逐期补。