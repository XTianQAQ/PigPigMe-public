# PigPigMe macOS 版

Mac 客户端使用 Avalonia，与 Windows 原版共用训练、待办和翻译的核心逻辑。每位用户使用自己的账号、API 密钥和本机数据目录。

## 安装

支持 macOS 14 Sonoma 及以上。Apple Silicon（M 系列）选择 `PigPigMe-osx-arm64.zip`；Intel 选择 `PigPigMe-osx-x64.zip`。可在“ → 关于本机”查看芯片或处理器。

从 [GitHub Releases](https://github.com/XTianQAQ/PigPigMe-public/releases) 下载对应 ZIP，解压后把 `PigPigMe.app` 拖入“应用程序”。应用自带 .NET 10 LTS 运行时，普通用户无需安装 SDK 或运行时。不要下载 GitHub 自动生成的 Source code 压缩包作为安装包。

当前版本使用 ad-hoc 签名，尚未使用 Apple Developer ID 签名和公证。首次打开如被系统拦截，确认下载来源后，在“系统设置 → 隐私与安全性”允许本次打开，不需要关闭 Gatekeeper。首次翻译可能出现登录钥匙串授权提示。

## 使用与功能

启动后右键小猪，或点击菜单栏图标打开功能窗口。

- 透明置顶桌宠、GIF 动画、点击、快速十连点和拖动反应；启动时待在原地。
- 训练账号绑定、CF / AtCoder / 牛客公开同步、洛谷公开过题、VP 与补题、置顶与备注、总 AC、北京时间今日 AC、提交热力图。同步后自动整理牛客周赛、练习赛、月赛，AtCoder ABC 和 Codeforces Div. 2、Div. 3 的待 VP 与补题。提交墙支持搜索、按日期筛选和分页。
- QOJ 在原生 WebKit 窗口中完成官方登录，并按绑定账号隔离网站数据。授权后，常规同步会复用该会话，增量读取提交，每次最多 100 页。
- 待办增删编辑、删除撤销、P0～P4、截止时间、长期与每日/每周/每月规则、排序。
- DeepSeek 文字翻译支持流式输出、停止、复制、模型与 HTTPS 服务设置和连接检测。在原文框上方点击「目标语言」，可在下拉菜单直接切换简体中文、法语、俄语或英语。也可以在「设置」中选定默认语言。
- 默认按 ⌘Z 直接框选截图，松开后将选区发送给已配置的翻译服务，Esc 取消。可在「设置」更改或关闭快捷键。首次使用需在 macOS 允许屏幕录制，截图翻译需配置支持图片输入的模型。

首次翻译前在“设置”填写自己的 API 密钥。更换 HTTPS 服务来源时需重新填写该服务的密钥。在“设置 → OJ 账号绑定”填写账号并保存后会同步。打开“比赛与补题”时也会同步，页面可见且窗口未最小化时每 15 分钟刷新一次。也可点击“同步”立即刷新。QOJ 待授权、授权过期或需要站点验证时，可点击底部的提示打开登录窗口，也可右键点击“同步”主动授权或查看同步详情。QOJ 登录账号可以与统计目标不同，界面会显示统计目标。应用使用内置登录窗口保存的会话进行同步。

## 软件更新

主窗口右上角的下载图标可以检查 GitHub Release。有适合这台 Mac 的新版时，图标旁会亮起薄荷绿小点。打开后可以查看更新摘要并下载 ZIP。

下载通过校验后，Finder 会定位 ZIP。解压后退出 PigPigMe，替换原来的 `PigPigMe.app`，再打开新版。新版首次启动会显示对应 Release 的更新摘要。首次从旧版安装带更新入口的版本时，应用会记录当前版本，供以后判断更新是否完成。

## 与 Windows 的差异

Mac 版尚无系统级划词全局快捷键、全屏自动隐藏和全局鼠标闲置触发。

译文完成后会自动收起输入框，点击“展开输入”可以继续编辑。阅读视图保留标题、列表和代码，用内置的 [KaTeX](https://katex.org/docs/supported) 和字体在本机排版数学公式，支持行内公式、矩阵、分段函数和多行推导。超宽的独立公式可横向滚动。公式排版无需联网或安装 TeX，翻译请求仍使用设置中的服务。

阅读视图不编译整份 LaTeX 文档，也不加载外部宏包。遇到不支持的命令或缺失括号时，可能保留命令或公式源码。“查看原文”可切回原始译文，“复制译文”保留 Markdown 和 LaTeX 写法。

超过 64 MB 解码缓存的 GIF 只显示首帧。钥匙串访问、QOJ 站点验证、菜单栏与多屏体验还需要在各用户的实际 Mac 环境中验证。不同平台和网站会限制公开记录的范围，详见 [训练说明](training.md)。

## 本地数据

配置、训练账号和记录、待办及自定义素材保存在：

```text
~/Library/Application Support/PigPigMe/
```

API 密钥保存在当前用户的 macOS 登录钥匙串中，按 HTTPS 服务来源隔离。QOJ 使用独立的 WebKit 网站资料。更新或替换 `.app` 不覆盖这些本机数据。具体网络与存储范围见 [隐私说明](../PRIVACY.md)。

换电脑后，在「设置 → OJ 账号绑定」重新绑定账号即可同步各平台可提供的记录。QOJ 需要重新授权，翻译 API 密钥需要重新填写。待办、手写备注、自定义计划和互动素材属于本机数据。

## 开发和打包

需要 .NET 10 LTS SDK 或更新兼容 SDK、Xcode Command Line Tools 和 PowerShell 7。依赖版本固定在项目文件中，恢复需要访问 NuGet。生成原创默认素材的脚本与源码见 [第三方声明](../THIRD_PARTY_NOTICES.md)。

```powershell
./check-desktop.ps1
./build-macos.ps1 -Runtime osx-arm64
./build-macos.ps1 -Runtime osx-x64
```

完整 `.app` 包在 Mac 上构建：编译 Swift QOJ 助手、生成图标、放置 Resources、设置执行权限、签名并验证后输出 ZIP。Windows 可进行托管代码检查和界面预览，不能代替 Apple SDK 编译、签名和公证。

分发流程只从干净源码与默认资源构建，不读取开发者本机配置。输出目录必须是新目录；CI 分别在 Apple Silicon 和 Intel Mac 上构建、启动和渲染检查。发布安全门禁与附件规则见 [发布流程](releasing.md)。

参考：[Avalonia 官方 macOS 打包说明](https://docs.avaloniaui.net/docs/deployment/macos)。
