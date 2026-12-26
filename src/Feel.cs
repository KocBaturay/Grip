// What the controller does back: vibration, adaptive triggers and light.
// Games' reports are merged into one state and sent at a steady, limited pace, so a chatty game cannot flood Bluetooth.
using System;
using System.Diagnostics;
using System.Threading;

namespace Grip
{
    struct FeelSettings
    {
        public int Rumble;          // percent
        public bool Triggers, GameLight, NoMic;
        public int Color, Bright;   // 0xRRGGBB; 0 bright, 1 medium, 2 dim
    }

    class PadFeel
    {
        // Offsets in the 47-byte output state
        const int Flag0 = 0, Flag1 = 1, MotorR = 2, MotorL = 3, MuteLed = 8, TrigR = 10, TrigL = 21, Flag2 = 38, Setup = 41, Brightness = 42, Player = 43, Red = 44;
        const byte F0Rumble = 0x03, F0TrigR = 0x04, F0TrigL = 0x08, F1Mute = 0x01, F1Light = 0x04, F1Player = 0x10, F2Bright = 0x01, F2Setup = 0x02, F2Rumble = 0x04;
        const int MinGapMs = 10;

        readonly object gate = new object(); readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly byte[] game = new byte[47];     // newest value of everything a game (or we) set
        byte due0, due1, due2;                   // what still has to be sent
        byte have0, have1, have2;                // everything ever set: sent again after a reconnect
        bool active;                             // games use our virtual controller
        FeelSettings set; DualSenseDevice dev; bool edge; int lightStep; long lastLight, lightAt;   // steps that wake the lights after connecting, 4 = ready
        bool haptics, switchBack;                // detailed haptics are playing; ordinary vibration would silence them
        int test; long testEnd; volatile bool stop;
        public int Sent, Failed;

        public PadFeel()
        {
            Off(game, TrigR); Off(game, TrigL);
            var t = new Thread(Loop); t.IsBackground = true; t.Name = "pad-feel"; t.Priority = ThreadPriority.AboveNormal; t.Start();
        }
        // Without a virtual controller, games and Steam drive the real one themselves. Any report from here would stop their
        // vibration, so the light is only refreshed while nobody plays and the motion sensor feels no motors.
        bool direct; long lastUse, lastShake; readonly int[] accel = new int[3]; PadState before; double shake;
        public void Watch(byte[] usb, PadState s, bool noVirtual)
        {
            direct = noVirtual; if (!noVirtual) return; long now = Now; int d = 0;
            for (int i = 0; i < 3; i++) { int v = (short)(usb[22 + 2 * i] | usb[23 + 2 * i] << 8); d += Math.Abs(v - accel[i]); accel[i] = v; }
            shake += (d - shake) * 0.05; if (shake > 160) lastShake = now;
            if (s.Buttons != before.Buttons || Far(s.LX, before.LX) || Far(s.LY, before.LY) || Far(s.RX, before.RX) || Far(s.RY, before.RY) || s.L2 > 8 || s.R2 > 8) { lastUse = now; before = s; }
        }
        static bool Far(byte a, byte b) { return Math.Abs(a - b) > 10; }
        bool SafeToRepeat() { return !direct || Now - lastUse > 3000 && Now - lastShake > 600; }

        static void Off(byte[] s, int o) { Array.Clear(s, o, 11); s[o] = 0x05; }
        static long Now { get { return Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency; } }

        public void Attach(DualSenseDevice d) { lock (gate) { if (haptics) switchBack = true; dev = d; edge = d.Pid == DualSenseDevice.PID_EDGE; micLight = false; due1 |= F1Mute; lightStep = 0; lightAt = 0; if (active) Resend(); else { due1 |= F1Light; due2 |= F2Bright; } } wake.Set(); }
        public void Detach() { lock (gate) dev = null; }
        void Resend() { due0 |= have0; due1 |= (byte)(have1 | F1Light); due2 |= (byte)(have2 | F2Bright); }

        public void Apply(FeelSettings s)
        {
            lock (gate)
            {
                if (s.Equals(set)) return;
                bool light = s.Color != set.Color || s.Bright != set.Bright || s.GameLight != set.GameLight;
                set = s; if (light && !active) { due1 |= F1Light; due2 |= F2Bright; }
                if (active)
                {
                if (light) { have1 &= unchecked((byte)~F1Light); have2 &= unchecked((byte)~F2Bright); due1 |= F1Light; due2 |= F2Bright; } // the user's choice shows at once and stays until the game changes its own
                due0 |= F0TrigR | F0TrigL; due0 |= (byte)(have0 & F0Rumble); due2 |= (byte)(have2 & F2Rumble);
                }
            }
            wake.Set();
        }

        // A game's output report 0x02 (report id + 47 bytes). Fields without their flag are left alone, as on a real pad.
        public void Game(byte[] r)
        {
            if (r.Length < 48) return;
            lock (gate)
            {
                byte f0 = r[1], f1 = r[2], f2 = r[1 + Flag2];
                if ((f0 & F0Rumble) != 0 || (f2 & F2Rumble) != 0)
                {
                    game[MotorR] = r[1 + MotorR]; game[MotorL] = r[1 + MotorL];
                    due0 = (byte)(due0 & ~F0Rumble | f0 & F0Rumble); have0 = (byte)(have0 & ~F0Rumble | f0 & F0Rumble);
                    due2 = (byte)(due2 & ~F2Rumble | f2 & F2Rumble); have2 = (byte)(have2 & ~F2Rumble | f2 & F2Rumble);
                }
                if ((f0 & F0TrigR) != 0) Take(r, TrigR, 11, ref due0, ref have0, F0TrigR);
                if ((f0 & F0TrigL) != 0) Take(r, TrigL, 11, ref due0, ref have0, F0TrigL);
                if ((f1 & F1Mute) != 0) Take(r, MuteLed, 1, ref due1, ref have1, F1Mute);
                if ((f1 & F1Light) != 0) TakeLight(r, Red, 3, ref due1, ref have1, F1Light, ref seenColor);
                if ((f1 & F1Player) != 0) Take(r, Player, 1, ref due1, ref have1, F1Player);
                if ((f2 & F2Bright) != 0) TakeLight(r, Brightness, 1, ref due2, ref have2, F2Bright, ref seenBright);
            }
            wake.Set();
        }
        void Take(byte[] r, int o, int n, ref byte due, ref byte have, byte flag)
        {
            bool same = (have & flag) != 0;
            for (int i = 0; i < n; i++) { if (game[o + i] != r[1 + o + i]) same = false; game[o + i] = r[1 + o + i]; }
            have |= flag; if (!same) due |= flag; // games repeat themselves a lot; only changes go out
        }

        // Programs like Steam repeat their colour all the time; only a new one replaces what the user picked.
        bool seenColor, seenBright; long gameLightAt, startAt = -100000; int lightLogs;
        // Programs own the light only while they show something: a game may blink it, but Steam just switches it off and leaves.
        bool ProgramLight { get { return set.GameLight && (have1 & F1Light) != 0 && (game[Red] + game[Red + 1] + game[Red + 2] > 0 || Now - gameLightAt < 3000); } }
        void TakeLight(byte[] r, int o, int n, ref byte due, ref byte have, byte flag, ref bool seen)
        {
            bool same = seen; seen = true;
            for (int i = 0; i < n; i++) { if (game[o + i] != r[1 + o + i]) same = false; game[o + i] = r[1 + o + i]; }
            if (!same)
            {
                // Steam paints every controller right after it is plugged in. That is no game, so the user's colour stays.
                bool greeting = Now - startAt < 8000; if (!greeting) { have |= flag; due |= flag; }
                if (n == 3) { gameLightAt = Now; if (lightLogs++ < 12) Log.Write("a program set the light to " + game[Red].ToString("X2") + game[Red + 1].ToString("X2") + game[Red + 2].ToString("X2") + (set.GameLight && !greeting ? "" : " (ignored)")); }
            }
        }

        // Xbox style vibration: big (left) and small (right) motor.
        public void Motors(byte big, byte small)
        {
            lock (gate) { game[MotorL] = big; game[MotorR] = small; RumbleFlags(ref due0, ref due2); RumbleFlags(ref have0, ref have2); }
            wake.Set();
        }
        // The Edge uses the improved vibration switch, the plain DualSense the original one.
        void RumbleFlags(ref byte f0, ref byte f2) { if (edge) { f0 = (byte)(f0 & ~1 | 2); f2 |= F2Rumble; } else f0 |= F0Rumble; }

        // While detailed haptics play, vibration is mixed into them instead (see PadSound).
        public void Haptics(bool on)
        {
            if (on == haptics && (!on || Now - lastSwitch < 250)) return;
            lock (gate) { haptics = on; lastSwitch = Now; if (on) switchBack = true; /* repeated while playing: other programs may flip the mode */ else if (game[MotorL] + game[MotorR] > 0) RumbleFlags(ref due0, ref due2); }
            wake.Set();
        }
        long lastSwitch;
        // Vibration part of a combined speaker report, while no detailed haptics play.
        public void FillRumble(byte[] r, int o)
        {
            int b, s; GetMotors(out b, out s); int pct = Math.Max(0, Math.Min(100, set.Rumble));
            RumbleFlags(ref r[o + Flag0], ref r[o + Flag2]); r[o + MotorL] = (byte)(b * pct / 100); r[o + MotorR] = (byte)(s * pct / 100);
        }
        public void GetMotors(out int big, out int small)
        {
            lock (gate) { big = test == 1 ? 230 : test == 2 ? 0 : game[MotorL]; small = test == 1 ? 230 : test == 2 ? 90 : game[MotorR]; }
        }

        // The light under the mute button shows that the microphone is on.
        bool micLight;
        public void MicLight(bool on) { lock (gate) { micLight = on; due1 |= F1Mute; } wake.Set(); }

        public void Start() { lock (gate) { active = true; startAt = Now; Resend(); } wake.Set(); }
        // The game's controller is gone: stop the motors, release the triggers, forget what the game wanted.
        public void Release()
        {
            lock (gate)
            {
                active = false; game[MotorL] = game[MotorR] = 0; Off(game, TrigR); Off(game, TrigL);
                have0 = have1 = have2 = 0; seenColor = seenBright = false; due1 = F1Light; due2 = F2Bright; due0 = F0TrigR | F0TrigL; RumbleFlags(ref due0, ref due2);
            }
            wake.Set();
        }

        // 1 strong, 2 soft vibration; 3 resistance, 4 click, 5 vibrating triggers; 0 stops. Stays on until stopped, with a safety limit.
        public void Test(int id) { lock (gate) { if (id == 0 && test == 0) return; test = id; testEnd = Now + (id <= 2 ? 20000 : 120000); Touch(); } wake.Set(); }
        void Touch() { due0 |= F0TrigR | F0TrigL; RumbleFlags(ref due0, ref due2); }

        static void Zones(byte[] s, int o, byte mode, int from, int strength) // strength 1..8 from one of ten zones to the end
        {
            Array.Clear(s, o, 11); int zones = 0; uint force = 0;
            for (int i = from; i < 10; i++) { zones |= 1 << i; force |= (uint)(strength - 1 & 7) << (3 * i); }
            s[o] = mode; s[o + 1] = (byte)zones; s[o + 2] = (byte)(zones >> 8);
            for (int i = 0; i < 4; i++) s[o + 3 + i] = (byte)(force >> (8 * i));
        }
        public static void TriggerEffect(byte[] s, int o, int test)
        {
            if (test == 3) Zones(s, o, 0x21, 2, 6);
            else if (test == 4) { Array.Clear(s, o, 11); int z = 1 << 3 | 1 << 6; s[o] = 0x25; s[o + 1] = (byte)z; s[o + 2] = (byte)(z >> 8); s[o + 3] = 7; }
            else { Zones(s, o, 0x26, 2, 6); s[o + 9] = 25; } // 25 pulses a second
        }

        // Soft screen colours look washed out on LEDs: the app's green turns blue. These are the same colours as light.
        static int Led(int c)
        {
            switch (c)
            {
                case 0x4ADE80: return 0x00FF10; // green
                case 0x22D3EE: return 0x00B4FF; // cyan
                case 0x3B82F6: return 0x0020FF; // blue
                case 0x8B5CF6: return 0x7800FF; // violet
                case 0xEC4899: return 0xFF0050; // pink
                case 0xEF4444: return 0xFF0000; // red
                case 0xF59E0B: return 0xFF5000; // amber
                default: return c;
            }
        }

        byte[] Build(out bool any)
        {
            var s = (byte[])game.Clone(); byte f0 = due0, f1 = due1, f2 = due2; due0 = due1 = due2 = 0;
            if (haptics) { f0 = (byte)(f0 & ~F0Rumble); f2 = (byte)(f2 & ~F2Rumble); }
            any = (f0 | f1 | f2) != 0 || switchBack; switchBack = false; if (!any) return s; // a report without vibration flags switches detailed haptics on
            // The controller stops its motors on any report without vibration flags, so running vibration goes along with every report.
            if (!haptics && (test == 1 || test == 2 || test == 0 && s[MotorL] + s[MotorR] > 0))
            {
                if (test == 0 && ((have0 & F0Rumble) != 0 || (have2 & F2Rumble) != 0)) { f0 |= (byte)(have0 & F0Rumble); f2 |= (byte)(have2 & F2Rumble); } // the way the game asked for it
                else RumbleFlags(ref f0, ref f2);
            }
            if (!ProgramLight) f2 = (byte)(f2 & ~F2Bright);   // the brightness command goes out only when a game asks for it
            int pct = Math.Max(0, Math.Min(100, set.Rumble));
            s[MotorL] = (byte)(s[MotorL] * pct / 100); s[MotorR] = (byte)(s[MotorR] * pct / 100);
            if (!set.Triggers) { Off(s, TrigR); Off(s, TrigL); }
            if (test != 0)
            {
                s[MotorL] = s[MotorR] = 0;
                if (test == 1) s[MotorL] = s[MotorR] = 230;
                else if (test == 2) s[MotorR] = 90;
                else { TriggerEffect(s, TrigR, test); TriggerEffect(s, TrigL, test); }
            }
            s[MuteLed] = micLight ? (byte)1 : (have1 & F1Mute) != 0 ? game[MuteLed] : (byte)0;
            if (!ProgramLight) { int c = Led(set.Color); s[Red] = (byte)(c >> 16); s[Red + 1] = (byte)(c >> 8); s[Red + 2] = (byte)c; }
            if (!ProgramLight || (have2 & F2Bright) == 0) s[Brightness] = 0;
            // The controller's own brightness setting does not dim this light, so the colour itself is dimmed.
            int dim = set.Bright == 1 ? 38 : set.Bright == 2 ? 10 : 100;
            for (int i = 0; i < 3; i++) if (s[Red + i] > 0) s[Red + i] = (byte)Math.Max(1, s[Red + i] * dim / 100);
            if ((f1 & F1Light) != 0) lastLight = Now;
            // only what this state machine manages; audio settings are never touched here
            s[Flag0] = f0; s[Flag1] = f1; s[Flag2] = f2; Array.Clear(s, 4, 4); s[9] = 0; Array.Clear(s, 32, 6); s[39] = s[40] = 0; if ((f2 & F2Setup) == 0) s[Setup] = 0;
            return s;
        }

        // Grip.exe --pad lights: shows one colour per way of waking the lights, over and over, to find out what a controller reacts to.
        volatile bool lab; long labEnd;
        public void LightLab() { lab = !lab; labEnd = Now + 300000; Log.Write("light test " + (lab ? "started" : "stopped")); wake.Set(); }
        void Put(Action<byte[]> fill) { DualSenseDevice d; lock (gate) d = dev; if (d == null) return; var s = new byte[47]; fill(s); try { int e = d.Write(d.StateReport(s)); if (e != 0) Log.Write("light test: write error " + e); } catch (ObjectDisposedException) { } }
        bool Show(int rgb, int ms) { for (long t = Now + ms; Now < t;) { if (!lab || stop) return false; Put(s => { s[Flag1] = F1Light; s[Red] = (byte)(rgb >> 16); s[Red + 1] = (byte)(rgb >> 8); s[Red + 2] = (byte)rgb; }); Thread.Sleep(400); } return true; }
        static byte[] AllOn(DualSenseDevice d) { var r = new byte[142]; r[0] = 0x32; r[1] = d.NextSeq(); r[2] = 0x91; r[3] = 7; r[4] = 0xFE; for (int i = 5; i < 10; i++) r[i] = 0x20; Crc32.Seal(r, 0xA2); return r; }
        void Dark() { Put(s => s[Flag1] = F1Light); Thread.Sleep(1200); }
        void Lab()
        {
            Dark(); if (!Show(0xFF0000, 4000)) return;                                               // red: colour only
            Dark(); DualSenseDevice d; lock (gate) d = dev;
            if (d != null && d.Bluetooth) { try { d.Write(AllOn(d)); } catch (ObjectDisposedException) { } }
            Thread.Sleep(200); if (!Show(0x00FF00, 4000)) return;                                    // green: every function switched on first
            Dark(); Put(s => { s[Flag2] = F2Setup; s[Setup] = 1; }); Thread.Sleep(600); if (!Show(0x0000FF, 4000)) return; // blue: "light on"
            Dark(); Put(s => { s[Flag2] = F2Setup; s[Setup] = 2; }); Thread.Sleep(1500); Put(s => s[Flag1] = 0x08); Thread.Sleep(400); if (!Show(0xFFFFFF, 4000)) return; // white: slow take-over
            Dark(); Put(s => { s[Flag1] = F1Mute | F1Player; s[Flag2] = F2Bright; s[MuteLed] = 1; s[Player] = 0x1F; s[Brightness] = 0; }); Show(0xFF00FF, 4000);  // purple with the mic light and all player lights
            Put(s => { s[Flag1] = F1Mute | F1Player; }); Thread.Sleep(300);
        }

        void Loop()
        {
            long next = 0; int told = -1; string tell = null;
            while (!stop)
            {
                if (lab) { if (Now > labEnd) lab = false; else Lab(); lock (gate) { due1 |= F1Light | F1Mute; due2 |= F2Bright; } continue; }
                wake.WaitOne(100);
                while (true)
                {
                    long wait = next - Now; if (wait > 0) Thread.Sleep((int)wait);
                    DualSenseDevice d; byte[] s; bool any;
                    lock (gate)
                    {
                        if (test != 0 && Now >= testEnd) { test = 0; Touch(); }
                        d = dev; if (d == null) break;
                        if (lightStep < 4 && Now >= lightAt)
                        {
                            // Wake the lights the way the light test proved: every function on, end the controller's own animation, reset, light on.
                            any = true; s = new byte[47];
                            if (lightStep == 0) { s = null; lightAt = Now + 200; }
                            else if (lightStep == 1) { s[Flag2] = F2Setup; s[Setup] = 2; lightAt = Now + 1500; }
                            else if (lightStep == 2) { s[Flag1] = 0x08; lightAt = Now + 400; }
                            else { s[Flag2] = F2Setup; s[Setup] = 1; lightAt = Now; }
                            lightStep++; due1 |= F1Light | F1Mute; due2 |= F2Bright; if (haptics) switchBack = true;
                        }
                        else
                        {
                            if ((!direct || !set.GameLight) && Now - lastLight > 300 && SafeToRepeat()) due1 |= F1Light; // colour only, as in the light test; anything else can paint the light in between
                            // other programs such as Steam also set the light
                            bool idle = !micLight && test == 0 && !switchBack && due0 == 0 && due2 == 0 && due1 == F1Light && !ProgramLight && (haptics || game[MotorL] + game[MotorR] == 0);
                            if (idle)
                            {
                                // the very same report as in the light test
                                due1 = 0; any = true; lastLight = Now; int c = Led(set.Color), dim = set.Bright == 1 ? 38 : set.Bright == 2 ? 10 : 100;
                                s = new byte[47]; s[Flag1] = F1Light; for (int i = 0; i < 3; i++) s[Red + i] = (byte)((c >> (16 - 8 * i) & 255) * dim / 100);
                                int rgb = s[Red] << 16 | s[Red + 1] << 8 | s[Red + 2]; if (rgb != told) { told = rgb; tell = rgb.ToString("X6"); }
                            }
                            else s = Build(out any);
                        }
                    }
                    if (!any) break;
                    int e; try { e = s != null ? d.Write(d.StateReport(s)) : d.Bluetooth ? d.Write(AllOn(d)) : 0; } catch (ObjectDisposedException) { e = 6; }
                    if (e == 0) Sent++; else Failed++;
                    if (tell != null) { Log.Write("own light colour " + tell + " sent, result " + e); tell = null; }
                    next = Now + MinGapMs;
                }
            }
        }

        // Leaves the controller quiet before the process ends.
        public void Stop() { lock (gate) test = 0; Release(); Thread.Sleep(60); stop = true; wake.Set(); }
    }
}
