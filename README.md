# 译镜

译镜是面向个人使用的 Windows 10 托盘工具，提供截图翻译、复制文字翻译和基于 Everything 的文件名/路径搜索。翻译使用 OpenAI 兼容接口，OCR 使用 Windows 本地 OCR，截图原图不会保存到磁盘。

## 功能

- `Ctrl+Alt+S`：框选屏幕区域，本地 OCR 后调用 AI 翻译，并按微信方式在截图上覆盖译文。
- 连续两次 `Ctrl+C`：翻译剪贴板文字，鼠标附近显示浮窗。
- `Ctrl+Alt+Space`：打开搜索面板，支持文件名、路径、`ext:`、通配符和正则表达式。
- 托盘菜单：暂停监听 5/30 分钟、最近 50 条翻译、设置、开机自启和退出。
- 快捷键可在设置中修改。

## 运行环境

- Windows 10/11 x64。
- [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0)。
- Windows OCR 中文语言包，建议同时安装英文语言包：
  ```powershell
  Add-WindowsCapability -Online -Name Language.OCR~~~zh-CN~0.0.1.0
  Add-WindowsCapability -Online -Name Language.OCR~~~en-US~0.0.1.0
  ```
- 文件搜索需要安装并运行 [Everything](https://www.voidtools.com/downloads/)。译镜会复用 Everything 的索引，不自行扫描磁盘。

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
- `Esc`：关闭。

搜索界面中：

- `Enter`：打开选中文件。
- `Ctrl+Enter`：在资源管理器中定位。
- `Shift+Enter`：复制完整路径。
- `Esc`：关闭。

## 开发

```powershell
dotnet restore Yijing.sln
dotnet build Yijing.sln -c Debug
dotnet test Yijing.sln -c Debug
dotnet publish src\Yijing\Yijing.csproj -c Release -r win-x64 --self-contained false -o dist\yijing-win-x64
```

测试使用本地模拟 HTTP 服务验证翻译协议；Everything 测试在检测不到用户会话实例或索引不可用时自动跳过。

文字翻译浮窗支持拖动标题栏，翻译完成后显示本次耗时。`%LOCALAPPDATA%\Yijing\app.log` 中的耗时记录分别标记本地 OCR、接口响应头等待、响应读取和整体处理时间，只包含耗时、状态、字符数或文本块数量，不记录原文、译文或 API Key。

可运行 `dotnet run --project tmp-probe\tmp-probe.csproj -- --measure`，使用固定英文样例测量本地 OCR 和当前已配置的翻译接口；结果写入 `%TEMP%\yijing-performance.log`。该诊断会发起真实接口请求，每次请求最多等待 45 秒，不修改设置或翻译历史。

## 已知限制

- 目标语言固定为简体中文。
- 文件搜索只查文件名和路径，不查文件内容。
- 截图原图不保存，只保存 OCR 文本和译文。
- 当前框架依赖便携包（`.NET 9 + Windows OCR`）实测约 24.6 MB，主要来自 Windows OCR 所需的 `Microsoft.Windows.SDK.NET.dll`。计划中的 20 MB 目标在当前 `.NET/WinRT` 依赖下无法达成；如果要进一步压缩，需要改用原生 C++/WinRT 或把 OCR 放到独立的原生组件中。
- 当前没有安装包、自动更新和代码签名，证书、图标与安装流程留到后续分发版本。
