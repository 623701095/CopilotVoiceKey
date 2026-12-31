# CopilotVoiceKey

将 Windows 11 笔记本/键盘上闲置的 **物理 Copilot 键** 映射为 **系统原生语音输入（`Win + H`）**，并在语音输入结束后 **自动关闭悬浮框**。

Remap the dedicated **Copilot key** on Windows 11 laptops/keyboards to **Windows Native Voice Typing (`Win + H`)**, and **automatically close the floating Voice Typing bar** once dictation finishes.

---

## 特性 / Features

- **图形化向导安装包（双击即装）**：提供单文件原生安装向导 `CopilotVoiceKey-Setup.exe`（约 ~340 KB，中英双语自适应），支持自定义目录、自动环境检测、实时安装日志、内置完成页语音测试框、以及系统「已安装的应用」一键卸载。
- **零依赖、极轻量**：纯 C# 原生实现，直接用 Windows 系统内置的 `.NET` 编译器（`csc.exe`）编译，无需安装 PowerToys、AutoHotkey 或任何第三方运行时。
- **无窗口、无托盘占用**：纯后台消息循环，平时 0% CPU 占用，不在系统托盘留下多余图标。
- **不误弹开始菜单**：精准拦截硬件 Copilot 键发出的 `Win + Shift + F23`（以及单键 `F23`），自动注入占位键屏蔽开始菜单误触发，松手后干净触发 `Win + H`。
- **说完自动关闭语音浮窗**：
  - 通过 Windows Core Audio（`IAudioSessionManager2`）实时监测 `TextInputHost.exe` 的麦克风采集状态，说完停麦或再按一次 Copilot 键结束收音后，短暂等待最后几个字上屏，自动关闭浮窗。
  - 通过 Windows UI Automation 直接触发浮窗内置的 `CloseButton`（不移动鼠标、不向当前软件误发 `Esc`）。
- **防误关保护**：当你点开语音浮窗的齿轮设置菜单（`SettingsMenuFlyout`）或鼠标停留在浮窗/菜单区域内时，自动暂停关窗，方便调整“自动标点”或麦克风设置。
- **全球语言通用**：全程基于控件 `AutomationId`、`ControlType` 与进程音频会话识别，不硬编码任何中文/英文按钮文案，兼容所有语言版本的 Windows 11。
- **兼容管理员窗口**：安装向导默认支持以最高权限注册开机自启计划任务，即使焦点位于管理员窗口中也能正常触发。

---

## 快速使用 / Quick Start

> 需要 **Windows 11**（64 位）。

### 方式一：图形化安装向导（推荐）/ GUI Installer (Recommended)

前往 [**Releases 页面**](https://github.com/623701095/CopilotVoiceKey/releases/latest) 下载 **`CopilotVoiceKey-Setup.exe`** 并双击运行：

1. 自动检测 Windows 11 系统环境，支持一键切换 **中文 / English**；
2. 可自由选择安装目录、开机静默自启、管理员权限窗口支持、自动开启在线语音识别开关、以及注册到 Windows「已安装的应用」；
3. 安装完成后可在完成页内置测试框中直接按下 **Copilot 键** 立即体验；
4. 随时可在 **Windows 设置 → 应用 → 已安装的应用** 中或再次运行 `CopilotVoiceKey-Setup.exe` 一键修复或彻底卸载。

> 如果你只想临时体验而不安装，也可以直接下载免安装单文件 **`CopilotVoiceKey.exe`** 双击运行（无窗口、无托盘图标）。

### 方式二：从源码编译（含安装包）/ Build from Source

```powershell
# 编译 CopilotVoiceKey.exe 与图形化安装包 CopilotVoiceKey-Setup.exe
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

编译产物位于 `bin\CopilotVoiceKey.exe` 与 `bin\CopilotVoiceKey-Setup.exe`。

或者使用命令行脚本直接编译安装 / 卸载（建议在管理员 PowerShell 中运行）：

```powershell
# 安装
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install.ps1

# 卸载
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
```

---

## 工作原理 / How It Works

1. **按键拦截（`WH_KEYBOARD_LL`）**：
   - Windows 11 规范中物理 Copilot 键会发送 `Left Win + Left Shift + F23`。
   - 程序在底层钩子中吞掉 `F23` 的按下与抬起，在 `Win` 键释放前注入无害占位键 `0xFF` 防止弹出开始菜单，待组合键全部松开后异步调用 `SendInput` 发送 `Win + H`。
2. **收音状态监测（Core Audio `IAudioSessionManager2`）**：
   - 仅在开启语音输入后启动轻量后台轮询，读取默认录音设备中 `TextInputHost.exe` 音频会话的 `AudioSessionState`。
   - 说话期间会话保持 `Active`；当用户再次按下 Copilot 键、点击停止或停顿后系统自动停麦，会话切换为 `Inactive`。
3. **静默关闭浮窗（COM `CUIAutomation8`）**：
   - 定位 `ApplicationFrameWindow` 下由 `TextInputHost.exe` 承载且未隐藏（`DWMWA_CLOAKED == 0`）的 `Windows.Shell.InputApp.VoiceTypingUI` 窗口，并检查是否存在可见的设置弹出层（`Xaml_WindowedPopupClass` / `SettingsMenuFlyout`）或鼠标悬停。
   - 确认安全后调用 `CloseButton` 的 `IUIAutomationInvokePattern.Invoke()` 将浮窗静默关闭。

---

## 使用小贴士 & 排查 / Tips & Troubleshooting

- **开启自动标点**：首次按下 Copilot 键弹出浮窗后，点击浮窗上的**齿轮图标**打开**“自动标点符号”**即可。
- **验证程序自检**：
  ```powershell
  .\bin\CopilotVoiceKey.exe --self-check
  .\bin\CopilotVoiceKey-Setup.exe --self-check
  ```
  返回码为 `0` 表示钩子、结构、内嵌包体与 COM 接口均正常。
- **静默卸载参数**：`Uninstall.exe --uninstall-silent`（对应系统 `QuietUninstallString`）。
- **少数键盘键值不标准？**
  极少数第三方或 OEM 键盘可能未按微软标准发送 `F23`。可先停止后台进程，再带 `--log` 参数运行以记录实际按键码：
  ```powershell
  .\bin\CopilotVoiceKey.exe --log .\keylog.txt
  ```
  按一下 Copilot 键后查看 `keylog.txt` 中的 `vk=` 键值即可在 [src/CopilotVoiceKey.cs](src/CopilotVoiceKey.cs) 中适配。

---

## 开源协议 / License

本项目采用 [MIT License](LICENSE) 开源。
