# 猪猪 · PigPigMe

PigPigMe 是一个 Windows / macOS 桌面宠物，提供互动、待办、算法竞赛训练记录和 DeepSeek 翻译。每位用户自行配置 API 密钥和 OJ 账号，个人数据保存在自己的电脑上。

## 下载与安装

从 [GitHub Releases](https://github.com/XTianQAQ/PigPigMe-public/releases) 选择一个版本，在 Assets 中下载对应 ZIP。GitHub 自动生成的 Source code 压缩包用于源码开发，不是可直接运行的应用。

| 系统 | 下载文件 | 安装方式 |
|---|---|---|
| Windows 10 / 11，64 位 | [`PigPigMe-win-x64.zip`](https://github.com/XTianQAQ/PigPigMe-public/releases/download/windows-v1.0.1/PigPigMe-win-x64.zip) | 解压整个目录，打开 `PigPigMe/PigPigMe.exe` |
| macOS 14+，Apple Silicon（M 系列） | [`PigPigMe-osx-arm64.zip`](https://github.com/XTianQAQ/PigPigMe-public/releases/download/v1.0.2/PigPigMe-osx-arm64.zip) | 解压后把 `PigPigMe.app` 拖入“应用程序” |
| macOS 14+，Intel | [`PigPigMe-osx-x64.zip`](https://github.com/XTianQAQ/PigPigMe-public/releases/download/v1.0.2/PigPigMe-osx-x64.zip) | 解压后把 `PigPigMe.app` 拖入“应用程序” |

Windows v1.0.1 是免安装 ZIP，未使用代码签名。可用 PowerShell 执行 `Get-FileHash .\PigPigMe-win-x64.zip -Algorithm SHA256`，与 [SHA256SUMS.txt](https://github.com/XTianQAQ/PigPigMe-public/releases/download/windows-v1.0.1/SHA256SUMS.txt) 比对。首次使用请完整解压。以后可在「设置与工具 → 更新」检查新版。

分发包自带 .NET 10 LTS 运行时，普通用户无需安装 .NET SDK。Windows 请将整个应用目录放在当前用户可写的位置，保留 DLL、`assets` 和 `selection-worker`，不要只移动 EXE。QOJ 内嵌登录需要 [Microsoft Edge WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/#download-section)；若系统尚未安装，按微软安装提示完成后重新打开软件。

[macOS v1.0.2 更新说明](https://github.com/XTianQAQ/PigPigMe-public/releases/tag/v1.0.2) · [Mac 安装包 SHA-256 校验清单](https://github.com/XTianQAQ/PigPigMe-public/releases/download/v1.0.2/SHA256SUMS.txt)

从 macOS v1.0.1 或更早版本升级时，请退出猪猪，解压并替换原应用。装好 v1.0.2 后，下次可在主窗口右上角检查更新，点击「更新并重启」即可自动安装。

Mac 版使用 ad-hoc 签名，尚未通过 Apple Developer ID 签名和公证。若系统拦截，确认下载来源后，在“系统设置 → 隐私与安全性”中允许本次打开，无需关闭 Gatekeeper。首次访问钥匙串时可能需要系统授权。Mac 功能差异见 [macOS 说明](docs/macos.md)。

发布附件中的 `SHA256SUMS.txt` 可用于比对下载文件的 SHA-256；它用于完整性核对，不代替发布者代码签名。

## 首次使用

1. 启动后右键小猪，打开待办、比赛与补题、翻译或设置。
2. 待办和桌宠互动可以离线使用，无需填写账号。
3. 要翻译时，在 DeepSeek 设置中填写自己的 API 密钥；可设置目标语言、HTTPS 服务地址和模型，保存前可以检测连接。默认服务为 DeepSeek。
4. 要同步训练记录时，在账号设置中绑定自己的平台账号或 UID。QOJ 需要在官方网页中完成登录和站点验证。

应用不提供共享 API 密钥或共享 OJ 账号。API 服务费用和平台访问权限由使用者自己的账号承担。

## 功能

- **桌宠互动**：启动时待在原地，支持点击、快速十连点和拖动反应；可配置自己的互动素材。
- **待办清单**：P0～P4 优先级、截止日期和时间、进度备注、普通/长期/每日/每周/每月规则、编辑删除与撤销。macOS 工具栏采用统一的深色圆角样式，可按优先级或截止时间排序。
- **比赛与补题**：近期赛程、VP 与补题计划、备注、平台账号同步、提交记录、总 AC 和北京时间今日 AC。不同平台可提供的数据范围不同，见 [训练清单说明](docs/training.md)。
- **翻译**：文字翻译、流式输出、停止、复制、阅读排版、HTTPS 兼容服务及模型设置。macOS 可在原文框上方选择简体中文、法语、俄语或英语。macOS 默认按 ⌘Z 直接框选，选完自动提交截图翻译。Mac 版内置 KaTeX 和数学字体，可离线排版译文中的矩阵、分段函数和多行公式。Windows 支持截图翻译和全局划词/截图快捷键。

Windows 操作详见 [使用说明](使用说明.txt)，Mac 操作及当前差异详见 [macOS 说明](docs/macos.md)。自动识别测评网站的结果反应尚未接入。

## 数据与隐私

| 内容 | Windows | macOS |
|---|---|---|
| 配置、训练账号与记录 | 应用目录的 `user-data/` | `~/Library/Application Support/PigPigMe/` |
| 待办 | `%LOCALAPPDATA%/PigPigMe/` | 同上 |
| API 密钥 | 当前 Windows 账户 DPAPI 加密 | 当前用户的登录钥匙串 |
| QOJ 会话 | 应用的 WebView2 用户资料目录 | 按绑定账号隔离的 WebKit 网站资料 |

默认安装包不包含个人配置、API 密钥、浏览器会话、账号或训练记录。各用户应保管自己的应用数据目录；不要共用或直接上传使用过的整个应用文件夹。

训练同步会访问所绑定的 OJ 平台及相关公开数据源；翻译时，原文或用户确认的截图会发送给自己配置的 API 服务。macOS 完成框选即提交，框选临时文件在读取后删除。应用不会自动将个人数据上传到 GitHub。

更换电脑后，重新绑定 OJ 账号即可同步平台可提供的记录，QOJ 需要重新授权，翻译 API 密钥需要重新填写。待办、手写备注、自定义计划和互动素材保存在本机。详细数据范围、备份与删除方式见 [隐私说明](PRIVACY.md)。

## 开发与检查

源码开发需要 .NET 10 LTS SDK 或更新兼容 SDK。依赖版本固定在项目文件中，首次恢复需要访问 NuGet；macOS 原生组件还需要 Xcode Command Line Tools 和 PowerShell 7。

```powershell
# Windows 原版及共享核心检查
./check.ps1

# 跨平台客户端及翻译设置检查
./check-desktop.ps1

# 更新本机开发实例，保留原有用户数据
./build.ps1
```

面向他人的分发包必须使用独立的干净构建流程：

```powershell
./build-windows-release.ps1 -Version 1.0.1
./build-macos.ps1 -Runtime osx-arm64
./build-macos.ps1 -Runtime osx-x64
```

Windows 版默认带有 5 个动作文件夹、12 份 GIF 和 PNG。右键小猪打开「设置与工具 → 互动素材」，可打开文件夹并重新加载。应用内更新保留用户的替换、添加和删除。手动升级请勿覆盖自己的 `互动素材` 和 `user-data`。

其他平台默认小猪的可编辑矢量参考见 [pig.svg](assets/original-source/pig.svg)，生成脚本为 [generate-original-assets.py](tools/generate-original-assets.py)。素材生成使用 Pillow 11.3.0；普通使用和应用构建不需要 Python 绘图库。

发布前执行源码、历史和包内容检查，详见 [发布流程](docs/releasing.md)。请勿将本机 `dist`、`user-data`、诊断、个人备份或素材原始备份加入 Git。

结构和扩展约定见 [架构](docs/architecture.md)、[性能](docs/performance.md) 和 [验证记录](docs/verification.md)。问题报告请先阅读 [安全说明](SECURITY.md)。

## 代码与素材许可

程序代码和公开版的原创默认小猪素材采用 [MIT 许可证](LICENSE)。Windows 版随附的互动图片及主要待机图由各自权利人保留权利，不纳入代码的 MIT 许可。

第三方软件依赖仍遵循各自许可证。说明见 [第三方声明](THIRD_PARTY_NOTICES.md)。
