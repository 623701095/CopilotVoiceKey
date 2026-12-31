using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Xml;
using Microsoft.Win32;

[assembly: AssemblyTitle("CopilotVoiceKey Setup")]
[assembly: AssemblyDescription("CopilotVoiceKey Installer and Uninstaller")]
[assembly: AssemblyProduct("CopilotVoiceKey")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: AssemblyCopyright("Copyright (c) CopilotVoiceKey Contributors")]

namespace CopilotVoiceKeySetup
{
    internal static class AppInfo
    {
        public const string AppName = "CopilotVoiceKey";
        public const string Version = "1.1.0";
        public const string Publisher = "CopilotVoiceKey Contributors";
        public const string ProjectUrl = "https://github.com/623701095/CopilotVoiceKey";
        public const string TaskName = "CopilotVoiceKey";
        public const string EmbeddedAppResource = "CopilotVoiceKey.exe";
        public const string UninstallRegSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\CopilotVoiceKey";
        public const string SpeechPrivacyRegSubKey = @"Software\Microsoft\Speech_OneCore\Settings\OnlineSpeechPrivacy";

        public static string DefaultInstallDir
        {
            get
            {
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                return Path.Combine(Path.Combine(localAppData, "Programs"), AppName);
            }
        }
    }

    internal enum UiLang
    {
        Zh = 0,
        En = 1
    }

    internal enum WizardPage
    {
        Welcome = 0,
        Options = 1,
        Maintenance = 2,
        UninstallConfirm = 3,
        Progress = 4,
        Finish = 5
    }

    internal sealed class InstallOptions
    {
        public string InstallDir = AppInfo.DefaultInstallDir;
        public bool CreateStartupTask = true;
        public bool ElevatedTask = true;
        public bool EnableSpeechPrivacy = true;
        public bool RegisterUninstall = true;
        public bool LaunchAfterInstall = true;
    }

    internal sealed class InstalledState
    {
        public bool IsInstalled;
        public string InstallDir;
        public bool ExeExists;
        public bool IsRunning;
        public bool HasTask;
        public bool TaskIsElevated;
        public bool HasUninstallReg;
        public string InstalledVersion;
    }

    internal static class NativeMethods
    {
        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                NativeMethods.SetProcessDPIAware();
            }
            catch
            {
            }

            bool selfCheck = false;
            bool uninstallMode = false;
            bool uninstallSilent = false;
            bool runInstallNow = false;
            bool runUninstallNow = false;
            UiLang? forcedLang = null;
            InstallOptions opts = new InstallOptions();

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (Eq(a, "--self-check"))
                {
                    selfCheck = true;
                }
                else if (Eq(a, "--uninstall"))
                {
                    uninstallMode = true;
                }
                else if (Eq(a, "--uninstall-silent"))
                {
                    uninstallSilent = true;
                }
                else if (Eq(a, "--run-install"))
                {
                    runInstallNow = true;
                }
                else if (Eq(a, "--run-uninstall"))
                {
                    runUninstallNow = true;
                }
                else if (Eq(a, "--dir") && i + 1 < args.Length)
                {
                    opts.InstallDir = args[++i];
                }
                else if (Eq(a, "--startup") && i + 1 < args.Length)
                {
                    opts.CreateStartupTask = args[++i] == "1";
                }
                else if (Eq(a, "--elevated-task") && i + 1 < args.Length)
                {
                    opts.ElevatedTask = args[++i] == "1";
                }
                else if (Eq(a, "--speech") && i + 1 < args.Length)
                {
                    opts.EnableSpeechPrivacy = args[++i] == "1";
                }
                else if (Eq(a, "--reg-uninstall") && i + 1 < args.Length)
                {
                    opts.RegisterUninstall = args[++i] == "1";
                }
                else if (Eq(a, "--launch") && i + 1 < args.Length)
                {
                    opts.LaunchAfterInstall = args[++i] == "1";
                }
                else if (Eq(a, "--lang") && i + 1 < args.Length)
                {
                    string l = args[++i];
                    if (Eq(l, "en")) forcedLang = UiLang.En;
                    else if (Eq(l, "zh")) forcedLang = UiLang.Zh;
                }
            }

            if (selfCheck)
            {
                return RunSelfCheck();
            }

            if (uninstallSilent)
            {
                try
                {
                    InstalledState st = InstallEngine.DetectInstalledState();
                    string dir = !string.IsNullOrEmpty(opts.InstallDir) && Directory.Exists(opts.InstallDir)
                        ? opts.InstallDir
                        : (st.InstallDir ?? AppInfo.DefaultInstallDir);
                    string selfCleanupDir = null;
                    InstallEngine.ExecuteUninstall(dir, UiLang.En, delegate { }, delegate { }, out selfCleanupDir);
                    if (!string.IsNullOrEmpty(selfCleanupDir))
                    {
                        InstallEngine.ScheduleSelfDelete(Application.ExecutablePath, selfCleanupDir);
                    }
                    return 0;
                }
                catch
                {
                    return 1;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            UiLang initialLang = forcedLang.HasValue
                ? forcedLang.Value
                : (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase)
                    ? UiLang.Zh
                    : UiLang.En);

            using (SetupForm form = new SetupForm(initialLang, opts, uninstallMode, runInstallNow, runUninstallNow))
            {
                Application.Run(form);
            }
            return 0;
        }

        private static bool Eq(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static int RunSelfCheck()
        {
            try
            {
                byte[] payload = InstallEngine.ReadEmbeddedAppBytes();
                if (payload == null || payload.Length < 4096 || payload[0] != 0x4D || payload[1] != 0x5A)
                {
                    return 2;
                }

                string sampleXml = InstallEngine.BuildTaskXml(
                    @"C:\Example\CopilotVoiceKey.exe",
                    @"C:\Example",
                    true);
                XmlDocument doc = new XmlDocument();
                doc.LoadXml(sampleXml);

                Application.EnableVisualStyles();
                using (SetupForm form = new SetupForm(UiLang.Zh, new InstallOptions(), false, false, false))
                {
                    form.CreateControl();
                }
                return 0;
            }
            catch
            {
                return 3;
            }
        }
    }

    internal static class InstallEngine
    {
        public delegate void ProgressCallback(int percent, string statusText);
        public delegate void LogCallback(string line);

        public static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static int GetWindowsBuildNumber()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (key != null)
                    {
                        object buildObj = key.GetValue("CurrentBuildNumber") ?? key.GetValue("CurrentBuild");
                        int build;
                        if (buildObj != null && int.TryParse(buildObj.ToString(), out build))
                        {
                            return build;
                        }
                    }
                }
            }
            catch
            {
            }
            return Environment.OSVersion.Version.Build;
        }

        public static byte[] ReadEmbeddedAppBytes()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream stream = asm.GetManifestResourceStream(AppInfo.EmbeddedAppResource))
            {
                if (stream == null)
                {
                    return null;
                }
                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        public static InstalledState DetectInstalledState()
        {
            InstalledState state = new InstalledState();

            // 1. Check uninstall registry key
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AppInfo.UninstallRegSubKey))
                {
                    if (key != null)
                    {
                        state.HasUninstallReg = true;
                        object loc = key.GetValue("InstallLocation");
                        if (loc != null && !string.IsNullOrEmpty(loc.ToString()))
                        {
                            state.InstallDir = loc.ToString().Trim();
                        }
                        object ver = key.GetValue("DisplayVersion");
                        if (ver != null)
                        {
                            state.InstalledVersion = ver.ToString().Trim();
                        }
                    }
                }
            }
            catch
            {
            }

            // 2. Check Scheduled Task XML (language-independent)
            try
            {
                string xmlOut;
                int code = RunHiddenProcess("schtasks.exe", "/Query /TN \"" + AppInfo.TaskName + "\" /XML", out xmlOut);
                if (code == 0 && !string.IsNullOrEmpty(xmlOut))
                {
                    state.HasTask = true;
                    XmlDocument doc = new XmlDocument();
                    doc.LoadXml(xmlOut);
                    XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable);
                    ns.AddNamespace("t", "http://schemas.microsoft.com/windows/2004/02/mit/task");

                    XmlNode runLevelNode = doc.SelectSingleNode("//t:RunLevel", ns) ?? doc.SelectSingleNode("//*[local-name()='RunLevel']");
                    if (runLevelNode != null && runLevelNode.InnerText.IndexOf("Highest", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        state.TaskIsElevated = true;
                    }

                    if (string.IsNullOrEmpty(state.InstallDir))
                    {
                        XmlNode cmdNode = doc.SelectSingleNode("//t:Exec/t:Command", ns) ?? doc.SelectSingleNode("//*[local-name()='Command']");
                        if (cmdNode != null && !string.IsNullOrEmpty(cmdNode.InnerText))
                        {
                            string cmdPath = cmdNode.InnerText.Trim().Trim('"');
                            string dir = Path.GetDirectoryName(cmdPath);
                            if (!string.IsNullOrEmpty(dir))
                            {
                                state.InstallDir = dir;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            // 3. Fallback to default directory
            if (string.IsNullOrEmpty(state.InstallDir))
            {
                string defDir = AppInfo.DefaultInstallDir;
                if (File.Exists(Path.Combine(defDir, "CopilotVoiceKey.exe")))
                {
                    state.InstallDir = defDir;
                }
            }

            if (!string.IsNullOrEmpty(state.InstallDir))
            {
                state.ExeExists = File.Exists(Path.Combine(state.InstallDir, "CopilotVoiceKey.exe"));
            }

            // 4. Running process check
            try
            {
                Process[] procs = Process.GetProcessesByName(AppInfo.AppName);
                state.IsRunning = procs.Length > 0;
                for (int i = 0; i < procs.Length; i++)
                {
                    procs[i].Dispose();
                }
            }
            catch
            {
            }

            state.IsInstalled = state.ExeExists || state.HasTask || state.HasUninstallReg;
            if (string.IsNullOrEmpty(state.InstallDir))
            {
                state.InstallDir = AppInfo.DefaultInstallDir;
            }
            return state;
        }

        public static bool CanStopRunningProcessesWithoutElevation()
        {
            try
            {
                Process[] procs = Process.GetProcessesByName(AppInfo.AppName);
                try
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        // Accessing Handle checks if we have sufficient access rights
                        IntPtr h = procs[i].Handle;
                        if (h == IntPtr.Zero) return false;
                    }
                }
                finally
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        procs[i].Dispose();
                    }
                }
                return true;
            }
            catch (Win32Exception)
            {
                return false;
            }
            catch
            {
                return true;
            }
        }

        public static string BuildTaskXml(string exePath, string workingDir, bool highestRunLevel)
        {
            string userSidOrName = Environment.UserDomainName + "\\" + Environment.UserName;
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    if (id != null && id.User != null)
                    {
                        userSidOrName = id.User.Value;
                    }
                }
            }
            catch
            {
            }

            StringBuilder sb = new StringBuilder();
            XmlWriterSettings xws = new XmlWriterSettings();
            xws.Indent = true;
            xws.Encoding = Encoding.Unicode;
            xws.OmitXmlDeclaration = false;

            using (StringWriterUtf16 sw = new StringWriterUtf16(sb))
            using (XmlWriter xw = XmlWriter.Create(sw, xws))
            {
                const string taskNs = "http://schemas.microsoft.com/windows/2004/02/mit/task";
                xw.WriteStartDocument();
                xw.WriteStartElement("Task", taskNs);
                xw.WriteAttributeString("version", "1.2");

                xw.WriteStartElement("RegistrationInfo", taskNs);
                xw.WriteElementString("Description", taskNs,
                    "Remap physical Copilot key (Win+Shift+F23) to Windows Voice Typing (Win+H) with auto-close.");
                xw.WriteEndElement();

                xw.WriteStartElement("Triggers", taskNs);
                xw.WriteStartElement("LogonTrigger", taskNs);
                xw.WriteElementString("Enabled", taskNs, "true");
                xw.WriteElementString("UserId", taskNs, userSidOrName);
                xw.WriteEndElement();
                xw.WriteEndElement();

                xw.WriteStartElement("Principals", taskNs);
                xw.WriteStartElement("Principal", taskNs);
                xw.WriteAttributeString("id", "Author");
                xw.WriteElementString("UserId", taskNs, userSidOrName);
                xw.WriteElementString("LogonType", taskNs, "InteractiveToken");
                xw.WriteElementString("RunLevel", taskNs, highestRunLevel ? "HighestAvailable" : "LeastPrivilege");
                xw.WriteEndElement();
                xw.WriteEndElement();

                xw.WriteStartElement("Settings", taskNs);
                xw.WriteElementString("MultipleInstancesPolicy", taskNs, "IgnoreNew");
                xw.WriteElementString("DisallowStartIfOnBatteries", taskNs, "false");
                xw.WriteElementString("StopIfGoingOnBatteries", taskNs, "false");
                xw.WriteElementString("AllowHardTerminate", taskNs, "true");
                xw.WriteElementString("StartWhenAvailable", taskNs, "true");
                xw.WriteElementString("RunOnlyIfNetworkAvailable", taskNs, "false");
                xw.WriteStartElement("IdleSettings", taskNs);
                xw.WriteElementString("StopOnIdleEnd", taskNs, "false");
                xw.WriteElementString("RestartOnIdle", taskNs, "false");
                xw.WriteEndElement();
                xw.WriteElementString("AllowStartOnDemand", taskNs, "true");
                xw.WriteElementString("Enabled", taskNs, "true");
                xw.WriteElementString("Hidden", taskNs, "false");
                xw.WriteElementString("RunOnlyIfIdle", taskNs, "false");
                xw.WriteElementString("WakeToRun", taskNs, "false");
                xw.WriteElementString("ExecutionTimeLimit", taskNs, "PT0S");
                xw.WriteElementString("Priority", taskNs, "7");
                xw.WriteEndElement();

                xw.WriteStartElement("Actions", taskNs);
                xw.WriteAttributeString("Context", "Author");
                xw.WriteStartElement("Exec", taskNs);
                xw.WriteElementString("Command", taskNs, exePath);
                xw.WriteElementString("WorkingDirectory", taskNs, workingDir);
                xw.WriteEndElement();
                xw.WriteEndElement();

                xw.WriteEndElement();
                xw.WriteEndDocument();
            }

            return sb.ToString();
        }

        private sealed class StringWriterUtf16 : StringWriter
        {
            public StringWriterUtf16(StringBuilder sb) : base(sb) { }
            public override Encoding Encoding { get { return Encoding.Unicode; } }
        }

        public static void ExecuteInstall(
            InstallOptions opts,
            UiLang lang,
            ProgressCallback progress,
            LogCallback log)
        {
            bool zh = lang == UiLang.Zh;
            string installDir = Path.GetFullPath(opts.InstallDir.Trim());
            string exePath = Path.Combine(installDir, "CopilotVoiceKey.exe");
            string uninstPath = Path.Combine(installDir, "Uninstall.exe");

            // Step 1: Stop existing instances
            progress(10, zh ? "正在停止旧版后台进程..." : "Stopping any running instance...");
            int stopped = StopRunningApp();
            log(zh
                ? (stopped > 0 ? string.Format("✓ 已停止 {0} 个旧进程", stopped) : "✓ 未检测到旧进程冲突")
                : (stopped > 0 ? string.Format("✓ Stopped {0} existing process(es)", stopped) : "✓ No running instance conflict"));
            Thread.Sleep(150);

            // Step 2: Create directory & extract main executable
            progress(28, zh ? "正在写入程序文件..." : "Extracting application files...");
            Directory.CreateDirectory(installDir);
            byte[] payload = ReadEmbeddedAppBytes();
            if (payload == null || payload.Length < 4096)
            {
                throw new InvalidOperationException(zh
                    ? "安装包内嵌主程序缺失，请重新下载完整安装包。"
                    : "Embedded application payload is missing or corrupted.");
            }
            File.WriteAllBytes(exePath, payload);
            log((zh ? "✓ 已释放主程序：" : "✓ Extracted binary: ") + exePath);

            // Copy setup itself as Uninstall.exe if not already running from that exact path
            string currentExe = Path.GetFullPath(Application.ExecutablePath);
            if (!string.Equals(currentExe, uninstPath, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    File.Copy(currentExe, uninstPath, true);
                    log(zh ? "✓ 已保存内置维护与卸载程序 (Uninstall.exe)" : "✓ Installed maintenance & uninstaller (Uninstall.exe)");
                }
                catch (Exception ex)
                {
                    log((zh ? "! 跳过复制卸载程序：" : "! Skipped copying uninstaller: ") + ex.Message);
                }
            }
            Thread.Sleep(120);

            // Step 3: Self-check
            progress(48, zh ? "正在执行兼容性与钩子自检..." : "Running compatibility self-check...");
            string selfCheckOut;
            int scCode = RunHiddenProcess(exePath, "--self-check", out selfCheckOut);
            if (scCode != 0)
            {
                throw new InvalidOperationException(zh
                    ? string.Format("主程序自检失败（退出码 {0}）。请确认运行在 64 位 Windows 11 系统上。", scCode)
                    : string.Format("Application self-check failed (exit code {0}).", scCode));
            }
            log(zh ? "✓ 自检通过（底层键盘钩子、Core Audio、UI Automation 正常）" : "✓ Self-check passed (keyboard hook, Core Audio & UIA OK)");
            Thread.Sleep(120);

            // Step 4: Online Speech Privacy
            if (opts.EnableSpeechPrivacy)
            {
                progress(62, zh ? "正在开启 Windows 在线语音识别权限..." : "Enabling Windows Online Speech Recognition...");
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AppInfo.SpeechPrivacyRegSubKey))
                {
                    if (key != null)
                    {
                        key.SetValue("HasAccepted", 1, RegistryValueKind.DWord);
                    }
                }
                log(zh ? "✓ 已开启系统在线语音识别开关 (OnlineSpeechPrivacy)" : "✓ Enabled Online Speech Recognition privacy setting");
            }
            else
            {
                progress(62, zh ? "已跳过语音识别开关配置" : "Skipped speech privacy configuration");
                log(zh ? "– 已跳过在线语音识别权限配置" : "– Skipped Online Speech privacy toggle");
            }
            Thread.Sleep(100);

            // Step 5: Scheduled Task
            if (opts.CreateStartupTask)
            {
                progress(76, zh ? "正在配置开机静默自启任务..." : "Registering logon startup task...");
                bool runHighest = opts.ElevatedTask && IsAdministrator();
                string xml = BuildTaskXml(exePath, installDir, runHighest);
                string tmpXml = Path.Combine(Path.GetTempPath(), "cvk_task_" + Guid.NewGuid().ToString("N") + ".xml");
                try
                {
                    File.WriteAllText(tmpXml, xml, Encoding.Unicode);
                    string taskOut;
                    int taskCode = RunHiddenProcess("schtasks.exe",
                        "/Create /TN \"" + AppInfo.TaskName + "\" /XML \"" + tmpXml + "\" /F",
                        out taskOut);
                    if (taskCode != 0)
                    {
                        throw new InvalidOperationException((zh ? "注册计划任务失败：" : "Failed to register Scheduled Task: ") + taskOut.Trim());
                    }
                }
                finally
                {
                    try { if (File.Exists(tmpXml)) File.Delete(tmpXml); } catch { }
                }
                log(zh
                    ? (runHighest ? "✓ 已注册开机静默自启任务（管理员权限）" : "✓ 已注册开机静默自启任务（标准权限）")
                    : (runHighest ? "✓ Registered logon task (Highest privileges)" : "✓ Registered logon task (Standard privileges)"));
            }
            else
            {
                progress(76, zh ? "正在清理旧自启任务..." : "Cleaning up old startup task...");
                string ignore;
                RunHiddenProcess("schtasks.exe", "/Delete /TN \"" + AppInfo.TaskName + "\" /F", out ignore);
                log(zh ? "– 未启用开机自启动" : "– Startup task not enabled");
            }
            Thread.Sleep(100);

            // Step 6: Windows Installed Apps registry entry
            if (opts.RegisterUninstall)
            {
                progress(88, zh ? "正在注册到 Windows「已安装的应用」..." : "Registering in Windows Installed Apps...");
                long totalBytes = 0;
                if (File.Exists(exePath)) totalBytes += new FileInfo(exePath).Length;
                if (File.Exists(uninstPath)) totalBytes += new FileInfo(uninstPath).Length;
                int sizeKb = Math.Max(64, (int)((totalBytes + 1023) / 1024));

                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AppInfo.UninstallRegSubKey))
                {
                    if (key != null)
                    {
                        key.SetValue("DisplayName", AppInfo.AppName, RegistryValueKind.String);
                        key.SetValue("DisplayVersion", AppInfo.Version, RegistryValueKind.String);
                        key.SetValue("Publisher", AppInfo.Publisher, RegistryValueKind.String);
                        key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
                        key.SetValue("DisplayIcon", exePath + ",0", RegistryValueKind.String);
                        key.SetValue("UninstallString", "\"" + uninstPath + "\" --uninstall", RegistryValueKind.String);
                        key.SetValue("QuietUninstallString", "\"" + uninstPath + "\" --uninstall-silent", RegistryValueKind.String);
                        key.SetValue("ModifyPath", "\"" + uninstPath + "\"", RegistryValueKind.String);
                        key.SetValue("URLInfoAbout", AppInfo.ProjectUrl, RegistryValueKind.String);
                        key.SetValue("EstimatedSize", sizeKb, RegistryValueKind.DWord);
                        key.SetValue("NoRepair", 0, RegistryValueKind.DWord);
                        key.SetValue("NoModify", 0, RegistryValueKind.DWord);
                        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                    }
                }
                log(zh ? "✓ 已写入系统「已安装的应用」卸载入口" : "✓ Registered in Windows Installed Apps");
            }
            else
            {
                progress(88, zh ? "已跳过系统卸载入口注册" : "Skipped Installed Apps registration");
                log(zh ? "– 已跳过注册表卸载入口" : "– Skipped Installed Apps entry");
            }
            Thread.Sleep(100);

            // Step 7: Start service
            if (opts.LaunchAfterInstall)
            {
                progress(96, zh ? "正在启动 CopilotVoiceKey 后台服务..." : "Starting CopilotVoiceKey background service...");
                bool started = false;
                if (opts.CreateStartupTask)
                {
                    string runOut;
                    int rc = RunHiddenProcess("schtasks.exe", "/Run /TN \"" + AppInfo.TaskName + "\"", out runOut);
                    if (rc == 0)
                    {
                        for (int attempt = 0; attempt < 15; attempt++)
                        {
                            Thread.Sleep(150);
                            if (IsAppRunning())
                            {
                                started = true;
                                break;
                            }
                        }
                    }
                }
                if (!started)
                {
                    ProcessStartInfo psi = new ProcessStartInfo(exePath);
                    psi.WorkingDirectory = installDir;
                    psi.UseShellExecute = false;
                    Process.Start(psi);
                    Thread.Sleep(300);
                    started = IsAppRunning();
                }

                if (!started)
                {
                    throw new InvalidOperationException(zh
                        ? "程序已安装，但后台进程未能确认启动。"
                        : "Installed successfully, but the background process failed to start.");
                }
                log(zh ? "✓ CopilotVoiceKey 已在后台静默运行（无托盘图标）" : "✓ CopilotVoiceKey is now running silently in the background");
            }

            progress(100, zh ? "安装完成！" : "Installation complete!");
        }

        public static void ExecuteUninstall(
            string installDir,
            UiLang lang,
            ProgressCallback progress,
            LogCallback log,
            out string selfCleanupDir)
        {
            bool zh = lang == UiLang.Zh;
            selfCleanupDir = null;

            // Step 1: Stop process
            progress(20, zh ? "正在停止 CopilotVoiceKey 后台进程..." : "Stopping CopilotVoiceKey process...");
            int stopped = StopRunningApp();
            log(zh
                ? (stopped > 0 ? string.Format("✓ 已终止 {0} 个后台进程", stopped) : "✓ 当前无运行中的进程")
                : (stopped > 0 ? string.Format("✓ Stopped {0} running process(es)", stopped) : "✓ No running process found"));
            Thread.Sleep(150);

            // Step 2: Remove Scheduled Task
            progress(45, zh ? "正在移除开机自启计划任务..." : "Removing startup Scheduled Task...");
            string delOut;
            int delCode = RunHiddenProcess("schtasks.exe", "/Delete /TN \"" + AppInfo.TaskName + "\" /F", out delOut);
            if (delCode == 0)
            {
                log(zh ? "✓ 已移除计划任务 CopilotVoiceKey" : "✓ Removed Scheduled Task CopilotVoiceKey");
            }
            else
            {
                log(zh ? "✓ 未找到残留计划任务（或已移除）" : "✓ No Scheduled Task remaining");
            }
            Thread.Sleep(120);

            // Step 3: Remove Uninstall Registry Key
            progress(70, zh ? "正在清理系统卸载注册表项..." : "Cleaning Windows Installed Apps entry...");
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(AppInfo.UninstallRegSubKey, false);
                log(zh ? "✓ 已移除「已安装的应用」注册表项" : "✓ Removed Installed Apps registry entry");
            }
            catch (Exception ex)
            {
                log((zh ? "! 清理注册表时提示：" : "! Registry cleanup note: ") + ex.Message);
            }
            Thread.Sleep(120);

            // Step 4: Clean known files and empty install directory
            progress(90, zh ? "正在删除安装文件..." : "Removing installed files...");
            if (!string.IsNullOrEmpty(installDir) && Directory.Exists(installDir))
            {
                string fullInstallDir = Path.GetFullPath(installDir).TrimEnd('\\');
                string currentExe = Path.GetFullPath(Application.ExecutablePath);
                string[] knownFiles = new string[]
                {
                    "CopilotVoiceKey.exe",
                    "CopilotVoiceKey.cs",
                    "install-task.ps1",
                    "uninstall.ps1",
                    "Uninstall.exe"
                };

                bool runningInsideInstallDir = currentExe.StartsWith(fullInstallDir + "\\", StringComparison.OrdinalIgnoreCase);

                for (int i = 0; i < knownFiles.Length; i++)
                {
                    string f = Path.Combine(fullInstallDir, knownFiles[i]);
                    if (!File.Exists(f)) continue;
                    if (string.Equals(Path.GetFullPath(f), currentExe, StringComparison.OrdinalIgnoreCase))
                    {
                        selfCleanupDir = fullInstallDir;
                        continue;
                    }
                    try
                    {
                        File.Delete(f);
                        log((zh ? "✓ 已删除文件：" : "✓ Removed file: ") + knownFiles[i]);
                    }
                    catch (Exception ex)
                    {
                        log((zh ? "! 无法删除 " : "! Could not remove ") + knownFiles[i] + ": " + ex.Message);
                    }
                }

                if (runningInsideInstallDir)
                {
                    selfCleanupDir = fullInstallDir;
                    log(zh ? "✓ 已安排窗口关闭后自动清除卸载程序与空目录" : "✓ Scheduled automatic cleanup of uninstaller on exit");
                }
                else
                {
                    try
                    {
                        if (Directory.GetFileSystemEntries(fullInstallDir).Length == 0)
                        {
                            Directory.Delete(fullInstallDir, false);
                            log((zh ? "✓ 已清理安装目录：" : "✓ Removed install directory: ") + fullInstallDir);
                        }
                        else
                        {
                            log(zh ? "– 安装目录中存在其他文件，已保留该目录" : "– Directory contains other files and was preserved");
                        }
                    }
                    catch
                    {
                    }
                }
            }
            else
            {
                log(zh ? "✓ 安装目录已不存在" : "✓ Install directory already removed");
            }

            progress(100, zh ? "卸载完成！" : "Uninstall complete!");
        }

        public static void ScheduleSelfDelete(string exePath, string installDir)
        {
            try
            {
                string args = string.Format(
                    "/C ping 127.0.0.1 -n 2 > nul & del /f /q \"{0}\" > nul 2>&1 & rmdir \"{1}\" > nul 2>&1",
                    exePath,
                    installDir);
                ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", args);
                psi.CreateNoWindow = true;
                psi.UseShellExecute = false;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch
            {
            }
        }

        public static bool IsAppRunning()
        {
            try
            {
                Process[] procs = Process.GetProcessesByName(AppInfo.AppName);
                bool running = procs.Length > 0;
                for (int i = 0; i < procs.Length; i++) procs[i].Dispose();
                return running;
            }
            catch
            {
                return false;
            }
        }

        public static int StopRunningApp()
        {
            int count = 0;
            Process[] procs = Process.GetProcessesByName(AppInfo.AppName);
            try
            {
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (!procs[i].HasExited)
                        {
                            procs[i].Kill();
                            procs[i].WaitForExit(3000);
                            count++;
                        }
                    }
                    catch
                    {
                        throw;
                    }
                }
            }
            finally
            {
                for (int i = 0; i < procs.Length; i++) procs[i].Dispose();
            }
            if (count > 0)
            {
                Thread.Sleep(250);
            }
            return count;
        }

        public static int RunHiddenProcess(string fileName, string arguments, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo(fileName, arguments);
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                output = string.IsNullOrEmpty(stderr) ? stdout : (stdout + Environment.NewLine + stderr);
                return p.ExitCode;
            }
        }
    }

    internal static class DrawUtil
    {
        public static GraphicsPath RoundedRect(RectangleF r, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2.0f;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0.5f)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void DrawAppLogo(Graphics g, RectangleF rect)
        {
            float s = Math.Min(rect.Width, rect.Height);
            float ox = rect.X + (rect.Width - s) / 2.0f;
            float oy = rect.Y + (rect.Height - s) / 2.0f;
            float radius = s * 0.24f;

            using (GraphicsPath bg = RoundedRect(new RectangleF(ox, oy, s, s), radius))
            using (LinearGradientBrush grad = new LinearGradientBrush(
                new RectangleF(ox, oy, s, s),
                Color.FromArgb(255, 56, 189, 248),
                Color.FromArgb(255, 79, 70, 229),
                45.0f))
            {
                g.FillPath(grad, bg);
                using (Pen border = new Pen(Color.FromArgb(90, 255, 255, 255), Math.Max(1.0f, s * 0.025f)))
                {
                    g.DrawPath(border, bg);
                }
            }

            float micW = s * 0.24f;
            float micH = s * 0.37f;
            float micX = ox + (s - micW) / 2.0f;
            float micY = oy + s * 0.18f;
            using (GraphicsPath mic = RoundedRect(new RectangleF(micX, micY, micW, micH), micW / 2.0f))
            using (SolidBrush wb = new SolidBrush(Color.White))
            {
                g.FillPath(wb, mic);
            }

            float stroke = Math.Max(1.6f, s * 0.072f);
            using (Pen wp = new Pen(Color.White, stroke))
            {
                wp.StartCap = LineCap.Round;
                wp.EndCap = LineCap.Round;
                float arcW = s * 0.45f;
                float arcH = s * 0.35f;
                float arcX = ox + (s - arcW) / 2.0f;
                float arcY = oy + s * 0.31f;
                g.DrawArc(wp, arcX, arcY, arcW, arcH, 0, 180);

                float cx = ox + s / 2.0f;
                float stemTop = arcY + arcH;
                float stemBottom = oy + s * 0.80f;
                g.DrawLine(wp, cx, stemTop, cx, stemBottom);
                g.DrawLine(wp, cx - s * 0.14f, stemBottom, cx + s * 0.14f, stemBottom);
            }
        }

        public static void DrawUacShield(Graphics g, float x, float y, float size)
        {
            float w = size;
            float h = size * 1.12f;
            float cx = x + w / 2.0f;
            float midY = y + h * 0.50f;

            using (GraphicsPath shield = new GraphicsPath())
            {
                shield.AddLine(cx, y, x + w, y + h * 0.18f);
                shield.AddLine(x + w, y + h * 0.18f, x + w, y + h * 0.54f);
                shield.AddBezier(x + w, y + h * 0.54f, x + w, y + h * 0.82f, cx + w * 0.15f, y + h * 0.94f, cx, y + h);
                shield.AddBezier(cx, y + h, cx - w * 0.15f, y + h * 0.94f, x, y + h * 0.82f, x, y + h * 0.54f);
                shield.AddLine(x, y + h * 0.54f, x, y + h * 0.18f);
                shield.CloseFigure();

                Region oldClip = g.Clip;
                g.SetClip(shield, CombineMode.Intersect);
                using (SolidBrush bBlue = new SolidBrush(Color.FromArgb(255, 59, 130, 246)))
                using (SolidBrush bYellow = new SolidBrush(Color.FromArgb(255, 250, 204, 21)))
                {
                    g.FillRectangle(bBlue, x, y, w / 2.0f, midY - y);
                    g.FillRectangle(bYellow, cx, y, w / 2.0f + 1, midY - y);
                    g.FillRectangle(bYellow, x, midY, w / 2.0f, y + h - midY + 1);
                    g.FillRectangle(bBlue, cx, midY, w / 2.0f + 1, y + h - midY + 1);
                }
                g.Clip = oldClip;

                using (Pen outline = new Pen(Color.FromArgb(220, 255, 255, 255), 1.1f))
                {
                    g.DrawPath(outline, shield);
                }
            }
        }
    }

    internal enum ButtonVariant
    {
        Primary,
        Secondary,
        Danger
    }

    internal sealed class ModernButton : Button
    {
        private bool _hover;
        private bool _pressed;
        private ButtonVariant _variant = ButtonVariant.Primary;
        private bool _showShield;
        private float _dpiScale = 1.0f;

        public ModernButton(float dpiScale)
        {
            _dpiScale = dpiScale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
        }

        public ButtonVariant Variant
        {
            get { return _variant; }
            set { _variant = value; Invalidate(); }
        }

        public bool ShowShield
        {
            get { return _showShield; }
            set { _showShield = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.White);

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float radius = 6.0f * _dpiScale;

            Color bg;
            Color fg;
            Color border = Color.Transparent;

            if (!Enabled)
            {
                bg = Color.FromArgb(255, 226, 232, 240);
                fg = Color.FromArgb(255, 148, 163, 184);
            }
            else if (_variant == ButtonVariant.Primary)
            {
                bg = _pressed ? Color.FromArgb(255, 30, 64, 175)
                    : (_hover ? Color.FromArgb(255, 29, 78, 216) : Color.FromArgb(255, 37, 99, 235));
                fg = Color.White;
            }
            else if (_variant == ButtonVariant.Danger)
            {
                bg = _pressed ? Color.FromArgb(255, 153, 27, 27)
                    : (_hover ? Color.FromArgb(255, 185, 28, 28) : Color.FromArgb(255, 220, 38, 38));
                fg = Color.White;
            }
            else
            {
                bg = _pressed ? Color.FromArgb(255, 226, 232, 240)
                    : (_hover ? Color.FromArgb(255, 241, 245, 249) : Color.White);
                fg = Color.FromArgb(255, 30, 41, 59);
                border = _hover ? Color.FromArgb(255, 148, 163, 184) : Color.FromArgb(255, 203, 213, 225);
            }

            using (GraphicsPath path = DrawUtil.RoundedRect(rect, radius))
            using (SolidBrush brush = new SolidBrush(bg))
            {
                g.FillPath(brush, path);
                if (border != Color.Transparent)
                {
                    using (Pen p = new Pen(border, 1.0f))
                    {
                        g.DrawPath(p, path);
                    }
                }
            }

            Size textSize = TextRenderer.MeasureText(g, Text, Font, new Size(Width, Height),
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            float shieldSize = 12.0f * _dpiScale;
            float gap = 6.0f * _dpiScale;
            float totalW = textSize.Width + (_showShield ? (shieldSize + gap) : 0);
            float startX = (Width - totalW) / 2.0f;

            if (_showShield)
            {
                float sy = (Height - shieldSize * 1.12f) / 2.0f;
                DrawUtil.DrawUacShield(g, startX, sy, shieldSize);
                startX += shieldSize + gap;
            }

            Rectangle textRect = new Rectangle(
                (int)Math.Round(startX),
                0,
                textSize.Width + 4,
                Height);
            TextRenderer.DrawText(g, Text, Font, textRect, fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class ModernProgressBar : Control
    {
        private int _value;
        private Color _fillStart = Color.FromArgb(255, 56, 189, 248);
        private Color _fillEnd = Color.FromArgb(255, 37, 99, 235);

        public ModernProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            TabStop = false;
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int v = Math.Max(0, Math.Min(100, value));
                if (_value != v)
                {
                    _value = v;
                    Invalidate();
                }
            }
        }

        public void SetStateColor(bool success, bool error)
        {
            if (error)
            {
                _fillStart = Color.FromArgb(255, 248, 113, 113);
                _fillEnd = Color.FromArgb(255, 220, 38, 38);
            }
            else if (success)
            {
                _fillStart = Color.FromArgb(255, 52, 211, 153);
                _fillEnd = Color.FromArgb(255, 22, 163, 74);
            }
            else
            {
                _fillStart = Color.FromArgb(255, 56, 189, 248);
                _fillEnd = Color.FromArgb(255, 37, 99, 235);
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.White);

            RectangleF track = new RectangleF(0, 0, Width - 1, Height - 1);
            float radius = track.Height / 2.0f;

            using (GraphicsPath tp = DrawUtil.RoundedRect(track, radius))
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 226, 232, 240)))
            {
                g.FillPath(tb, tp);
            }

            if (_value > 0)
            {
                float fillW = Math.Max(track.Height, (track.Width * _value) / 100.0f);
                if (fillW > track.Width) fillW = track.Width;
                RectangleF fillRect = new RectangleF(0, 0, fillW, track.Height);
                using (GraphicsPath fp = DrawUtil.RoundedRect(fillRect, radius))
                using (LinearGradientBrush fb = new LinearGradientBrush(fillRect, _fillStart, _fillEnd, 0.0f))
                {
                    g.FillPath(fb, fp);
                }
            }
        }
    }

    internal sealed class RoundedCardPanel : Panel
    {
        private float _dpiScale;
        public Color CardFill = Color.FromArgb(255, 248, 250, 252);
        public Color CardBorder = Color.FromArgb(255, 226, 232, 240);
        public float BorderWidth = 1.0f;
        public float CornerRadius = 8.0f;

        public RoundedCardPanel(float dpiScale)
        {
            _dpiScale = dpiScale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(255, 248, 250, 252);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.White);

            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = DrawUtil.RoundedRect(r, CornerRadius * _dpiScale))
            using (SolidBrush sb = new SolidBrush(CardFill))
            using (Pen pen = new Pen(CardBorder, BorderWidth))
            {
                g.FillPath(sb, path);
                g.DrawPath(pen, path);
            }
        }
    }

    internal sealed class SetupForm : Form
    {
        private readonly float _dpiScale;
        private UiLang _lang;
        private readonly InstallOptions _opts;
        private InstalledState _state;
        private WizardPage _page;
        private bool _maintenanceFlow;
        private bool _isBusy;
        private bool _lastOpWasUninstall;
        private bool _lastOpSucceeded;
        private string _lastErrorMessage;
        private string _selfCleanupDir;

        // Core layout panels
        private Panel _sidebar;
        private Panel _contentHost;
        private Panel _footer;
        private Rectangle _langPillRect;
        private bool _langPillHover;

        // Footer controls
        private ModernButton _btnBack;
        private ModernButton _btnPrimary;
        private ModernButton _btnCancel;

        // Shared fonts
        private Font _fontTitle;
        private Font _fontSubtitle;
        private Font _fontSection;
        private Font _fontBody;
        private Font _fontBodyBold;
        private Font _fontSmall;
        private Font _fontMono;

        // Welcome page controls
        private Panel _pageWelcome;
        private Label _lblWelcomeTitle;
        private Label _lblWelcomeSub;
        private Panel _welcomeFeaturesBox;
        private RoundedCardPanel _sysCheckCard;
        private Label _lblSysCheck;

        // Options page controls
        private Panel _pageOptions;
        private Label _lblOptTitle;
        private Label _lblOptSub;
        private Label _lblDirCaption;
        private TextBox _txtInstallDir;
        private ModernButton _btnBrowse;
        private RoundedCardPanel _optCard;
        private CheckBox _chkStartup;
        private Label _lblStartupHint;
        private CheckBox _chkElevated;
        private Label _lblElevatedHint;
        private CheckBox _chkSpeech;
        private Label _lblSpeechHint;
        private CheckBox _chkUninstallReg;
        private Label _lblUninstallRegHint;
        private CheckBox _chkLaunch;

        // Maintenance page controls
        private Panel _pageMaint;
        private Label _lblMaintTitle;
        private Label _lblMaintSub;
        private RoundedCardPanel _maintStatusCard;
        private Label _lblMaintDirTitle;
        private Label _lblMaintDirVal;
        private Label _lblMaintRunVal;
        private Label _lblMaintTaskVal;
        private RoundedCardPanel _cardRepair;
        private Label _lblRepairTitle;
        private Label _lblRepairDesc;
        private RoundedCardPanel _cardUninstall;
        private Label _lblUninstTitle;
        private Label _lblUninstDesc;
        private bool _maintChooseUninstall;

        // Uninstall confirm page controls
        private Panel _pageUninstConfirm;
        private Label _lblUcTitle;
        private Label _lblUcSub;
        private RoundedCardPanel _ucCard;
        private Label _lblUcDetails;

        // Progress page controls
        private Panel _pageProgress;
        private Label _lblProgTitle;
        private Label _lblProgStatus;
        private ModernProgressBar _progressBar;
        private TextBox _txtLog;

        // Finish page controls
        private Panel _pageFinish;
        private Panel _finishBadge;
        private Label _lblFinishTitle;
        private Label _lblFinishSub;
        private RoundedCardPanel _finishTestCard;
        private Label _lblTestHint;
        private TextBox _txtLiveTest;
        private Label _lblFinishTip;

        private readonly bool _runInstallOnShown;
        private readonly bool _runUninstallOnShown;
        private Image _sidebarLogo;

        public SetupForm(
            UiLang lang,
            InstallOptions opts,
            bool uninstallMode,
            bool runInstallNow,
            bool runUninstallNow)
        {
            _lang = lang;
            _opts = opts ?? new InstallOptions();
            _runInstallOnShown = runInstallNow;
            _runUninstallOnShown = runUninstallNow;

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                _dpiScale = Math.Max(1.0f, g.DpiX / 96.0f);
            }

            _state = InstallEngine.DetectInstalledState();
            if (!runInstallNow && _state.IsInstalled && !string.IsNullOrEmpty(_state.InstallDir))
            {
                _opts.InstallDir = _state.InstallDir;
            }

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            ClientSize = new Size(S(740), S(500));

            try
            {
                string exeLoc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(exeLoc) && File.Exists(exeLoc))
                {
                    Icon = Icon.ExtractAssociatedIcon(exeLoc);
                }
            }
            catch
            {
            }

            try
            {
                using (Stream logoStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CopilotVoiceKey.png"))
                {
                    if (logoStream != null)
                    {
                        using (Image tmp = Image.FromStream(logoStream))
                        {
                            _sidebarLogo = new Bitmap(tmp);
                        }
                    }
                }
            }
            catch
            {
            }

            CreateFonts();
            BuildShellLayout();
            BuildAllPages();

            if (runInstallNow)
            {
                _maintenanceFlow = false;
                NavigateTo(WizardPage.Progress);
            }
            else if (runUninstallNow)
            {
                _maintenanceFlow = true;
                NavigateTo(WizardPage.Progress);
            }
            else if (uninstallMode)
            {
                _maintenanceFlow = true;
                NavigateTo(WizardPage.UninstallConfirm);
            }
            else if (_state.IsInstalled)
            {
                _maintenanceFlow = true;
                NavigateTo(WizardPage.Maintenance);
            }
            else
            {
                _maintenanceFlow = false;
                NavigateTo(WizardPage.Welcome);
            }

            ApplyLocalization();
            Shown += OnFormShown;
            FormClosing += OnFormClosing;
            FormClosed += OnFormClosed;
        }

        private int S(int px)
        {
            return (int)Math.Round(px * _dpiScale);
        }

        private void CreateFonts()
        {
            DisposeFonts();
            string family = _lang == UiLang.Zh ? "Microsoft YaHei UI" : "Segoe UI";
            _fontTitle = new Font(family, 14.5f, FontStyle.Bold);
            _fontSubtitle = new Font(family, 9.2f, FontStyle.Regular);
            _fontSection = new Font(family, 9.5f, FontStyle.Bold);
            _fontBody = new Font(family, 9.2f, FontStyle.Regular);
            _fontBodyBold = new Font(family, 9.2f, FontStyle.Bold);
            _fontSmall = new Font(family, 8.3f, FontStyle.Regular);
            _fontMono = new Font("Consolas", 8.5f, FontStyle.Regular);
        }

        private void DisposeFonts()
        {
            if (_fontTitle != null) _fontTitle.Dispose();
            if (_fontSubtitle != null) _fontSubtitle.Dispose();
            if (_fontSection != null) _fontSection.Dispose();
            if (_fontBody != null) _fontBody.Dispose();
            if (_fontBodyBold != null) _fontBodyBold.Dispose();
            if (_fontSmall != null) _fontSmall.Dispose();
            if (_fontMono != null) _fontMono.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeFonts();
                if (_sidebarLogo != null)
                {
                    _sidebarLogo.Dispose();
                    _sidebarLogo = null;
                }
            }
            base.Dispose(disposing);
        }

        private void BuildShellLayout()
        {
            int sideW = S(226);
            int footH = S(64);
            int rightW = ClientSize.Width - sideW;

            _sidebar = new DoubleBufferedPanel();
            _sidebar.Bounds = new Rectangle(0, 0, sideW, ClientSize.Height);
            _sidebar.Paint += Sidebar_Paint;
            _sidebar.MouseMove += Sidebar_MouseMove;
            _sidebar.MouseLeave += Sidebar_MouseLeave;
            _sidebar.MouseClick += Sidebar_MouseClick;
            Controls.Add(_sidebar);

            _contentHost = new Panel();
            _contentHost.Bounds = new Rectangle(sideW, 0, rightW, ClientSize.Height - footH);
            _contentHost.BackColor = Color.White;
            Controls.Add(_contentHost);

            _footer = new DoubleBufferedPanel();
            _footer.Bounds = new Rectangle(sideW, ClientSize.Height - footH, rightW, footH);
            _footer.BackColor = Color.FromArgb(255, 248, 250, 252);
            _footer.Paint += Footer_Paint;
            Controls.Add(_footer);

            int btnH = S(34);
            int btnY = (footH - btnH) / 2;

            _btnCancel = new ModernButton(_dpiScale);
            _btnCancel.Variant = ButtonVariant.Secondary;
            _btnCancel.Bounds = new Rectangle(S(24), btnY, S(92), btnH);
            _btnCancel.Click += BtnCancel_Click;
            _footer.Controls.Add(_btnCancel);

            _btnPrimary = new ModernButton(_dpiScale);
            _btnPrimary.Variant = ButtonVariant.Primary;
            _btnPrimary.Bounds = new Rectangle(rightW - S(24) - S(132), btnY, S(132), btnH);
            _btnPrimary.Click += BtnPrimary_Click;
            _footer.Controls.Add(_btnPrimary);

            _btnBack = new ModernButton(_dpiScale);
            _btnBack.Variant = ButtonVariant.Secondary;
            _btnBack.Bounds = new Rectangle(_btnPrimary.Left - S(10) - S(96), btnY, S(96), btnH);
            _btnBack.Click += BtnBack_Click;
            _footer.Controls.Add(_btnBack);

            AcceptButton = _btnPrimary;
        }

        private void Footer_Paint(object sender, PaintEventArgs e)
        {
            using (Pen p = new Pen(Color.FromArgb(255, 226, 232, 240), 1.0f))
            {
                e.Graphics.DrawLine(p, 0, 0, _footer.Width, 0);
            }
        }

        private void Sidebar_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _sidebar.Width;
            int h = _sidebar.Height;

            // Rich modern slate-to-blue Fluent vertical gradient
            using (LinearGradientBrush grad = new LinearGradientBrush(
                new Rectangle(0, 0, w, h),
                Color.FromArgb(255, 15, 23, 42),
                Color.FromArgb(255, 29, 78, 216),
                75.0f))
            {
                ColorBlend cb = new ColorBlend();
                cb.Colors = new Color[]
                {
                    Color.FromArgb(255, 15, 23, 42),
                    Color.FromArgb(255, 23, 37, 84),
                    Color.FromArgb(255, 30, 64, 175)
                };
                cb.Positions = new float[] { 0.0f, 0.52f, 1.0f };
                grad.InterpolationColors = cb;
                g.FillRectangle(grad, 0, 0, w, h);
            }

            // Subtle ambient glow accents
            using (SolidBrush glow1 = new SolidBrush(Color.FromArgb(22, 56, 189, 248)))
            using (SolidBrush glow2 = new SolidBrush(Color.FromArgb(16, 165, 180, 252)))
            {
                g.FillEllipse(glow1, -S(50), -S(40), S(200), S(200));
                g.FillEllipse(glow2, S(75), h - S(150), S(210), S(210));
            }

            // Logo + Title + Version pill
            int padX = S(24);
            RectangleF logoRect = new RectangleF(padX, S(24), S(52), S(52));
            if (_sidebarLogo != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(_sidebarLogo, logoRect);
            }
            else
            {
                DrawUtil.DrawAppLogo(g, logoRect);
            }

            using (Font brandFont = new Font("Segoe UI", 12.5f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, AppInfo.AppName, brandFont,
                    new Rectangle(padX, S(84), w - padX * 2, S(26)),
                    Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            // Version pill
            RectangleF verRect = new RectangleF(padX, S(114), S(62), S(20));
            using (GraphicsPath vp = DrawUtil.RoundedRect(verRect, S(10)))
            using (SolidBrush vb = new SolidBrush(Color.FromArgb(40, 255, 255, 255)))
            {
                g.FillPath(vb, vp);
            }
            using (Font verFont = new Font("Segoe UI", 8.0f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, "v" + AppInfo.Version, verFont,
                    Rectangle.Round(verRect), Color.FromArgb(235, 224, 242, 254),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }

            // Stepper
            string[] steps;
            int activeIdx;
            if (_maintenanceFlow)
            {
                steps = _lang == UiLang.Zh
                    ? new string[] { "管理与选择", "执行操作", "完成" }
                    : new string[] { "Manage", "Applying", "Finish" };
                if (_page == WizardPage.Maintenance || _page == WizardPage.UninstallConfirm || _page == WizardPage.Options)
                    activeIdx = 0;
                else if (_page == WizardPage.Progress)
                    activeIdx = 1;
                else
                    activeIdx = 2;
            }
            else
            {
                steps = _lang == UiLang.Zh
                    ? new string[] { "欢迎", "安装选项", "正在安装", "完成" }
                    : new string[] { "Welcome", "Options", "Installing", "Finish" };
                if (_page == WizardPage.Welcome) activeIdx = 0;
                else if (_page == WizardPage.Options) activeIdx = 1;
                else if (_page == WizardPage.Progress) activeIdx = 2;
                else activeIdx = 3;
            }

            int startY = S(168);
            int stepGap = S(42);
            int circleD = S(22);
            int cx = padX + circleD / 2;

            // Vertical connecting track
            if (steps.Length > 1)
            {
                using (Pen rail = new Pen(Color.FromArgb(55, 255, 255, 255), Math.Max(1.5f, 1.5f * _dpiScale)))
                {
                    g.DrawLine(rail, cx, startY + circleD / 2, cx, startY + (steps.Length - 1) * stepGap + circleD / 2);
                }
            }

            for (int i = 0; i < steps.Length; i++)
            {
                int sy = startY + i * stepGap;
                RectangleF dot = new RectangleF(padX, sy, circleD, circleD);
                bool completed = i < activeIdx || (_page == WizardPage.Finish && i == activeIdx && _lastOpSucceeded);
                bool active = i == activeIdx && !completed;

                if (completed)
                {
                    using (SolidBrush gb = new SolidBrush(Color.FromArgb(255, 34, 197, 94)))
                    {
                        g.FillEllipse(gb, dot);
                    }
                    using (Pen cp = new Pen(Color.White, Math.Max(1.8f, 1.8f * _dpiScale)))
                    {
                        cp.StartCap = LineCap.Round;
                        cp.EndCap = LineCap.Round;
                        cp.LineJoin = LineJoin.Round;
                        float x0 = dot.X + circleD * 0.27f;
                        float y0 = dot.Y + circleD * 0.52f;
                        float x1 = dot.X + circleD * 0.44f;
                        float y1 = dot.Y + circleD * 0.69f;
                        float x2 = dot.X + circleD * 0.74f;
                        float y2 = dot.Y + circleD * 0.34f;
                        g.DrawLines(cp, new PointF[] { new PointF(x0, y0), new PointF(x1, y1), new PointF(x2, y2) });
                    }
                }
                else if (active)
                {
                    RectangleF halo = RectangleF.Inflate(dot, S(3), S(3));
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(65, 56, 189, 248)))
                    {
                        g.FillEllipse(hb, halo);
                    }
                    using (SolidBrush ab = new SolidBrush(Color.FromArgb(255, 56, 189, 248)))
                    {
                        g.FillEllipse(ab, dot);
                    }
                    float inner = circleD * 0.36f;
                    using (SolidBrush wb = new SolidBrush(Color.White))
                    {
                        g.FillEllipse(wb, dot.X + (circleD - inner) / 2.0f, dot.Y + (circleD - inner) / 2.0f, inner, inner);
                    }
                }
                else
                {
                    using (SolidBrush ub = new SolidBrush(Color.FromArgb(255, 23, 37, 84)))
                    using (Pen up = new Pen(Color.FromArgb(100, 203, 213, 225), Math.Max(1.3f, 1.3f * _dpiScale)))
                    {
                        g.FillEllipse(ub, dot);
                        g.DrawEllipse(up, dot);
                    }
                }

                Color textColor = (active || completed) ? Color.White : Color.FromArgb(170, 203, 213, 225);
                Font f = active ? _fontBodyBold : _fontBody;
                TextRenderer.DrawText(g, steps[i], f,
                    new Rectangle(padX + circleD + S(12), sy - S(1), w - padX - circleD - S(20), circleD + S(2)),
                    textColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }

            // Language switcher pill at bottom
            _langPillRect = new Rectangle(padX, h - S(64), S(126), S(28));
            using (GraphicsPath lp = DrawUtil.RoundedRect(_langPillRect, S(14)))
            using (SolidBrush lb = new SolidBrush(Color.FromArgb(_langPillHover ? 62 : 34, 255, 255, 255)))
            using (Pen lpen = new Pen(Color.FromArgb(75, 255, 255, 255), 1.0f))
            {
                g.FillPath(lb, lp);
                g.DrawPath(lpen, lp);
            }
            string langText = _lang == UiLang.Zh ? "中文  /  English" : "English  /  中文";
            TextRenderer.DrawText(g, langText, _fontSmall, _langPillRect, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            TextRenderer.DrawText(g, "Windows 11 · MIT Open Source", _fontSmall,
                new Rectangle(padX, h - S(28), w - padX * 2, S(18)),
                Color.FromArgb(145, 203, 213, 225),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private void Sidebar_MouseMove(object sender, MouseEventArgs e)
        {
            bool over = !_isBusy && _langPillRect.Contains(e.Location);
            if (over != _langPillHover)
            {
                _langPillHover = over;
                _sidebar.Cursor = over ? Cursors.Hand : Cursors.Default;
                _sidebar.Invalidate();
            }
        }

        private void Sidebar_MouseLeave(object sender, EventArgs e)
        {
            if (_langPillHover)
            {
                _langPillHover = false;
                _sidebar.Cursor = Cursors.Default;
                _sidebar.Invalidate();
            }
        }

        private void Sidebar_MouseClick(object sender, MouseEventArgs e)
        {
            if (!_isBusy && _langPillRect.Contains(e.Location))
            {
                _lang = _lang == UiLang.Zh ? UiLang.En : UiLang.Zh;
                CreateFonts();
                ApplyFontsToControls();
                ApplyLocalization();
                _sidebar.Invalidate();
                _welcomeFeaturesBox.Invalidate();
            }
        }

        private void BuildAllPages()
        {
            BuildWelcomePage();
            BuildOptionsPage();
            BuildMaintenancePage();
            BuildUninstallConfirmPage();
            BuildProgressPage();
            BuildFinishPage();
            ApplyFontsToControls();
        }

        private Panel CreatePagePanel()
        {
            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.BackColor = Color.White;
            p.Visible = false;
            _contentHost.Controls.Add(p);
            return p;
        }

        private void BuildWelcomePage()
        {
            _pageWelcome = CreatePagePanel();
            int pad = S(28);
            int innerW = _contentHost.Width - pad * 2;

            _lblWelcomeTitle = new Label();
            _lblWelcomeTitle.Bounds = new Rectangle(pad, S(24), innerW, S(34));
            _lblWelcomeTitle.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _pageWelcome.Controls.Add(_lblWelcomeTitle);

            _lblWelcomeSub = new Label();
            _lblWelcomeSub.Bounds = new Rectangle(pad, S(60), innerW, S(42));
            _lblWelcomeSub.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _pageWelcome.Controls.Add(_lblWelcomeSub);

            _welcomeFeaturesBox = new DoubleBufferedPanel();
            _welcomeFeaturesBox.Bounds = new Rectangle(pad, S(108), innerW, S(252));
            _welcomeFeaturesBox.BackColor = Color.White;
            _welcomeFeaturesBox.Paint += WelcomeFeatures_Paint;
            _pageWelcome.Controls.Add(_welcomeFeaturesBox);

            _sysCheckCard = new RoundedCardPanel(_dpiScale);
            _sysCheckCard.Bounds = new Rectangle(pad, S(370), innerW, S(42));
            _sysCheckCard.CardFill = Color.FromArgb(255, 240, 253, 244);
            _sysCheckCard.CardBorder = Color.FromArgb(255, 187, 247, 208);
            _sysCheckCard.BackColor = _sysCheckCard.CardFill;
            _pageWelcome.Controls.Add(_sysCheckCard);

            _lblSysCheck = new Label();
            _lblSysCheck.Bounds = new Rectangle(S(14), S(1), innerW - S(28), S(40));
            _lblSysCheck.TextAlign = ContentAlignment.MiddleLeft;
            _lblSysCheck.BackColor = Color.Transparent;
            _lblSysCheck.ForeColor = Color.FromArgb(255, 21, 128, 61);
            _sysCheckCard.Controls.Add(_lblSysCheck);
        }

        private void WelcomeFeatures_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);

            string[] titles = _lang == UiLang.Zh
                ? new string[]
                {
                    "一键直连 Windows 原生语音输入",
                    "说完自动收起浮窗，操作设置不误关",
                    "极致轻量，无托盘图标零打扰"
                }
                : new string[]
                {
                    "Remap Copilot Key to Native Voice Typing",
                    "Auto-Close Floating Bar When Dictation Ends",
                    "Ultra-Light, Trayless & Zero Dependencies"
                };

            string[] descs = _lang == UiLang.Zh
                ? new string[]
                {
                    "拦截物理 Copilot 键（Win+Shift+F23），屏蔽开始菜单并干净触发 Win+H。",
                    "实时监测系统麦克风状态，停说后自动收起浮窗；操作设置或悬停时自动暂停。",
                    "纯原生后台消息循环，零第三方运行时，平时几乎 0% CPU 占用。"
                }
                : new string[]
                {
                    "Intercepts Win+Shift+F23, blocks Start Menu, and triggers Win+H cleanly.",
                    "Tracks Core Audio mic activity and closes Voice Typing automatically.",
                    "Native Windows background loop with no tray icon and ~0% idle CPU."
                };

            int cardH = S(76);
            int gap = S(10);
            int w = _welcomeFeaturesBox.Width;

            for (int i = 0; i < 3; i++)
            {
                int y = i * (cardH + gap);
                RectangleF cardRect = new RectangleF(0.5f, y + 0.5f, w - 1.5f, cardH - 1.0f);
                using (GraphicsPath cp = DrawUtil.RoundedRect(cardRect, S(8)))
                using (SolidBrush cb = new SolidBrush(Color.FromArgb(255, 248, 250, 252)))
                using (Pen cpen = new Pen(Color.FromArgb(255, 226, 232, 240), 1.0f))
                {
                    g.FillPath(cb, cp);
                    g.DrawPath(cpen, cp);
                }

                // Icon badge
                int badgeSize = S(36);
                RectangleF badgeRect = new RectangleF(S(14), y + (cardH - badgeSize) / 2.0f, badgeSize, badgeSize);
                Color badgeBg = i == 0 ? Color.FromArgb(255, 219, 234, 254)
                    : (i == 1 ? Color.FromArgb(255, 224, 231, 255) : Color.FromArgb(255, 209, 250, 229));
                Color iconFg = i == 0 ? Color.FromArgb(255, 37, 99, 235)
                    : (i == 1 ? Color.FromArgb(255, 79, 70, 229) : Color.FromArgb(255, 5, 150, 105));

                using (GraphicsPath bp = DrawUtil.RoundedRect(badgeRect, S(9)))
                using (SolidBrush bb = new SolidBrush(badgeBg))
                {
                    g.FillPath(bb, bp);
                }

                DrawFeatureGlyph(g, badgeRect, i, iconFg);

                int textX = S(62);
                int textW = w - textX - S(14);
                TextRenderer.DrawText(g, titles[i], _fontBodyBold,
                    new Rectangle(textX, y + S(9), textW, S(22)),
                    Color.FromArgb(255, 15, 23, 42),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(g, descs[i], _fontSmall,
                    new Rectangle(textX, y + S(32), textW, S(40)),
                    Color.FromArgb(255, 100, 116, 139),
                    TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        private void DrawFeatureGlyph(Graphics g, RectangleF r, int index, Color color)
        {
            float cx = r.X + r.Width / 2.0f;
            float cy = r.Y + r.Height / 2.0f;
            float u = r.Width * 0.28f;

            using (Pen pen = new Pen(color, Math.Max(1.8f, 1.8f * _dpiScale)))
            using (SolidBrush brush = new SolidBrush(color))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;

                if (index == 0)
                {
                    // Microphone glyph
                    using (GraphicsPath mic = DrawUtil.RoundedRect(
                        new RectangleF(cx - u * 0.36f, cy - u * 0.92f, u * 0.72f, u * 1.15f), u * 0.36f))
                    {
                        g.FillPath(brush, mic);
                    }
                    g.DrawArc(pen, cx - u * 0.72f, cy - u * 0.45f, u * 1.44f, u * 1.12f, 0, 180);
                    g.DrawLine(pen, cx, cy + u * 0.67f, cx, cy + u * 1.02f);
                    g.DrawLine(pen, cx - u * 0.42f, cy + u * 1.02f, cx + u * 0.42f, cy + u * 1.02f);
                }
                else if (index == 1)
                {
                    // Window with checkmark / auto-close glyph
                    using (GraphicsPath box = DrawUtil.RoundedRect(
                        new RectangleF(cx - u * 0.95f, cy - u * 0.72f, u * 1.9f, u * 1.44f), u * 0.25f))
                    {
                        g.DrawPath(pen, box);
                    }
                    g.DrawLine(pen, cx - u * 0.95f, cy - u * 0.25f, cx + u * 0.95f, cy - u * 0.25f);
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(cx - u * 0.35f, cy + u * 0.22f),
                        new PointF(cx - u * 0.08f, cy + u * 0.46f),
                        new PointF(cx + u * 0.42f, cy + u * 0.02f)
                    });
                }
                else
                {
                    // Lightning bolt (lightweight / fast)
                    PointF[] bolt = new PointF[]
                    {
                        new PointF(cx + u * 0.15f, cy - u * 0.95f),
                        new PointF(cx - u * 0.62f, cy + u * 0.08f),
                        new PointF(cx - u * 0.02f, cy + u * 0.08f),
                        new PointF(cx - u * 0.18f, cy + u * 0.95f),
                        new PointF(cx + u * 0.62f, cy - u * 0.10f),
                        new PointF(cx + u * 0.04f, cy - u * 0.10f)
                    };
                    g.FillPolygon(brush, bolt);
                }
            }
        }

        private void BuildOptionsPage()
        {
            _pageOptions = CreatePagePanel();
            int pad = S(28);
            int innerW = _contentHost.Width - pad * 2;

            _lblOptTitle = new Label();
            _lblOptTitle.Bounds = new Rectangle(pad, S(22), innerW, S(32));
            _lblOptTitle.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _pageOptions.Controls.Add(_lblOptTitle);

            _lblOptSub = new Label();
            _lblOptSub.Bounds = new Rectangle(pad, S(54), innerW, S(24));
            _lblOptSub.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _pageOptions.Controls.Add(_lblOptSub);

            _lblDirCaption = new Label();
            _lblDirCaption.Bounds = new Rectangle(pad, S(86), innerW, S(22));
            _lblDirCaption.ForeColor = Color.FromArgb(255, 30, 41, 59);
            _pageOptions.Controls.Add(_lblDirCaption);

            int browseW = S(84);
            _txtInstallDir = new TextBox();
            _txtInstallDir.Bounds = new Rectangle(pad, S(111), innerW - browseW - S(8), S(28));
            _txtInstallDir.Text = _opts.InstallDir;
            _pageOptions.Controls.Add(_txtInstallDir);

            _btnBrowse = new ModernButton(_dpiScale);
            _btnBrowse.Variant = ButtonVariant.Secondary;
            _btnBrowse.Bounds = new Rectangle(pad + innerW - browseW, S(109), browseW, S(30));
            _btnBrowse.Click += BtnBrowse_Click;
            _pageOptions.Controls.Add(_btnBrowse);

            _optCard = new RoundedCardPanel(_dpiScale);
            _optCard.Bounds = new Rectangle(pad, S(152), innerW, S(218));
            _pageOptions.Controls.Add(_optCard);

            int cx = S(16);
            int cw = innerW - S(32);

            _chkStartup = new CheckBox();
            _chkStartup.Bounds = new Rectangle(cx, S(14), cw, S(22));
            _chkStartup.Checked = _opts.CreateStartupTask;
            _chkStartup.BackColor = Color.Transparent;
            _chkStartup.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _chkStartup.CheckedChanged += OptionCheck_Changed;
            _optCard.Controls.Add(_chkStartup);

            _lblStartupHint = new Label();
            _lblStartupHint.Bounds = new Rectangle(cx + S(20), S(35), cw - S(20), S(18));
            _lblStartupHint.BackColor = Color.Transparent;
            _lblStartupHint.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _optCard.Controls.Add(_lblStartupHint);

            _chkElevated = new CheckBox();
            _chkElevated.Bounds = new Rectangle(cx, S(64), cw, S(22));
            _chkElevated.Checked = _opts.ElevatedTask;
            _chkElevated.BackColor = Color.Transparent;
            _chkElevated.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _chkElevated.CheckedChanged += OptionCheck_Changed;
            _optCard.Controls.Add(_chkElevated);

            _lblElevatedHint = new Label();
            _lblElevatedHint.Bounds = new Rectangle(cx + S(20), S(85), cw - S(20), S(18));
            _lblElevatedHint.BackColor = Color.Transparent;
            _lblElevatedHint.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _optCard.Controls.Add(_lblElevatedHint);

            _chkSpeech = new CheckBox();
            _chkSpeech.Bounds = new Rectangle(cx, S(114), cw, S(22));
            _chkSpeech.Checked = _opts.EnableSpeechPrivacy;
            _chkSpeech.BackColor = Color.Transparent;
            _chkSpeech.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _optCard.Controls.Add(_chkSpeech);

            _lblSpeechHint = new Label();
            _lblSpeechHint.Bounds = new Rectangle(cx + S(20), S(135), cw - S(20), S(18));
            _lblSpeechHint.BackColor = Color.Transparent;
            _lblSpeechHint.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _optCard.Controls.Add(_lblSpeechHint);

            _chkUninstallReg = new CheckBox();
            _chkUninstallReg.Bounds = new Rectangle(cx, S(164), cw, S(22));
            _chkUninstallReg.Checked = _opts.RegisterUninstall;
            _chkUninstallReg.BackColor = Color.Transparent;
            _chkUninstallReg.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _optCard.Controls.Add(_chkUninstallReg);

            _lblUninstallRegHint = new Label();
            _lblUninstallRegHint.Bounds = new Rectangle(cx + S(20), S(185), cw - S(20), S(18));
            _lblUninstallRegHint.BackColor = Color.Transparent;
            _lblUninstallRegHint.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _optCard.Controls.Add(_lblUninstallRegHint);

            _chkLaunch = new CheckBox();
            _chkLaunch.Bounds = new Rectangle(pad + S(4), S(382), innerW - S(8), S(24));
            _chkLaunch.Checked = _opts.LaunchAfterInstall;
            _chkLaunch.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _pageOptions.Controls.Add(_chkLaunch);
        }

        private void BuildMaintenancePage()
        {
            _pageMaint = CreatePagePanel();
            int pad = S(28);
            int innerW = _contentHost.Width - pad * 2;

            _lblMaintTitle = new Label();
            _lblMaintTitle.Bounds = new Rectangle(pad, S(22), innerW, S(32));
            _lblMaintTitle.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _pageMaint.Controls.Add(_lblMaintTitle);

            _lblMaintSub = new Label();
            _lblMaintSub.Bounds = new Rectangle(pad, S(54), innerW, S(24));
            _lblMaintSub.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _pageMaint.Controls.Add(_lblMaintSub);

            _maintStatusCard = new RoundedCardPanel(_dpiScale);
            _maintStatusCard.Bounds = new Rectangle(pad, S(88), innerW, S(106));
            _pageMaint.Controls.Add(_maintStatusCard);

            _lblMaintDirTitle = new Label();
            _lblMaintDirTitle.Bounds = new Rectangle(S(16), S(12), innerW - S(32), S(20));
            _lblMaintDirTitle.BackColor = Color.Transparent;
            _lblMaintDirTitle.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _maintStatusCard.Controls.Add(_lblMaintDirTitle);

            _lblMaintDirVal = new Label();
            _lblMaintDirVal.Bounds = new Rectangle(S(16), S(32), innerW - S(32), S(22));
            _lblMaintDirVal.BackColor = Color.Transparent;
            _lblMaintDirVal.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _lblMaintDirVal.AutoEllipsis = true;
            _maintStatusCard.Controls.Add(_lblMaintDirVal);

            _lblMaintRunVal = new Label();
            _lblMaintRunVal.Bounds = new Rectangle(S(16), S(64), (innerW - S(40)) / 2, S(26));
            _lblMaintRunVal.BackColor = Color.Transparent;
            _maintStatusCard.Controls.Add(_lblMaintRunVal);

            _lblMaintTaskVal = new Label();
            _lblMaintTaskVal.Bounds = new Rectangle(S(16) + (innerW - S(40)) / 2 + S(8), S(64), (innerW - S(40)) / 2, S(26));
            _lblMaintTaskVal.BackColor = Color.Transparent;
            _maintStatusCard.Controls.Add(_lblMaintTaskVal);

            // Action Card 1: Repair / Upgrade
            _cardRepair = new RoundedCardPanel(_dpiScale);
            _cardRepair.Bounds = new Rectangle(pad, S(212), innerW, S(84));
            _cardRepair.Cursor = Cursors.Hand;
            _cardRepair.Click += SelectRepairCard;
            _pageMaint.Controls.Add(_cardRepair);

            _lblRepairTitle = new Label();
            _lblRepairTitle.Bounds = new Rectangle(S(18), S(14), innerW - S(36), S(24));
            _lblRepairTitle.BackColor = Color.Transparent;
            _lblRepairTitle.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _lblRepairTitle.Cursor = Cursors.Hand;
            _lblRepairTitle.Click += SelectRepairCard;
            _cardRepair.Controls.Add(_lblRepairTitle);

            _lblRepairDesc = new Label();
            _lblRepairDesc.Bounds = new Rectangle(S(18), S(40), innerW - S(36), S(34));
            _lblRepairDesc.BackColor = Color.Transparent;
            _lblRepairDesc.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _lblRepairDesc.Cursor = Cursors.Hand;
            _lblRepairDesc.Click += SelectRepairCard;
            _cardRepair.Controls.Add(_lblRepairDesc);

            // Action Card 2: Uninstall
            _cardUninstall = new RoundedCardPanel(_dpiScale);
            _cardUninstall.Bounds = new Rectangle(pad, S(310), innerW, S(84));
            _cardUninstall.Cursor = Cursors.Hand;
            _cardUninstall.Click += SelectUninstallCard;
            _pageMaint.Controls.Add(_cardUninstall);

            _lblUninstTitle = new Label();
            _lblUninstTitle.Bounds = new Rectangle(S(18), S(14), innerW - S(36), S(24));
            _lblUninstTitle.BackColor = Color.Transparent;
            _lblUninstTitle.ForeColor = Color.FromArgb(255, 185, 28, 28);
            _lblUninstTitle.Cursor = Cursors.Hand;
            _lblUninstTitle.Click += SelectUninstallCard;
            _cardUninstall.Controls.Add(_lblUninstTitle);

            _lblUninstDesc = new Label();
            _lblUninstDesc.Bounds = new Rectangle(S(18), S(40), innerW - S(36), S(34));
            _lblUninstDesc.BackColor = Color.Transparent;
            _lblUninstDesc.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _lblUninstDesc.Cursor = Cursors.Hand;
            _lblUninstDesc.Click += SelectUninstallCard;
            _cardUninstall.Controls.Add(_lblUninstDesc);

            UpdateMaintenanceCardStyles();
        }

        private void SelectRepairCard(object sender, EventArgs e)
        {
            _maintChooseUninstall = false;
            UpdateMaintenanceCardStyles();
            UpdateFooterButtons();
        }

        private void SelectUninstallCard(object sender, EventArgs e)
        {
            _maintChooseUninstall = true;
            UpdateMaintenanceCardStyles();
            UpdateFooterButtons();
        }

        private void UpdateMaintenanceCardStyles()
        {
            if (!_maintChooseUninstall)
            {
                _cardRepair.CardFill = Color.FromArgb(255, 239, 246, 255);
                _cardRepair.CardBorder = Color.FromArgb(255, 37, 99, 235);
                _cardRepair.BorderWidth = 1.6f;
                _cardRepair.BackColor = _cardRepair.CardFill;

                _cardUninstall.CardFill = Color.FromArgb(255, 248, 250, 252);
                _cardUninstall.CardBorder = Color.FromArgb(255, 226, 232, 240);
                _cardUninstall.BorderWidth = 1.0f;
                _cardUninstall.BackColor = _cardUninstall.CardFill;
            }
            else
            {
                _cardRepair.CardFill = Color.FromArgb(255, 248, 250, 252);
                _cardRepair.CardBorder = Color.FromArgb(255, 226, 232, 240);
                _cardRepair.BorderWidth = 1.0f;
                _cardRepair.BackColor = _cardRepair.CardFill;

                _cardUninstall.CardFill = Color.FromArgb(255, 254, 242, 242);
                _cardUninstall.CardBorder = Color.FromArgb(255, 220, 38, 38);
                _cardUninstall.BorderWidth = 1.6f;
                _cardUninstall.BackColor = _cardUninstall.CardFill;
            }
            _cardRepair.Invalidate();
            _cardUninstall.Invalidate();
        }

        private void BuildUninstallConfirmPage()
        {
            _pageUninstConfirm = CreatePagePanel();
            int pad = S(28);
            int innerW = _contentHost.Width - pad * 2;

            _lblUcTitle = new Label();
            _lblUcTitle.Bounds = new Rectangle(pad, S(26), innerW, S(34));
            _lblUcTitle.ForeColor = Color.FromArgb(255, 185, 28, 28);
            _pageUninstConfirm.Controls.Add(_lblUcTitle);

            _lblUcSub = new Label();
            _lblUcSub.Bounds = new Rectangle(pad, S(64), innerW, S(42));
            _lblUcSub.ForeColor = Color.FromArgb(255, 71, 85, 105);
            _pageUninstConfirm.Controls.Add(_lblUcSub);

            _ucCard = new RoundedCardPanel(_dpiScale);
            _ucCard.Bounds = new Rectangle(pad, S(118), innerW, S(210));
            _ucCard.CardFill = Color.FromArgb(255, 254, 242, 242);
            _ucCard.CardBorder = Color.FromArgb(255, 254, 202, 202);
            _ucCard.BackColor = _ucCard.CardFill;
            _pageUninstConfirm.Controls.Add(_ucCard);

            _lblUcDetails = new Label();
            _lblUcDetails.Bounds = new Rectangle(S(18), S(16), innerW - S(36), S(180));
            _lblUcDetails.BackColor = Color.Transparent;
            _lblUcDetails.ForeColor = Color.FromArgb(255, 127, 29, 29);
            _ucCard.Controls.Add(_lblUcDetails);
        }

        private void BuildProgressPage()
        {
            _pageProgress = CreatePagePanel();
            int pad = S(28);
            int innerW = _contentHost.Width - pad * 2;

            _lblProgTitle = new Label();
            _lblProgTitle.Bounds = new Rectangle(pad, S(24), innerW, S(34));
            _lblProgTitle.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _pageProgress.Controls.Add(_lblProgTitle);

            _lblProgStatus = new Label();
            _lblProgStatus.Bounds = new Rectangle(pad, S(62), innerW, S(24));
            _lblProgStatus.ForeColor = Color.FromArgb(255, 71, 85, 105);
            _pageProgress.Controls.Add(_lblProgStatus);

            _progressBar = new ModernProgressBar();
            _progressBar.Bounds = new Rectangle(pad, S(94), innerW, S(12));
            _pageProgress.Controls.Add(_progressBar);

            RoundedCardPanel logFrame = new RoundedCardPanel(_dpiScale);
            logFrame.Bounds = new Rectangle(pad, S(122), innerW, S(284));
            _pageProgress.Controls.Add(logFrame);

            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.TabStop = false;
            _txtLog.HideSelection = true;
            _txtLog.BorderStyle = BorderStyle.None;
            _txtLog.BackColor = Color.FromArgb(255, 248, 250, 252);
            _txtLog.ForeColor = Color.FromArgb(255, 30, 41, 59);
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.Bounds = new Rectangle(S(12), S(12), innerW - S(24), S(260));
            logFrame.Controls.Add(_txtLog);
        }

        private void BuildFinishPage()
        {
            _pageFinish = CreatePagePanel();
            int pad = S(28);
            int innerW = _contentHost.Width - pad * 2;

            _finishBadge = new DoubleBufferedPanel();
            _finishBadge.Bounds = new Rectangle(pad, S(24), S(48), S(48));
            _finishBadge.BackColor = Color.White;
            _finishBadge.Paint += FinishBadge_Paint;
            _pageFinish.Controls.Add(_finishBadge);

            _lblFinishTitle = new Label();
            _lblFinishTitle.Bounds = new Rectangle(pad + S(60), S(24), innerW - S(60), S(30));
            _lblFinishTitle.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _pageFinish.Controls.Add(_lblFinishTitle);

            _lblFinishSub = new Label();
            _lblFinishSub.Bounds = new Rectangle(pad + S(60), S(54), innerW - S(60), S(44));
            _lblFinishSub.ForeColor = Color.FromArgb(255, 71, 85, 105);
            _pageFinish.Controls.Add(_lblFinishSub);

            _finishTestCard = new RoundedCardPanel(_dpiScale);
            _finishTestCard.Bounds = new Rectangle(pad, S(114), innerW, S(226));
            _finishTestCard.CardFill = Color.FromArgb(255, 248, 250, 252);
            _finishTestCard.CardBorder = Color.FromArgb(255, 203, 213, 225);
            _pageFinish.Controls.Add(_finishTestCard);

            _lblTestHint = new Label();
            _lblTestHint.Bounds = new Rectangle(S(16), S(14), innerW - S(32), S(40));
            _lblTestHint.BackColor = Color.Transparent;
            _lblTestHint.ForeColor = Color.FromArgb(255, 30, 41, 59);
            _finishTestCard.Controls.Add(_lblTestHint);

            _txtLiveTest = new TextBox();
            _txtLiveTest.Multiline = true;
            _txtLiveTest.AcceptsReturn = true;
            _txtLiveTest.ScrollBars = ScrollBars.Vertical;
            _txtLiveTest.BorderStyle = BorderStyle.FixedSingle;
            _txtLiveTest.BackColor = Color.White;
            _txtLiveTest.ForeColor = Color.FromArgb(255, 15, 23, 42);
            _txtLiveTest.Bounds = new Rectangle(S(16), S(60), innerW - S(32), S(148));
            _finishTestCard.Controls.Add(_txtLiveTest);

            _lblFinishTip = new Label();
            _lblFinishTip.Bounds = new Rectangle(pad, S(356), innerW, S(48));
            _lblFinishTip.ForeColor = Color.FromArgb(255, 100, 116, 139);
            _pageFinish.Controls.Add(_lblFinishTip);
        }

        private void FinishBadge_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);

            RectangleF r = new RectangleF(1, 1, _finishBadge.Width - 3, _finishBadge.Height - 3);
            Color bg = _lastOpSucceeded ? Color.FromArgb(255, 220, 252, 231) : Color.FromArgb(255, 254, 226, 226);
            Color fg = _lastOpSucceeded ? Color.FromArgb(255, 22, 163, 74) : Color.FromArgb(255, 220, 38, 38);

            using (SolidBrush sb = new SolidBrush(bg))
            {
                g.FillEllipse(sb, r);
            }
            using (Pen p = new Pen(fg, Math.Max(2.8f, 2.8f * _dpiScale)))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                p.LineJoin = LineJoin.Round;

                float w = _finishBadge.Width;
                if (_lastOpSucceeded)
                {
                    g.DrawLines(p, new PointF[]
                    {
                        new PointF(w * 0.28f, w * 0.52f),
                        new PointF(w * 0.44f, w * 0.68f),
                        new PointF(w * 0.74f, w * 0.34f)
                    });
                }
                else
                {
                    g.DrawLine(p, w * 0.32f, w * 0.32f, w * 0.68f, w * 0.68f);
                    g.DrawLine(p, w * 0.68f, w * 0.32f, w * 0.32f, w * 0.68f);
                }
            }
        }

        private void ApplyFontsToControls()
        {
            _btnCancel.Font = _fontBody;
            _btnBack.Font = _fontBody;
            _btnPrimary.Font = _fontBodyBold;

            _lblWelcomeTitle.Font = _fontTitle;
            _lblWelcomeSub.Font = _fontSubtitle;
            _lblSysCheck.Font = _fontSmall;

            _lblOptTitle.Font = _fontTitle;
            _lblOptSub.Font = _fontSubtitle;
            _lblDirCaption.Font = _fontSection;
            _txtInstallDir.Font = _fontBody;
            _btnBrowse.Font = _fontBody;
            _chkStartup.Font = _fontBodyBold;
            _lblStartupHint.Font = _fontSmall;
            _chkElevated.Font = _fontBodyBold;
            _lblElevatedHint.Font = _fontSmall;
            _chkSpeech.Font = _fontBodyBold;
            _lblSpeechHint.Font = _fontSmall;
            _chkUninstallReg.Font = _fontBodyBold;
            _lblUninstallRegHint.Font = _fontSmall;
            _chkLaunch.Font = _fontBodyBold;

            _lblMaintTitle.Font = _fontTitle;
            _lblMaintSub.Font = _fontSubtitle;
            _lblMaintDirTitle.Font = _fontSmall;
            _lblMaintDirVal.Font = _fontBodyBold;
            _lblMaintRunVal.Font = _fontBodyBold;
            _lblMaintTaskVal.Font = _fontBodyBold;
            _lblRepairTitle.Font = _fontSection;
            _lblRepairDesc.Font = _fontSmall;
            _lblUninstTitle.Font = _fontSection;
            _lblUninstDesc.Font = _fontSmall;

            _lblUcTitle.Font = _fontTitle;
            _lblUcSub.Font = _fontSubtitle;
            _lblUcDetails.Font = _fontBody;

            _lblProgTitle.Font = _fontTitle;
            _lblProgStatus.Font = _fontBody;
            _txtLog.Font = _lang == UiLang.Zh ? _fontSmall : _fontMono;

            _lblFinishTitle.Font = _fontTitle;
            _lblFinishSub.Font = _fontSubtitle;
            _lblTestHint.Font = _fontBodyBold;
            _txtLiveTest.Font = _fontBody;
            _lblFinishTip.Font = _fontSmall;
        }

        private void ApplyLocalization()
        {
            bool zh = _lang == UiLang.Zh;
            Text = zh ? "CopilotVoiceKey 安装向导" : "CopilotVoiceKey Setup";

            // Welcome
            _lblWelcomeTitle.Text = zh ? "欢迎安装 CopilotVoiceKey" : "Welcome to CopilotVoiceKey";
            _lblWelcomeSub.Text = zh
                ? "将键盘上闲置的物理 Copilot 键映射为 Windows 11 原生语音输入（Win + H），并在说完后自动关闭语音悬浮框。"
                : "Remap the physical Copilot key to native Windows 11 Voice Typing (Win + H) with smart auto-close.";

            int build = InstallEngine.GetWindowsBuildNumber();
            bool win11 = build >= 22000;
            bool is64 = Environment.Is64BitOperatingSystem;
            if (win11 && is64)
            {
                _sysCheckCard.CardFill = Color.FromArgb(255, 240, 253, 244);
                _sysCheckCard.CardBorder = Color.FromArgb(255, 187, 247, 208);
                _lblSysCheck.ForeColor = Color.FromArgb(255, 21, 128, 61);
                _lblSysCheck.Text = zh
                    ? string.Format("✓ 环境检测通过：Windows 11 (Build {0}) · 64 位系统", build)
                    : string.Format("✓ System check passed: Windows 11 (Build {0}) · 64-bit", build);
            }
            else
            {
                _sysCheckCard.CardFill = Color.FromArgb(255, 255, 251, 235);
                _sysCheckCard.CardBorder = Color.FromArgb(255, 253, 230, 138);
                _lblSysCheck.ForeColor = Color.FromArgb(255, 180, 83, 9);
                _lblSysCheck.Text = zh
                    ? string.Format("! 检测到 Windows Build {0}：建议使用 64 位 Windows 11 获得完整体验", build)
                    : string.Format("! Detected Windows Build {0}: 64-bit Windows 11 is recommended", build);
            }
            _sysCheckCard.BackColor = _sysCheckCard.CardFill;
            _sysCheckCard.Invalidate();

            // Options
            _lblOptTitle.Text = zh ? "配置安装选项" : "Installation Options";
            _lblOptSub.Text = zh ? "选择安装位置与系统集成选项（均使用 Windows 原生机制）。" : "Choose install location and native Windows integration options.";
            _lblDirCaption.Text = zh ? "安装位置" : "Install Location";
            _btnBrowse.Text = zh ? "浏览..." : "Browse...";

            _chkStartup.Text = zh ? "开机静默自启动（推荐）" : "Start silently at Windows logon (Recommended)";
            _lblStartupHint.Text = zh ? "通过 Windows 计划任务自启，无托盘图标、不限电池、无 72 小时超时" : "Uses Windows Task Scheduler with no tray icon and no battery limit";

            _chkElevated.Text = zh ? "支持在管理员权限窗口中使用快捷键" : "Enable hotkey inside elevated (Admin) windows";
            _lblElevatedHint.Text = zh ? "以最高权限注册自启任务（安装时将请求一次 UAC 授权）" : "Registers an elevated logon task (requires a one-time UAC prompt)";

            _chkSpeech.Text = zh ? "自动开启 Windows 在线语音识别开关" : "Enable Windows Online Speech Recognition";
            _lblSpeechHint.Text = zh ? "自动配置 Win + H 语音输入所需的系统隐私开关" : "Automatically enables the privacy toggle required by Win + H";

            _chkUninstallReg.Text = zh ? "注册到 Windows「已安装的应用」" : "Register in Windows Installed Apps";
            _lblUninstallRegHint.Text = zh ? "安装后可直接在系统设置或控制面板中一键卸载" : "Allows clean one-click uninstall from Windows Settings";

            _chkLaunch.Text = zh ? "安装完成后立即在后台启动 CopilotVoiceKey" : "Launch CopilotVoiceKey immediately after install";

            // Maintenance
            _lblMaintTitle.Text = zh ? "管理 CopilotVoiceKey" : "Manage CopilotVoiceKey";
            _lblMaintSub.Text = zh ? "检测到你的电脑已安装 CopilotVoiceKey，请选择要执行的操作：" : "CopilotVoiceKey is already installed on this PC. Choose an action:";
            _lblMaintDirTitle.Text = zh ? "当前安装位置" : "Current Installation Folder";
            _lblMaintDirVal.Text = _state.InstallDir;

            if (_state.IsRunning)
            {
                _lblMaintRunVal.ForeColor = Color.FromArgb(255, 22, 163, 74);
                _lblMaintRunVal.Text = zh ? "● 后台状态：运行中" : "● Service: Running";
            }
            else
            {
                _lblMaintRunVal.ForeColor = Color.FromArgb(255, 100, 116, 139);
                _lblMaintRunVal.Text = zh ? "○ 后台状态：未运行" : "○ Service: Stopped";
            }

            if (_state.HasTask)
            {
                _lblMaintTaskVal.ForeColor = Color.FromArgb(255, 37, 99, 235);
                _lblMaintTaskVal.Text = zh
                    ? (_state.TaskIsElevated ? "● 开机自启：已启用（管理员）" : "● 开机自启：已启用（标准）")
                    : (_state.TaskIsElevated ? "● Auto-start: On (Admin)" : "● Auto-start: On (Standard)");
            }
            else
            {
                _lblMaintTaskVal.ForeColor = Color.FromArgb(255, 100, 116, 139);
                _lblMaintTaskVal.Text = zh ? "○ 开机自启：未启用" : "○ Auto-start: Disabled";
            }

            _lblRepairTitle.Text = zh ? "修复 / 升级重新安装" : "Repair or Reinstall";
            _lblRepairDesc.Text = zh
                ? "更新为最新版、重新校验系统自检与自启任务，并注册到「已安装的应用」。"
                : "Update to the latest binary, re-verify self-check & startup task, and refresh Installed Apps.";

            _lblUninstTitle.Text = zh ? "彻底卸载 CopilotVoiceKey" : "Completely Uninstall CopilotVoiceKey";
            _lblUninstDesc.Text = zh
                ? "停止后台进程、移除开机计划任务、清理系统注册表与安装文件，不留残留。"
                : "Stop background process, remove logon task, clean registry entry and installed files.";

            // Uninstall confirm
            _lblUcTitle.Text = zh ? "确认卸载 CopilotVoiceKey？" : "Uninstall CopilotVoiceKey?";
            _lblUcSub.Text = zh
                ? "卸载后将立即释放物理 Copilot 键拦截并移除所有相关配置。"
                : "Uninstalling will stop the background hotkey handler and remove all installed components.";
            _lblUcDetails.Text = zh
                ? string.Format(
                    "将要清理的内容：\r\n\r\n" +
                    "• 停止后台运行的 CopilotVoiceKey.exe 进程\r\n" +
                    "• 移除开机自启计划任务「{0}」\r\n" +
                    "• 清理 Windows「已安装的应用」卸载注册表项\r\n" +
                    "• 删除安装目录中的程序文件：\r\n  {1}",
                    AppInfo.TaskName,
                    _state.InstallDir)
                : string.Format(
                    "The following items will be removed:\r\n\r\n" +
                    "• Running CopilotVoiceKey.exe background process\r\n" +
                    "• Logon Scheduled Task '{0}'\r\n" +
                    "• Windows Installed Apps registry entry\r\n" +
                    "• Installed files in:\r\n  {1}",
                    AppInfo.TaskName,
                    _state.InstallDir);

            // Finish texts (only when actually on Finish page)
            if (_page == WizardPage.Finish)
            {
                RefreshFinishTexts();
            }
            UpdateOptionDependencies();
            UpdateFooterButtons();
        }

        private void RefreshFinishTexts()
        {
            bool zh = _lang == UiLang.Zh;
            if (!_lastOpSucceeded)
            {
                _lblFinishTitle.Text = zh ? "操作未能完成" : "Operation Failed";
                _lblFinishSub.Text = zh
                    ? "执行过程中遇到错误，详情如下："
                    : "An error occurred while applying changes:";
                _finishTestCard.Visible = true;
                _lblTestHint.Text = zh ? "错误详情：" : "Error details:";
                _txtLiveTest.ReadOnly = true;
                _txtLiveTest.Text = string.IsNullOrEmpty(_lastErrorMessage)
                    ? (zh ? "未知错误，请以管理员身份重试。" : "Unknown error. Please retry as Administrator.")
                    : _lastErrorMessage;
                _lblFinishTip.Text = zh ? "提示：你可以点击「返回」调整选项后重试。" : "Tip: Click Back to adjust options and retry.";
                _finishBadge.Invalidate();
                return;
            }

            if (_txtLiveTest.ReadOnly)
            {
                _txtLiveTest.ReadOnly = false;
                _txtLiveTest.Clear();
            }

            if (_lastOpWasUninstall)
            {
                _lblFinishTitle.Text = zh ? "已彻底卸载 CopilotVoiceKey" : "CopilotVoiceKey Uninstalled";
                _lblFinishSub.Text = zh
                    ? "后台进程、开机自启任务及安装文件均已清理完毕，无残留项。"
                    : "The background process, startup task, registry entry, and files have been cleanly removed.";
                _finishTestCard.Visible = false;
                _lblFinishTip.Text = zh ? "感谢使用 CopilotVoiceKey！随时可重新运行安装包再次安装。" : "Thank you for using CopilotVoiceKey!";
            }
            else
            {
                _lblFinishTitle.Text = zh ? "安装完成！" : "Installation Complete!";
                _lblFinishSub.Text = zh
                    ? "CopilotVoiceKey 已就绪并在后台静默运行（不会在任务栏托盘留下图标）。"
                    : "CopilotVoiceKey is installed and running silently in the background (no tray icon).";
                _finishTestCard.Visible = true;
                _lblTestHint.Text = zh
                    ? "立即测试：点击下方输入框，按下键盘上的 Copilot 键说一句话，停说后观察语音框自动关闭："
                    : "Try it right now: click inside the box below, press your Copilot key, speak, and watch it auto-close:";
                _lblFinishTip.Text = zh
                    ? "小贴士：首次弹出语音框时，可点击框上的「齿轮图标」开启「自动标点符号」。"
                    : "Tip: Click the gear icon on the Voice Typing bar to enable Automatic Punctuation.";
            }
            _finishBadge.Invalidate();
        }

        private void OptionCheck_Changed(object sender, EventArgs e)
        {
            UpdateOptionDependencies();
            UpdateFooterButtons();
        }

        private void UpdateOptionDependencies()
        {
            _chkElevated.Enabled = _chkStartup.Checked;
            if (!_chkStartup.Checked)
            {
                _lblElevatedHint.ForeColor = Color.FromArgb(255, 148, 163, 184);
            }
            else
            {
                _lblElevatedHint.ForeColor = Color.FromArgb(255, 100, 116, 139);
            }
        }

        private bool NeedsElevationForInstall()
        {
            if (InstallEngine.IsAdministrator()) return false;
            if (_chkStartup.Checked && _chkElevated.Checked) return true;
            if (_state.HasTask && _state.TaskIsElevated) return true;
            if (_state.IsRunning && !InstallEngine.CanStopRunningProcessesWithoutElevation()) return true;
            return false;
        }

        private bool NeedsElevationForUninstall()
        {
            if (InstallEngine.IsAdministrator()) return false;
            if (_state.HasTask && _state.TaskIsElevated) return true;
            if (_state.IsRunning && !InstallEngine.CanStopRunningProcessesWithoutElevation()) return true;
            return false;
        }

        private void NavigateTo(WizardPage target)
        {
            _page = target;
            _pageWelcome.Visible = target == WizardPage.Welcome;
            _pageOptions.Visible = target == WizardPage.Options;
            _pageMaint.Visible = target == WizardPage.Maintenance;
            _pageUninstConfirm.Visible = target == WizardPage.UninstallConfirm;
            _pageProgress.Visible = target == WizardPage.Progress;
            _pageFinish.Visible = target == WizardPage.Finish;

            UpdateFooterButtons();
            _sidebar.Invalidate();
        }

        private void UpdateFooterButtons()
        {
            bool zh = _lang == UiLang.Zh;
            _btnPrimary.ShowShield = false;
            _btnPrimary.Variant = ButtonVariant.Primary;

            switch (_page)
            {
                case WizardPage.Welcome:
                    _btnCancel.Visible = true;
                    _btnCancel.Enabled = true;
                    _btnCancel.Text = zh ? "取消" : "Cancel";
                    _btnBack.Visible = false;
                    _btnPrimary.Visible = true;
                    _btnPrimary.Enabled = true;
                    _btnPrimary.Text = zh ? "下一步 →" : "Next →";
                    break;

                case WizardPage.Options:
                    _btnCancel.Visible = true;
                    _btnCancel.Enabled = true;
                    _btnCancel.Text = zh ? "取消" : "Cancel";
                    _btnBack.Visible = true;
                    _btnBack.Enabled = true;
                    _btnBack.Text = zh ? "← 上一步" : "← Back";
                    _btnPrimary.Visible = true;
                    _btnPrimary.Enabled = true;
                    _btnPrimary.Text = zh ? "立即安装" : "Install Now";
                    _btnPrimary.ShowShield = NeedsElevationForInstall();
                    break;

                case WizardPage.Maintenance:
                    _btnCancel.Visible = true;
                    _btnCancel.Enabled = true;
                    _btnCancel.Text = zh ? "关闭" : "Close";
                    _btnBack.Visible = false;
                    _btnPrimary.Visible = true;
                    _btnPrimary.Enabled = true;
                    if (_maintChooseUninstall)
                    {
                        _btnPrimary.Variant = ButtonVariant.Danger;
                        _btnPrimary.Text = zh ? "下一步：卸载" : "Uninstall →";
                    }
                    else
                    {
                        _btnPrimary.Variant = ButtonVariant.Primary;
                        _btnPrimary.Text = zh ? "下一步 →" : "Next →";
                    }
                    break;

                case WizardPage.UninstallConfirm:
                    _btnCancel.Visible = true;
                    _btnCancel.Enabled = true;
                    _btnCancel.Text = zh ? "取消" : "Cancel";
                    _btnBack.Visible = _state.IsInstalled;
                    _btnBack.Enabled = true;
                    _btnBack.Text = zh ? "← 返回" : "← Back";
                    _btnPrimary.Visible = true;
                    _btnPrimary.Enabled = true;
                    _btnPrimary.Variant = ButtonVariant.Danger;
                    _btnPrimary.Text = zh ? "确认卸载" : "Uninstall";
                    _btnPrimary.ShowShield = NeedsElevationForUninstall();
                    break;

                case WizardPage.Progress:
                    _btnCancel.Visible = true;
                    _btnCancel.Enabled = false;
                    _btnCancel.Text = zh ? "取消" : "Cancel";
                    _btnBack.Visible = false;
                    _btnPrimary.Visible = true;
                    _btnPrimary.Enabled = false;
                    _btnPrimary.Text = zh ? "请稍候..." : "Working...";
                    break;

                case WizardPage.Finish:
                    _btnCancel.Visible = false;
                    _btnBack.Visible = !_lastOpSucceeded;
                    _btnBack.Enabled = !_lastOpSucceeded;
                    _btnBack.Text = zh ? "← 返回" : "← Back";
                    _btnPrimary.Visible = true;
                    _btnPrimary.Enabled = true;
                    _btnPrimary.Variant = ButtonVariant.Primary;
                    _btnPrimary.Text = zh ? "完成" : "Finish";
                    break;
            }
        }

        private void OnFormShown(object sender, EventArgs e)
        {
            if (_runInstallOnShown)
            {
                StartInstallWorker();
            }
            else if (_runUninstallOnShown)
            {
                StartUninstallWorker();
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_isBusy)
            {
                e.Cancel = true;
            }
        }

        private void OnFormClosed(object sender, FormClosedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_selfCleanupDir))
            {
                InstallEngine.ScheduleSelfDelete(Application.ExecutablePath, _selfCleanupDir);
            }
        }

        private void BtnBrowse_Click(object sender, EventArgs e)
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog())
            {
                fbd.Description = _lang == UiLang.Zh ? "选择 CopilotVoiceKey 安装目录" : "Select CopilotVoiceKey install folder";
                if (Directory.Exists(_txtInstallDir.Text))
                {
                    fbd.SelectedPath = _txtInstallDir.Text;
                }
                if (fbd.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(fbd.SelectedPath))
                {
                    string selected = fbd.SelectedPath;
                    if (!selected.EndsWith(AppInfo.AppName, StringComparison.OrdinalIgnoreCase))
                    {
                        selected = Path.Combine(selected, AppInfo.AppName);
                    }
                    _txtInstallDir.Text = selected;
                }
            }
        }

        private void BtnCancel_Click(object sender, EventArgs e)
        {
            if (!_isBusy)
            {
                Close();
            }
        }

        private void BtnBack_Click(object sender, EventArgs e)
        {
            if (_isBusy) return;
            if (_page == WizardPage.Options)
            {
                NavigateTo(_maintenanceFlow ? WizardPage.Maintenance : WizardPage.Welcome);
            }
            else if (_page == WizardPage.UninstallConfirm)
            {
                NavigateTo(WizardPage.Maintenance);
            }
            else if (_page == WizardPage.Finish && !_lastOpSucceeded)
            {
                NavigateTo(_lastOpWasUninstall ? WizardPage.UninstallConfirm : WizardPage.Options);
            }
        }

        private void BtnPrimary_Click(object sender, EventArgs e)
        {
            if (_isBusy) return;

            switch (_page)
            {
                case WizardPage.Welcome:
                    NavigateTo(WizardPage.Options);
                    break;

                case WizardPage.Maintenance:
                    if (_maintChooseUninstall)
                    {
                        NavigateTo(WizardPage.UninstallConfirm);
                    }
                    else
                    {
                        NavigateTo(WizardPage.Options);
                    }
                    break;

                case WizardPage.Options:
                    if (string.IsNullOrWhiteSpace(_txtInstallDir.Text))
                    {
                        MessageBox.Show(this,
                            _lang == UiLang.Zh ? "请输入有效的安装目录。" : "Please enter a valid installation directory.",
                            AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    _opts.InstallDir = _txtInstallDir.Text.Trim();
                    _opts.CreateStartupTask = _chkStartup.Checked;
                    _opts.ElevatedTask = _chkElevated.Checked;
                    _opts.EnableSpeechPrivacy = _chkSpeech.Checked;
                    _opts.RegisterUninstall = _chkUninstallReg.Checked;
                    _opts.LaunchAfterInstall = _chkLaunch.Checked;

                    if (NeedsElevationForInstall())
                    {
                        RelaunchElevatedForInstall();
                    }
                    else
                    {
                        StartInstallWorker();
                    }
                    break;

                case WizardPage.UninstallConfirm:
                    if (NeedsElevationForUninstall())
                    {
                        RelaunchElevatedForUninstall();
                    }
                    else
                    {
                        StartUninstallWorker();
                    }
                    break;

                case WizardPage.Finish:
                    Close();
                    break;
            }
        }

        private void RelaunchElevatedForInstall()
        {
            string args = string.Format(
                "--run-install --dir \"{0}\" --startup {1} --elevated-task {2} --speech {3} --reg-uninstall {4} --launch {5} --lang {6}",
                _opts.InstallDir.TrimEnd('\\'),
                _opts.CreateStartupTask ? 1 : 0,
                _opts.ElevatedTask ? 1 : 0,
                _opts.EnableSpeechPrivacy ? 1 : 0,
                _opts.RegisterUninstall ? 1 : 0,
                _opts.LaunchAfterInstall ? 1 : 0,
                _lang == UiLang.Zh ? "zh" : "en");

            if (TryRelaunchElevated(args))
            {
                Close();
            }
        }

        private void RelaunchElevatedForUninstall()
        {
            string args = string.Format(
                "--run-uninstall --dir \"{0}\" --lang {1}",
                (_state.InstallDir ?? AppInfo.DefaultInstallDir).TrimEnd('\\'),
                _lang == UiLang.Zh ? "zh" : "en");

            if (TryRelaunchElevated(args))
            {
                Close();
            }
        }

        private bool TryRelaunchElevated(string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, arguments);
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch (Win32Exception ex)
            {
                // User cancelled UAC prompt (ERROR_CANCELLED = 1223)
                if (ex.NativeErrorCode != 1223)
                {
                    MessageBox.Show(this, ex.Message, AppInfo.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return false;
            }
        }

        private void StartInstallWorker()
        {
            _isBusy = true;
            _lastOpWasUninstall = false;
            _lastOpSucceeded = false;
            _lastErrorMessage = null;
            _txtLog.Clear();
            _progressBar.SetStateColor(false, false);
            _progressBar.Value = 0;
            _lblProgTitle.Text = _lang == UiLang.Zh ? "正在安装 CopilotVoiceKey..." : "Installing CopilotVoiceKey...";
            _lblProgStatus.Text = _lang == UiLang.Zh ? "准备中..." : "Preparing...";
            NavigateTo(WizardPage.Progress);

            Thread worker = new Thread(delegate()
            {
                try
                {
                    InstallEngine.ExecuteInstall(
                        _opts,
                        _lang,
                        delegate(int pct, string msg)
                        {
                            SafeUi(delegate()
                            {
                                _progressBar.Value = pct;
                                _lblProgStatus.Text = msg;
                            });
                        },
                        delegate(string line)
                        {
                            SafeUi(delegate()
                            {
                                _txtLog.AppendText(line + Environment.NewLine);
                                _txtLog.SelectionStart = _txtLog.TextLength;
                                _txtLog.SelectionLength = 0;
                            });
                        });

                    SafeUi(delegate()
                    {
                        _progressBar.SetStateColor(true, false);
                        _progressBar.Value = 100;
                        _lastOpSucceeded = true;
                        _isBusy = false;
                        _state = InstallEngine.DetectInstalledState();
                        RefreshFinishTexts();
                        NavigateTo(WizardPage.Finish);
                        if (_txtLiveTest.Visible)
                        {
                            _txtLiveTest.Focus();
                        }
                    });
                }
                catch (Exception ex)
                {
                    SafeUi(delegate()
                    {
                        _progressBar.SetStateColor(false, true);
                        _txtLog.AppendText("✗ " + ex.Message + Environment.NewLine);
                        _lastOpSucceeded = false;
                        _lastErrorMessage = ex.Message;
                        _isBusy = false;
                        RefreshFinishTexts();
                        NavigateTo(WizardPage.Finish);
                    });
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void StartUninstallWorker()
        {
            _isBusy = true;
            _lastOpWasUninstall = true;
            _lastOpSucceeded = false;
            _lastErrorMessage = null;
            _txtLog.Clear();
            _progressBar.SetStateColor(false, false);
            _progressBar.Value = 0;
            _lblProgTitle.Text = _lang == UiLang.Zh ? "正在卸载 CopilotVoiceKey..." : "Uninstalling CopilotVoiceKey...";
            _lblProgStatus.Text = _lang == UiLang.Zh ? "准备中..." : "Preparing...";
            NavigateTo(WizardPage.Progress);

            string targetDir = !string.IsNullOrEmpty(_opts.InstallDir) && Directory.Exists(_opts.InstallDir)
                ? _opts.InstallDir
                : _state.InstallDir;

            Thread worker = new Thread(delegate()
            {
                try
                {
                    string cleanupDir;
                    InstallEngine.ExecuteUninstall(
                        targetDir,
                        _lang,
                        delegate(int pct, string msg)
                        {
                            SafeUi(delegate()
                            {
                                _progressBar.Value = pct;
                                _lblProgStatus.Text = msg;
                            });
                        },
                        delegate(string line)
                        {
                            SafeUi(delegate()
                            {
                                _txtLog.AppendText(line + Environment.NewLine);
                            });
                        },
                        out cleanupDir);

                    SafeUi(delegate()
                    {
                        _selfCleanupDir = cleanupDir;
                        _progressBar.SetStateColor(true, false);
                        _progressBar.Value = 100;
                        _lastOpSucceeded = true;
                        _isBusy = false;
                        RefreshFinishTexts();
                        NavigateTo(WizardPage.Finish);
                    });
                }
                catch (Exception ex)
                {
                    SafeUi(delegate()
                    {
                        _progressBar.SetStateColor(false, true);
                        _txtLog.AppendText("✗ " + ex.Message + Environment.NewLine);
                        _lastOpSucceeded = false;
                        _lastErrorMessage = ex.Message;
                        _isBusy = false;
                        RefreshFinishTexts();
                        NavigateTo(WizardPage.Finish);
                    });
                }
            });
            worker.IsBackground = true;
            worker.Start();
        }

        private void SafeUi(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(action); } catch { }
            }
            else
            {
                action();
            }
        }
    }

    internal sealed class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
    }
}
