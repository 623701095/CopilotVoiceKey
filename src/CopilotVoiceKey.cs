using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace CopilotVoiceKey
{
    internal static class Program
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;

        private const uint LLKHF_INJECTED = 0x00000010;

        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        private const ushort VK_LWIN = 0x5B;
        private const ushort VK_RWIN = 0x5C;
        private const ushort VK_LSHIFT = 0xA0;
        private const ushort VK_RSHIFT = 0xA1;
        private const ushort VK_H = 0x48;
        private const ushort VK_F23 = 0x86;
        private const ushort VK_DUMMY = 0xFF;

        private const ushort SCAN_LWIN = 0x5B;
        private const ushort SCAN_H = 0x23;

        private static readonly IntPtr EXTRA_INFO_TAG = new IntPtr(0x43564B31); // "CVK1"

        private static IntPtr _hookId = IntPtr.Zero;
        private static LowLevelKeyboardProc _proc = HookCallback;

        private static bool _lwinDown = false;
        private static bool _rwinDown = false;
        private static bool _lshiftDown = false;
        private static bool _rshiftDown = false;
        private static bool _f23Down = false;
        private static bool _pendingTrigger = false;
        private static long _lastTriggerTicks = 0;

        private static int _watchGeneration = 0;
        private static string _logPath = null;

        [STAThread]
        private static int Main(string[] args)
        {
            bool selfCheck = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--self-check", StringComparison.OrdinalIgnoreCase))
                {
                    selfCheck = true;
                }
                else if (string.Equals(args[i], "--log", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    _logPath = args[++i];
                }
            }

            if (selfCheck)
            {
                int inputSize = Marshal.SizeOf(typeof(INPUT));
                IntPtr testHook = InstallHook();
                if (testHook == IntPtr.Zero)
                {
                    return 2;
                }
                UnhookWindowsHookEx(testHook);
                int expectedSize = IntPtr.Size == 8 ? 40 : 28;
                if (inputSize != expectedSize)
                {
                    return 3;
                }
                // Verify COM UIA and Core Audio interfaces initialize cleanly.
                bool comOk = VoiceBarController.SelfCheckCom();
                return comOk ? 0 : 4;
            }

            bool createdNew = false;
            Mutex mutex = null;
            try
            {
                mutex = new Mutex(true, "Local\\CopilotVoiceKey_SingleInstance", out createdNew);
                if (!createdNew)
                {
                    return 0;
                }
            }
            catch (UnauthorizedAccessException)
            {
                return 0;
            }

            try
            {
                _hookId = InstallHook();
                if (_hookId == IntPtr.Zero)
                {
                    return 1;
                }

                MSG msg;
                while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0)
                {
                    TranslateMessage(ref msg);
                    DispatchMessage(ref msg);
                }
            }
            finally
            {
                if (_hookId != IntPtr.Zero)
                {
                    UnhookWindowsHookEx(_hookId);
                    _hookId = IntPtr.Zero;
                }
                if (mutex != null)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                    mutex.Dispose();
                }
            }

            return 0;
        }

        private static IntPtr InstallHook()
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                IntPtr hMod = GetModuleHandle(curModule.ModuleName);
                return SetWindowsHookEx(WH_KEYBOARD_LL, _proc, hMod, 0);
            }
        }

        private static bool IsModifierDown()
        {
            return _lwinDown || _rwinDown || _lshiftDown || _rshiftDown;
        }

        private static bool IsKeyPhysicallyDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        private static void SyncModifiersFromAsyncState()
        {
            if (_lwinDown && !IsKeyPhysicallyDown(VK_LWIN)) _lwinDown = false;
            if (_rwinDown && !IsKeyPhysicallyDown(VK_RWIN)) _rwinDown = false;
            if (_lshiftDown && !IsKeyPhysicallyDown(VK_LSHIFT)) _lshiftDown = false;
            if (_rshiftDown && !IsKeyPhysicallyDown(VK_RSHIFT)) _rshiftDown = false;
        }

        private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                KBDLLHOOKSTRUCT hookStruct = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));

                if ((hookStruct.flags & LLKHF_INJECTED) != 0 || hookStruct.dwExtraInfo == EXTRA_INFO_TAG)
                {
                    return CallNextHookEx(_hookId, nCode, wParam, lParam);
                }

                int msg = wParam.ToInt32();
                bool isDown = (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN);
                bool isUp = (msg == WM_KEYUP || msg == WM_SYSKEYUP);
                uint vk = hookStruct.vkCode;

                if (_logPath != null && (isDown || isUp))
                {
                    LogEvent(string.Format("{0:HH:mm:ss.fff} {1} vk=0x{2:X2} scan=0x{3:X2} flags=0x{4:X2}",
                        DateTime.Now, isDown ? "DOWN" : "UP  ", vk, hookStruct.scanCode, hookStruct.flags));
                }

                if (vk == VK_LWIN)
                {
                    if (isDown) _lwinDown = true;
                    else if (isUp) _lwinDown = false;
                }
                else if (vk == VK_RWIN)
                {
                    if (isDown) _rwinDown = true;
                    else if (isUp) _rwinDown = false;
                }
                else if (vk == VK_LSHIFT)
                {
                    if (isDown) _lshiftDown = true;
                    else if (isUp) _lshiftDown = false;
                }
                else if (vk == VK_RSHIFT)
                {
                    if (isDown) _rshiftDown = true;
                    else if (isUp) _rshiftDown = false;
                }
                else if (vk == VK_H && isDown)
                {
                    // Also attach auto-close watcher when user manually presses Win + H.
                    SyncModifiersFromAsyncState();
                    if ((_lwinDown || _rwinDown) && !_lshiftDown && !_rshiftDown)
                    {
                        StartAutoCloseWatcher();
                    }
                }
                else if (vk == VK_F23)
                {
                    if (isDown)
                    {
                        SyncModifiersFromAsyncState();
                        if (!_f23Down)
                        {
                            _f23Down = true;
                            _pendingTrigger = true;
                            if (_lwinDown || _rwinDown || IsKeyPhysicallyDown(VK_LWIN) || IsKeyPhysicallyDown(VK_RWIN))
                            {
                                SendDummyMaskKey();
                            }
                        }
                        return (IntPtr)1;
                    }
                    else if (isUp)
                    {
                        _f23Down = false;
                        SyncModifiersFromAsyncState();
                        if (_pendingTrigger && !IsModifierDown())
                        {
                            _pendingTrigger = false;
                            QueueVoiceTypingTrigger();
                        }
                        else if (_pendingTrigger)
                        {
                            ThreadPool.QueueUserWorkItem(FailsafeTriggerWait);
                        }
                        return (IntPtr)1;
                    }
                }

                if (isUp && _pendingTrigger && !_f23Down)
                {
                    SyncModifiersFromAsyncState();
                    if (!IsModifierDown())
                    {
                        _pendingTrigger = false;
                        QueueVoiceTypingTrigger();
                    }
                }
            }

            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        private static void FailsafeTriggerWait(object state)
        {
            Thread.Sleep(180);
            if (_pendingTrigger && !_f23Down)
            {
                SyncModifiersFromAsyncState();
                if (!IsModifierDown())
                {
                    _pendingTrigger = false;
                    QueueVoiceTypingTrigger();
                }
            }
        }

        private static void QueueVoiceTypingTrigger()
        {
            long now = DateTime.UtcNow.Ticks;
            long prev = Interlocked.Read(ref _lastTriggerTicks);
            if (now - prev < TimeSpan.FromMilliseconds(220).Ticks)
            {
                return;
            }
            Interlocked.Exchange(ref _lastTriggerTicks, now);

            Thread t = new Thread(HandleCopilotAction);
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        private static void HandleCopilotAction()
        {
            Thread.Sleep(25);
            bool wasListening = VoiceBarController.IsTextInputMicActive();
            SendWinH();

            if (wasListening)
            {
                // User pressed Copilot key to stop active dictation: wait briefly for final words to commit, then close bar.
                int gen = Interlocked.Increment(ref _watchGeneration);
                Thread.Sleep(350);
                if (Volatile.Read(ref _watchGeneration) != gen) return;
                IntPtr vh = VoiceBarController.FindVoiceTypingHwnd();
                if (vh != IntPtr.Zero &&
                    !VoiceBarController.IsTextInputMicActive() &&
                    !VoiceBarController.IsSettingsMenuOpen(vh) &&
                    !VoiceBarController.IsCursorOverVoiceUi(vh))
                {
                    VoiceBarController.TryCloseVoiceBar(vh);
                }
            }
            else
            {
                // User started voice typing: watch mic state and auto-close the bar once dictation finishes.
                StartAutoCloseWatcher();
            }
        }

        private static void StartAutoCloseWatcher()
        {
            int gen = Interlocked.Increment(ref _watchGeneration);
            Thread watcher = new Thread(delegate()
            {
                WatchAndAutoClose(gen);
            });
            watcher.IsBackground = true;
            watcher.SetApartmentState(ApartmentState.MTA);
            watcher.Start();
        }

        private static void WatchAndAutoClose(int gen)
        {
            try
            {
                bool sawMicActive = false;
                int inactiveStreak = 0;
                int waitStartupMs = 0;

                // Phase 1: Wait up to 4 seconds for Voice Typing to enter active listening state.
                while (waitStartupMs < 4000)
                {
                    if (Volatile.Read(ref _watchGeneration) != gen) return;
                    Thread.Sleep(200);
                    waitStartupMs += 200;

                    if (VoiceBarController.IsTextInputMicActive())
                    {
                        sawMicActive = true;
                        break;
                    }
                }

                if (!sawMicActive)
                {
                    return;
                }

                // Phase 2: Monitor while Voice Typing is open; auto-close once mic stops listening.
                while (Volatile.Read(ref _watchGeneration) == gen)
                {
                    Thread.Sleep(250);
                    if (Volatile.Read(ref _watchGeneration) != gen) return;

                    if (VoiceBarController.IsTextInputMicActive())
                    {
                        inactiveStreak = 0;
                        continue;
                    }

                    IntPtr hwnd = VoiceBarController.FindVoiceTypingHwnd();
                    if (hwnd == IntPtr.Zero)
                    {
                        // Already closed by the user.
                        return;
                    }

                    // Never auto-close while the Settings flyout/submenu is open or the mouse cursor is interacting with the bar.
                    if (VoiceBarController.IsSettingsMenuOpen(hwnd) || VoiceBarController.IsCursorOverVoiceUi(hwnd))
                    {
                        inactiveStreak = 0;
                        continue;
                    }

                    inactiveStreak++;
                    // Require ~500ms of continuous inactive mic so final text commits and brief audio dips don't false-close.
                    if (inactiveStreak >= 2)
                    {
                        // Final check before closing in case user opened settings or restarted mic.
                        if (!VoiceBarController.IsTextInputMicActive() &&
                            !VoiceBarController.IsSettingsMenuOpen(hwnd) &&
                            !VoiceBarController.IsCursorOverVoiceUi(hwnd))
                        {
                            VoiceBarController.TryCloseVoiceBar(hwnd);
                            return;
                        }
                    }
                }
            }
            catch { }
        }

        private static void SendDummyMaskKey()
        {
            INPUT[] inputs = new INPUT[2];
            inputs[0] = CreateKeyInput(VK_DUMMY, 0, 0);
            inputs[1] = CreateKeyInput(VK_DUMMY, 0, KEYEVENTF_KEYUP);
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private static void SendWinH()
        {
            INPUT[] inputs = new INPUT[4];
            inputs[0] = CreateKeyInput(VK_LWIN, SCAN_LWIN, KEYEVENTF_EXTENDEDKEY);
            inputs[1] = CreateKeyInput(VK_H, SCAN_H, 0);
            inputs[2] = CreateKeyInput(VK_H, SCAN_H, KEYEVENTF_KEYUP);
            inputs[3] = CreateKeyInput(VK_LWIN, SCAN_LWIN, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP);
            SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        private static INPUT CreateKeyInput(ushort vk, ushort scan, uint flags)
        {
            INPUT input = new INPUT();
            input.type = INPUT_KEYBOARD;
            input.U.ki.wVk = vk;
            input.U.ki.wScan = scan;
            input.U.ki.dwFlags = flags;
            input.U.ki.time = 0;
            input.U.ki.dwExtraInfo = EXTRA_INFO_TAG;
            return input;
        }

        private static void LogEvent(string line)
        {
            try
            {
                File.AppendAllText(_logPath, line + Environment.NewLine);
            }
            catch { }
        }

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public IntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int ptX;
            public int ptY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

        [DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll")]
        private static extern IntPtr DispatchMessage(ref MSG lpMsg);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
    }

    internal static class VoiceBarController
    {
        private const int DWMWA_CLOAKED = 14;
        private const int UIA_ControlTypePropertyId = 30003;
        private const int UIA_AutomationIdPropertyId = 30011;
        private const int UIA_IsOffscreenPropertyId = 30022;
        private const int UIA_InvokePatternId = 10000;
        private const int TreeScope_Descendants = 4;

        private const int AudioSessionStateActive = 1;
        private const int eCapture = 1;
        private const int eConsole = 0;
        private const int eCommunications = 2;
        private const int CLSCTX_ALL = 23;

        private static readonly Guid IID_IAudioSessionManager2 = new Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F");

        public static bool SelfCheckCom()
        {
            bool ok = false;
            Thread t = new Thread(delegate()
            {
                try
                {
                    IUIAutomation uia = (IUIAutomation)(new CUIAutomation8());
                    IntPtr tc;
                    uia.CreateTrueCondition(out tc);
                    if (tc != IntPtr.Zero) Marshal.Release(tc);
                    Marshal.FinalReleaseComObject(uia);

                    IsTextInputMicActive();
                    ok = true;
                }
                catch
                {
                    ok = false;
                }
            });
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
            t.Join(3000);
            return ok;
        }

        public static bool IsTextInputMicActive()
        {
            uint textInputPid = GetTextInputHostPid();
            if (IsTextInputMicActiveForRole(eConsole, textInputPid)) return true;
            if (IsTextInputMicActiveForRole(eCommunications, textInputPid)) return true;
            return false;
        }

        private static bool IsTextInputMicActiveForRole(int role, uint textInputPid)
        {
            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            object mgrObj = null;
            IAudioSessionEnumerator sessionEnum = null;
            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                if (enumerator.GetDefaultAudioEndpoint(eCapture, role, out device) != 0 || device == null)
                {
                    return false;
                }
                Guid iid = IID_IAudioSessionManager2;
                if (device.Activate(ref iid, CLSCTX_ALL, IntPtr.Zero, out mgrObj) != 0 || mgrObj == null)
                {
                    return false;
                }
                IAudioSessionManager2 mgr = (IAudioSessionManager2)mgrObj;
                if (mgr.GetSessionEnumerator(out sessionEnum) != 0 || sessionEnum == null)
                {
                    return false;
                }
                int count = 0;
                sessionEnum.GetCount(out count);
                for (int i = 0; i < count; i++)
                {
                    IAudioSessionControl ctl = null;
                    try
                    {
                        if (sessionEnum.GetSession(i, out ctl) != 0 || ctl == null) continue;
                        int state = 0;
                        ctl.GetState(out state);
                        if (state != AudioSessionStateActive) continue;

                        IAudioSessionControl2 ctl2 = ctl as IAudioSessionControl2;
                        if (ctl2 != null)
                        {
                            uint pid = 0;
                            ctl2.GetProcessId(out pid);
                            if (textInputPid != 0 && pid == textInputPid)
                            {
                                return true;
                            }
                            string sid = null;
                            try { ctl2.GetSessionIdentifier(out sid); } catch { }
                            if (sid != null && sid.IndexOf("TextInputHost.exe", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                return true;
                            }
                        }
                    }
                    finally
                    {
                        if (ctl != null) Marshal.ReleaseComObject(ctl);
                    }
                }
            }
            catch { }
            finally
            {
                if (sessionEnum != null) Marshal.ReleaseComObject(sessionEnum);
                if (mgrObj != null) Marshal.ReleaseComObject(mgrObj);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
            return false;
        }

        public static IntPtr FindVoiceTypingHwnd()
        {
            uint textInputPid = GetTextInputHostPid();
            if (textInputPid == 0) return IntPtr.Zero;

            IUIAutomation uia = null;
            IntPtr tc = IntPtr.Zero;
            try
            {
                uia = (IUIAutomation)(new CUIAutomation8());
                uia.CreateTrueCondition(out tc);

                // Search ApplicationFrameWindow children first (Windows 11 hosts Voice Typing CoreWindow inside Explorer's ApplicationFrameWindow).
                IntPtr top = IntPtr.Zero;
                while ((top = FindWindowEx(IntPtr.Zero, top, "ApplicationFrameWindow", null)) != IntPtr.Zero)
                {
                    if (!IsWindowVisible(top)) continue;
                    IntPtr child = FindWindowEx(top, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                    while (child != IntPtr.Zero)
                    {
                        if (IsVoiceTypingCoreWindow(child, textInputPid, uia, tc))
                        {
                            return child;
                        }
                        child = FindWindowEx(top, child, "Windows.UI.Core.CoreWindow", null);
                    }
                }

                // Fallback: check top-level CoreWindows owned by TextInputHost.
                IntPtr cw = IntPtr.Zero;
                while ((cw = FindWindowEx(IntPtr.Zero, cw, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
                {
                    if (IsVoiceTypingCoreWindow(cw, textInputPid, uia, tc))
                    {
                        return cw;
                    }
                }
            }
            catch { }
            finally
            {
                if (tc != IntPtr.Zero) Marshal.Release(tc);
                if (uia != null) Marshal.FinalReleaseComObject(uia);
            }

            return IntPtr.Zero;
        }

        private static bool IsVoiceTypingCoreWindow(IntPtr hwnd, uint textInputPid, IUIAutomation uia, IntPtr tc)
        {
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid != textInputPid) return false;
            if (!IsWindowVisible(hwnd)) return false;

            int cloak = -1;
            DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloak, 4);
            if (cloak != 0) return false;

            IUIAutomationElement root = null;
            IUIAutomationElementArray arr = null;
            try
            {
                uia.ElementFromHandle(hwnd, out root);
                if (root == null) return false;
                root.FindAll(TreeScope_Descendants, tc, out arr);
                if (arr == null) return false;
                int len = 0;
                arr.get_Length(out len);
                for (int i = 0; i < len; i++)
                {
                    IUIAutomationElement c = null;
                    try
                    {
                        arr.GetElement(i, out c);
                        if (c == null) continue;
                        if (GetStringProp(c, UIA_AutomationIdPropertyId) == "Windows.Shell.InputApp.VoiceTypingUI")
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        if (c != null) Marshal.ReleaseComObject(c);
                    }
                }
            }
            catch { }
            finally
            {
                if (arr != null) Marshal.ReleaseComObject(arr);
                if (root != null) Marshal.ReleaseComObject(root);
            }
            return false;
        }

        public static bool IsSettingsMenuOpen()
        {
            IntPtr hwnd = FindVoiceTypingHwnd();
            if (hwnd == IntPtr.Zero) return false;
            return IsSettingsMenuOpen(hwnd);
        }

        public static bool IsSettingsMenuOpen(IntPtr hwnd)
        {
            uint textInputPid = GetTextInputHostPid();
            if (textInputPid == 0) return false;

            IUIAutomation uia = null;
            IntPtr tc = IntPtr.Zero;
            try
            {
                uia = (IUIAutomation)(new CUIAutomation8());
                uia.CreateTrueCondition(out tc);

                // In Windows 11 WinUI, SettingsMenuFlyout and its submenus are hosted in top-level Xaml_WindowedPopupClass windows.
                IntPtr popup = IntPtr.Zero;
                while ((popup = FindWindowEx(IntPtr.Zero, popup, "Xaml_WindowedPopupClass", null)) != IntPtr.Zero)
                {
                    uint pid;
                    GetWindowThreadProcessId(popup, out pid);
                    if (pid != textInputPid) continue;
                    if (!IsWindowVisible(popup)) continue;
                    int cloak = -1;
                    DwmGetWindowAttribute(popup, DWMWA_CLOAKED, out cloak, 4);
                    if (cloak != 0) continue;

                    if (ContainsSettingsControls(popup, uia, tc))
                    {
                        return true;
                    }
                }

                // Fallback: also check descendants of the Voice Typing panel itself.
                if (hwnd != IntPtr.Zero && ContainsSettingsControls(hwnd, uia, tc))
                {
                    return true;
                }
            }
            catch { }
            finally
            {
                if (tc != IntPtr.Zero) Marshal.Release(tc);
                if (uia != null) Marshal.FinalReleaseComObject(uia);
            }
            return false;
        }

        private static bool ContainsSettingsControls(IntPtr targetHwnd, IUIAutomation uia, IntPtr tc)
        {
            IUIAutomationElement root = null;
            IUIAutomationElementArray arr = null;
            try
            {
                uia.ElementFromHandle(targetHwnd, out root);
                if (root == null) return false;
                root.FindAll(TreeScope_Descendants, tc, out arr);
                if (arr == null) return false;

                int len = 0;
                arr.get_Length(out len);
                for (int i = 0; i < len; i++)
                {
                    IUIAutomationElement c = null;
                    try
                    {
                        arr.GetElement(i, out c);
                        if (c == null) continue;
                        string off = GetStringProp(c, UIA_IsOffscreenPropertyId);
                        if (!string.Equals(off, "False", StringComparison.OrdinalIgnoreCase)) continue;

                        string aid = GetStringProp(c, UIA_AutomationIdPropertyId);
                        string ct = GetStringProp(c, UIA_ControlTypePropertyId);
                        // 50002=CheckBox, 50009=Menu (MenuFlyout), 50011=MenuItem (ToggleMenuFlyoutItem / MenuFlyoutSubItem)
                        if (aid == "SettingsMenuFlyout" || aid == "SettingToggleSwitch" ||
                            ct == "50009" || ct == "50011" || ct == "50002")
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        if (c != null) Marshal.ReleaseComObject(c);
                    }
                }
            }
            catch { }
            finally
            {
                if (arr != null) Marshal.ReleaseComObject(arr);
                if (root != null) Marshal.ReleaseComObject(root);
            }
            return false;
        }

        public static bool IsCursorOverVoiceUi(IntPtr voiceHwnd)
        {
            try
            {
                POINT pt;
                if (!GetCursorPos(out pt)) return false;

                if (voiceHwnd != IntPtr.Zero && IsPointInWindow(voiceHwnd, pt, 16))
                {
                    return true;
                }

                uint textInputPid = GetTextInputHostPid();
                if (textInputPid == 0) return false;

                IntPtr popup = IntPtr.Zero;
                while ((popup = FindWindowEx(IntPtr.Zero, popup, "Xaml_WindowedPopupClass", null)) != IntPtr.Zero)
                {
                    uint pid;
                    GetWindowThreadProcessId(popup, out pid);
                    if (pid != textInputPid) continue;
                    if (!IsWindowVisible(popup)) continue;
                    int cloak = -1;
                    DwmGetWindowAttribute(popup, DWMWA_CLOAKED, out cloak, 4);
                    if (cloak != 0) continue;

                    if (IsPointInWindow(popup, pt, 12))
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool IsPointInWindow(IntPtr hwnd, POINT pt, int pad)
        {
            RECT r;
            if (!GetWindowRect(hwnd, out r)) return false;
            return pt.X >= r.Left - pad && pt.X <= r.Right + pad && pt.Y >= r.Top - pad && pt.Y <= r.Bottom + pad;
        }

        public static bool TryCloseVoiceBar()
        {
            IntPtr hwnd = FindVoiceTypingHwnd();
            if (hwnd == IntPtr.Zero) return false;
            return TryCloseVoiceBar(hwnd);
        }

        public static bool TryCloseVoiceBar(IntPtr hwnd)
        {
            IUIAutomation uia = null;
            IntPtr tc = IntPtr.Zero;
            IUIAutomationElement root = null;
            IUIAutomationElementArray arr = null;
            try
            {
                uia = (IUIAutomation)(new CUIAutomation8());
                uia.CreateTrueCondition(out tc);
                uia.ElementFromHandle(hwnd, out root);
                if (root == null) return false;
                root.FindAll(TreeScope_Descendants, tc, out arr);
                if (arr == null) return false;

                int len = 0;
                arr.get_Length(out len);
                for (int i = 0; i < len; i++)
                {
                    IUIAutomationElement c = null;
                    object patObj = null;
                    try
                    {
                        arr.GetElement(i, out c);
                        if (c == null) continue;
                        if (GetStringProp(c, UIA_AutomationIdPropertyId) == "CloseButton")
                        {
                            c.GetCurrentPattern(UIA_InvokePatternId, out patObj);
                            IUIAutomationInvokePattern inv = patObj as IUIAutomationInvokePattern;
                            if (inv != null)
                            {
                                inv.Invoke();
                                return true;
                            }
                        }
                    }
                    finally
                    {
                        if (patObj != null) Marshal.ReleaseComObject(patObj);
                        if (c != null) Marshal.ReleaseComObject(c);
                    }
                }
            }
            catch { }
            finally
            {
                if (arr != null) Marshal.ReleaseComObject(arr);
                if (root != null) Marshal.ReleaseComObject(root);
                if (tc != IntPtr.Zero) Marshal.Release(tc);
                if (uia != null) Marshal.FinalReleaseComObject(uia);
            }
            return false;
        }

        private static uint GetTextInputHostPid()
        {
            try
            {
                Process[] ps = Process.GetProcessesByName("TextInputHost");
                try
                {
                    if (ps.Length > 0) return (uint)ps[0].Id;
                }
                finally
                {
                    for (int i = 0; i < ps.Length; i++) ps[i].Dispose();
                }
            }
            catch { }
            return 0;
        }

        private static string GetStringProp(IUIAutomationElement el, int propId)
        {
            try
            {
                object v;
                el.GetCurrentPropertyValue(propId, out v);
                return v == null ? "" : v.ToString();
            }
            catch
            {
                return "";
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string cls, string title);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int val, int size);

        // --- Core Audio COM ---
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints();
            int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppDevice);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            int GetAudioSessionControl();
            int GetSimpleAudioVolume();
            int GetSessionEnumerator(out IAudioSessionEnumerator SessionEnum);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            int GetCount(out int SessionCount);
            int GetSession(int SessionCount, out IAudioSessionControl Session);
        }

        [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
            int GetState(out int pRetVal);
        }

        [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            int GetState(out int pRetVal);
            int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int SetDisplayName();
            int GetIconPath();
            int SetIconPath();
            int GetGroupingParam();
            int SetGroupingParam();
            int RegisterAudioSessionNotification();
            int UnregisterAudioSessionNotification();
            int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string pRetVal);
            int GetProcessId(out uint pRetVal);
        }

        // --- UI Automation COM ---
        [ComImport, Guid("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomation
        {
            void CompareElements();
            void CompareRuntimeIds();
            void GetRootElement(out IUIAutomationElement root);
            void ElementFromHandle(IntPtr hwnd, out IUIAutomationElement element);
            void ElementFromPoint();
            void GetFocusedElement();
            void GetRootElementBuildCache();
            void ElementFromHandleBuildCache();
            void ElementFromPointBuildCache();
            void GetFocusedElementBuildCache();
            void CreateTreeWalker();
            void get_ControlViewWalker();
            void get_ContentViewWalker();
            void get_RawViewWalker();
            void CreateTrueCondition(out IntPtr cond);
        }

        [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationElement
        {
            void SetFocus();
            void GetRuntimeId();
            void FindFirst();
            void FindAll(int scope, IntPtr condition, out IUIAutomationElementArray found);
            void FindFirstBuildCache();
            void FindAllBuildCache();
            void BuildUpdatedCache();
            void GetCurrentPropertyValue(int propertyId, out object retVal);
            void GetCurrentPropertyValueEx(int propertyId, int ignoreDefaultValue, out object retVal);
            void GetCachedPropertyValue();
            void GetCachedPropertyValueEx();
            void GetCurrentPatternAs();
            void GetCachedPatternAs();
            void GetCurrentPattern(int patternId, [MarshalAs(UnmanagedType.IUnknown)] out object patternObject);
        }

        [ComImport, Guid("14314595-b4bc-4055-95f2-58f2e42c9855"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationElementArray
        {
            void get_Length(out int length);
            void GetElement(int index, out IUIAutomationElement element);
        }

        [ComImport, Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IUIAutomationInvokePattern
        {
            void Invoke();
        }

        [ComImport, Guid("e22ad333-b25f-460c-83d0-0581107395c9")]
        private class CUIAutomation8 { }
    }
}
