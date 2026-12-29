# CodexMeter（Codex 余量悬浮栏）

一款面向 **Windows 10/11 版 OpenAI Codex 桌面客户端** 的轻量级**单文件**透明悬浮额度状态栏。

将 **5 小时（5h）** 与 **7 天（7d）** 剩余额度无感贴合在 Codex 输入框的原生上下文圆环左侧，无需切出界面或手动查询，实时掌握额度余量与重置倒计时。

---

## 核心特性

- **纯单文件、双击即用、自动跟随 Codex 启停**：
  - 全功能集成在唯一一个约 **51 KB** 的 `CodexMeter.exe` 中；
  - **首次双击自动安装并默认开启「跟随 Codex 启停」**：自动部署到 `%LOCALAPPDATA%\Programs\CodexMeter\CodexMeter.exe`、写入开机联动启动项并拉起悬浮栏（下载的原文件立刻解除占用可直接删除）；
  - 打开 Codex 桌面版自动显示、关闭 Codex 自动退出；平时后台仅运行极轻的 `--link` 无界面守护模式（不加载 WinForms/WPF）；若后续手动取消勾选联动，程序会记住偏好不再自动开启。
- **无感贴合原生界面**：自动识别 Codex 桌面主窗口输入框工具栏，紧靠原生上下文圆环左侧显示 `5h` 与 `7d` 双圆环及剩余百分比；状态栏与提示框均支持**鼠标点击穿透**，不干扰正常输入。
- **低额度预警与 0% 持久化**：
  - 余量 `≤ 25%` 自动切换橙色提醒，`≤ 10%` 切换红色警告；
  - 额度耗尽（`0%`）或新开聊天 / Instant 聊天时，通过本地缓存快照保留最后有效额度与重置倒计时，不丢失显示。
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

## 快速安装与使用（仅需 2 步）

1. 前往本仓库右侧 **[Releases](https://github.com/leiandping/codex-meter/releases)** 直接下载 **`CodexMeter.exe`**（或下载 `CodexMeter-Windows.zip` 解压）。
2. **双击运行 `CodexMeter.exe`** 即可完成全部配置：
   - 若首次运行触发 Windows SmartScreen 保护提示，点击「更多信息 → 仍要运行」；
   - 程序会自动部署到 `%LOCALAPPDATA%\Programs\CodexMeter\CodexMeter.exe` 并自动开启「跟随 Codex 启停」；
   - 后续发布新版本时，下载新版 `CodexMeter.exe` 直接双击即可一键覆盖升级。

> 命令行参数：`--enable-link` / `--disable-link` 开关联动，`--quit` 退出悬浮栏，`--no-auto-install` 仅在当前位置便携运行。

---

## 托盘菜单与外观设置

右键系统托盘中的蓝色仪表图标可执行以下操作：

- **查看最新额度记录时间**：确认上次读取到的本地额度快照时间；
- **暂停显示**（或双击托盘图标）：临时隐藏/恢复悬浮栏；
- **外观主题**：支持「跟随系统」「浅色」「深色」（悬停提示框固定采用接近 Codex 原生的深黑样式）；
- **紧凑显示**：窄窗口下更节省横向空间；
- **位置微调**：左移 / 右移 / 上移 / 下移及「恢复到上下文圆环左侧」；
- **跟随 Codex 启停**：默认自动勾选，随时可手动取消或重新开启；
- **退出 Codex 余量**：优雅关闭状态栏进程。

个人偏好保存在 `%LOCALAPPDATA%\CodexMeter\display.ini`，额度缓存保存在 `%LOCALAPPDATA%\CodexMeter\quota_cache.txt`。

---

## 工作原理与限制说明

- **数据来源**：默认读取 `%USERPROFILE%\.codex`（支持 `CODEX_HOME` 环境变量）下的 `state_*.sqlite` 与最近 20 个本地会话 `.jsonl` 末尾的 `token_count` / `rate_limits` 事件，并持久化最新有效快照作为兜底。
- **首次使用提示**：由于程序完全不联网，新电脑上若 Codex 尚未产生过对话记录，首次会显示 `—`，发送第一条消息后即自动刷新。
- **适用平台**：仅支持 **Windows 10 / 11** 上的 OpenAI Codex 桌面客户端。

---

## 项目结构

```text
.
├── Program.cs         # 主入口、轻量模式路由（--link）、托盘菜单与后台状态协调
├── LinkWatcher.cs     # 纯 Win32 轻量守护模式（--link），监听 Codex 主窗口自动启停
├── Follow.cs          # 首次自动安装、一键覆盖升级与开机联动快捷方式管理
├── Meters.cs          # 只读解析本地 SQLite 与会话 JSONL 额度数据及持久化缓存
├── Placement.cs       # 基于 UI Automation 定位 Codex 输入框锚点与跨 DPI 检测
├── Paint.cs           # 透明分层悬浮窗、双圆环绘制与前台智能 Z-Order 层级管理
├── Hover.cs           # 基于 WPF DirectWrite 的原生质感黑色悬停提示与倒计时渲染
└── build.ps1          # Windows 一键编译脚本（无需外部编译器）
```

---

## 从源码编译

环境要求：仅需 **Windows 10 / 11**（直接使用系统自带 `.NET Framework 4.8` 的 `csc.exe`，无需安装 MinGW / gcc 或 .NET SDK）。

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

编译完成后会在当前目录生成单文件 `CodexMeter.exe`。

---

## 卸载方式

1. 右键托盘蓝色图标，取消勾选 **「跟随 Codex 启停」**；
2. 点击 **「退出 Codex 余量」**；
3. 删除 `%LOCALAPPDATA%\Programs\CodexMeter` 与 `%LOCALAPPDATA%\CodexMeter` 目录即可彻底清理，不影响 Codex 本体、账号与聊天记录。

---

## 版本记录

### v1.0.0
- 首个正式版本发布：纯单文件 `CodexMeter.exe`（约 51 KB），支持双击自动安装并默认开启「跟随 Codex 启停」、5h / 7d 实时透明悬浮额度栏、DirectWrite 原生质感黑色悬停倒计时、0% 额度缓存兜底、最小化秒级恢复与多显示器跨 DPI 适配。
