# 译镜

译镜是面向个人使用的 Windows 10/11 x64 托盘工具，提供截图翻译、复制文字翻译和基于 Everything 的文件名/路径搜索。翻译使用 OpenAI 兼容接口，OCR 使用随包离线 Tesseract 中英文模型，截图原图不会保存到磁盘。

## 功能

- `Ctrl+Alt+S`：框选屏幕区域，本地 OCR 后调用 AI 翻译，并按微信方式在截图上覆盖译文。
- 连续两次 `Ctrl+C`：翻译剪贴板文字，鼠标附近显示浮窗。
- `Ctrl+Alt+Space`：打开搜索面板，支持文件名、路径、`ext:`、通配符和正则表达式。
- 托盘菜单：暂停监听 5/30 分钟、最近 50 条翻译、设置、开机自启和退出。
- 快捷键可在设置中修改。

## 运行环境

- Windows 10 2004（19041）及以上 / Windows 11，x64。
- 解压完整文件夹后直接运行 `Yijing.exe`，无需预装 .NET 10、Windows OCR 语言包或 VC++ 运行库，无需管理员权限。
- 随包包含 .NET 10 Desktop Runtime、固定版本 Tesseract、简体中文/英文 LSTM 模型和 x64 VC++ DLL。保持多文件发布，不做 WPF trimming。
- 在设置中添加搜索目录。Everything 使用独立的 `Yijing` 命名实例，只索引用户选择的目录，数据保存在本机；不安装服务，不复用、修改或关闭默认 Everything 实例。首次扫描需要时间，不可访问目录会显示状态并保留配置。
- 搜索不承诺免服务整盘 NTFS 索引。随包附有版本信息、第三方许可和文件哈希。

便携启动、更新和数据位置见 [便携使用说明](docs/PORTABLE.md)。当前仅完成本机验证，干净 Windows 10/11 环境的验收尚未完成。

## 配置

首次启动会打开设置窗口：

1. 填写 OpenAI 兼容接口的 `Base URL`、`API Key` 和文本模型。
2. 默认 `Base URL` 为 `https://api.openai.com/v1`。
3. 如果要启用 OCR 失败兜底，填写视觉模型并勾选“允许多模态兜底”。
4. 点击“测试连接”确认接口可用。
5. `Base URL` 必须指向 OpenAI 兼容接口，通常以 `/v1` 结尾。如果误填成网页地址（例如 `/v1z`），译镜会提示“返回了网页而不是接口数据”。
6. 部分第三方站点的 `deepseek-v4.1-flash` 会尝试联网检索。译镜已过滤这类工具调用标记，并发送 `reasoning_effort: none` 和 `tool_choice: none`；站点明确拒绝某个参数时，会去掉该参数后重试。实际速度仍取决于所选模型和服务。
7. 每次接口请求的等待上限为 60 秒，包含响应正文读取、参数兼容重试和短暂错误重试。超时后直接提示失败，可以手动重试。

`API Key` 只写入 Windows 凭据管理器，不会进入 `settings.json`。设置和最近 50 条历史保存在 `%LOCALAPPDATA%\Yijing`。

程序包不含设置、历史或 Key；同机更新继续使用本机数据，换电脑不会随文件夹迁移。移动程序前先退出译镜；移动后手动启动一次，会更新已经启用的自启路径，不会自行开启自启。

## 快捷键

| 功能 | 默认快捷键 |
| --- | --- |
| 截图翻译 | `Ctrl+Alt+S` |
| 文件搜索 | `Ctrl+Alt+Space` |
| 文字翻译 | 连续两次 `Ctrl+C` |

快捷键被其他程序占用时，译镜会打开设置并标明冲突。可尝试 `Ctrl+Alt+Shift+S` 等其他组合；保存前会验证新组合，失败时保留原来可用的快捷键。

截图覆盖界面中：

- `Space`：切换原文和译文。
- `Ctrl+C`：复制完整译文。
- “复制原文”按钮 / `Ctrl+Shift+C`：按 OCR 顺序复制原文。识别完成后即可使用，翻译失败时仍可复制；无 OCR 文本或仅视觉模型翻译时禁用。不自动覆盖剪贴板，也不触发全局双击复制翻译。
- `Esc`：关闭。

搜索界面中：

- `Enter`：打开选中文件。
- `Ctrl+Enter`：在资源管理器中定位。
- `Shift+Enter`：复制完整路径。
- `Esc`：关闭。

## 开发

需要 .NET 10 SDK（x64）。如果使用当前用户目录下的隔离安装，在当前 PowerShell 会话中先设置 SDK 和运行时路径：

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
$env:PATH = "$env:DOTNET_ROOT;$env:PATH"
```

```powershell
dotnet restore Yijing.sln
dotnet build Yijing.sln -c Debug
dotnet test Yijing.sln -c Debug
./scripts/Build-Portable.ps1
./scripts/Test-PortablePackage.ps1 -ZipPath dist/Yijing-0.2.0-win-x64-portable.zip
```

测试使用本地模拟 HTTP 服务和固定占位 Key 验证翻译协议，不读取用户的真实 API Key；设置窗口的布局测试使用独立的测试凭据名，自启测试使用独立注册表测试项。文件搜索集成测试并行启动默认实例和译镜命名实例，验证目录范围、中文/空格/逗号路径、查询语法、数据库重启与默认实例不受影响。固定 PNG 样例验证离线 OCR，UI 测试覆盖原文复制与翻译失败路径。

发行脚本校验 `tools/portable-dependencies.json` 和 NuGet 锁文件，输出带版本号的 ZIP、SHA-256 与实测体积报告，并刷新 `dist/yijing-win-x64`；旧输出保存在 `dist/.previous`。启动探针在业务代码执行前退出，验证解压和移动后的本地运行时、WPF、原生 DLL 与 OCR，不读取凭据或调用翻译接口。详细的干净环境验收见 [验收清单](docs/PORTABLE-ACCEPTANCE.md)。

Everything SDK 的命名实例包装源码在 `tools/EverythingSdk`，使用 Visual Studio C++ x64 Build Tools 运行 `scripts/Build-EverythingSdk.ps1` 重建。更新任何第三方资源后，都应同步许可、版本和哈希，并重新执行发行验证。

文字翻译浮窗支持拖动标题栏，翻译完成后显示本次耗时。`%LOCALAPPDATA%\Yijing\app.log` 中的耗时记录分别标记本地 OCR、接口响应头等待、响应读取和整体处理时间，只包含耗时、状态、字符数或文本块数量，不记录原文、译文或 API Key。

可运行 `dotnet run --project tmp-probe\tmp-probe.csproj -- --measure`，使用固定英文样例测量本地 OCR 和当前已配置的翻译接口；结果写入 `%TEMP%\yijing-performance.log`。该诊断会发起真实接口请求，每次请求最多等待 45 秒，不修改设置或翻译历史。

## 已知限制

- 目标语言固定为简体中文。
- 文件搜索只查文件名和路径，不查文件内容；随包的 Everything 组件会把索引数据库写入 `%LOCALAPPDATA%\Yijing\Everything`。
- 截图原图不保存，只保存 OCR 文本和译文。
- self-contained 运行时和 OCR 资源会增加体积，以 ZIP 旁 `.release.json` 中的实测字节数为准，不设置 20 MiB 硬门槛。
- 当前没有安装包、自动更新和代码签名；本阶段仅生成本地便携发行包，不发布外部平台。
