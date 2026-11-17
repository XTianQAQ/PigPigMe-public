# PigPigMe macOS 版

Mac 客户端使用 Avalonia，与 Windows 原版共用训练、待办和翻译的核心逻辑。每位用户使用自己的账号、API 密钥和本机数据目录。

## 安装

支持 macOS 14 Sonoma 及以上。Apple Silicon（M 系列）选择 `PigPigMe-osx-arm64.zip`；Intel 选择 `PigPigMe-osx-x64.zip`。可在“ → 关于本机”查看芯片或处理器。

从 [GitHub Releases](https://github.com/XTianQAQ/PigPigMe-public/releases) 下载对应 ZIP，解压后把 `PigPigMe.app` 拖入“应用程序”。应用自带 .NET 10 LTS 运行时，普通用户无需安装 SDK 或运行时。不要下载 GitHub 自动生成的 Source code 压缩包作为安装包。

当前版本使用 ad-hoc 签名，尚未使用 Apple Developer ID 签名和公证。首次打开如被系统拦截，确认下载来源后，在“系统设置 → 隐私与安全性”允许本次打开，不需要关闭 Gatekeeper。首次截图需要屏幕录制授权；首次翻译可能出现登录钥匙串授权提示。

## 使用与功能

启动后右键小猪，或点击菜单栏图标打开功能窗口。

- 透明置顶桌宠、GIF 动画、点击、快速十连点和拖动反应；启动时待在原地。
- 训练账号绑定、CF / AtCoder / 牛客公开同步、洛谷公开过题、手动 VP 与补题、置顶与备注、总 AC、北京时间今日 AC、提交热力图。
- QOJ 在原生 WebKit 窗口中完成官方登录，在同一浏览器环境读取绑定统计账号最近 5 页；按绑定账号隔离网站数据。
- 待办增删编辑、删除撤销、P0～P4、截止时间、长期与每日/每周/每月规则、排序。
- DeepSeek 文字与截图翻译、流式输出、停止、复制、目标语言、模型、HTTPS 服务设置和连接检测。截图预览后由用户点击“翻译”发送。
- 可导入、导出个人迁移包；加密 `.ppmb` 包使用单独保管的恢复密钥。

首次翻译前在“设置与迁移”填写自己的 API 密钥。更换 HTTPS 服务来源时需重新填写该服务的密钥。首次同步前绑定自己的平台账号；QOJ 登录账号可以与统计目标不同，界面会显示统计目标。

## 与 Windows 的差异

Mac 预览版尚无系统级划词/截图全局快捷键、全屏自动隐藏、全局鼠标闲置触发和复杂公式阅读排版。译文展示可复制的 Markdown / LaTeX 原文，提交页显示最近 200 条，完整记录仍保留在本机。

超过 64 MB 解码缓存的 GIF 只显示首帧。截图权限、钥匙串访问、QOJ 站点验证、菜单栏与多屏体验还需要在各用户的实际 Mac 环境中验证。不同平台和网站会限制公开记录的范围，详见 [训练说明](training.md)。

## 数据与迁移

配置、训练账号和记录、待办及自定义素材保存在：

```text
~/Library/Application Support/PigPigMe/
```

API 密钥保存在当前用户的 macOS 登录钥匙串中，按 HTTPS 服务来源隔离。QOJ 使用独立的 WebKit 网站资料。更新或替换 `.app` 不覆盖这些本机数据。具体网络与存储范围见 [隐私说明](../PRIVACY.md)。

从 Windows 迁移时，先退出 Windows 猪猪，再在源码项目目录运行：

```powershell
./tools/export-migration.ps1 -Destination "$env:USERPROFILE/Desktop/PigPigMe-data.zip"
```

迁移包包括训练账号与记录、翻译选项、待办和自定义素材，不包括 API 密钥、浏览器会话、诊断或开发文件。普通 ZIP 未加密，仍含个人数据；请通过自己的可信渠道传输，不要提交到源码仓库或公开 Release。

在 Mac 的“设置与迁移 → 导入迁移包”选择 ZIP 或加密 `.ppmb`。加密包需要单独保存的恢复密钥。为避免覆盖，导入要求数据目录没有已有文件；首次自动创建的空素材目录不影响导入。导入后关闭并重新打开功能窗口，再填写 API 密钥并登录 QOJ。

如果 Mac 上已经有记录，先导出并退出，将整个数据目录另行备份后再迁移。原 Windows 数据不会被修改。请自行保留恢复密钥，项目公开下载页不提供个人备份或密钥。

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
