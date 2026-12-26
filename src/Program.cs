// Grip - mouse macros and full DualSense support in one small tray app.
// Builds with the C# 5 compiler that ships with Windows (.NET Framework 4.x), see build.ps1.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Grip
{
    // ================================================================ config
    public class Binding
    {
        public string Button { get; set; }   // Middle | Back | Forward
        public string Action { get; set; }   // Default | Keys | Disabled
        public bool Ctrl { get; set; }
        public bool Alt { get; set; }
        public bool Shift { get; set; }
        public bool Win { get; set; }
        public string Key { get; set; }      // System.Windows.Forms.Keys name, e.g. "C"
        public int Repeat { get; set; }
        public Binding() { Action = "Default"; Key = ""; Repeat = 1; }

        public string Describe()
        {
            if (Action == "Disabled") return "Disabled";
            if (Action != "Keys" || string.IsNullOrEmpty(Key)) return "Default click";
            string s = "";
            if (Ctrl) s += "Ctrl+";
            if (Alt) s += "Alt+";
            if (Shift) s += "Shift+";
            if (Win) s += "Win+";
            s += Key;
            if (Repeat > 1) s += " x" + Repeat;
            return s;
        }
    }

    public class Config
    {
        public bool Enabled { get; set; }
        public bool StartWithWindows { get; set; }
        public bool RunAsAdmin { get; set; }
        public bool LowBatteryWarning { get; set; }
        public string PadMode { get; set; }   // Off | DualSense | Xbox: what games see
        public bool PadHide { get; set; }     // hide the real controller while games get the virtual one
        public List<PadProfile> PadProfiles { get; set; }   // the first one is the default
        public bool PadKeyboardSet { get; set; }     // the mute button got its first job once
        public bool PadMouseSet { get; set; }        // mouse mode got its first button once
        public int PadRumble { get; set; }        // percent
        public int PadSpeaker { get; set; }       // percent
        public bool PadMic { get; set; }          // programs may listen to the controller's microphone
        public bool PadTriggers { get; set; }     // games may use the adaptive triggers
        public bool PadGameLight { get; set; }    // games may change the light
        public int PadColor { get; set; }         // 0xRRGGBB
        public int PadBright { get; set; }        // 0 bright, 1 medium, 2 dim
        public List<Binding> Bindings { get; set; }
        public Config() { Enabled = true; LowBatteryWarning = true; PadMode = "Off"; PadHide = true; PadProfiles = new List<PadProfile>(); PadRumble = 100; PadSpeaker = 70; PadMic = true; PadTriggers = true; PadGameLight = true; PadColor = 0x4ADE80; Bindings = new List<Binding>(); }

        public static readonly string[] Buttons = { "Back", "Forward", "Middle" };
        public static string TestDir; // tests keep their own settings
        static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Grip"); } }
        public static string FilePath { get { return Path.Combine(Dir, "config.json"); } }

        public Binding Get(string button)
        {
            foreach (var b in Bindings) if (b.Button == button) return b;
            var nb = new Binding(); nb.Button = button; Bindings.Add(nb); return nb;
        }

        public static Config Load()
        {
            Config c = null;
            try { if (File.Exists(FilePath)) c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(FilePath)); }
            catch { }
            if (c == null)
            {
                // Defaults imported from the user's Razer Synapse profile.
                c = new Config();
                var back = c.Get("Back"); back.Action = "Keys"; back.Win = true; back.Key = "M";
                var fwd = c.Get("Forward"); fwd.Action = "Keys"; fwd.Ctrl = true; fwd.Alt = true; fwd.Key = "C";
                c.StartWithWindows = Startup.RunKeyExists();
                c.Save();
            }
            foreach (var b in Buttons) c.Get(b);
            if (c.PadProfiles == null) c.PadProfiles = new List<PadProfile>();
            if (c.PadProfiles.Count == 0) c.PadProfiles.Add(new PadProfile());
            if (!c.PadMouseSet) { c.PadMouseSet = true; var mm = c.PadProfiles[0].Get("FnLeft+PaddleRight"); if (!mm.IsSet) { mm.Action = "More"; mm.Target = "MouseMode"; } }
            if (!c.PadKeyboardSet) // hardly any PC game uses the mute button, so it opens the on-screen keyboard unless it already has a job
            {
                c.PadKeyboardSet = true; var mute = c.PadProfiles[0].Get("Mute"); if (!mute.IsSet) mute.Action = "Keyboard";
            }
            return c;
        }

        public void Save()
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this));
        }
    }

    // ================================================================ startup: HKCU Run (normal) or Task Scheduler (admin)
    static class Startup
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "Grip";
        public const string TaskName = "Grip";

        public static bool IsAdmin()
        {
            return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);
        }

        public static bool RunKeyExists()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && k.GetValue(Name) != null;
        }
        public static void SetRunKey(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) k.SetValue(Name, "\"" + Application.ExecutablePath + "\" --tray");
                else if (k.GetValue(Name) != null) k.DeleteValue(Name);
            }
        }

        static int Exec(string args) { string o; return Exec(args, out o); }
        static int Exec(string args, out string output)
        {
            var psi = new ProcessStartInfo("schtasks.exe", args)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                output = p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
                p.WaitForExit();
                return p.ExitCode;
            }
        }

        // Does the admin task already launch this exe with the wanted trigger? (Avoid re-registering it at every start.)
        public static bool TaskUpToDate(bool atLogon)
        {
            string xml;
            if (Exec("/query /tn " + TaskName + " /xml", out xml) != 0) return false;
            bool pathOk = xml.IndexOf(SecurityElement.Escape(Application.ExecutablePath), StringComparison.OrdinalIgnoreCase) >= 0;
            bool trigOk = (xml.IndexOf("<LogonTrigger>", StringComparison.OrdinalIgnoreCase) >= 0) == atLogon;
            return pathOk && trigOk;
        }

        public static bool TaskExists() { return Exec("/query /tn " + TaskName) == 0; }
        public static bool RunTask() { return Exec("/run /tn " + TaskName) == 0; }

        // Must run elevated.
        public static int InstallTask(bool atLogon, string user)
        {
            string exe = SecurityElement.Escape(Application.ExecutablePath);
            string dir = SecurityElement.Escape(Path.GetDirectoryName(Application.ExecutablePath));
            string u = SecurityElement.Escape(user);
            string trigger = atLogon ? "<LogonTrigger><Enabled>true</Enabled><UserId>" + u + "</UserId></LogonTrigger>" : "";
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n" +
                "<RegistrationInfo><Description>Grip - mouse macros and controller support (runs as administrator so shortcuts work in admin apps)</Description></RegistrationInfo>\n" +
                "<Triggers>" + trigger + "</Triggers>\n" +
                "<Principals><Principal id=\"Author\"><UserId>" + u + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\n" +
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>" +
                "<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>false</StartWhenAvailable>" +
                "<IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>" +
                "<AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>4</Priority></Settings>\n" +
                "<Actions Context=\"Author\"><Exec><Command>" + exe + "</Command><Arguments>--tray</Arguments><WorkingDirectory>" + dir + "</WorkingDirectory></Exec></Actions>\n" +
                "</Task>";
            string tmp = Path.Combine(Path.GetTempPath(), "Grip-task.xml");
            File.WriteAllText(tmp, xml, Encoding.Unicode);
            try
            {
                int e = Exec("/create /tn " + TaskName + " /xml \"" + tmp + "\" /f");
                if (e == 0 && Exec("/query /tn " + OldName.Task) == 0) Exec("/delete /tn " + OldName.Task + " /f"); // or the old app would start as well
                return e;
            }
            finally { try { File.Delete(tmp); } catch { } }
        }
        public static int RemoveTask() { return TaskExists() ? Exec("/delete /tn " + TaskName + " /f") : 0; }

        // From any process: create/remove the admin task, asking for UAC once if needed.
        public static bool ApplyAdminTask(bool install, bool atLogon)
        {
            string user = WindowsIdentity.GetCurrent().Name;
            if (IsAdmin()) return (install ? InstallTask(atLogon, user) : RemoveTask()) == 0;
            string args = install ? "--install-task " + (atLogon ? "logon" : "manual") + " \"" + user + "\"" : "--remove-task";
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath, args) { Verb = "runas", UseShellExecute = true };
                using (var p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode == 0; }
            }
            catch (Win32Exception) { return false; } // UAC cancelled
        }
    }

    // ================================================================ Win32
    static class Native
    {
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        public const int WH_MOUSE_LL = 14;
        public const int WM_MBUTTONDOWN = 0x0207, WM_MBUTTONUP = 0x0208, WM_XBUTTONDOWN = 0x020B, WM_XBUTTONUP = 0x020C;
        public const uint LLMHF_INJECTED = 1;

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT { public int x, y; public uint mouseData, flags, time; public IntPtr extra; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT { public uint type; public InputUnion u; }

        public const uint INPUT_KEYBOARD = 1, KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2;

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr hMod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint uiParam, ref int pv, uint winIni);
        [DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint action, uint uiParam, int[] pv, uint winIni);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfo")] public static extern bool SystemParametersInfoSet(uint action, uint uiParam, IntPtr pv, uint winIni);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint msg, uint action, IntPtr info);
        public static readonly IntPtr HWND_MESSAGE = new IntPtr(-3);

        [StructLayout(LayoutKind.Sequential)]
        public struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
        [DllImport("user32.dll")] public static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] public static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] public static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern UIntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr fn);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();

        public const uint SPI_GETMOUSE = 0x03, SPI_SETMOUSE = 0x04, SPI_GETMOUSESPEED = 0x70, SPI_SETMOUSESPEED = 0x71,
                          SPI_GETWHEELSCROLLLINES = 0x68, SPI_SETWHEELSCROLLLINES = 0x69, SPIF_UPDATE_SEND = 0x03;
    }

    // ================================================================ single-instance IPC (works across admin / non-admin)
    class Ipc : NativeWindow
    {
        const string Title = "Grip.IPC";
        static readonly uint ShowMsg = Native.RegisterWindowMessage("Grip.ShowSettings");
        static readonly uint QuitMsg = Native.RegisterWindowMessage("Grip.Quit"); // --quit, so updates can replace a running admin copy

        static readonly uint PadMsg = Native.RegisterWindowMessage("Grip.PadMode");   // --pad off|dualsense|xbox
        public static readonly string[] PadModes = { "Off", "DualSense", "Xbox" };
        public static void PostPad(IntPtr h, int mode) { Native.PostMessage(h, PadMsg, (IntPtr)mode, IntPtr.Zero); }

        public Ipc()
        {
            var cp = new CreateParams { Caption = Title, Parent = Native.HWND_MESSAGE };
            CreateHandle(cp);
            Native.ChangeWindowMessageFilterEx(Handle, ShowMsg, 1 /*MSGFLT_ALLOW*/, IntPtr.Zero);
            Native.ChangeWindowMessageFilterEx(Handle, QuitMsg, 1, IntPtr.Zero);
            Native.ChangeWindowMessageFilterEx(Handle, PadMsg, 1, IntPtr.Zero);
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == (int)ShowMsg) App.ShowSettings();
            if (m.Msg == (int)QuitMsg) { Log.Write("quit requested"); Application.Exit(); }
            if (m.Msg == (int)PadMsg) { int p = m.WParam.ToInt32(); if (p >= 100 && p <= 103) { if (App.Pad != null) App.Pad.Test(p); } else if (p >= 1000) App.MapPad((p - 1000) / 20, (p - 1000) % 20); else if (p >= 0 && p < PadModes.Length) App.SetPadMode(PadModes[p]); }
            base.WndProc(ref m);
        }
        public static IntPtr Find() { return Native.FindWindowEx(Native.HWND_MESSAGE, IntPtr.Zero, null, Title); }
        public static void PostQuit(IntPtr h) { Native.PostMessage(h, QuitMsg, IntPtr.Zero, IntPtr.Zero); }
        public static void PostShow(IntPtr h) { Native.PostMessage(h, ShowMsg, IntPtr.Zero, IntPtr.Zero); }
        public static IntPtr WaitFor(int ms)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms) { var h = Find(); if (h != IntPtr.Zero) return h; Thread.Sleep(100); }
            return IntPtr.Zero;
        }
    }

    // ================================================================ small rolling log (%APPDATA%\Grip\log.txt)
    static class Log
    {
        static readonly object gate = new object();
        public static string FileName = "log.txt";
        public static string FilePath { get { return Path.Combine(Path.GetDirectoryName(Config.FilePath), FileName); } }
        public static void Write(string line)
        {
            try
            {
                lock (gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    var fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > 256 * 1024)
                    {
                        var old = Path.Combine(fi.DirectoryName, FileName.Replace(".", ".old."));
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(FilePath, old);
                    }
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine);
                }
            }
            catch { }
        }
    }

    // ================================================================ key sending
    static class KeySender
    {
        static readonly HashSet<Keys> Extended = new HashSet<Keys> {
            Keys.Insert, Keys.Delete, Keys.Home, Keys.End, Keys.PageUp, Keys.PageDown,
            Keys.Left, Keys.Right, Keys.Up, Keys.Down, Keys.NumLock, Keys.RControlKey, Keys.RMenu,
            Keys.LWin, Keys.RWin, Keys.Apps, Keys.Divide, Keys.PrintScreen,
            Keys.VolumeUp, Keys.VolumeDown, Keys.VolumeMute, Keys.MediaPlayPause, Keys.MediaNextTrack, Keys.MediaPreviousTrack };

        static int lastBlockedLog = -120000;

        static Native.INPUT Make(Keys k, bool up)
        {
            var i = new Native.INPUT();
            i.type = Native.INPUT_KEYBOARD;
            i.u.ki.wVk = (ushort)k;
            i.u.ki.wScan = (ushort)Native.MapVirtualKey((uint)k, 0);
            i.u.ki.dwFlags = (up ? Native.KEYEVENTF_KEYUP : 0) | (Extended.Contains(k) ? Native.KEYEVENTF_EXTENDEDKEY : 0);
            return i;
        }
        static void Send(Keys k, bool up)
        {
            var arr = new[] { Make(k, up) };
            if (Native.SendInput(1, arr, Marshal.SizeOf(typeof(Native.INPUT))) == 0 && Environment.TickCount - lastBlockedLog > 60000)
            {
                lastBlockedLog = Environment.TickCount;
                Log.Write("SendInput blocked (error " + Marshal.GetLastWin32Error() + ") - foreground window is probably elevated or a secure desktop");
            }
            Thread.Sleep(4);
        }

        static bool Parse(Binding b, out Keys key, out List<Keys> mods)
        {
            mods = new List<Keys>(); key = Keys.None;
            if (string.IsNullOrEmpty(b.Key) || !Enum.TryParse(b.Key, out key)) return false;
            if (b.Ctrl) mods.Add(Keys.LControlKey);
            if (b.Alt) mods.Add(Keys.LMenu);
            if (b.Shift) mods.Add(Keys.LShiftKey);
            if (b.Win) mods.Add(Keys.LWin);
            return true;
        }
        // Down on press, up on release: controller buttons can hold a key.
        public static void Hold(Binding b, bool down)
        {
            Keys key; List<Keys> mods; if (!Parse(b, out key, out mods)) return;
            if (down) { foreach (var m in mods) Send(m, false); Send(key, false); return; }
            Send(key, true); for (int i = mods.Count - 1; i >= 0; i--) Send(mods[i], true);
        }

        public static void Play(Binding b)
        {
            Keys key; List<Keys> mods; if (!Parse(b, out key, out mods)) return;
            int n = Math.Max(1, Math.Min(50, b.Repeat));
            for (int r = 0; r < n; r++)
            {
                foreach (var m in mods) Send(m, false);
                Send(key, false);
                Send(key, true);
                for (int i = mods.Count - 1; i >= 0; i--) Send(mods[i], true);
                if (r < n - 1) Thread.Sleep(20);
            }
        }
    }

    // ================================================================ mouse hook
    // Windows silently removes a low-level hook whose callback is ever too slow (system load, resume from
    // sleep, a busy UI thread). So the hook lives on its own high-priority thread that does nothing else,
    // and a watchdog re-installs it every few seconds and after resume / unlock.
    static class MouseHook
    {
        static IntPtr hook = IntPtr.Zero;
        static Native.HookProc proc = Callback; // keep delegate alive
        static readonly BlockingCollection<Binding> queue = new BlockingCollection<Binding>();
        static uint hookThreadId;
        const uint WM_TIMER = 0x0113, WM_QUIT = 0x0012, WM_APP_REHOOK = 0x8001;
        const uint RehookMs = 10000;
        public static Config Config;
        public static SynchronizationContext Ui;
        public static event Action<string> ButtonSeen;   // delivered on the UI thread
        public static volatile bool Inspecting;           // settings window focused

        public static void Start()
        {
            var worker = new Thread(() => { foreach (var b in queue.GetConsumingEnumerable()) { try { KeySender.Play(b); } catch (Exception ex) { Log.Write("macro failed: " + ex.Message); } } });
            worker.IsBackground = true; worker.Name = "macro-player"; worker.Start();

            var ready = new ManualResetEvent(false);
            var t = new Thread(() =>
            {
                hookThreadId = Native.GetCurrentThreadId();
                Install("start");
                Native.SetTimer(IntPtr.Zero, IntPtr.Zero, RehookMs, IntPtr.Zero);
                ready.Set();
                Native.MSG m;
                while (Native.GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
                {
                    if (m.message == WM_TIMER && m.hwnd == IntPtr.Zero) Install(null);
                    else if (m.message == WM_APP_REHOOK) Install("requested");
                    else { Native.TranslateMessage(ref m); Native.DispatchMessage(ref m); }
                }
                if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            });
            t.IsBackground = true; t.Name = "mouse-hook"; t.Priority = ThreadPriority.Highest;
            t.Start();
            ready.WaitOne(5000);

            SystemEvents.PowerModeChanged += (s, e) => { if (e.Mode == PowerModes.Resume) Rehook("resume from sleep"); };
            SystemEvents.SessionSwitch += (s, e) =>
            {
                if (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect) Rehook("session " + e.Reason);
            };
        }

        public static void Rehook(string why)
        {
            if (hookThreadId != 0) Native.PostThreadMessage(hookThreadId, WM_APP_REHOOK, IntPtr.Zero, IntPtr.Zero);
            Log.Write("rehook requested: " + why);
        }
        public static void Stop() { if (hookThreadId != 0) Native.PostThreadMessage(hookThreadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero); }

        // Runs on the hook thread.
        static void Install(string why)
        {
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            hook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, proc, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) Log.Write("SetWindowsHookEx failed, error " + Marshal.GetLastWin32Error());
            else if (why != null) Log.Write("hook installed (" + why + ")");
        }

        static IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            try { return Handle(nCode, wParam, lParam); }
            catch { return Native.CallNextHookEx(hook, nCode, wParam, lParam); }
        }

        static IntPtr Handle(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var info = (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                if ((info.flags & Native.LLMHF_INJECTED) == 0)
                {
                    int msg = wParam.ToInt32();
                    string btn = null; bool down = false;
                    if (msg == Native.WM_MBUTTONDOWN || msg == Native.WM_MBUTTONUP) { btn = "Middle"; down = msg == Native.WM_MBUTTONDOWN; }
                    else if (msg == Native.WM_XBUTTONDOWN || msg == Native.WM_XBUTTONUP)
                    {
                        btn = ((info.mouseData >> 16) & 0xFFFF) == 1 ? "Back" : "Forward";
                        down = msg == Native.WM_XBUTTONDOWN;
                    }
                    if (btn != null)
                    {
                        var seen = ButtonSeen; var ui = Ui;
                        if (down && seen != null && ui != null) { var name = btn; ui.Post(_ => seen(name), null); }
                        var cfg = Config;
                        if (cfg != null && cfg.Enabled)
                        {
                            var b = cfg.Get(btn);
                            if (b.Action == "Disabled") return (IntPtr)1;
                            // Settings window focused: the button only selects itself there, no macro.
                            if (b.Action == "Keys" && Inspecting) return (IntPtr)1;
                            if (b.Action == "Keys" && !string.IsNullOrEmpty(b.Key))
                            {
                                if (down) queue.Add(b);
                                return (IntPtr)1; // swallow the original click
                            }
                        }
                    }
                }
            }
            return Native.CallNextHookEx(hook, nCode, wParam, lParam);
        }
    }

    // ================================================================ Razer device info over HID feature reports
    public class DeviceInfo
    {
        public string Connection = "Not connected";
        public bool MouseAwake;
        public int Battery = -1;      // percent
        public int Dpi = -1;
        public int PollingHz = -1;
        public string Firmware;
        public DateTime Time = DateTime.Now;

        public string BatteryText { get { return Battery >= 0 ? Battery + "%" : "-"; } }
        public string Short()
        {
            if (Connection == "Not connected") return "Mouse not connected";
            if (!MouseAwake) return "Mouse asleep / off";
            return "Battery " + BatteryText + " · " + (Connection.StartsWith("Bluetooth") ? "BT" : "2.4 GHz");
        }
    }

    static class RazerDevice
    {
        const ushort VID = 0x1532;
        const ushort PID_DONGLE = 0x0094, PID_BT = 0x0095;   // Orochi V2
        static readonly object gate = new object();

        [StructLayout(LayoutKind.Sequential)] struct SP_DEVICE_INTERFACE_DATA { public uint cbSize; public Guid Guid; public uint Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct HIDD_ATTRIBUTES { public uint Size; public ushort VendorID, ProductID, Version; }
        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
                          NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
                          NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
        }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES a);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr pp);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr pp);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr pp, ref HIDP_CAPS caps);
        [DllImport("hid.dll")] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll")] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr en, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid g, uint idx, ref SP_DEVICE_INTERFACE_DATA d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, uint size, out uint req, IntPtr dev);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

        class Iface { public string Path; public ushort Pid; public int FeatureLen; }

        static List<Iface> Enumerate()
        {
            var list = new List<Iface>();
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12 /*PRESENT|DEVICEINTERFACE*/);
            if (set == new IntPtr(-1)) return list;
            try
            {
                for (uint i = 0; ; i++)
                {
                    var d = new SP_DEVICE_INTERFACE_DATA(); d.cbSize = (uint)Marshal.SizeOf(d);
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d)) break;
                    uint req; SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    IntPtr buf = Marshal.AllocHGlobal((int)req);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref d, buf, req, out req, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                        if (path.IndexOf("1532", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        using (var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                        {
                            if (h.IsInvalid) continue;
                            var a = new HIDD_ATTRIBUTES(); a.Size = (uint)Marshal.SizeOf(a);
                            if (!HidD_GetAttributes(h, ref a) || a.VendorID != VID) continue;
                            int flen = 0; IntPtr pp;
                            if (HidD_GetPreparsedData(h, out pp))
                            {
                                var caps = new HIDP_CAPS(); HidP_GetCaps(pp, ref caps); HidD_FreePreparsedData(pp);
                                flen = caps.FeatureReportByteLength;
                            }
                            list.Add(new Iface { Path = path, Pid = a.ProductID, FeatureLen = flen });
                        }
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return list;
        }

        // Razer 90-byte report (+1 report id). Returns the response or null; status in r[1] (2 = ok, 4 = no response).
        static byte[] Cmd(SafeFileHandle h, byte tid, byte cls, byte id, byte size, params byte[] args)
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                var b = new byte[91];
                b[2] = tid; b[6] = size; b[7] = cls; b[8] = id;
                for (int i = 0; i < args.Length; i++) b[9 + i] = args[i];
                byte crc = 0; for (int i = 3; i < 89; i++) crc ^= b[i];
                b[89] = crc;
                if (!HidD_SetFeature(h, b, b.Length)) return null;
                Thread.Sleep(60);
                var r = new byte[91];
                if (!HidD_GetFeature(h, r, r.Length)) return null;
                if (r[1] == 0x01) { Thread.Sleep(80); continue; } // busy
                return r;
            }
            return null;
        }
        static bool Ok(byte[] r, byte cls, byte id) { return r != null && r[1] == 0x02 && r[7] == cls && r[8] == id; }

        public static DeviceInfo Query(StringBuilder log)
        {
            lock (gate)
            {
                var info = new DeviceInfo();
                List<Iface> ifs;
                try { ifs = Enumerate(); } catch (Exception ex) { if (log != null) log.AppendLine("enum failed: " + ex.Message); return info; }
                bool dongle = false, bt = false;
                foreach (var f in ifs)
                {
                    if (log != null) log.AppendLine(string.Format("pid={0:X4} flen={1} {2}", f.Pid, f.FeatureLen, f.Path));
                    if (f.Pid == PID_DONGLE) dongle = true;
                    if (f.Pid == PID_BT) bt = true;
                }
                if (dongle) info.Connection = "2.4 GHz wireless (USB receiver)";
                else if (bt) info.Connection = "Bluetooth";
                else return info;

                foreach (var f in ifs)
                {
                    if (f.FeatureLen != 91) continue;
                    using (var h = CreateFile(f.Path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                    {
                        if (h.IsInvalid) continue;
                        foreach (byte tid in new byte[] { 0x1F, 0x3F, 0xFF })
                        {
                            var r = Cmd(h, tid, 0x07, 0x80, 0x02);
                            if (log != null) log.AppendLine(string.Format("  tid {0:X2} battery -> {1}", tid, r == null ? "io fail" : "status " + r[1] + " cls " + r[7].ToString("X2") + " id " + r[8].ToString("X2") + " args " + r[9] + "," + r[10]));
                            if (r == null) break;
                            if (r[1] == 0x04 || r[1] == 0x03) continue; // try other tid; may also mean asleep
                            if (!Ok(r, 0x07, 0x80)) continue;
                            info.MouseAwake = true;
                            info.Battery = (int)Math.Round(r[10] * 100.0 / 255.0);
                            var d = Cmd(h, tid, 0x04, 0x85, 0x07, 0x01);
                            if (Ok(d, 0x04, 0x85)) info.Dpi = (d[10] << 8) | d[11];
                            var p = Cmd(h, tid, 0x00, 0x85, 0x01);
                            if (Ok(p, 0x00, 0x85)) { int v = p[9]; info.PollingHz = v == 1 ? 1000 : v == 2 ? 500 : v == 8 ? 125 : -1; }
                            var fw = Cmd(h, tid, 0x00, 0x81, 0x02);
                            if (Ok(fw, 0x00, 0x81)) info.Firmware = "v" + fw[9] + "." + fw[10].ToString("D2");
                            if (log != null) log.AppendLine("  dpi=" + info.Dpi + " poll=" + info.PollingHz + " fw=" + info.Firmware);
                            return info;
                        }
                    }
                }
                return info;
            }
        }
    }

    // ================================================================ Windows pointer settings
    static class Pointer
    {
        public static int Speed { get { int v = 10; Native.SystemParametersInfo(Native.SPI_GETMOUSESPEED, 0, ref v, 0); return v; }
                                  set { Native.SystemParametersInfoSet(Native.SPI_SETMOUSESPEED, 0, (IntPtr)value, Native.SPIF_UPDATE_SEND); } }
        public static int ScrollLines { get { int v = 3; Native.SystemParametersInfo(Native.SPI_GETWHEELSCROLLLINES, 0, ref v, 0); return v; }
                                        set { Native.SystemParametersInfoSet(Native.SPI_SETWHEELSCROLLLINES, (uint)value, IntPtr.Zero, Native.SPIF_UPDATE_SEND); } }
        public static bool Precision
        {
            get { var a = new int[3]; Native.SystemParametersInfo(Native.SPI_GETMOUSE, 0, a, 0); return a[2] != 0; }
            set { var a = new int[3]; Native.SystemParametersInfo(Native.SPI_GETMOUSE, 0, a, 0);
                  if (value) { a[0] = 6; a[1] = 10; a[2] = 1; } else { a[0] = 0; a[1] = 0; a[2] = 0; }
                  Native.SystemParametersInfo(Native.SPI_SETMOUSE, 0, a, Native.SPIF_UPDATE_SEND); }
        }
    }

    // ================================================================ tray app
    static class App
    {
        public static Icon AppIcon;
        static NotifyIcon tray;
        static Config cfg;
        static SettingsForm settings;
        static ToolStripMenuItem enabledItem, deviceItem;
        static Ipc ipc;
        static Mutex mutex;
        static SynchronizationContext ui;
        static System.Threading.Timer devTimer;
        static bool lowWarned;
        public static DeviceInfo LastDevice;
        public static event Action<DeviceInfo> DeviceUpdated;

        static Icon LoadIcon(Size size)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                return new Icon(s, size);
        }

        public static void Refresh()
        {
            MouseHook.Config = cfg;
            enabledItem.Checked = cfg.Enabled;
            string dev = LastDevice == null ? "checking mouse..." : LastDevice.Short();
            deviceItem.Text = dev;
            var tip = "Grip" + (cfg.Enabled ? "" : " (paused)") + "\n" + dev;
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        public static void RefreshDevice()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                DeviceInfo info;
                try { info = RazerDevice.Query(null); } catch { info = new DeviceInfo(); }
                ui.Post(__ =>
                {
                    LastDevice = info;
                    Refresh();
                    if (DeviceUpdated != null) DeviceUpdated(info);
                    if (info.MouseAwake && info.Battery >= 0)
                    {
                        if (info.Battery <= 15 && !lowWarned && cfg.LowBatteryWarning)
                        {
                            lowWarned = true;
                            tray.ShowBalloonTip(8000, "Mouse battery low", "Orochi V2 battery is at " + info.Battery + "%.", ToolTipIcon.Warning);
                        }
                        if (info.Battery >= 25) lowWarned = false;
                    }
                }, null);
            });
        }

        // One controller process, shared by the game mode (always running) and the Controller tab (while open).
        public static PadClient Pad; static bool padTab;
        public static void PadTabOpen(bool open) { padTab = open; SyncPad(); }
        // Grip.exe --map PaddleLeft VolumeDown: gives an extra button a ready-made job in the default profile
        public static readonly string[] MapSources = { "FnLeft", "FnRight", "PaddleLeft", "PaddleRight" };
        public static void MapPad(int source, int job)
        {
            if (source < 0 || source >= MapSources.Length || job < 0 || job >= PadExtras.Names.Length) return;
            var m = cfg.PadProfiles[0].Get(MapSources[source]); m.Action = "More"; m.Target = PadExtras.Names[job]; cfg.Save(); Log.Write(m.Button + " is now " + m.Target); PadProfileTick(true); SyncPad();
        }
        public static void SetPadMode(string mode) { cfg.PadMode = mode; cfg.Save(); Log.Write("games see: " + mode); SyncPad(); }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        public static PadProfile PadEditing;      // profile shown on the Buttons page; tried out while the window is in front
        public static PadProfile PadActive; static string activeJson; static uint fgPid; static string fgName = "";
        // Picks the profile of the game in front, or the default one.
        public static void PadProfileTick(bool changed)
        {
            uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            if (pid != fgPid) { fgPid = pid; try { using (var p = Process.GetProcessById((int)pid)) fgName = p.ProcessName; } catch { fgName = ""; } }
            bool mine = padTab && MouseHook.Inspecting; PadProfile use = null;
            if (mine && PadEditing != null) use = PadEditing;
            else foreach (var p in cfg.PadProfiles) if (!string.IsNullOrEmpty(p.Exe) && string.Equals(p.Exe, fgName, StringComparison.OrdinalIgnoreCase)) { use = p; break; }
            if (use == null) use = cfg.PadProfiles[0];
            if (use != PadActive || changed || activeJson == null) { if (use != PadActive && !mine) Log.Write("controller profile: " + use.Name); PadActive = use; activeJson = new JavaScriptSerializer().Serialize(use); }
            if (Pad != null) Pad.SetProfile(activeJson, !KeyBox.Recording);
        }
        static bool PadKeysWanted() { foreach (var p in cfg.PadProfiles) if (p.HasExtraKeys()) return true; return false; }

        public static void SyncPad()
        {
            int mode = cfg.PadMode == "DualSense" ? 1 : cfg.PadMode == "Xbox" ? 2 : 0;
            if (mode == 0 && !padTab && !PadKeysWanted()) { var p = Pad; Pad = null; if (p != null) p.Dispose(); return; }
            bool start = Pad == null; if (start) { Pad = new PadClient(); PadProfileTick(false); }
            Pad.Set(mode, cfg.PadHide, new FeelSettings { Rumble = cfg.PadRumble, Triggers = cfg.PadTriggers, GameLight = cfg.PadGameLight, NoMic = !cfg.PadMic, Color = cfg.PadColor, Bright = cfg.PadBright }, cfg.PadSpeaker); if (start) { Pad.Start(); Log.Write("controller process requested, mode " + mode + ", " + Pad.Describe()); }
        }

        public static void ShowSettings()
        {
            if (settings != null && !settings.IsDisposed) { settings.WindowState = FormWindowState.Normal; settings.Activate(); return; }
            settings = new SettingsForm(cfg);
            settings.Show();
            settings.Activate();
            RefreshDevice();
        }

        // Applies the startup/admin choices; may ask for UAC once and restart elevated.
        public static void ApplyStartup(bool wantAdmin, bool wantStart)
        {
            bool restartElevated = false;
            if (wantAdmin)
            {
                if (!cfg.RunAsAdmin || wantStart != cfg.StartWithWindows || !Startup.TaskExists())
                {
                    if (Startup.ApplyAdminTask(true, wantStart))
                    {
                        cfg.RunAsAdmin = true; cfg.StartWithWindows = wantStart;
                        restartElevated = !Startup.IsAdmin();
                    }
                    else
                    {
                        MessageBox.Show("Admin mode was not turned on (permission was declined).", "Grip", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        wantAdmin = false;
                    }
                }
            }
            if (!wantAdmin)
            {
                if (cfg.RunAsAdmin) Startup.ApplyAdminTask(false, false);
                cfg.RunAsAdmin = false; cfg.StartWithWindows = wantStart;
            }
            try { Startup.SetRunKey(!cfg.RunAsAdmin && cfg.StartWithWindows); } catch { }
            cfg.Save();
            Refresh();
            if (restartElevated) RestartElevated(true);
        }

        static void RestartElevated(bool showSettings)
        {
            if (Pad != null) { Pad.Dispose(); Pad = null; }
            MouseHook.Stop();
            tray.Visible = false;
            ipc.DestroyHandle();
            try { mutex.ReleaseMutex(); mutex.Dispose(); } catch { }
            if (Startup.RunTask() && showSettings)
            {
                var h = Ipc.WaitFor(8000);
                if (h != IntPtr.Zero) Ipc.PostShow(h);
            }
            Environment.Exit(0);
        }

        [STAThread]
        static void Main(string[] args)
        {
            int i = Array.IndexOf(args, "--install-task");
            if (i >= 0) { Environment.Exit(Startup.InstallTask(args.Length > i + 1 && args[i + 1] == "logon", args.Length > i + 2 ? args[i + 2] : WindowsIdentity.GetCurrent().Name)); return; }
            if (Array.IndexOf(args, "--remove-task") >= 0) { Environment.Exit(Startup.RemoveTask()); return; }
            if (Array.IndexOf(args, "--diag") >= 0)
            {
                var log = new StringBuilder();
                var info = RazerDevice.Query(log);
                log.AppendLine("=> " + info.Connection + " awake=" + info.MouseAwake + " battery=" + info.Battery + " dpi=" + info.Dpi + " poll=" + info.PollingHz + " fw=" + info.Firmware);
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "Grip-diag.txt"), log.ToString());
                return;
            }
            i = Array.IndexOf(args, "--pad-engine");
            if (i >= 0 && args.Length > i + 1) { PadEngine.Run(int.Parse(args[i + 1])); return; }
            bool trayOnly = Array.IndexOf(args, "--tray") >= 0;
            int snap = Array.IndexOf(args, "--snap"); // dev: render the settings window to a PNG, next to a running app

            // Already running (possibly elevated)? Just ask it to show its window.
            if (snap >= 0) Config.TestDir = Path.Combine(Path.GetTempPath(), "Grip-preview"); // pictures never use or change the real settings
            var other = Ipc.Find();
            if (Array.IndexOf(args, "--quit") >= 0) { if (other != IntPtr.Zero) Ipc.PostQuit(other); return; }
            i = Array.IndexOf(args, "--map");
            if (i >= 0)
            {
                int src = args.Length > i + 2 ? Array.IndexOf(App.MapSources, args[i + 1]) : -1, job = src < 0 ? -1 : PadExtras.Index(args[i + 2]);
                if (job >= 0 && other != IntPtr.Zero) Ipc.PostPad(other, 1000 + src * 20 + job);
                return;
            }
            i = Array.IndexOf(args, "--pad");
            if (i >= 0 && args.Length > i + 1 && other != IntPtr.Zero)
            {
                int pm = Array.FindIndex(Ipc.PadModes, x => string.Equals(x, args[i + 1], StringComparison.OrdinalIgnoreCase));
                if (string.Equals(args[i + 1], "keyboard", StringComparison.OrdinalIgnoreCase)) pm = 100; // open or close the on-screen keyboard
                if (string.Equals(args[i + 1], "lights", StringComparison.OrdinalIgnoreCase)) pm = 101; // start or stop the light test
                if (string.Equals(args[i + 1], "voice", StringComparison.OrdinalIgnoreCase)) pm = 102; // the voice key of the on-screen keyboard
                if (string.Equals(args[i + 1], "mouse", StringComparison.OrdinalIgnoreCase)) pm = 103; // mouse mode on or off
                if (pm >= 0) Ipc.PostPad(other, pm);
                return;
            }
            if (snap < 0 && other != IntPtr.Zero) { if (!trayOnly) Ipc.PostShow(other); return; }

            bool imported = snap < 0 && OldName.Import();
            cfg = Config.Load();
            if (imported)
            {
                Log.Write("settings brought over from MouseMacros"); OldName.Close(); try { OldName.RemoveRunKey(); } catch { }
                // admin mode was on: ask for it again under the new name, as Windows requires
                if (cfg.RunAsAdmin && !Startup.IsAdmin() && !Startup.ApplyAdminTask(true, cfg.StartWithWindows)) { cfg.RunAsAdmin = false; cfg.Save(); Log.Write("admin mode was declined"); }
            }
            if (Array.IndexOf(args, "--pad") >= 0) return; // only for a running app

            // Admin mode: hand over to the elevated scheduled task (no UAC prompt).
            if (snap < 0 && cfg.RunAsAdmin && !Startup.IsAdmin() && Array.IndexOf(args, "--no-elevate") < 0 && Startup.RunTask())
            {
                if (!trayOnly) { var h = Ipc.WaitFor(8000); if (h != IntPtr.Zero) Ipc.PostShow(h); }
                return;
            }

            bool created = true;
            if (snap < 0) try { mutex = new Mutex(true, "Grip.SingleInstance", out created); }
            catch (UnauthorizedAccessException) { created = false; }
            if (!created) return;

            try { Native.SetProcessDPIAware(); } catch { }
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException); // before any window exists
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ui =new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(ui);

            using (var sg = Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = sg.DpiX / 96f * Theme.Zoom;
            AppIcon = LoadIcon(new Size(256, 256));

            if (snap >= 0 && args.Length > snap + 1)
            {
                var path = args[snap + 1];
                LastDevice = RazerDevice.Query(null);
                padTab = Array.IndexOf(args, "controller") >= 0; cfg.PadMode = "Off"; // never touch the real setup from a test render
                var f = new SettingsForm(cfg);
                if (padTab) f.OpenTab(1); if (Array.IndexOf(args, "feel") >= 0) f.OpenPadPage(1); if (Array.IndexOf(args, "buttons") >= 0) f.OpenPadPage(2);
                f.Shown += (s, e) =>
                {
                    var t = new System.Windows.Forms.Timer { Interval = padTab ? 6000 : 600 };
                    t.Tick += (s2, e2) =>
                    {
                        t.Stop();
                        using (var bmp = new Bitmap(f.Width, f.Height)) { f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height)); bmp.Save(path); }
                        Application.Exit();
                    };
                    t.Start();
                };
                Application.Run(f);
                return;
            }
            Application.ThreadException += (s, e) => Log.Write("UI exception: " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Write("FATAL: " + e.ExceptionObject);
            Log.Write("started " + Application.ProductVersion + (Startup.IsAdmin() ? " (admin)" : " (standard)") + " args: " + string.Join(" ", args));
            ipc = new Ipc();

            // Keep startup entries pointing at the current exe location (e.g. after moving the folder).
            try
            {
                if (cfg.RunAsAdmin && Startup.IsAdmin() && !Startup.TaskUpToDate(cfg.StartWithWindows))
                {
                    Startup.InstallTask(cfg.StartWithWindows, WindowsIdentity.GetCurrent().Name);
                    Log.Write("admin task re-registered for " + Application.ExecutablePath);
                }
                else if (!cfg.RunAsAdmin) Startup.SetRunKey(cfg.StartWithWindows);
            }
            catch { }

            var menu = new ContextMenuStrip();
            menu.Items.Add("Settings...", null, (s, e) => ShowSettings()).Font = new Font(menu.Font, FontStyle.Bold);
            deviceItem = new ToolStripMenuItem("checking mouse...") { Enabled = false };
            menu.Items.Add(deviceItem);
            menu.Items.Add(new ToolStripSeparator());
            enabledItem = new ToolStripMenuItem("Macros enabled", null, (s, e) => { cfg.Enabled = !cfg.Enabled; cfg.Save(); Refresh(); });
            menu.Items.Add(enabledItem);
            menu.Items.Add("Open config folder", null, (s, e) => Process.Start("explorer.exe", "\"" + Path.GetDirectoryName(Config.FilePath) + "\""));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => Application.Exit());
            menu.Opening += (s, e) => RefreshDevice();

            tray = new NotifyIcon { Icon = LoadIcon(SystemInformation.SmallIconSize), ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };
            Refresh();

            MouseHook.Config = cfg;
            MouseHook.Ui = ui;
            MouseHook.Start();

            devTimer = new System.Threading.Timer(_ => RefreshDevice(), null, 1500, 5 * 60 * 1000);

            try { SyncPad(); } catch (Exception ex) { Log.Write("controller: " + ex.Message); }
            var padWatch = new System.Windows.Forms.Timer { Interval = 500 };
            padWatch.Tick += (s, e) => { if (Pad != null) { Pad.Check(); PadProfileTick(false); } }; padWatch.Start();
            if (!trayOnly) ShowSettings();
            Application.Run();
            if (Pad != null) Pad.Dispose();

            MouseHook.Stop();
            tray.Visible = false;
            GC.KeepAlive(mutex);
        }
    }
}
