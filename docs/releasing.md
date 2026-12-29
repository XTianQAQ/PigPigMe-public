# 面向公众的发布流程

发布对象是程序和干净默认资源。开发者与使用者自己的配置、账号、密钥、会话、训练记录、待办和备份都不属于发布内容。

## 首次公开前

1. 程序代码和公开版原创默认素材使用 [MIT 许可证](../LICENSE)，发布时一并附上。
2. Windows 仅从 `assets/windows/互动素材` 分发选定的 12 份图片，校验目录、文件数量与哈希。不得从运行中的程序目录收集文件。图片许可详见 [第三方声明](../THIRD_PARTY_NOTICES.md)。
3. 审查所有待公开 Git 引用的历史，不只审查当前工作区。首次公开使用全新的干净仓库，不把旧私人仓库的历史、标签或附件导入。
4. 审查 GitHub Releases、Actions artifacts、说明正文和其他已上传附件。个人数据备份即使经过加密，也应移出面向公众的发布记录。
5. 若曾发现真实凭据，先撤销或轮换，再处理历史与其他副本。仓库公开会使已存在的历史和附件可被他人访问；新公开仓库只导入经过审查的代码和原创资源。旧私人仓库保持私有。

## 发布安全门禁

从仓库根目录执行。需要 Git 和 Python 3：

```powershell
py -3 tools/release-safety.py --root . --tracked
py -3 tools/release-safety.py --root . --history
py -3 -m unittest discover -s tests -p release_safety_test.py
```

Mac / Linux 上可将 `py -3` 替换为 `python3`。

门禁检查不应输出秘密值。任何真实凭据、浏览器资料、个人记录或备份命中，都应停止发布并检查原因。扫描器无法证明不存在所有未知格式的秘密，人工审阅暂存内容、Git 历史和远端附件仍有必要。

`.gitignore` 只防止新的误加入，不能删除已经跟踪或上传的文件。不要为了绕过检查而添加覆盖整个目录或所有历史的宽泛白名单。

## 发布 Mac 正式版

1. 将要发布的源码合到 `main`，打开 [Actions → Publish macOS](https://github.com/XTianQAQ/PigPigMe-public/actions/workflows/publish-macos.yml)，点击 **Run workflow**，选择 `main`。
2. 在 `version` 中填写新版本号，如 `1.0.3` 或 `v1.0.3`。可选填 `summary`，供客户端显示更新摘要。如果已提交 `docs/releases/macos-v1.0.3.md`，优先使用这份说明，其中要有「## 更新内容」小节。两者都没有时，工作流会附上版本对比链接。
3. 点击 **Run workflow**，等待审查、两种架构的构建和发布完成。也可在登录 GitHub CLI 后执行下面的命令，版本号请替换成实际目标版本。

```sh
gh workflow run publish-macos.yml --ref main -f version=1.0.3
```

工作流以触发时的提交为准，在 Apple Silicon 和 Intel 上分别测试、打包、签名并验证启动。发布附件只有两个 Mac ZIP 和 `SHA256SUMS.txt`。工作流会创建标签，勿提前推送 `v*` 标签，以免触发原有的跨平台发布流程。

发布后，工作流检查公开附件、下载地址和 SHA-256，再基于最新的 `main` 提交 README 的 Mac 下载链接、更新说明和校验清单链接。Windows 下载地址和历史升级提示保持原样。只在内容变化时提交，不强推。

若 Release 已公开但 README 更新失败，排查报错后在 `main` 上用相同版本号重新运行。当前正式版只复核附件并修复链接，更低的版本会被拒绝。若标签存在却没有完整公开的 Release，请先检查该标签和草稿，工作流不会覆盖它们。修改工作流、脚本或对应测试时，推送到 `main` 只会运行只读检查，不会发布版本。

## 从干净源码构建

CI 使用新的检出目录和临时输出目录，不读取维护者本机的 `dist`、`.work` 或操作系统用户数据。各用户首次启动后才生成自己的个人数据。

Windows 发行包：

```powershell
./check.ps1
./check-desktop.ps1
./build-windows-release.ps1 -Version 1.0.1
```

Windows 单独发布使用 `windows-v主版本.次版本.修订号`，例如 `windows-v1.0.1`。构建时传入对应的纯数字版本。只上传 `PigPigMe-win-x64.zip` 和单独生成的 `SHA256SUMS.txt`，无需改动其他平台的发布。更新客户端兼容旧的 `v主版本.次版本.修订号` 标签。

Windows 分发包包含 x64 的 .NET 10 LTS 运行时、主程序和 selection-worker。QOJ 需要系统中的 WebView2 Evergreen Runtime，不将维护者本机的浏览器运行时或用户资料复制进包。

Mac 发行包在相应原生构建机上生成：

```powershell
./check-desktop.ps1
./build-macos.ps1 -Runtime osx-arm64
./build-macos.ps1 -Runtime osx-x64
```

Mac 包自带 .NET 10 LTS 运行时并使用当前配置的 ad-hoc 签名。Apple Developer ID 签名与公证尚未配置，发行说明必须如实保留这一点。最低系统版本及功能差异见 [Mac 说明](macos.md)。

构建脚本拒绝覆盖已有分发目录，避免将干净输出与使用过的应用混合。本机开发用的 `build.ps1` 则刻意保留个人设置和素材，不能把其输出直接当作分发包。

## 检查产物

对各已解压的应用目录执行：

```powershell
py -3 tools/release-safety.py --root . --package <应用目录>
```

包中不得包含 `user-data`、QOJ / WebView2 / WebKit 用户资料、API 密钥文件、实际 `settings.json` / `training.json` / `todo.json` / `translation.json`、运行诊断、个人备份、旧版恢复密钥、源码调试符号、构建缓存或素材原始备份。

应用运行所需的 `*.deps.json`、`*.runtimeconfig.json`、动作定义与来源清单可以随程序分发，它们不能携带本机配置。对打包 ZIP 还应检查文件清单、解压路径与敏感文件，避免多套一层压缩绕过目录检查。

在测试账户或临时数据目录启动产物，确认首次启动没有绑定账号、已有记录或 API 密钥。测试数据和诊断必须保留在包外；打包完成后核对 Windows 与两种 Mac 架构的可执行文件、签名状态和 SHA-256。

## 发布附件

面向他人的 Release 只上传经验证的固定文件：

- `PigPigMe-win-x64.zip`
- `PigPigMe-osx-arm64.zip`
- `PigPigMe-osx-x64.zip`
- `SHA256SUMS.txt`
- 必要的通用使用说明

发布说明应包含系统要求、安装方法、当前功能差异、签名与公证状态，不应包含个人账号、数据包地址、恢复密钥或维护者的本机路径。每位用户自行绑定自己的 DeepSeek 与 OJ 账号。

发布 macOS 下载包时，将 GitHub 标签完整传给 `build-macos.ps1` 的 `-ReleaseTag`，例如 `v0.2.0-preview.4`。`-Version` 仍使用 `0.2.0` 供 macOS 版本字段使用。在 Release 正文的「更新内容」二级标题下写几条用户可见的改动。更新窗口会读取这个小节和 GitHub 提供的下载包 SHA-256。

发布后再次查看远端附件列表与哈希，确认未混入旧的私人迁移文件。不要从本机目录批量上传通配符匹配到的所有文件。
