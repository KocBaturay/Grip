// On-screen keyboard for the controller. Its window never takes the focus, so the text field stays active.
// Never filter the PC's keyboard or mouse input here: a stall of this process would freeze them for everyone.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Grip
{
    // Turns buttons and the left stick into clean steps: the first at once, then a steady repeat.
    class TypePad
    {
        const PadButtons Repeat = PadButtons.Up | PadButtons.Down | PadButtons.Left | PadButtons.Right | PadButtons.Square | PadButtons.L1 | PadButtons.R1;
        const int Delay = 270, Every = 78, Fast = 60;
        PadState raw; PadButtons held, lastDirs, before; int count, nextAt; bool fresh, r2;
        public bool L2 { get { return raw.L2 > 60; } }
        public void Reset() { raw = new PadState { LX = 128, LY = 128, RX = 128, RY = 128 }; held = lastDirs = before = 0; r2 = false; fresh = true; }

        static PadButtons Stick(PadState s, PadButtons now)
        {
            int x = s.LX - 128, y = s.LY - 128, ax = Math.Abs(x), ay = Math.Abs(y), need = now == 0 ? 70 : 50; // easier to hold than to start
            if (Math.Max(ax, ay) < need) return 0;
            return ax >= ay ? (x < 0 ? PadButtons.Left : PadButtons.Right) : y < 0 ? PadButtons.Up : PadButtons.Down;
        }
        readonly Queue<PadButtons> once = new Queue<PadButtons>();
        public void Input(PadState s, int now)
        {
            if (fresh) { if (s.Buttons != 0 || s.R2 > 60) return; fresh = false; }  // the press that opened the keyboard
            raw = s; var pressed = s.Buttons & ~before; before = s.Buttons;
            foreach (var b in new[] { PadButtons.Cross, PadButtons.Circle, PadButtons.Triangle, PadButtons.Options, PadButtons.Create, PadButtons.L3, PadButtons.R3, PadButtons.Touchpad }) if ((pressed & b) != 0) once.Enqueue(b);
            bool r = s.R2 > 60; if (r && !r2) once.Enqueue(PadButtons.Options); r2 = r;   // R2 is Enter
            var dirs = s.Buttons & Repeat; var want = (dirs & held) != 0 ? held : 0;
            foreach (var b in new[] { PadButtons.Up, PadButtons.Down, PadButtons.Left, PadButtons.Right, PadButtons.Square, PadButtons.L1, PadButtons.R1 })
                if ((dirs & b) != 0 && (want == 0 || (lastDirs & b) == 0)) want = b;       // a new press takes over
            foreach (var b in new[] { PadButtons.Up, PadButtons.Down, PadButtons.Left, PadButtons.Right, PadButtons.Square, PadButtons.L1, PadButtons.R1 })
                if ((dirs & b) != 0 && (lastDirs & b) == 0) { once.Enqueue(b); }
            lastDirs = dirs; if (want == 0) { want = Stick(s, held); if (want != 0 && want != held) once.Enqueue(want); }
            if (want == held) return;
            held = want; count = 0; nextAt = now + Delay;
        }
        // Next step to carry out, 0 when there is none.
        public PadButtons Next(int now)
        {
            if (once.Count > 0) return once.Dequeue();
            if (held == 0 || now - nextAt < 0) return 0;
            count++; nextAt = now + (count > 9 ? Fast : Every); return held;
        }
    }

    class PadKeyboard
    {
        public Action<int> Tick = n => { }; public Action Opened = () => { }, Closed = () => { };
        public Func<bool> Ready = () => true;       // false while the controller is being taken away from Steam
        KeyForm form; volatile bool open, letGo; readonly TypePad steps = new TypePad(); volatile int lastInput; readonly ManualResetEvent up = new ManualResetEvent(false);

        public PadKeyboard()
        {
            var t = new Thread(() => { form = new KeyForm(this); var h = form.Handle; up.Set(); Application.Run(); });
            t.IsBackground = true; t.Name = "pad-keyboard"; t.SetApartmentState(ApartmentState.STA); t.Start();
        }
        void Post(Action a) { if (up.WaitOne(3000)) try { form.BeginInvoke(a); } catch (InvalidOperationException) { } }
        public void Toggle() { Post(() => { if (open) Close(); else Open(); }); }
        void Open() { lock (steps) steps.Reset(); lastInput = Environment.TickCount; open = true; Opened(); form.Open(); Log.Write("on-screen keyboard opened"); }
        public void Close() { if (!open) return; VoiceMic.KeyboardClosed(); open = false; letGo = true; form.Shut(); Closed(); Log.Write("on-screen keyboard closed"); }
        public void Stop() { if (open) Post(Close); }
        public bool IsOpen { get { return open; } }
        public void Voice() { Post(() => { if (open) VoiceMic.Toggle(); }); }

        // True while the keyboard has the controller; games then get one with nothing pressed.
        public bool Take(PadState s)
        {
            if (open) { lastInput = Environment.TickCount; if (Ready()) lock (steps) steps.Input(s, Environment.TickCount); return true; }
            if (letGo && s.Buttons == 0 && s.L2 == 0 && s.R2 == 0) letGo = false;   // the press that closed it must not reach the game
            return letGo;
        }

        class Key { public string A, B, Hint; public Keys Vk; public string Act; public RectangleF R; }

        class KeyForm : Form
        {
            [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int n);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
            [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
            [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
            const float U = 46, H = 40, Gap = 4, Pad = 12, Top = 46;             // logical sizes: one key unit, row height
            readonly PadKeyboard k; readonly System.Windows.Forms.Timer timer; readonly List<Key>[] rows = new List<Key>[5];
            int row = 2, col = 5; bool caps, symbols, atTop = true, moved, shiftWas, readyWas, secret, hearing; RectangleF hi; double flash; float wantX; readonly StringBuilder typed = new StringBuilder(); int blink;

            protected override bool ShowWithoutActivation { get { return true; } }
            protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x08000000 | 0x80 | 0x8; return c; } } // no activate, tool window, topmost
            protected override void WndProc(ref Message m) { if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } base.WndProc(ref m); }       // a mouse click does not activate it either

            public KeyForm(PadKeyboard k)
            {
                this.k = k; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; BackColor = Theme.Bg; Text = "Grip keyboard";
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
                Layout2(); timer = new System.Windows.Forms.Timer { Interval = 10 }; timer.Tick += (s, e) => Step();
            }
            protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); int r = 2; try { DwmSetWindowAttribute(Handle, 33, ref r, 4); } catch { } }

            void Row(int i, params object[] d) // text, shifted text, width in units, [action or Keys], [hint]
            {
                var l = new List<Key>(); float x = Pad;
                for (int p = 0; p < d.Length; p += 5) { float w = Convert.ToSingle(d[p + 2]) * U; l.Add(new Key { A = (string)d[p], B = (string)d[p + 1], Act = d[p + 3] as string, Vk = d[p + 3] is Keys ? (Keys)d[p + 3] : 0, Hint = (string)d[p + 4], R = new RectangleF(x, Top + i * H, w - Gap, H - Gap) }); x += w; }
                rows[i] = l;
            }
            static object[] Chars(string a, string b) { var o = new List<object>(); for (int i = 0; i < a.Length; i++) o.AddRange(new object[] { a[i].ToString(), b[i].ToString(), 1, null, null }); return o.ToArray(); }
            static object[] Join(params object[][] p) { var o = new List<object>(); foreach (var x in p) o.AddRange(x); return o.ToArray(); }
            static object[] One(string t, float w, object act, string hint) { return new object[] { t, t, w, act, hint }; }
            void Layout2()
            {
                string[] a = symbols ? new[] { "\u20BA\u20AC$\u00A3\u00A5\u00A9\u00AE\u2122\u00B0\u00B1\u00D7\u00F7\u2260", "\u00E7\u011F\u0131i\u00F6\u015F\u00FC\u00E2\u00EE\u00FB\u00E4\u00DF", "\u00E9\u00E8\u00EA\u00E0\u00E1\u00F1\u00F3\u00FA\u00ED\u2026\u2013", "<>{}[]|~\u00AB\u00BB" }
                                     : new[] { "`1234567890-=", "qwertyuiop[]", "asdfghjkl;'", "zxcvbnm,./" };
                string[] b = symbols ? new[] { "\u20BA\u20AC$\u00A3\u00A5\u00A9\u00AE\u2122\u00B0\u00B1\u00D7\u00F7\u2260", "\u00C7\u011EI\u0130\u00D6\u015E\u00DC\u00C2\u00CE\u00DB\u00C4\u1E9E", "\u00C9\u00C8\u00CA\u00C0\u00C1\u00D1\u00D3\u00DA\u00CD\u2026\u2014", "<>{}[]|~\u00AB\u00BB" }
                                     : new[] { "~!@#$%^&*()_+", "QWERTYUIOP{}", "ASDFGHJKL:\"", "ZXCVBNM<>?" };
                Row(0, Join(Chars(a[0], b[0]), One("Backspace", 2, Keys.Back, "\u25A1")));
                Row(1, Join(One("Tab", 1.5f, Keys.Tab, null), Chars(a[1], b[1]), symbols ? One("@", 1.5f, null, null) : new object[] { "\\", "|", 1.5f, null, null }));
                Row(2, Join(One("Caps", 1.75f, "caps", "L3"), Chars(a[2], b[2]), One("Enter", 2.25f, Keys.Return, "R2")));
                Row(3, Join(One("Shift", 2.25f, "shift", "L2"), Chars(a[3], b[3]), One("Shift", 2.75f, "shift", "L2")));
                Row(4, Join(One(symbols ? "abc" : "\u00E7 \u20BA #", 1.75f, "symbols", null), One("\u25C2", 1, Keys.Left, "L1"), One("\u25B8", 1, Keys.Right, "R1"), One("Space", 5.25f, Keys.Space, "\u25B3"), One("Voice", 2, "voice", "pad"), One("Move", 2, "move", "R3"), One("Close", 2, "close", "\u25CB")));
            }
            Key Cur { get { return rows[row][Math.Min(col, rows[row].Count - 1)]; } }
            bool Upper(Key x) { bool shift = shiftWas ^ once; return x.A.Length == 1 && char.IsLetter(x.A[0]) ? shift ^ caps : shift; }
            bool once; // the on-screen Shift key counts for one character

            public void Open()
            {
                typed.Length = 0; row = 2; col = 5; symbols = once = secret = false; Layout2(); hi = Cur.R; wantX = hi.X + hi.Width / 2; moved = false; readyWas = false; flash = 0;
                Size = new Size(Theme.S(15 * U + 2 * Pad - Gap), Theme.S(5 * H + Top + Pad - Gap)); Place(); ShowWindow(Handle, 4); // show without activating
                SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); timer.Start(); Invalidate(); FindField();
            }
            public void Shut() { timer.Stop(); ShowWindow(Handle, 0); }
            void Place()
            {
                var s = Screen.FromHandle(GetForegroundWindow()).WorkingArea; int m = Theme.S(14);
                Location = new Point(s.X + (s.Width - Width) / 2, atTop ? s.Y + m : s.Bottom - Height - m);
            }
            // Opens on the side where the text field is not. The answer may come a moment later; a manual move wins.
            void FindField()
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    Rectangle r = Rectangle.Empty; bool pw = false; var w = new Thread(() => { try { r = FieldFinder.Find(out pw); } catch { } }); w.IsBackground = true; w.SetApartmentState(ApartmentState.STA); w.Start();
                    if (!w.Join(3000) || r.IsEmpty) return;
                    try { BeginInvoke((Action)(() => { if (!Visible && !k.open) return; secret = pw; var s = Screen.FromRectangle(r).WorkingArea; if (!moved) { atTop = r.Y + r.Height / 2 > s.Y + s.Height / 2; Place(); } Invalidate(); })); } catch (InvalidOperationException) { }
                });
            }

            static void Send(ushort vk, ushort unicode)
            {
                var a = new Native.INPUT[2];
                for (int i = 0; i < 2; i++)
                {
                    a[i].type = 1; a[i].u.ki.wVk = vk; a[i].u.ki.wScan = unicode != 0 ? unicode : (ushort)Native.MapVirtualKey(vk, 0);
                    a[i].u.ki.dwFlags = (i == 1 ? 2u : 0u) | (unicode != 0 ? 4u : 0u) | (vk == 0x25 || vk == 0x27 ? 1u : 0u);
                }
                Native.SendInput(2, a, Marshal.SizeOf(typeof(Native.INPUT)));
            }
            void Special(Keys v)
            {
                Send((ushort)v, 0);
                if (v == Keys.Back) { if (typed.Length > 0) typed.Length--; } else if (v == Keys.Return) typed.Length = 0; else if (v == Keys.Space) typed.Append(' ');
                if (typed.Length > 200) typed.Remove(0, 100);
            }
            void Press(Key x)
            {
                flash = 1;
                if (x.Act == "caps") caps = !caps; else if (x.Act == "shift") once = !once; else if (x.Act == "symbols") { symbols = !symbols; Layout2(); }
                else if (x.Act == "voice") VoiceMic.Toggle(); else if (x.Act == "move") { atTop = !atTop; moved = true; Place(); } else if (x.Act == "close") k.Close();
                else if (x.Vk != 0) Special(x.Vk);
                else { string s = Upper(x) ? x.B : x.A; foreach (char c in s) Send(0, c); typed.Append(s); once = false; }
            }
            void Go(PadButtons b)
            {
                if (b == PadButtons.Left || b == PadButtons.Right) { int n = rows[row].Count; col = (Math.Min(col, n - 1) + (b == PadButtons.Right ? 1 : n - 1)) % n; wantX = Cur.R.X + Cur.R.Width / 2; }
                else
                {
                    row = (row + (b == PadButtons.Down ? 1 : 4)) % 5; float best = 1e9f; // nearest key above or below, remembering the column
                    for (int i = 0; i < rows[row].Count; i++) { var r = rows[row][i].R; float d = wantX < r.X ? r.X - wantX : wantX > r.Right ? wantX - r.Right : 0; if (d < best) { best = d; col = i; } }
                }
            }
            void Step()
            {
                bool hears = VoiceMic.Listening(); if (hears != hearing) { hearing = hears; Invalidate(); }
                bool ready = k.Ready(); if (ready != readyWas) { readyWas = ready; Invalidate(); }
                if (Environment.TickCount - k.lastInput > 15000) { k.Close(); return; } // the controller is gone
                bool draw = false;
                for (int guard = 0; guard < 8; guard++)
                {
                    PadButtons b; bool l2; lock (k.steps) { b = k.steps.Next(Environment.TickCount); l2 = k.steps.L2; }
                    if (l2 != shiftWas) { shiftWas = l2; draw = true; }
                    if (b == 0) break; draw = true; int tick = 26;
                    switch (b)
                    {
                        case PadButtons.Up: case PadButtons.Down: case PadButtons.Left: case PadButtons.Right: Go(b); break;
                        case PadButtons.Cross: Press(Cur); tick = 46; break;
                        case PadButtons.Square: Special(Keys.Back); break;
                        case PadButtons.Triangle: Special(Keys.Space); tick = 40; break;
                        case PadButtons.Options: Special(Keys.Return); tick = 46; break;
                        case PadButtons.L1: Send(0x25, 0); break;
                        case PadButtons.R1: Send(0x27, 0); break;
                        case PadButtons.L3: caps = !caps; break;
                        case PadButtons.Create: symbols = !symbols; Layout2(); break;
                        case PadButtons.Touchpad: VoiceMic.Toggle(); tick = 46; break;
                        case PadButtons.R3: atTop = !atTop; moved = true; Place(); break;
                        case PadButtons.Circle: k.Close(); return;
                    }
                    k.Tick(tick);
                }
                var t = Cur.R; float f = 0.42f; // the highlight glides to the next key
                if (Math.Abs(t.X - hi.X) + Math.Abs(t.Y - hi.Y) + Math.Abs(t.Width - hi.Width) > 0.6f) { hi = new RectangleF(hi.X + (t.X - hi.X) * f, hi.Y + (t.Y - hi.Y) * f, hi.Width + (t.Width - hi.Width) * f, t.Height); draw = true; } else if (hi != t) { hi = t; draw = true; }
                if (flash > 0) { flash = Math.Max(0, flash - 0.12); draw = true; }
                if (++blink % 35 == 0) draw = true;
                if (draw) Invalidate();
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.Clear(Theme.Bg); Theme.Prep(g); float s = Theme.Scale; Func<RectangleF, RectangleF> R = r => new RectangleF(r.X * s, r.Y * s, r.Width * s, r.Height * s);
                // what has been typed, so it can be read even when the field is covered
                var strip = R(new RectangleF(Pad, 8, 15 * U - Gap, Top - 14)); Theme.Fill(g, strip, 9 * s, Theme.Surface);
                string text = secret ? new string('\u2022', typed.Length) : typed.ToString(); var tf = Theme.Regular(11f);
                while (text.Length > 1 && Theme.Measure(g, text, tf).Width > strip.Width - 40 * s) text = text.Substring(1);
                if (!readyWas) Theme.Str(g, "getting the controller ready\u2026", Theme.Regular(9.5f), Theme.Warn, strip.X + 12 * s, strip.Y + 7 * s);
                else if (hearing) Theme.Str(g, "listening\u2026 speak now", Theme.Regular(9.5f), Theme.Accent, strip.X + 12 * s, strip.Y + 7 * s);
                else if (text == "") Theme.Str(g, "your text appears here", Theme.Regular(9.5f), Theme.Faint, strip.X + 12 * s, strip.Y + 7 * s);
                else { Theme.Str(g, text, tf, Theme.Text, strip.X + 12 * s, strip.Y + 5 * s); if (blink / 35 % 2 == 0) { float cx = strip.X + 13 * s + Theme.Measure(g, text.Replace(' ', '\u00A0'), tf).Width; using (var p = new Pen(Theme.Accent, 1.5f * s)) g.DrawLine(p, cx, strip.Y + 7 * s, cx, strip.Bottom - 7 * s); } }

                foreach (var l in rows) foreach (var k2 in l) { bool on = k2.Act == "caps" && caps || k2.Act == "shift" && (shiftWas || once) || k2.Act == "symbols" && symbols || k2.Act == "voice" && hearing; Theme.Fill(g, R(k2.R), 7 * s, on ? Theme.AccentDim : k2.Act != null || k2.Vk != 0 ? Theme.Surface : Theme.Surface2); }
                var hr = R(hi); if (flash > 0) { var o = hr; o.Inflate((float)(4 * s * flash), (float)(4 * s * flash)); Theme.Fill(g, o, 9 * s, Theme.Alpha(Theme.Accent, (int)(110 * flash))); }
                Theme.Fill(g, hr, 7 * s, readyWas ? Theme.Accent : Theme.Line2); var cur = Cur;
                foreach (var l in rows)
                    foreach (var k2 in l)
                    {
                        bool sel = k2 == cur, letter = k2.Act == null && k2.Vk == 0; var r = Rectangle.Round(R(k2.R)); string t = letter && Upper(k2) ? k2.B : k2.A;
                        Theme.TextCenter(g, t, letter ? Theme.Regular(13f) : Theme.Regular(9f), sel && readyWas ? Theme.Bg : letter ? Theme.Text : Theme.Muted, r);
                        if (k2.Hint != null) { var hf = Theme.Semi(6.5f); var z = Theme.Measure(g, k2.Hint, hf); Theme.Str(g, k2.Hint, hf, sel && readyWas ? Theme.Bg : Theme.Faint, r.Right - z.Width - 5 * s, r.Y + 2 * s); }
                    }
                using (var p = new Pen(Theme.Line2, 1f)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            }
        }
    }

    // Where is the text field? Asked politely through Windows' accessibility interfaces, always with a time limit.
    static class FieldFinder
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
        [StructLayout(LayoutKind.Sequential)] struct Gui { public int size, flags; public IntPtr active, focus, capture, menu, move, caret; public int l, t, r, b; }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref Gui g);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
        public static Rectangle Find(out bool password)
        {
            password = false; uint pid; var g = new Gui(); g.size = Marshal.SizeOf(typeof(Gui));
            if (GetGUIThreadInfo(GetWindowThreadProcessId(GetForegroundWindow(), out pid), ref g) && g.caret != IntPtr.Zero && g.b > g.t) { var p = new Point(g.l, g.t); ClientToScreen(g.caret, ref p); return new Rectangle(p, new Size(Math.Max(1, g.r - g.l), g.b - g.t)); }
            var e = System.Windows.Automation.AutomationElement.FocusedElement; if (e == null) return Rectangle.Empty;
            var b = e.Current.BoundingRectangle; password = e.Current.IsPassword; if (b.IsEmpty || b.Height > 700) return Rectangle.Empty;
            return new Rectangle((int)b.X, (int)b.Y, (int)b.Width, (int)b.Height);
        }
    }
}
