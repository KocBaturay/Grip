// Button remapping, Fn combinations and stick deadzones for the controller.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Grip
{
    // Binding.Button = what is pressed: a PadButtons name, or a combination like "FnLeft+PaddleRight".
    public class PadMap : Binding
    {
        public string Target { get; set; }   // PadButtons name when Action is "Button", a name from PadExtras when it is "More"
        public PadMap() { Target = ""; }
        [System.Web.Script.Serialization.ScriptIgnore] public bool IsSet { get { return Action == "Disabled" || Action == "Keyboard" || Action == "Button" && !string.IsNullOrEmpty(Target) || Action == "More" && PadExtras.Index(Target) >= 0 || Action == "Keys" && !string.IsNullOrEmpty(Key); } }
    }

    public class PadProfile
    {
        public string Name { get; set; }
        public string Exe { get; set; }      // "game.exe", empty for the default profile
        public int DeadLeft { get; set; }    // percent
        public int DeadRight { get; set; }
        public List<PadMap> Maps { get; set; }
        public PadProfile() { Name = "Default"; Exe = ""; Maps = new List<PadMap>(); }

        public PadMap Find(string source) { foreach (var m in Maps) if (m.Button == source) return m; return null; }
        public PadMap Get(string source) { var m = Find(source); if (m == null) { m = new PadMap { Button = source }; Maps.Add(m); } return m; }
        public bool HasExtraKeys() { foreach (var m in Maps) if (m.Action == "Keyboard" || m.Action == "More" && m.IsSet || m.Action == "Keys" && m.IsSet && PadNames.IsExtra(m.Button)) return true; return false; }
    }

    // Ready-made jobs that need no key on the user's own keyboard.
    static class PadExtras
    {
        public static readonly string[] Names = { "VolumeUp", "VolumeDown", "VolumeMute", "MediaPlayPause", "MediaNextTrack", "MediaPreviousTrack", "Dictation", "MouseMode" };
        static readonly string[] pretty = { "Volume up", "Volume down", "Mute sound", "Play / pause", "Next track", "Previous track", "Voice typing", "Mouse mode" };
        public static int Index(string n) { return Array.IndexOf(Names, n); }
        public static string Pretty(string n) { int i = Index(n); return i < 0 ? "" : pretty[i]; }
        public static bool Repeats(string n) { return n == "VolumeUp" || n == "VolumeDown"; }
        public static Binding Keys(string n) { return n == "Dictation" ? new Binding { Action = "Keys", Win = true, Key = "H" } : new Binding { Action = "Keys", Key = n }; }
    }

    static class PadNames
    {
        static readonly Dictionary<string, string> pretty = new Dictionary<string, string> {
            { "FnLeft", "Left Fn" }, { "FnRight", "Right Fn" }, { "PaddleLeft", "Left paddle" }, { "PaddleRight", "Right paddle" },
            { "Up", "D-pad up" }, { "Down", "D-pad down" }, { "Left", "D-pad left" }, { "Right", "D-pad right" },
            { "L3", "Left stick click" }, { "R3", "Right stick click" }, { "Touchpad", "Touchpad click" }, { "PS", "PS button" } };
        public static readonly string[] Targets = { "Cross", "Circle", "Square", "Triangle", "L1", "R1", "L2", "R2", "L3", "R3", "Up", "Down", "Left", "Right", "Create", "Options", "PS", "Touchpad", "Mute" };
        public static string Pretty(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int i = s.IndexOf('+'); if (i > 0) return Pretty(s.Substring(0, i)) + " + " + Pretty(s.Substring(i + 1)).ToLowerInvariant();
            string p; return pretty.TryGetValue(s, out p) ? p : s;
        }
        // Buttons a normal controller does not have; games never see them on their own.
        public static bool IsExtra(string s) { return s.StartsWith("Fn") || s.StartsWith("Paddle"); }
        public static string Describe(PadMap m)
        {
            if (m == null || !m.IsSet) return "";
            return m.Action == "Disabled" ? "off" : m.Action == "Keyboard" ? "keyboard" : m.Action == "More" ? PadExtras.Pretty(m.Target).ToLowerInvariant() : m.Action == "Button" ? Pretty(m.Target) : m.Describe();
        }
    }

    // Holds and releases keys on its own thread, so input never waits for Windows.
    class KeyHolder
    {
        struct Job { public PadMap Map; public bool Down; }
        readonly BlockingCollection<Job> jobs = new BlockingCollection<Job>(); readonly List<PadMap> held = new List<PadMap>();
        const int RepeatDelay = 350, RepeatEvery = 90, Silence = 150;
        volatile int beat; public Action<Binding> Send = KeySender.Play; public Action MousePressed = () => { };
        public void Beat() { beat = Environment.TickCount; }   // the controller is still talking to us
        public KeyHolder()
        {
            var t = new Thread(() =>
            {
                PadMap volume = null; int next = 0;
                while (true)
                    try
                    {
                        Job j;
                        if (!jobs.TryTake(out j, volume == null ? -1 : 15))
                        {
                            int now = Environment.TickCount;
                            // never go on when the controller falls silent: a dropped connection must not turn the volume all the way up
                            if (now - beat > Silence) next = now + RepeatDelay; else if (now - next >= 0) { Send(PadExtras.Keys(volume.Target)); next = now + RepeatEvery; }
                            continue;
                        }
                        if (j.Map == null) { volume = null; foreach (var h in held) KeySender.Hold(h, false); held.Clear(); }
                        else if (j.Map.Action == "More")
                        {
                            if (j.Down) { if (j.Map.Target == "MouseMode") MousePressed(); else Send(PadExtras.Keys(j.Map.Target)); if (PadExtras.Repeats(j.Map.Target)) { volume = j.Map; next = Environment.TickCount + RepeatDelay; } }
                            else if (volume == j.Map) volume = null;
                        }
                        else if (j.Map.Repeat > 1) { if (j.Down) KeySender.Play(j.Map); }
                        else if (j.Down) { held.Add(j.Map); KeySender.Hold(j.Map, true); }
                        else if (held.Remove(j.Map)) KeySender.Hold(j.Map, false);
                    }
                    catch (Exception ex) { Log.Write("controller key failed: " + ex.Message); }
            });
            t.IsBackground = true; t.Name = "pad-keys"; t.Start();
        }
        public void Set(PadMap m, bool down) { jobs.Add(new Job { Map = m, Down = down }); }
        public void ReleaseAll() { jobs.Add(new Job()); }
    }

    // Turns the real controller's state into what games should see. Called for every report, from one thread.
    class Remapper
    {
        class Rule { public PadButtons Source, With; public PadMap Map; public PadButtons Target; public bool Active; public long PulseEnd; }
        const int PulseMs = 70;
        const PadButtons Fns = PadButtons.FnLeft | PadButtons.FnRight, Extra = Fns | PadButtons.PaddleLeft | PadButtons.PaddleRight;
        public Action KeyboardPressed = () => { };   // the Windows on-screen keyboard, works in every mode
        readonly Action<PadMap, bool> key; readonly Action releaseKeys;
        Rule[] rules = new Rule[0]; PadButtons comboFns, taps, last; double deadL, deadR; bool any;
        volatile PadProfile next; volatile bool swap;
        public volatile bool KeysAllowed = true;   // false while a new shortcut is being recorded
        public volatile bool Busy;                 // keyboard or mouse mode has the controller: ordinary buttons only do their job there
        public volatile bool GamesUseIt = true;    // false: games have the real pad, only keys on Fn and paddles make sense

        public Remapper(Action<PadMap, bool> key, Action releaseKeys) { this.key = key; this.releaseKeys = releaseKeys; }
        PadProfile current;
        public void Use(PadProfile p) { current = p; next = p; swap = true; }
        public void Reset() { next = current; swap = true; } // new connection: start with nothing pressed

        static PadButtons Parse(string s) { PadButtons b; return Enum.TryParse(s, out b) ? b : PadButtons.None; }
        void Load(PadProfile p)
        {
            Release(); var l = new List<Rule>(); comboFns = 0;
            if (p != null)
                foreach (var m in p.Maps)
                {
                    if (!m.IsSet) continue;
                    var r = new Rule { Map = m, Target = m.Action == "Button" ? Parse(m.Target) : 0 }; int i = m.Button.IndexOf('+');
                    if (i > 0) { r.With = Parse(m.Button.Substring(0, i)); r.Source = Parse(m.Button.Substring(i + 1)); comboFns |= r.With; } else r.Source = Parse(m.Button);
                    if (r.Source != 0) l.Add(r);
                }
            l.Sort((a, b) => (b.With != 0 ? 1 : 0) - (a.With != 0 ? 1 : 0)); // combinations first
            rules = l.ToArray(); deadL = p == null ? 0 : p.DeadLeft / 100.0; deadR = p == null ? 0 : p.DeadRight / 100.0;
            any = rules.Length > 0 || deadL > 0 || deadR > 0;
        }
        // Everything up: on a drop, a profile change or shutdown.
        public void Release() { foreach (var r in rules) { r.Active = false; r.PulseEnd = 0; } taps = 0; last = 0; releaseKeys(); }

        static void Dead(ref byte bx, ref byte by, double dz)
        {
            if (dz <= 0) return;
            double x = (bx - 128) / 127.0, y = (by - 128) / 127.0, r = Math.Sqrt(x * x + y * y);
            if (r <= dz) { bx = by = 128; return; }
            double k = Math.Min(1.0, (r - dz) / (1 - dz)) / r; // starts at zero right outside the deadzone, still reaches the edge
            bx = (byte)Math.Max(0, Math.Min(255, Math.Round(128 + x * k * 127))); by = (byte)Math.Max(0, Math.Min(255, Math.Round(128 + y * k * 127)));
        }

        public void Apply(byte[] usb, ref PadState s, long nowMs)
        {
            if (swap) { swap = false; Load(next); }
            if (!any) return;
            PadButtons raw = s.Buttons, pressed = raw & ~last, released = last & ~raw, left = raw, add = 0; last = raw;
            // An Fn button that also has combinations acts when it is let go, unless it was used in one.
            taps |= pressed & comboFns;
            foreach (var r in rules)
            {
                bool on;
                if (r.With != 0)
                {
                    if (!r.Active && (pressed & r.Source) != 0 && (raw & r.With) != 0) { on = true; taps &= ~r.With; } else on = r.Active && (raw & r.Source) != 0;
                    if (on) left &= ~r.Source;
                }
                else if ((r.Source & comboFns) != 0)
                {
                    if ((released & r.Source & taps) != 0) r.PulseEnd = nowMs + PulseMs;
                    on = nowMs < r.PulseEnd; left &= ~r.Source;
                }
                else { on = (left & r.Source) != 0; }
                if (on != r.Active) { r.Active = on; if (on && Busy && r.With == 0 && (r.Source & Extra) == 0 && r.Map.Action != "Keyboard" && r.Map.Target != "MouseMode") { } else if (r.Map.Action == "Keyboard") { if (on && KeysAllowed) KeyboardPressed(); } else if (r.Map.Action == "More") { if (!on || KeysAllowed) key(r.Map, on); } else if (r.Map.Action == "Keys" && (!on || KeysAllowed) && (GamesUseIt || (r.Source & Extra) != 0)) key(r.Map, on); }
            }
            taps &= ~released;
            foreach (var r in rules)
            {
                if (r.With == 0) left &= ~r.Source;   // replaced by its new job
                if (r.Active) add |= r.Target;
            }
            if ((raw & ~left & PadButtons.L2) != 0 || Replaced(PadButtons.L2)) s.L2 = 0;
            if ((raw & ~left & PadButtons.R2) != 0 || Replaced(PadButtons.R2)) s.R2 = 0;
            if ((add & PadButtons.L2) != 0) s.L2 = 255;
            if ((add & PadButtons.R2) != 0) s.R2 = 255;
            s.Buttons = left | add;
            Dead(ref s.LX, ref s.LY, deadL); Dead(ref s.RX, ref s.RY, deadR);
            Write(usb, s);
        }
        bool Replaced(PadButtons b) { foreach (var r in rules) if (r.With == 0 && r.Source == b) return true; return false; }

        // Puts the state back into a USB layout report.
        public static void Write(byte[] u, PadState s)
        {
            u[1] = s.LX; u[2] = s.LY; u[3] = s.RX; u[4] = s.RY; u[5] = s.L2; u[6] = s.R2;
            uint v = (uint)s.Buttons; bool up = (s.Buttons & PadButtons.Up) != 0, dn = (s.Buttons & PadButtons.Down) != 0, lf = (s.Buttons & PadButtons.Left) != 0, rt = (s.Buttons & PadButtons.Right) != 0;
            if (up && dn) up = dn = false; if (lf && rt) lf = rt = false;
            int hat = up ? (rt ? 1 : lf ? 7 : 0) : dn ? (rt ? 3 : lf ? 5 : 4) : rt ? 2 : lf ? 6 : 8;
            u[8] = (byte)(v & 0xF0 | (uint)hat); u[9] = (byte)(v >> 8); u[10] = (byte)(v >> 16 & 0x07);
        }
    }
}
