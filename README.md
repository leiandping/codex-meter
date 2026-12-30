<div align="center">
  <img src="docs/images/logo.png" width="84" height="84" alt="CodexMeter Logo" />
  <h1>CodexMeter（Codex 余量悬浮栏）</h1>
  <p><strong>Windows 10/11 版 OpenAI Codex 桌面客户端纯单文件透明悬浮额度状态栏</strong></p>
  <p>
    <a href="https://github.com/leiandping/codex-meter/releases"><img src="https://img.shields.io/github/v/release/leiandping/codex-meter?label=Release&color=2563eb" height="20" alt="Release" /></a>
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%7C%2011-0f172a" height="20" alt="Windows 10/11" />
    <img src="https://img.shields.io/badge/Single%20EXE-~162%20KB-16a34a" height="20" alt="Single EXE" />
    <img src="https://img.shields.io/badge/Offline%20%26%20Read--Only-Zero%20Deps-6366f1" height="20" alt="Offline & Zero Dependencies" />
  </p>
</div>

将 **5 小时（5h）** 与 **7 天（7d）** 剩余额度无感贴合在 Codex 输入框的原生上下文圆环左侧，无需切出界面或手动查询，实时掌握额度余量与重置倒计时。

---

## 效果预览

### 浅色 / 深色主题无感贴合（自动跟随系统与色阶预警）

<p align="center">
  <img src="docs/images/hero-preview.png" alt="CodexMeter 浅色与深色主题预览" width="100%" />
</p>

### 原生质感黑色悬停倒计时（WPF DirectWrite 渲染 & 0% 耗尽持久显示）

<p align="center">
  <img src="docs/images/hover-tooltip.png" alt="CodexMeter 悬停倒计时提示与 0% 预警预览" width="100%" />
</p>

---

## 核心特性

- **纯单文件原地运行、无安装目录、自动跟随 Codex 启停**：
  - 全功能与专属多分辨率应用图标全部打包在唯一一个 `CodexMeter.exe` 中，**不复制到 `AppData\Local\Programs`、不写注册表**；
  - 把 `CodexMeter.exe` 放在桌面或任意文件夹，**双击即原地运行**，并自动在 Windows 开机启动文件夹（`Startup`）写入指向当前 exe 的联动快捷方式（桌面不会多出额外图标）；
  - 打开 Codex 桌面版自动显示、关闭 Codex 自动退出；平时后台仅运行极轻的 `--link` 无界面守护模式；若以后移动了 `CodexMeter.exe` 的位置，在新位置双击一次即自动更新联动路径；若在托盘手动取消勾选联动，程序会记住偏好不再自动开启。
- **无感贴合原生界面**：自动识别 Codex 桌面主窗口输入框工具栏，紧靠原生上下文圆环左侧显示 `5h` 与 `7d` 双圆环及剩余百分比；状态栏与提示框均支持**鼠标点击穿透**，不干扰正常输入。
- **低额度预警、预热/跨电脑自动同步与 0% 兜底**：
  - 余量 `≤ 25%` 自动切换橙色提醒，`≤ 10%` 切换红色警告；
  - 平时优先零延迟只读本地 `.jsonl` 会话日志；当本地记录过期/缺失（例如使用 `--ephemeral` 自动预热完成、或刚切换到另一台电脑）时，后台自动通过本机官方 `codex.exe app-server`（`account/rateLimits/read`）无感同步最新 5h / 7d 余量与精确重置倒计时，避免停留在 `5h —`；
  - 同时保留本地快照与 Codex 限额横幅解析双重兜底，确保 `0%` 耗尽状态也稳稳显示。
- **原生质感黑色悬停提示（DirectWrite）**：
  - 鼠标停留在 `5h` 或 `7d` 上约 0.35 秒即可展开黑色圆角提示框，显示**本机时区的准确重置时间**与**按秒跳动的倒计时**；
  - 采用 Windows 原生 **WPF DirectWrite** 渲染引擎（与 Chromium 同源），中英文与数字边缘清晰平滑。
- **多显示器跨 DPI 与最小化秒级恢复**：
  - 支持不同缩放比例的多显示器（例如 100% ↔ 200% DPI）无缝拖动与自适应重绘；
  - 最小化后保留相对锚点缓存，还原窗口瞬间（约 0.1～0.2 秒）立刻恢复显示；
  - Codex 在前台时自动置顶防遮挡，切换到其他应用后立刻退回 Codex 上方，不遮挡其他窗口。
- **极简轻量 & 隐私安全**：
  - 基于 Windows 自带 `.NET Framework 4.x` / `WPF` / `winsqlite3.dll`，**无需安装任何运行库、字体或管理员权限**；
  - **完全离线、不联网、不注入客户端、不改写 Codex 配置、不模拟输入**，仅只读解析本机 `%USERPROFILE%\.codex` 会话记录与公开的 UI Automation 控件位置。

---

## 快速使用（仅需 2 步）

1. 前往本仓库右侧 **[Releases](https://github.com/leiandping/codex-meter/releases)** 直接下载 **`CodexMeter.exe`**（或下载 `CodexMeter-Windows.zip` 解压），放到桌面或你喜欢的任意文件夹。
2. **双击运行 `CodexMeter.exe`** 即可：
   - 若首次运行触发 Windows SmartScreen 保护提示，点击「更多信息 → 仍要运行」；
   - 程序会原地启动并自动开启「跟随 Codex 启停」；之后请保留该 `CodexMeter.exe` 文件（如果挪动了目录，在新位置双击一次即可自动更新开机联动路径）；
   - 后续更新版本时，用新版 `CodexMeter.exe` 替换旧文件并双击即可自动接管。

> 命令行参数：`--enable-link` / `--disable-link` 开关联动，`--quit` 退出悬浮栏，`--no-auto-link` 仅单次运行不自动写入开机联动。

---

## 托盘菜单与外观设置

右键系统托盘中的应用图标可执行以下操作：

- **查看最新额度记录时间 / 立即刷新额度**：查看上次读取到的额度时间，或一键通过本机官方 `codex.exe` 立即刷新最新 5h / 7d 额度；
- **暂停显示**（或双击托盘图标）：临时隐藏/恢复悬浮栏；
- **外观主题**：支持「跟随系统」「浅色」「深色」（悬停提示框固定采用接近 Codex 原生的深黑样式）；
- **紧凑显示**：窄窗口下更节省横向空间；
- **位置微调**：左移 / 右移 / 上移 / 下移及「恢复到上下文圆环左侧」；
- **跟随 Codex 启停**：默认自动勾选，随时可手动取消或重新开启；
- **退出 Codex 余量**：优雅关闭状态栏进程。

个人偏好与额度缓存轻量保存在 `%LOCALAPPDATA%\CodexMeter\`。

---

## 项目结构

```text
.
├── Program.cs         # 主入口、轻量模式路由（--link）、托盘菜单与后台状态协调
├── LinkWatcher.cs     # 纯 Win32 轻量守护模式（--link），监听 Codex 主窗口自动启停
├── Follow.cs          # 原地便携联动与开机启动快捷方式管理（不复制安装目录）
├── Meters.cs          # 只读解析本地 SQLite 与会话 JSONL 额度数据及持久化缓存
├── Placement.cs       # UI Automation 定位 Codex 输入框锚点、跨 DPI 检测与限额横幅解析
├── Paint.cs           # 透明分层悬浮窗、双圆环绘制与前台智能 Z-Order 层级管理
├── Hover.cs           # 基于 WPF DirectWrite 的原生质感黑色悬停提示与倒计时渲染
├── CodexMeter.ico     # 多分辨率透明应用图标（16px～256px）
├── docs/images/       # README 展示效果图与 Logo
└── build.ps1          # Windows 一键编译脚本（无需外部编译器）
```

---

## 从源码编译

环境要求：仅需 **Windows 10 / 11**（直接使用系统自带 `.NET Framework 4.8` 的 `csc.exe`，无需安装 MinGW / gcc 或 .NET SDK）。

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译完成后会在当前目录生成自带应用图标的单文件 `CodexMeter.exe`。

---

## 卸载方式

1. 右键托盘图标，取消勾选 **「跟随 Codex 启停」** 并点击 **「退出 Codex 余量」**；
2. 直接删除你的 `CodexMeter.exe` 文件（以及可选删除 `%LOCALAPPDATA%\CodexMeter` 缓存目录）即可彻底清理，不影响 Codex 本体、账号与聊天记录。

---

## 版本记录

### v1.0.0
- 首个正式版本发布：纯单文件原地便携运行 `CodexMeter.exe`（内嵌多分辨率现代仪表图标、无安装目录）、双击自动开启「跟随 Codex 启停」、5h / 7d 实时透明悬浮额度栏、DirectWrite 原生质感黑色悬停倒计时、跨电脑 0% 限额横幅解析兜底、最小化秒级恢复与多显示器跨 DPI 适配。
