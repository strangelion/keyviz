# Keyviz Native (C# .NET 8 WPF)

基于 [`mulaRahul/keyviz`](https://github.com/mulaRahul/keyviz)（GPL-3.0）克隆并重构的纯原生 Windows 桌面端版本。

- **移除 Rust 与 WebView2**：纯原生 C# / .NET 8 WPF + Win32 P/Invoke（零外部 NuGet 依赖），内存占用显著低于 Tauri/WebView2 版本。
- **游戏常用键位悬浮面板**（默认右下角）：常驻高亮 `ESC` / `1-4` / `TAB` / `QWER` / `Shift` / `ASDF` / `Ctrl` / `Space` / `Alt` 及 `LMB` / `RMB` / 滚轮。
- **多手柄适配与轮廓图示**（默认右下角）：
  - **XInput 120Hz 轮询**（Slots 0–3）：兼容 Xbox 手柄与 **Sunshine ViGEm 虚拟 Xbox 360 手柄**。
  - **RawInput HID 监听**（自动通过 `IG_` 路径去重，不重复计数）：兼容 **DualSense / DualShock 4（含 ViGEm DS4）**、**Switch Pro** 与通用 DirectInput 手柄。
  - **三种多手柄模式**：自动切换当前活动手柄 / 同时显示全部已连接手柄（最多 4 个）/ 仅显示指定槽位。
  - 支持 **Xbox / PlayStation / Switch** 键位图标与颜色切换、摇杆死区、扳机阈值与模拟测试。
- **可拖动调整位置 & 一键关闭**：
  - 按 `Shift + F9`（或托盘菜单「拖动调整位置」/ 设置页按钮）进入拖动模式，直接拖动「游戏键位」与「手柄轮廓」到任意位置，点击面板右上角 **`✕`** 可快速关闭/隐藏，按 `Esc` 或 `Shift + F9` 锁定位置并恢复鼠标穿透。
- **经典 Keyviz 键帽流与鼠标可视化**：保留 4 种键帽风格（极简 / 笔记本 / 矮轴 / PBT）、修饰键高亮、连击计数、鼠标点击光圈与光标按键指示器。

## Sunshine / Moonlight 串流联动

本程序**不启用**防截屏保护（`WDA_EXCLUDEFROMCAPTURE`），Sunshine 可直接捕获并推流到 Moonlight：

1. 游戏建议使用 **无边框窗口**（Borderless Windowed）模式。
2. 在 Sunshine 应用配置中填入：
   - **Do Command（启动时自动开启）**：`"<安装目录>\Keyviz.exe"`
   - **Undo Command（串流结束自动退出）**：`"<安装目录>\Keyviz.exe" --quit`
   （设置页「通用」内提供一键复制按钮。）

### 支持的命令行参数（单实例 IPC）
- `--settings`：打开设置窗口
- `--edit-pos`：切换拖动调整位置模式
- `--toggle`：暂停 / 恢复输入监听
- `--quit` / `--close`：通知正在运行的实例优雅退出

## 常用快捷键与托盘
- `Shift + F10`：暂停 / 恢复输入可视化
- `Shift + F9`：进入 / 锁定面板拖动调整模式（`Esc` 也可退出）
- 系统托盘左键 / 双击：打开设置窗口；右键：开关游戏键位、开关手柄轮廓、拖动调整位置、退出。

## 构建与运行

需要 **.NET 8 SDK**（或更高版本，如 .NET 10 SDK，需包含 Windows Desktop 组件）：

```powershell
# 构建 Release
dotnet build Keyviz.sln -c Release

# 运行单元测试
dotnet run --project tests\Keyviz.Tests\Keyviz.Tests.csproj -c Release

# 启动已签名的发布版本
.\dist\Keyviz.exe
```

## 键帽流外观

在「键帽流 → 键帽外观」启用透明后，可选择「清透」或「液态玻璃」。液态玻璃借鉴了 [kube.io 的液态玻璃实验](https://kube.io/blog/liquid-glass-css-svg/) 中的边缘反光和分层思路，在原生 WPF 悬浮窗中绘制半透明玻璃和边缘反光。只有选择「折光扫掠」时才会出现斜向高光。「彩虹流光框」沿每个键帽的轮廓同步流动。

## Windows 安装包

使用 Inno Setup 6（包含简体中文语言文件）生成当前用户安装包：

```powershell
powershell -File .\scripts\build-installer.ps1
```

生成的 `dist\Keyviz-Native-Setup-x64.exe` 包含 .NET Desktop Runtime，可在 Windows x64 上直接安装。覆盖安装时，安装程序会等待正在运行的 Keyviz 正常退出后再替换文件。安装程序可以通过 Windows 的「已安装的应用」卸载。构建时可用 `-OutputDirectory` 指定输出目录，或用 `-Sign` 复用本机已有的开发签名证书。

GitHub Actions 会在 Windows 上构建并运行测试。通过后，可在对应运行记录的 Artifacts 区域下载未签名的 x64 安装包。

### 自动发布签名版

在发布提交上创建与项目版本一致的版本标签，例如 v2.2.4，并将标签推送至 GitHub。发布工作流运行测试，用 Keyviz 发布证书为应用和安装包签名并验证时间戳，再将安装包和 SHA256 校验文件上传到 Releases。自签名安装包可能触发 Windows 的发布者信任提示。

配置发布时，将 PFX 的 Base64 内容和密码保存为 release-signing 环境的 KEYVIZ_SIGNING_PFX 和 KEYVIZ_SIGNING_PASSWORD Secrets，将公钥证书指纹保存为 KEYVIZ_SIGNING_THUMBPRINT Variable。该环境只允许 v* 标签部署。

## 代码签名与本地信任

本仓库提供了自签名 Windows Authenticode 代码签名脚本（私钥仅保存在当前用户的 Windows 证书存储 `Cert:\CurrentUser\My` 中，不会写入仓库）：

- **发布并签名**：`powershell -ExecutionPolicy Bypass -File .\scripts\sign-release.ps1`
  - 自动创建/复用 `CN=Keyviz Native Local Dev` 自签名代码签名证书（5 年有效期，SHA-256）
  - 导出公钥证书到 `certs\KeyvizNative.cer`（不含私钥）
  - 发布到 `dist\Keyviz.exe` 并使用 `signtool.exe` 签名（同时签名 `dist\` 与 `bin\Release\` 下的 `.exe`/`.dll`）
- **让当前用户信任该签名**（可选，会弹出 Windows 确认对话框）：
  `powershell -ExecutionPolicy Bypass -File .\scripts\trust-cert.ps1`

## 开源协议
本项目遵循与上游 `mulaRahul/keyviz` 相同的 **GPL-3.0** 协议（见 [LICENSE](./LICENSE)）。
