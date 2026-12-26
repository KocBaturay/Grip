// Controller engine. Runs as its own process (Grip.exe --pad-engine <parent pid>), so nothing that
// happens to a controller can stall or crash the mouse macros. State is shared through a memory-mapped file.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Windows.Forms;

namespace Grip
{
    class PadSnapshot
    {
        public const int Buckets = 240, BucketMs = 250;  // one minute of link history
        public int Heartbeat;            // Environment.TickCount of the engine
        public bool Connected, Edge, Bluetooth;
        public PadState State;
        public int Firmware;             // e.g. 0x0217 = 2.23
        public float Rate;               // reports per second
        public int Drops, LastError;
        public int Head;                 // next bucket to be written
        public int Mode;                 // 0 off, 1 DualSense, 2 Xbox (what games see)
        public int Virtual;              // 0 none, 1 starting, 2 ready, 3 problem
        public bool Hidden;              // real controller hidden from games
        public string Message = "";      // problem text
        public float[] Gap = new float[Buckets];   // longest gap in ms; -1 = disconnected, 0 = no data yet
        public float[] Long = new float[Buckets];  // number of gaps over 20 ms

        public byte[] ToBytes()
        {
            var ms = new MemoryStream(); var w = new BinaryWriter(ms); var s = State;
            w.Write(Heartbeat); w.Write(Connected); w.Write(Edge); w.Write(Bluetooth);
            w.Write(s.LX); w.Write(s.LY); w.Write(s.RX); w.Write(s.RY); w.Write(s.L2); w.Write(s.R2);
            w.Write((uint)s.Buttons); w.Write(s.BatteryPercent); w.Write(s.PowerState);
            w.Write(Firmware); w.Write(Rate); w.Write(Drops); w.Write(LastError); w.Write(Head);
            w.Write(Mode); w.Write(Virtual); w.Write(Hidden);
            var msg = new byte[200]; string cut = Message.Length > 95 ? Message.Substring(0, 95) : Message;
            System.Text.Encoding.Unicode.GetBytes(cut, 0, cut.Length, msg, 0); w.Write(msg);
            foreach (var f in Gap) w.Write(f);
            foreach (var f in Long) w.Write(f);
            return ms.ToArray();
        }
        public static readonly int Size = new PadSnapshot().ToBytes().Length;
        public static PadSnapshot From(byte[] b)
        {
            var r = new BinaryReader(new MemoryStream(b)); var p = new PadSnapshot(); var s = new PadState();
            p.Heartbeat = r.ReadInt32(); p.Connected = r.ReadBoolean(); p.Edge = r.ReadBoolean(); p.Bluetooth = r.ReadBoolean();
            s.LX = r.ReadByte(); s.LY = r.ReadByte(); s.RX = r.ReadByte(); s.RY = r.ReadByte(); s.L2 = r.ReadByte(); s.R2 = r.ReadByte();
            s.Buttons = (PadButtons)r.ReadUInt32(); s.BatteryPercent = r.ReadInt32(); s.PowerState = r.ReadInt32(); p.State = s;
            p.Firmware = r.ReadInt32(); p.Rate = r.ReadSingle(); p.Drops = r.ReadInt32(); p.LastError = r.ReadInt32(); p.Head = r.ReadInt32();
            p.Mode = r.ReadInt32(); p.Virtual = r.ReadInt32(); p.Hidden = r.ReadBoolean();
            p.Message = System.Text.Encoding.Unicode.GetString(r.ReadBytes(200)).TrimEnd('\0');
            for (int i = 0; i < Buckets; i++) p.Gap[i] = r.ReadSingle();
            for (int i = 0; i < Buckets; i++) p.Long[i] = r.ReadSingle();
            return p;
        }

        // Sum of long gaps per second and longest gap over the last few seconds. False when there is too little data.
        public bool Quality(int seconds, out float longPerSecond, out float longest)
        {
            longPerSecond = 0; longest = 0; int n = 0;
            for (int i = 1; i <= seconds * 1000 / BucketMs; i++)
            {
                int k = (Head - i + Buckets * 2) % Buckets;
                if (Gap[k] <= 0) break;
                n++; longPerSecond += Long[k]; longest = Math.Max(longest, Gap[k]);
            }
            if (n < 8) return false;
            longPerSecond /= n * BucketMs / 1000f;
            return true;
        }
    }

    // Layout: int sequence (odd while writing), int stop flag, int mode, int hide, feel settings, try-it request, then the snapshot bytes.
    static class PadShare
    {
        public const int Stop = 4, Mode = 8, Hide = 12, Rumble = 16, Flags = 20, Color = 24, Bright = 28, TestNo = 32, TestId = 36, Speaker = 40, MapNo = 44, Keys = 48, Fake = 52, Watched = 56, MapBytes = 24000, Data = 64;
        public static int Map { get { return Data + PadSnapshot.Size; } } // int length, then the active button profile as JSON
        public static string Name(int parentPid) { return "Grip.Pad." + parentPid; }
        public static long Capacity { get { return Map + 4 + MapBytes; } }
    }

    static class PadEngine
    {
        static readonly object gate = new object();
        static readonly PadSnapshot snap = new PadSnapshot();
        static long lastTick; static double bucketMax; static int bucketLong, reports, readError; static bool haveInput;

        static readonly PadFeel feel = new PadFeel(); static readonly PadSound sound = new PadSound(feel);
        static PadKeyboard keyboard; static readonly PadMouse mouse = new PadMouse(); static volatile bool typingHide, typingReady; static readonly KeyHolder holder = new KeyHolder(); static readonly Remapper remap = new Remapper(holder.Set, holder.ReleaseAll);
        static volatile IVirtualPad virt; static volatile bool stopping; static volatile int wantMode; static volatile bool wantHide, expectDrop; static volatile PadButtons fake; // pressed by a test, not by a hand
        static int expectUntil;
        static readonly Dictionary<byte, byte[]> features = new Dictionary<byte, byte[]>();
        static readonly byte[] usb = new byte[64], rawUsb = new byte[64]; static long lostAt; static string devicePath, hiddenPath;
        const int KeepVirtualMs = 5 * 60 * 1000; // games keep their controller through drops shorter than this

        static double MsSince(long t) { return (Stopwatch.GetTimestamp() - t) * 1000.0 / Stopwatch.Frequency; }

        public static void Run(int parentPid)
        {
            Log.FileName = "controller.log"; // own file: two processes must not share one
            Process parent;
            try { parent = Process.GetProcessById(parentPid); } catch { return; }
            // When the app goes away, clean up (unhide, unplug) before leaving.
            var watch = new Thread(() => { try { parent.WaitForExit(); } catch { } stopping = true; Thread.Sleep(15000); Environment.Exit(0); });
            watch.IsBackground = true; watch.Start();

            using (var map = MemoryMappedFile.OpenExisting(PadShare.Name(parentPid)))
            using (var v = map.CreateViewAccessor(0, PadShare.Capacity))
            {
                Log.Write("controller process started"); 
                try { Native.SetProcessDPIAware(); } catch { }
                using (var sg = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) Theme.Scale = sg.DpiX / 96f * Theme.Zoom;
                keyboard = new PadKeyboard { Tick = sound.Tick }; remap.KeyboardPressed = keyboard.Toggle; mouse.Tick = sound.Tick; holder.MousePressed = mouse.Toggle;
                VoiceMic.Listening = () => sound.MicWanted; VoiceMic.KeyboardOpen = () => keyboard.IsOpen;
                // Steam turns the real controller into arrow keys and Enter. While typing it is hidden from Steam (with a game mode on, it already is).
                keyboard.Opened = () => { typingReady = false; typingHide = wantMode == 0 && SteamRuns(); }; keyboard.Closed = () => typingHide = false;
                keyboard.Ready = () => { if (!typingHide) return true; lock (gate) return typingReady && snap.Connected; };
                wantMode = v.ReadInt32(PadShare.Mode); wantHide = v.ReadInt32(PadShare.Hide) != 0;
                var manager = new Thread(ManageVirtual); manager.IsBackground = true; manager.Name = "virtual-pad"; manager.Start();
                DualSenseDevice dev = null; int seq = 0; long nextOpen = 0; string lastWhy = null;
                int mapSeen = 0, testSeen = v.ReadInt32(PadShare.TestNo); var clock = Stopwatch.StartNew(); long nextBucket = PadSnapshot.BucketMs, nextPublish = 0;
                while (!stopping && v.ReadInt32(PadShare.Stop) == 0)
                {
                    wantMode = v.ReadInt32(PadShare.Mode); wantHide = v.ReadInt32(PadShare.Hide) != 0;
                    int fl = v.ReadInt32(PadShare.Flags);
                    feel.Apply(new FeelSettings { Rumble = v.ReadInt32(PadShare.Rumble), Triggers = (fl & 1) != 0, GameLight = (fl & 2) != 0, Color = v.ReadInt32(PadShare.Color), Bright = v.ReadInt32(PadShare.Bright) });
                    fake = (PadButtons)v.ReadInt32(PadShare.Fake); bool micSafe; lock (gate) micSafe = snap.Hidden && snap.Connected; // Steam reads microphone packets as button presses, so never while it can see the real controller
                    sound.MicAllowed = micSafe && (v.ReadInt32(PadShare.Flags) & 4) == 0; remap.KeysAllowed = v.ReadInt32(PadShare.Keys) != 0;
                    int mn = v.ReadInt32(PadShare.MapNo);
                    if (mn != mapSeen)
                        try
                        {
                            int len = Math.Max(0, Math.Min(PadShare.MapBytes, v.ReadInt32(PadShare.Map))); var js = new byte[len]; v.ReadArray(PadShare.Map + 4, js, 0, len);
                            remap.Use(len == 0 ? null : new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<PadProfile>(System.Text.Encoding.UTF8.GetString(js))); mapSeen = mn;
                        }
                        catch (Exception ex) { mapSeen = mn; Log.Write("button profile not usable: " + ex.Message); }
                    int tn = v.ReadInt32(PadShare.TestNo); if (tn != testSeen) { testSeen = tn; int id = v.ReadInt32(PadShare.TestId); if (id == 100) keyboard.Toggle(); else if (id == 101) feel.LightLab(); else if (id == 102) keyboard.Voice(); else if (id == 103) mouse.Toggle(); else if (id <= 5) { sound.Sample(0); feel.Test(id); } else { feel.Test(0); sound.Sample(id - 5); } }
                    sound.Set(v.ReadInt32(PadShare.Rumble), v.ReadInt32(PadShare.Speaker));
                    long now = clock.ElapsedMilliseconds;
                    if (dev == null && now >= nextOpen)
                    {
                        nextOpen = now + 500; string why;
                        dev = DualSenseDevice.Open(out why);
                        if (dev != null)
                        {
                            int e; dev.GetFeature(0x05, out e); // switches Bluetooth to full reports
                            int e2; var fw = dev.GetFeature(0x20, out e2);
                            lock (gate)
                            {
                                snap.Edge = dev.Pid == DualSenseDevice.PID_EDGE; snap.Bluetooth = dev.Bluetooth;
                                snap.Firmware = fw != null && fw.Length > 45 ? BitConverter.ToUInt16(fw, 44) : 0;
                                features.Clear();
                                foreach (byte id in new byte[] { 0x05, 0x09, 0x20 })
                                {
                                    int fe; var f = dev.GetFeature(id, out fe); if (f == null) continue;
                                    int n = id == 0x05 ? 41 : id == 0x09 ? 20 : 64; var cut = new byte[n]; Buffer.BlockCopy(f, 0, cut, 0, n);
                                    if (dev.Bluetooth) Array.Clear(cut, n - 4, 4); // Bluetooth checksum, not present on USB
                                    features[id] = cut;
                                }
                                devicePath = dev.Path;
                                haveInput = false; readError = 0; lastTick = Stopwatch.GetTimestamp(); bucketMax = 0; bucketLong = 0; reports = 0;
                            }
                            remap.Reset(); StartReader(dev); feel.Attach(dev); sound.Attach(dev); lastWhy = null;
                        }
                        else if (why != lastWhy) { Log.Write(why); lastWhy = why; }
                    }
                    if (dev != null)
                    {
                        int err; bool was, silent;
                        lock (gate) { err = readError; silent = MsSince(lastTick) > 3000; was = snap.Connected; if (haveInput && !was) snap.Connected = true; }
                        if (!was && haveInput) Log.Write("connected over " + (dev.Bluetooth ? "Bluetooth" : "USB"));
                        if (err != 0 || silent)
                        {
                            Log.Write((was ? "connection lost: " : "opened but no input: ") + (err != 0 ? "Windows error " + err : "no input for 3 s"));
                            feel.Detach(); sound.LinkLost(); sound.Detach(); holder.ReleaseAll(); var dead = dev; dev = null; dead.Dispose();
                            lock (gate) { if (was && !expectDrop) snap.Drops++; expectDrop = false; snap.LastError = err; snap.Connected = false; haveInput = false; snap.Rate = 0; snap.State = new PadState { LX = 128, LY = 128, RX = 128, RY = 128 }; lostAt = Stopwatch.GetTimestamp(); }
                            var vp = virt; if (vp != null) { VirtualDualSense.Neutral(usb); vp.Submit(usb, snap.State); } // let go of everything
                            nextOpen = now + 500;
                        }
                    }
                    if (now >= nextBucket)
                    {
                        nextBucket = now + PadSnapshot.BucketMs;
                        lock (gate)
                        {
                            double open = snap.Connected ? MsSince(lastTick) : 0;
                            snap.Gap[snap.Head] = snap.Connected ? (float)Math.Max(1, Math.Max(bucketMax, open)) : -1;
                            snap.Long[snap.Head] = bucketLong;
                            snap.Head = (snap.Head + 1) % PadSnapshot.Buckets;
                            if (snap.Connected) { float r = reports * 1000f / PadSnapshot.BucketMs; snap.Rate = snap.Rate <= 0 ? r : snap.Rate * 0.85f + r * 0.15f; }
                            bucketMax = 0; bucketLong = 0; reports = 0;
                        }
                    }
                    bool watched = Environment.TickCount - v.ReadInt32(PadShare.Watched) < 1000;
                    if (!watched && now < nextPublish) { Thread.Sleep(15); continue; }
                    nextPublish = now + 200;
                    byte[] bytes;
                    lock (gate) { snap.Heartbeat = Environment.TickCount; bytes = snap.ToBytes(); }
                    v.Write(0, ++seq); Thread.MemoryBarrier();
                    v.WriteArray(PadShare.Data, bytes, 0, bytes.Length); Thread.MemoryBarrier();
                    v.Write(0, ++seq);
                    Thread.Sleep(5);
                }
                stopping = true; holder.ReleaseAll(); keyboard.Stop(); mouse.Stop(); manager.Join(12000); sound.Stop(); feel.Stop();
                if (dev != null) dev.Dispose();
                Log.Write("controller process stopped");
            }
            Environment.Exit(0);
        }

        static bool SteamRuns() { var p = Process.GetProcessesByName("steam"); foreach (var x in p) x.Dispose(); return p.Length > 0; }
        static string Rival()
        {
            foreach (var p in Process.GetProcesses())
                using (p) foreach (var n in new[] { "opends", "DS4Windows", "DSX", "DualSenseX" })
                    if (string.Equals(p.ProcessName, n, StringComparison.OrdinalIgnoreCase)) return p.ProcessName;
            return null;
        }
        static void Status(int state, string msg) { lock (gate) { if (msg != "" && msg != snap.Message) Log.Write(msg); snap.Virtual = state; snap.Message = msg; snap.Mode = wantMode; } }

        // Release everything before unplugging: Steam would otherwise keep the keys down that it pressed for those buttons.
        static void LetGo(IVirtualPad p)
        {
            var n = new byte[64]; VirtualDualSense.Neutral(n);
            try { p.Submit(n, new PadState { LX = 128, LY = 128, RX = 128, RY = 128 }); } catch { }
            Thread.Sleep(80);
        }
        static bool hidForTyping;
        static void Restart(string id)
        {
            expectDrop = true; string o; int e = Cli.Run("pnputil.exe", "/restart-device \"" + id + "\"", 10000, out o);
            Log.Write("restart of the real controller: " + e + " " + o.Replace("\r\n", " ")); expectUntil = Environment.TickCount + 5000;
        }

        // Own thread: plugging in, hiding and unplugging can take seconds and must not hold up input.
        static void ManageVirtual()
        {
            int have = 0; long retry = 0; var clock = Stopwatch.StartNew();
            try { PadHide.Restore(); } catch (Exception ex) { Log.Write("unhide failed: " + ex.Message); } // left over from a crash; can be slow, so not in the way of input
            while (!stopping)
            {
                try
                {
                    if (expectDrop && expectUntil != 0 && Environment.TickCount - expectUntil > 0) { expectDrop = false; expectUntil = 0; }
                    int want = wantMode; bool on, gone; string path;
                    lock (gate) { on = snap.Connected; path = devicePath; gone = !on && (lostAt == 0 || MsSince(lostAt) > KeepVirtualMs); }
                    if (virt != null && (want != have || gone || !virt.Alive))
                    {
                        Log.Write(want != have ? "game controller unplugged" : gone ? "controller away for 5 minutes, unplugging it for games" : "virtual controller stopped working");
                        var old = virt; virt = null; LetGo(old); old.Dispose(); have = 0; feel.Release();
                    }
                    if (hiddenPath != null && !typingHide && (want == 0 || !wantHide))
                    {
                        string back = PadHide.InstanceOf(hiddenPath); sound.MicAllowed = false; lock (gate) snap.Hidden = false; for (int i = 0; i < 40 && sound.MicIsOn; i++) Thread.Sleep(10); PadHide.Restore(); hiddenPath = null; lock (gate) snap.Hidden = false; Log.Write("real controller visible again");
                        if (hidForTyping) { hidForTyping = false; Restart(back); } // so Steam and games find it again
                    }
                    if (want == 0) Status(0, "");
                    else if (virt == null && !on) Status(0, "");
                    else if (virt == null && clock.ElapsedMilliseconds >= retry)
                    {
                        retry = clock.ElapsedMilliseconds + 3000; string rival = Rival();
                        if (rival != null) Status(3, "Close " + rival + " first. Only one controller tool can run at a time.");
                        else
                        {
                            Status(1, "");
                            IVirtualPad made; Dictionary<byte, byte[]> f; lock (gate) f = new Dictionary<byte, byte[]>(features);
                            if (want == 1) { var before = AudioGuard.Defaults(); AudioGuard.Watch(before, 12000); made = new VirtualDualSense(f, feel.Game, sound); } else made = new XboxPad(feel.Motors);
                            have = want; virt = made; feel.Start(); Status(2, ""); Log.Write("games now see " + (want == 1 ? "a DualSense" : "an Xbox controller"));
                        }
                    }
                    if ((virt != null && wantHide || typingHide) && on && path != null && path != hiddenPath)
                    {
                        string id = PadHide.InstanceOf(path); bool typing = virt == null || !wantHide; bool isNew = PadHide.Hide(id, System.Windows.Forms.Application.ExecutablePath);
                        hiddenPath = path; if (typing) hidForTyping = true; else Status(2, ""); lock (gate) snap.Hidden = true; Log.Write("real controller hidden " + (typing ? "while typing" : "from games"));
                        if (isNew) Restart(id); // programs such as Steam may already hold it open; restarting makes them let go
                    }
                    if (typingHide && !typingReady && hiddenPath != null) typingReady = true;
                }
                catch (Exception ex) { Status(3, ex.Message); retry = clock.ElapsedMilliseconds + 5000; }
                Thread.Sleep(100);
            }
            var last = virt; virt = null;
            try { if (last != null) { LetGo(last); last.Dispose(); } } catch { }
            sound.MicAllowed = false; for (int i = 0; i < 40 && sound.MicIsOn; i++) Thread.Sleep(10);
            try { PadHide.Restore(); } catch { }
        }

        static void StartReader(DualSenseDevice dev)
        {
            var t = new Thread(() =>
            {
                var b = new byte[Math.Max(dev.InLen, 78)]; bool first = true;
                while (true)
                {
                    int e = dev.Read(b);
                    if (e != 0) { lock (gate) if (readError == 0) readError = e; return; }
                    if (dev.Bluetooth && b[0] == 0x31 && (b[1] & 15) == 2) { if (Crc32.Check(b, 78, 0xA1)) sound.Mic.Packet(b); continue; }
                    PadState s;
                    if (!dev.Parse(b, out s) || dev.Bluetooth && !Crc32.Check(b, 78, 0xA1)) continue;
                    lock (gate)
                    {
                        double gap = MsSince(lastTick); lastTick = Stopwatch.GetTimestamp();
                        if (!first) { if (gap > bucketMax) bucketMax = gap; if (gap > 20) bucketLong++; }
                        first = false; reports++; snap.State = s; haveInput = true;
                    }
                    sound.Headphones = (b[dev.Bluetooth ? 55 : 54] & 1) != 0;
                    var vp = virt;
                    s.Buttons |= fake; holder.Beat();
                    dev.ToUsb(b, usb); Buffer.BlockCopy(usb, 0, rawUsb, 0, 64); feel.Watch(usb, s, vp == null); remap.GamesUseIt = vp != null; var raw = s; bool typing = keyboard != null && keyboard.IsOpen; remap.Busy = typing || mouse.On; // both work with the real buttons, whatever they are mapped to
                    remap.Apply(usb, ref s, Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency); // the window keeps showing the real buttons
                    bool took = keyboard != null && keyboard.Take(raw); if (mouse.Take(raw, rawUsb, typing)) took = true;
                    if (took) { VirtualDualSense.Neutral(usb); s = new PadState { LX = 128, LY = 128, RX = 128, RY = 128 }; }
                    if (vp != null) vp.Submit(usb, s);
                }
            });
            t.IsBackground = true; t.Priority = ThreadPriority.Highest; t.Name = "pad-reader"; t.Start();
        }
    }

    // UI side: starts the engine, restarts it if it dies, reads its state.
    class PadClient : IDisposable
    {
        readonly int pid = Process.GetCurrentProcess().Id;
        MemoryMappedFile map; MemoryMappedViewAccessor view; Process proc; int startedAt;
        readonly byte[] buf = new byte[PadSnapshot.Size];

        int mode; bool hide; FeelSettings feel; int tests, speaker;
        public void Set(int mode, bool hide, FeelSettings f, int speaker)
        {
            this.speaker = speaker; this.mode = mode; this.hide = hide; feel = f; if (view == null) return;
            view.Write(PadShare.Rumble, f.Rumble); view.Write(PadShare.Speaker, speaker); view.Write(PadShare.Flags, (f.Triggers ? 1 : 0) | (f.GameLight ? 2 : 0) | (f.NoMic ? 4 : 0)); view.Write(PadShare.Color, f.Color); view.Write(PadShare.Bright, f.Bright);
            view.Write(PadShare.Hide, hide ? 1 : 0); view.Write(PadShare.Mode, mode);
        }
        string profile = ""; bool keys = true; int maps;
        public void SetProfile(string json, bool allowKeys)
        {
            if (view != null && allowKeys != keys) view.Write(PadShare.Keys, allowKeys ? 1 : 0); keys = allowKeys;
            if (json == profile) return; profile = json; SendMap();
        }
        void SendMap()
        {
            if (view == null) return; var b = System.Text.Encoding.UTF8.GetBytes(profile); if (b.Length > PadShare.MapBytes) { Log.Write("button profile too large"); return; }
            view.WriteArray(PadShare.Map + 4, b, 0, b.Length); view.Write(PadShare.Map, b.Length); Thread.MemoryBarrier(); view.Write(PadShare.MapNo, ++maps);
        }
        public void Press(PadButtons b) { if (view != null) view.Write(PadShare.Fake, (int)b); }
        public void Test(int id) { if (view == null) return; view.Write(PadShare.TestId, id); Thread.MemoryBarrier(); view.Write(PadShare.TestNo, ++tests); }

        public void Start()
        {
            if (map == null) { map = MemoryMappedFile.CreateOrOpen(PadShare.Name(pid), PadShare.Capacity); view = map.CreateViewAccessor(0, PadShare.Capacity); }
            view.Write(PadShare.Stop, 0); Set(mode, hide, feel, speaker); view.Write(PadShare.Keys, keys ? 1 : 0); SendMap();
            startedAt = Environment.TickCount;
            try { proc = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--pad-engine " + pid) { UseShellExecute = false }); }
            catch (Exception ex) { Log.Write("controller process did not start: " + ex.Message); }
        }

        public string Describe() { try { return proc == null ? "not started" : proc.HasExited ? "exited with " + proc.ExitCode : "running as " + proc.Id; } catch (Exception ex) { return ex.Message; } }

        // Restarts the engine if it died; called every 2 s even when no window is open.
        public void Check() { if (view != null && (proc == null || proc.HasExited) && Environment.TickCount - startedAt > 2000) { Log.Write("controller process ended, restarting it"); Start(); } }

        // Null while the engine is not delivering.
        public PadSnapshot Read()
        {
            if (view == null) return null;
            if (proc == null || proc.HasExited) { Check(); return null; }
            view.Write(PadShare.Watched, Environment.TickCount);
            for (int i = 0; i < 5; i++)
            {
                int a = view.ReadInt32(0); Thread.MemoryBarrier();
                if (a == 0) return null;
                if ((a & 1) != 0) { Thread.Yield(); continue; }
                view.ReadArray(PadShare.Data, buf, 0, buf.Length); Thread.MemoryBarrier();
                if (view.ReadInt32(0) != a) continue;
                var s = PadSnapshot.From(buf);
                return Environment.TickCount - s.Heartbeat > 2000 ? null : s;
            }
            return null;
        }

        public void Dispose()
        {
            if (view == null) return;
            view.Write(PadShare.Stop, 1);
            try { if (proc != null && !proc.HasExited && !proc.WaitForExit(mode == 0 ? 1500 : 12000)) proc.Kill(); } catch { }
            view.Dispose(); map.Dispose(); view = null; map = null; proc = null;
        }
    }
}
