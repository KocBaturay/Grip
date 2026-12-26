// Detailed haptics and the controller's speaker over Bluetooth.
// Games play 4-channel audio to a DualSense: 1+2 are the speaker, 3+4 drive the left and right grip.
// Every 10.667 ms: 512 frames at 48 kHz become 32 haptic frames at 3 kHz (8 bit) and one 10 ms Opus frame.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Grip
{
    class PadSound
    {
        [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
        [DllImport("libopus-0.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr opus_encoder_create(int fs, int ch, int app, out int err);
        [DllImport("libopus-0.dll", CallingConvention = CallingConvention.Cdecl)] static extern int opus_encoder_ctl(IntPtr e, int req, int val);
        [DllImport("libopus-0.dll", CallingConvention = CallingConvention.Cdecl)] static extern int opus_encode(IntPtr e, short[] pcm, int frames, byte[] o, int max);

        const int In = 512, HOut = 32, SOut = 480, Taps = 96, Dec = 16;
        const double PeriodMs = 512 / 48.0;
        const int PrimeFrames = 960, MaxFrames = 48 * 70;   // start with 20 ms in hand, never fall more than 70 ms behind
        const byte Buffer = 0x20;                           // controller side buffer: about 40 ms delay, rides out short radio gaps
        const int TailMs = 5000;                            // keep the stream warm this long after the last sound

        readonly PadFeel feel; readonly object gate = new object();
        readonly short[] ring = new short[48000 * 4]; int rd, count; bool primed;
        DualSenseDevice dev; IntPtr enc;
        volatile int strength = 100, volume = 70; public volatile bool Headphones; volatile bool stop;
        int sample; double sampleT; Random rnd = new Random();
        public int Sent, Failed, Late, Gaps, SlowWrites; public bool SpeakerReady { get { return enc != IntPtr.Zero; } }

        public PadSound(PadFeel feel)
        {
            this.feel = feel; timeBeginPeriod(1);
            try
            {
                if (LoadLibrary(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "libopus-0.dll")) != IntPtr.Zero)
                {
                    int err; enc = opus_encoder_create(48000, 2, 2049, out err);
                    Mic.Init(); if (enc != IntPtr.Zero) { opus_encoder_ctl(enc, 4002, 160000); opus_encoder_ctl(enc, 4006, 0); opus_encoder_ctl(enc, 4010, 0); }
                }
                else Log.Write("libopus-0.dll is missing, the controller speaker stays off");
            }
            catch (Exception ex) { Log.Write("speaker not available: " + ex.Message); }
            MakeFilter();
            var t = new Thread(Loop); t.IsBackground = true; t.Priority = ThreadPriority.Highest; t.Name = "pad-sound"; t.Start();
        }

        public void Set(int strengthPct, int volumePct) { strength = strengthPct; volume = volumePct; }
        public void Attach(DualSenseDevice d) { lock (gate) { dev = d.Bluetooth ? d : null; micSent = false; } }
        public void Detach() { lock (gate) dev = null; }
        // 1 water, 2 sand, 3 metal, 4 speaker chime
        public void Sample(int id) { lock (gate) { sample = id; sampleT = 0; phase.Clear(); } }
        // Microphone: wanted while a program listens to the virtual one, unless switched off or found to break the connection.
        public readonly PadMic Mic = new PadMic(); public volatile bool MicWanted, MicAllowed = true, MicBlocked; volatile bool micSent; int micSince;
        public void MicListen(bool on) { if (on == MicWanted) return; if (on) Mic.Reset(); else Mic.Report(); MicWanted = on; }
        // A connection that breaks right after switching the microphone on is not worth it.
        public void LinkLost() { if (micSent && Environment.TickCount - micSince < 3000) { MicBlocked = true; Log.Write("the connection broke right after the microphone was switched on, leaving it off until Grip restarts"); } micSent = false; }
        public bool MicIsOn { get { return micSent; } }
        bool MicOn { get { return MicWanted && MicAllowed && !MicBlocked; } }
        void SwitchMic(DualSenseDevice d)
        {
            bool on = MicOn; if (on == micSent) return;
#if TEST
            if (Environment.GetEnvironmentVariable("GRIP_TEST_WAV") != null) { micSent = false; feel.MicLight(on); return; } // never switch the real one on in tests
#endif
            var r = new byte[142]; r[0] = 0x32; r[1] = d.NextSeq(); r[2] = 0x91; r[3] = 7; r[4] = (byte)(on ? 0xFF : 0xFE); for (int i = 5; i < 10; i++) r[i] = Buffer; r[10] = counter++; Crc32.Seal(r, 0xA2);
            int e; try { e = d.Write(r); } catch (ObjectDisposedException) { e = 6; }
            if (e == 0) { micSent = on; micSince = Environment.TickCount; feel.MicLight(on); Log.Write("controller microphone " + (on ? "on" : "off")); }
        }
        volatile int tick;
        public void Tick(int amount) { tick = amount; }   // one small tap in both grips
        public void Clear() { lock (gate) { count = 0; primed = false; sample = 0; } }

        // Interleaved 16-bit 4-channel audio from the virtual sound card.
        public void Push(byte[] pcm, int bytes, bool mute)
        {
            int n = bytes / 8;
            lock (gate)
            {
                for (int i = 0; i < n; i++)
                    for (int c = 0; c < 4; c++)
                        ring[((rd + count + i) % 48000) * 4 + c] = mute && c < 2 ? (short)0 : (short)(pcm[i * 8 + c * 2] | pcm[i * 8 + c * 2 + 1] << 8);
                count += n;
                if (count > MaxFrames) { int drop = count - PrimeFrames; rd = (rd + drop) % 48000; count -= drop; Late++; }
            }
        }

        // ---- 48 kHz -> 3 kHz with a low-pass at 1.2 kHz
        static double[] fir; readonly double[] hist = new double[(Taps + In) * 2];
        static void MakeFilter()
        {
            var f = new double[Taps]; double sum = 0;
            for (int i = 0; i < Taps; i++)
            {
                double x = i - (Taps - 1) / 2.0, fc = 1200.0 / 48000;
                f[i] = Math.Sin(2 * Math.PI * fc * x) / (Math.PI * x) * (0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (Taps - 1))); sum += f[i];
            }
            for (int i = 0; i < Taps; i++) f[i] /= sum; fir = f;
        }

        // ---- built-in footsteps, six steps alternating left and right
        readonly Dictionary<int, double> phase = new Dictionary<int, double>(); double lp1, lp2, hp1, grain;
        const double StepS = 0.52;
        double Osc(int id, double hz) { double p; phase.TryGetValue(id, out p); p += hz / 3000; phase[id] = p; return Math.Sin(2 * Math.PI * p); }
        double Texture(int id, double t)
        {
            double n = rnd.NextDouble() * 2 - 1;
            if (id == 1) // water: soft low push, then a slow rolling swash
            {
                lp1 += 0.16 * (n - lp1); lp2 += 0.16 * (lp1 - lp2);
                double push = Math.Exp(-t / 0.05) * Osc(1, 55) * 45;
                double env = Math.Min(1, t / 0.06) * Math.Exp(-Math.Max(0, t - 0.06) / 0.14), roll = 0.6 + 0.4 * Math.Sin(2 * Math.PI * 9 * t);
                return push + env * roll * lp2 * 330;
            }
            if (id == 2) // sand: dense fine grains that fade as the foot settles
            {
                double density = 0.4 * Math.Exp(-t / 0.13); if (rnd.NextDouble() < density) grain = (rnd.Next(2) * 2 - 1) * (70 + 57 * rnd.NextDouble());
                double v = grain; grain *= 0.72; double y = v - hp1; hp1 += 0.12 * (v - hp1); // grains long enough for the grips to follow
                return y * 0.42 * Math.Min(1, t / 0.008) + Math.Exp(-t / 0.03) * Osc(1, 70) * 30;
            }
            // metal: hard heel click, ringing plate, lighter toe click
            double click = t < 0.0025 ? 120 : 0, toe = t > 0.085 && t < 0.0875 ? 70 : 0;
            double ring1 = Math.Exp(-t / 0.075) * (Osc(1, 235) * 62 + Osc(2, 392) * 34), ring2 = t > 0.085 ? Math.Exp(-(t - 0.085) / 0.05) * Osc(3, 310) * 34 : 0;
            return click + toe + ring1 + ring2;
        }
        void AddTexture(double[] h, int id)
        {
            for (int i = 0; i < HOut; i++, sampleT += 1 / 3000.0)
            {
                int step = (int)(sampleT / StepS); if (step >= 38) { sample = 0; return; }
                double v = Texture(id, sampleT - step * StepS); int foot = step & 1;
                h[i * 2 + foot] += v; h[i * 2 + 1 - foot] += v * 0.22;
            }
        }
        void AddChime(double[] s)
        {
            double[] notes = { 659.3, 784.0, 1046.5 };
            for (int i = 0; i < In; i++, sampleT += 1 / 48000.0)
            {
                if (sampleT > 1.3) { sample = 0; return; }
                double v = 0; for (int k = 0; k < 3; k++) { double t = sampleT - k * 0.14; if (t > 0) v += Math.Sin(2 * Math.PI * notes[k] * t) * Math.Exp(-t / 0.28) * Math.Min(1, t / 0.004); }
                s[i] += v * 8000;
            }
        }

        // ---- ordinary vibration while detailed haptics play: the motors' job is mixed into the stream
        double mL, mR;
        static sbyte Clip(double v) { return (sbyte)Math.Max(-127, Math.Min(127, Math.Round(v))); }

        int idle; byte counter; bool streaming; long lastHaptic, lastSpeaker;
        void Loop()
        {
            var clock = Stopwatch.StartNew(); double next = 0; var block = new short[In * 4];
            var h = new double[HOut * 2]; var mono = new double[In]; var pcm = new short[SOut * 2]; var opus = new byte[200]; var hb = new byte[64];
            while (!stop)
            {
                double wait = next - clock.Elapsed.TotalMilliseconds;
                if (wait > 0) { Thread.Sleep(wait > 1.5 ? Math.Max(1, (int)wait - 1) : 0); continue; }
                if (wait < -100) next = clock.Elapsed.TotalMilliseconds; // after a stall, go on from now instead of bursting
                next += PeriodMs;

                DualSenseDevice d; int smp; bool have = false;
                lock (gate)
                {
                    d = dev; smp = sample;
                    if (!primed && count >= PrimeFrames) primed = true;
                    if (primed && count >= In) { for (int i = 0; i < In * 4; i++) block[i] = ring[(rd * 4 + i) % ring.Length]; rd = (rd + In) % 48000; count -= In; have = true; }
                    else if (primed && count < In) { primed = false; Gaps++; }
                }
                if (!have) Array.Clear(block, 0, block.Length);
                if (d == null) { if (streaming) { streaming = false; feel.Haptics(false); } continue; }
                SwitchMic(d);

                // nothing to play and nothing left in the filter: no work
                if (have || smp != 0 || tick > 0) idle = 0; else if (!streaming && ++idle > 3) { feel.Haptics(false); idle = 4; continue; }

                // haptics
                Array.Copy(hist, In * 2, hist, 0, Taps * 2);
                for (int i = 0; i < In; i++) { hist[(Taps + i) * 2] = block[i * 4 + 2]; hist[(Taps + i) * 2 + 1] = block[i * 4 + 3]; }
                for (int o = 0; o < HOut; o++)
                    for (int c = 0; c < 2; c++) { double a = 0; int b = (o + 1) * Dec; for (int k = 0; k < Taps; k++) a += fir[k] * hist[(b + k) * 2 + c]; h[o * 2 + c] = a / 256; }
                if (smp >= 1 && smp <= 3) AddTexture(h, smp);
                int tk = tick; if (tk > 0) { tick = 0; for (int i = 0; i < HOut; i++) { double v = tk * Math.Exp(-i / 9.0) * Math.Sin(2 * Math.PI * 190 * i / 3000.0); h[i * 2] += v; h[i * 2 + 1] += v; } }
                bool felt = false; foreach (var v in h) if (Math.Abs(v) >= 0.5) { felt = true; break; }

                // speaker
                bool heard = false; for (int i = 0; i < In; i++) { mono[i] = (block[i * 4] + block[i * 4 + 1]) / 2.0; if (Math.Abs(mono[i]) > 6) heard = true; }
                if (smp == 4) { AddChime(mono); heard = true; }
                if (enc == IntPtr.Zero || volume == 0) heard = false;

                long now = clock.ElapsedMilliseconds;
                if (felt) lastHaptic = now; if (heard) lastSpeaker = now;
                bool run = felt || heard || streaming && now - Math.Max(lastHaptic, lastSpeaker) < TailMs, speaker = heard || streaming && lastSpeaker > 0 && now - lastSpeaker < TailMs;
                // detailed haptics and ordinary vibration are two modes of the controller
                bool hold = felt || lastHaptic > 0 && now - lastHaptic < 400; feel.Haptics(hold);
                if (!run) { streaming = false; continue; }
                if (!streaming) { streaming = true; counter = 0; }

                if (hold)
                {
                    int big, small; feel.GetMotors(out big, out small);
                    if (big + small > 0) for (int i = 0; i < HOut; i++) { mL += 62 / 3000.0; mR += 170 / 3000.0; h[i * 2] += Math.Sin(2 * Math.PI * mL) * big * 0.4; h[i * 2 + 1] += Math.Sin(2 * Math.PI * mR) * small * 0.3; }
                }
                double g = strength / 100.0; for (int i = 0; i < 64; i++) hb[i] = (byte)Clip(h[i] * g);

                byte[] r;
                if (speaker)
                {
                    double vg = volume / 100.0;
                    for (int i = 0; i < SOut; i++) // 512 -> 480 frames: the controller plays one 480-frame packet per report
                    {
                        double x = i * (In / (double)SOut); int k = (int)x; double a = mono[k], b = k + 1 < In ? mono[k + 1] : mono[In - 1];
                        short v = (short)Math.Max(-32767, Math.Min(32767, (a + (b - a) * (x - k)) * vg)); pcm[i * 2] = pcm[i * 2 + 1] = v;
                    }
                    int n = opus_encode(enc, pcm, SOut, opus, 200); if (n != 200) { Failed++; continue; }
                    r = new byte[398]; r[0] = 0x36; Header(r, d); r[11] = 0x90; r[12] = 0x3F;
                    r[13] = 0x20 | 0x80 | 0x10; r[14] = 0x80; r[13 + 4] = 80; r[13 + 5] = 100; r[13 + 7] = (byte)(Headphones ? 0x00 : 0x30); r[13 + 37] = 2; // volumes, route, gain
                    if (!hold) feel.FillRumble(r, 13);  // otherwise no vibration flags: that keeps detailed haptics on
                    r[76] = 0x92; r[77] = 64; System.Buffer.BlockCopy(hb, 0, r, 78, 64);
                    r[142] = (byte)(Headphones ? 0x96 : 0x93); r[143] = 200; System.Buffer.BlockCopy(opus, 0, r, 144, 200);
                }
                else { r = new byte[142]; r[0] = 0x32; Header(r, d); r[11] = 0x92; r[12] = 64; System.Buffer.BlockCopy(hb, 0, r, 13, 64); }
                Crc32.Seal(r, 0xA2);
                long w0 = clock.ElapsedMilliseconds; int e; try { e = d.Write(r); } catch (ObjectDisposedException) { e = 6; }
                if (clock.ElapsedMilliseconds - w0 > 40) SlowWrites++;   // Bluetooth could not keep up
                if (e == 0) Sent++; else Failed++;
            }
        }
        void Header(byte[] r, DualSenseDevice d) { r[1] = d.NextSeq(); r[2] = 0x91; r[3] = 7; r[4] = (byte)(micSent ? 0xFF : 0xFE); for (int i = 5; i < 10; i++) r[i] = Buffer; r[10] = counter++; }
        // One line per game session: tells apart Bluetooth trouble (slow, failed) from trouble on the PC (gaps, skips).
        public void Report()
        {
            if (Sent + Failed > 0) Log.Write("haptics and speaker: " + Sent + " packets sent, " + Failed + " failed, " + SlowWrites + " slow, " + Gaps + " gaps, " + Late + " skips");
            Sent = Failed = SlowWrites = Gaps = Late = 0;
        }
        public void Stop() { stop = true; Report(); }
    }

    // Plugging in a sound card can make Windows switch to it. Puts the user's own default devices back.
    static class AudioGuard
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out ICollection list); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICollection { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IDevice d); }
        [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid Id; public int Pid; }
        [StructLayout(LayoutKind.Sequential)] struct PropVar { public short Type; public short a, b, c; public IntPtr P, Q; }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStore { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetAt(int i, out PropKey k); [PreserveSig] int GetValue(ref PropKey k, out PropVar v); }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVar v);
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, out IntPtr o); [PreserveSig] int OpenPropertyStore(int mode, out IStore store); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyClient { }
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicy { void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j(); [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }

        // Id of the active microphone with this text in its name.
        public static string FindMic(string text)
        {
            try
            {
                ICollection list; int n; if (((IEnumerator)new Enumerator()).EnumAudioEndpoints(1, 1, out list) != 0 || list.GetCount(out n) != 0) return null;
                for (int i = 0; i < n; i++)
                {
                    IDevice d; IStore s; if (list.Item(i, out d) != 0 || d.OpenPropertyStore(0, out s) != 0) continue;
                    var key = new PropKey { Id = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Pid = 14 }; PropVar v; string name = null; // friendly name
                    if (s.GetValue(ref key, out v) == 0) { if (v.Type == 31) name = Marshal.PtrToStringUni(v.P); PropVariantClear(ref v); }
                    if (name != null && name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) { string id; d.GetId(out id); return id; }
                }
            }
            catch (Exception ex) { Log.Write("microphone list: " + ex.Message); }
            return null;
        }
        public static bool SetDefault(string id, int role) { try { return ((IPolicy)new PolicyClient()).SetDefaultEndpoint(id, role) == 0; } catch { return false; } }

        public static string[] Defaults() // render then capture, three roles each
        {
            var r = new string[6];
            try
            {
                var en = (IEnumerator)new Enumerator();
                for (int i = 0; i < 6; i++) { IDevice d; if (en.GetDefaultAudioEndpoint(i / 3, i % 3, out d) == 0 && d != null) { string id; d.GetId(out id); r[i] = id; } }
            }
            catch { }
            return r;
        }
        public static void Watch(string[] before, int ms)
        {
            var t = new Thread(() =>
            {
                var sw = Stopwatch.StartNew(); bool logged = false;
                while (sw.ElapsedMilliseconds < ms)
                {
                    Thread.Sleep(150); var now = Defaults();
                    for (int i = 0; i < 6; i++)
                        if (before[i] != null && now[i] != null && now[i] != before[i])
                            try { ((IPolicy)new PolicyClient()).SetDefaultEndpoint(before[i], i % 3); if (!logged) { logged = true; Log.Write("Windows switched its sound device to the controller, switched it back"); } }
                            catch (Exception ex) { if (!logged) { logged = true; Log.Write("could not switch the sound device back: " + ex.Message); } }
                }
            });
            t.IsBackground = true; t.Name = "audio-guard"; t.Start();
        }
    }
}
