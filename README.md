# CopilotVoiceKey

将 Windows 11 笔记本/键盘上闲置的 **物理 Copilot 键** 映射为 **系统原生语音输入（`Win + H`）**，并在语音输入结束后 **自动关闭悬浮框**。

Remap the dedicated **Copilot key** on Windows 11 laptops/keyboards to **Windows Native Voice Typing (`Win + H`)**, and **automatically close the floating Voice Typing bar** once dictation finishes.

---

## 特性 / Features

- **零依赖、极轻量**：单个 C# 源码文件，直接用 Windows 系统内置的 `.NET` 编译器（`csc.exe`）编译为约 ~15 KB 原生可执行文件，无需安装 PowerToys、AutoHotkey 或任何第三方运行时。
- **无窗口、无托盘占用**：纯后台消息循环，平时 0% CPU 占用，不在系统托盘留下多余图标。
- **不误弹开始菜单**：精准拦截硬件 Copilot 键发出的 `Win + Shift + F23`（以及单键 `F23`），自动注入占位键屏蔽开始菜单误触发，松手后干净触发 `Win + H`。
- **说完自动关闭语音浮窗**：
  - 通过 Windows Core Audio（`IAudioSessionManager2`）实时监测 `TextInputHost.exe` 的麦克风采集状态，说完停麦或再按一次 Copilot 键结束收音后，短暂等待最后几个字上屏，自动关闭浮窗。
  - 通过 Windows UI Automation 直接触发浮窗内置的 `CloseButton`（不移动鼠标、不向当前软件误发 `Esc`）。
- **防误关保护**：当你点开语音浮窗的齿轮设置菜单（`SettingsMenuFlyout`）或鼠标停留在浮窗/菜单区域内时，自动暂停关窗，方便调整“自动标点”或麦克风设置。
- **全球语言通用**：全程基于控件 `AutomationId`、`ControlType` 与进程音频会话识别，不硬编码任何中文/英文按钮文案，兼容所有语言版本的 Windows 11。
- **兼容管理员窗口**：以管理员权限运行安装脚本注册计划任务后，即使焦点位于管理员窗口中也能正常触发。

---

## 快速使用 / Quick Start

> 需要 **Windows 11**（64 位）。

### 方式一：直接下载预编译版本（最简单）/ Download Prebuilt Binary

前往 [**Releases 页面**](https://github.com/623701095/CopilotVoiceKey/releases/latest) 下载：

- **仅需立即体验**：下载 **`CopilotVoiceKey.exe`** 后直接双击运行（无窗口、无托盘图标），在任意输入框按一下键盘上的 **Copilot 键** 即可开始语音输入。
- **需要开机静默自启 + 兼容管理员窗口**：下载并解压 **`CopilotVoiceKey-v1.0.0-win-x64.zip`**，在解压目录打开**管理员 PowerShell** 运行：
  ```powershell
  powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install.ps1
  ```

### 方式二：从源码一键编译安装 / Build & Install from Source

> 建议在 **管理员 PowerShell** 中运行，以支持在管理员权限窗口内使用快捷键。

```powershell
# 克隆或下载仓库并进入项目目录后执行：
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\install.ps1
```

安装脚本会自动完成以下操作：
1. 调用系统自带 `csc.exe` 编译并安装到 `%LOCALAPPDATA%\Programs\CopilotVoiceKey\CopilotVoiceKey.exe`；
2. 运行 `--self-check` 自检（校验 `SendInput` 64 位结构、底层键盘钩子及 COM 接口）；
3. 开启 Windows 在线语音识别开关（`OnlineSpeechPrivacy\HasAccepted = 1`）；
4. 注册登录静默自启计划任务 `CopilotVoiceKey`（取消电池限制与 72 小时自动终止）并立即启动。

### 仅编译不安装 / Build Only

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
```

编译产物位于 `bin\CopilotVoiceKey.exe`。

### 彻底卸载 / Uninstall

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\uninstall.ps1
```

将停止后台进程、移除开机计划任务并删除安装目录，不留残留。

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
  ```
  返回码为 `0` 表示钩子、结构与 COM 接口均正常。
- **少数键盘键值不标准？**
  极少数第三方或 OEM 键盘可能未按微软标准发送 `F23`。可先停止后台进程，再带 `--log` 参数运行以记录实际按键码：
  ```powershell
  .\bin\CopilotVoiceKey.exe --log .\keylog.txt
  ```
  按一下 Copilot 键后查看 `keylog.txt` 中的 `vk=` 键值即可在 [src/CopilotVoiceKey.cs](src/CopilotVoiceKey.cs) 中适配。

---

## 开源协议 / License

本项目采用 [MIT License](LICENSE) 开源。
