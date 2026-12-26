// Grip - custom drawn main window and shared drawing helpers.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Grip
{
    // ================================================================ theme + drawing helpers
    static class Theme
    {
        public static readonly Color Bg = C(0x10, 0x12, 0x11), Surface = C(0x17, 0x1A, 0x19), Surface2 = C(0x1F, 0x23, 0x21),
            Line = C(0x25, 0x2A, 0x28), Line2 = C(0x36, 0x3C, 0x39), Text = C(0xE9, 0xED, 0xEB), Muted = C(0x8B, 0x93, 0x8F),
            Faint = C(0x5A, 0x62, 0x5E), Accent = C(0x4A, 0xDE, 0x80), AccentDim = C(0x16, 0x36, 0x24),
            Warn = C(0xFB, 0xBF, 0x24), Danger = C(0xF8, 0x71, 0x71);
        static Color C(int r, int g, int b) { return Color.FromArgb(r, g, b); }

        public static float Zoom = 0.86f; // overall UI size (layout + fonts)
        public static float Scale = 1f;
        public static int S(float v) { return (int)Math.Round(v * Scale); }
        public static float F(float v) { return v * Scale; }

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        static Font Get(string face, float pt)
        {
            string k = face + "|" + pt; Font f;
            if (!fonts.TryGetValue(k, out f)) { f = new Font(face, pt * Zoom, GraphicsUnit.Point); fonts[k] = f; }
            return f;
        }
        public static Font Regular(float pt) { return Get("Segoe UI", pt); }
        public static Font Light(float pt) { return Get("Segoe UI Light", pt); }
        public static Font Semi(float pt) { return Get("Segoe UI Semibold", pt); }

        public static Color Alpha(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c); }
        public static Color Lerp(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
        public static void Fill(Graphics g, RectangleF r, float rad, Color c) { using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
        public static void Stroke(Graphics g, RectangleF r, float rad, Color c, float w) { using (var p = Round(r, rad)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p); }

        public static void Prep(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        const TextFormatFlags TF = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        // Text is always drawn in device pixels (TextRenderer ignores Graphics scale transforms).
        public static void Str(Graphics g, string s, Font f, Color c, float x, float y)
        { TextRenderer.DrawText(g, s, f, new Point((int)Math.Round(x), (int)Math.Round(y)), c, TF); }
        public static void TextCenter(Graphics g, string s, Font f, Color c, Rectangle r)
        { TextRenderer.DrawText(g, s, f, r, c, TF | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
        public static Size Measure(Graphics g, string s, Font f)
        { return TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, int.MaxValue), TF); }

        public static string Spaced(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in s.ToUpperInvariant()) { if (sb.Length > 0) sb.Append(' '); sb.Append(ch); }
            return sb.ToString();
        }

        public static string KeyName(string k)
        {
            if (string.IsNullOrEmpty(k)) return "";
            if (k.Length == 2 && k[0] == 'D' && char.IsDigit(k[1])) return k.Substring(1);
            switch (k)
            {
                case "Next": case "PageDown": return "PgDn";
                case "Prior": case "PageUp": return "PgUp";
                case "Return": return "Enter";
                case "Capital": return "Caps";
                case "Escape": return "Esc";
                case "Oemcomma": return ",";
                case "OemPeriod": return ".";
                case "OemMinus": return "-";
                case "Oemplus": return "=";
                case "OemQuestion": return "/";
                case "OemSemicolon": case "Oem1": return ";";
                case "OemQuotes": case "Oem7": return "'";
                case "OemOpenBrackets": case "Oem4": return "[";
                case "OemCloseBrackets": case "Oem6": return "]";
                case "OemPipe": case "Oem5": return "\\";
                case "Oemtilde": case "Oem3": return "`";
                case "Snapshot": case "PrintScreen": return "PrtSc";
                case "MediaPlayPause": return "Play/Pause";
                case "VolumeUp": return "Vol+";
                case "VolumeDown": return "Vol-";
                case "VolumeMute": return "Mute";
            }
            return k;
        }

        public static List<string> Tokens(Binding b)
        {
            var t = new List<string>();
            if (b.Action != "Keys" || string.IsNullOrEmpty(b.Key)) return t;
            if (b.Ctrl) t.Add("Ctrl");
            if (b.Alt) t.Add("Alt");
            if (b.Shift) t.Add("Shift");
            if (b.Win) t.Add("Win");
            t.Add(KeyName(b.Key));
            return t;
        }

        // Keycap at device-pixel coordinates; returns its width.
        public static float Keycap(Graphics g, string label, float x, float y, float h, bool accent)
        {
            var f = Semi(8.5f);
            var sz = Measure(g, label, f);
            float w = Math.Max(h, sz.Width + F(14));
            Fill(g, new RectangleF(x, y + F(2), w, h), F(5), accent ? Alpha(Accent, 70) : Line);
            Fill(g, new RectangleF(x, y, w, h), F(5), accent ? AccentDim : Surface2);
            Stroke(g, new RectangleF(x + 0.5f, y + 0.5f, w - 1, h - 1), F(5), accent ? Alpha(Accent, 140) : Line2, 1f);
            Str(g, label, f, accent ? Accent : Text, x + (w - sz.Width) / 2f, y + (h - sz.Height) / 2f - 0.5f);
            return w;
        }

        public static void Caps(Graphics g, Binding b, float x, float y, bool accent)
        {
            var toks = Tokens(b);
            float h = F(24);
            if (toks.Count == 0)
            {
                Str(g, b.Action == "Disabled" ? "disabled" : "default click", Regular(9f), Faint, x, y + F(3));
                return;
            }
            for (int i = 0; i < toks.Count; i++)
            {
                x += Keycap(g, toks[i], x, y, h, accent);
                if (i < toks.Count - 1) { Str(g, "+", Regular(9f), Faint, x + F(5), y + F(3)); x += F(18); }
            }
            if (b.Repeat > 1) Str(g, "×" + b.Repeat, Regular(9f), Muted, x + F(8), y + F(3));
        }
    }

    // ================================================================ base control
    class Ctl : Control
    {
        protected bool Hover;
        public Ctl()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardDoubleClick, false); // quick clicks count as clicks, not as a double-click
            BackColor = Theme.Bg;
        }
        protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnPaint(PaintEventArgs e) { var g = e.Graphics; g.Clear(BackColor); Theme.Prep(g); Draw(g); }
        protected virtual void Draw(Graphics g) { }
    }

    class Toggle : Ctl
    {
        bool on; float anim; readonly Timer t;
        public string Sub;
        public event EventHandler Changed;
        public bool Checked { get { return on; } set { on = value; anim = on ? 1 : 0; Invalidate(); } }
        public Toggle(string text, string sub)
        {
            Text = text; Sub = sub; Cursor = Cursors.Hand;
            t = new Timer { Interval = 15 };
            t.Tick += (s, e) =>
            {
                float target = on ? 1 : 0;
                anim += (target - anim) * 0.3f;
                if (Math.Abs(target - anim) < 0.02f) { anim = target; t.Stop(); }
                Invalidate();
            };
        }
        protected override void OnClick(EventArgs e) { on = !on; t.Start(); if (Changed != null) Changed(this, EventArgs.Empty); base.OnClick(e); }
        protected override void Draw(Graphics g)
        {
            float w = Theme.F(34), h = Theme.F(18), x = Width - w - 1, y = Theme.F(6);
            Color track = Theme.Lerp(Hover ? Theme.Faint : Theme.Line2, Theme.Accent, anim);
            Theme.Fill(g, new RectangleF(x, y, w, h), h / 2, track);
            float k = h - Theme.F(6);
            float kx = x + Theme.F(3) + (w - k - Theme.F(6)) * anim;
            using (var b = new SolidBrush(Theme.Lerp(Theme.Text, Theme.Bg, anim))) g.FillEllipse(b, kx, y + Theme.F(3), k, k);
            Theme.Str(g, Text, Theme.Regular(9.5f), Enabled ? Theme.Text : Theme.Faint, 0, Theme.F(5));
            if (Sub != null) Theme.Str(g, Sub, Theme.Regular(8.5f), Theme.Muted, 0, Theme.F(26));
        }
    }

    class Chip : Ctl
    {
        bool on;
        public event EventHandler Changed;
        public bool Checked { get { return on; } set { on = value; Invalidate(); } }
        public Chip(string text) { Text = text; Cursor = Cursors.Hand; }
        protected override void OnClick(EventArgs e) { on = !on; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); base.OnClick(e); }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            bool en = Enabled;
            Color fill = on && en ? Theme.AccentDim : (Hover && en ? Theme.Surface2 : BackColor);
            Color border = !en ? Theme.Line : on ? Theme.Alpha(Theme.Accent, 160) : Theme.Line2;
            Color text = !en ? Theme.Faint : on ? Theme.Accent : Theme.Text;
            Theme.Fill(g, r, r.Height / 2, fill);
            Theme.Stroke(g, r, r.Height / 2, border, 1f);
            Theme.TextCenter(g, Text, Theme.Regular(9f), text, ClientRectangle);
        }
    }

    class Segmented : Ctl
    {
        readonly string[] items; int sel, hov = -1;
        public event EventHandler Changed;
        public Segmented(params string[] items) { this.items = items; Cursor = Cursors.Hand; }
        public string SelectedItem { get { return items[sel]; } set { int i = Array.IndexOf(items, value); sel = i < 0 ? 0 : i; Invalidate(); } }
        int At(int x) { return Math.Max(0, Math.Min(items.Length - 1, (int)(x / (Width / (float)items.Length)))); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != hov) { hov = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int i = At(e.X);
            if (i != sel) { sel = i; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
            base.OnMouseDown(e);
        }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.Fill(g, r, Theme.F(9), Theme.Bg);
            Theme.Stroke(g, r, Theme.F(9), Theme.Line, 1f);
            float w = Width / (float)items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                var seg = new RectangleF(i * w + Theme.F(3), Theme.F(3), w - Theme.F(6), Height - Theme.F(6));
                if (i == sel) Theme.Fill(g, seg, Theme.F(7), Theme.Line2);
                else if (i == hov) Theme.Fill(g, seg, Theme.F(7), Theme.Surface2);
                Theme.TextCenter(g, items[i], i == sel ? Theme.Semi(9f) : Theme.Regular(9f), i == sel ? Theme.Text : Theme.Muted, Rectangle.Round(seg));
            }
        }
    }

    class KeyBox : Ctl
    {
        string key = "";
        public event EventHandler Changed;
        public string Key { get { return key; } set { key = value ?? ""; Invalidate(); } }
        public event Action<bool, bool, bool, bool> Modifiers;   // Ctrl, Alt, Shift, Win of a recorded combination
        public static bool Recording { get { return hook != IntPtr.Zero; } }
        // While recording, keys go here only: Win+M must not minimize the window, Alt+F4 must not close it.
        static IntPtr hook; static KeyBox owner; static readonly Native.HookProc proc = OnKey; bool c, a, s, w;
        [StructLayout(LayoutKind.Sequential)] struct KeyInfo { public int vk, scan, flags, time; public IntPtr extra; }
        public KeyBox() { SetStyle(ControlStyles.Selectable, true); TabStop = false; Cursor = Cursors.Hand; }
        protected override void OnMouseDown(MouseEventArgs e) { if (Focused) StopRecording(); else Focus(); base.OnMouseDown(e); }
        protected override void OnGotFocus(EventArgs e)
        {
            c = a = s = w = false; owner = this;
            if (hook == IntPtr.Zero) hook = Native.SetWindowsHookEx(13, proc, Native.GetModuleHandle(null), 0);
            App.PadProfileTick(false); Invalidate(); base.OnGotFocus(e);
        }
        protected override void OnLostFocus(EventArgs e) { Unhook(); Invalidate(); base.OnLostFocus(e); }
        protected override void Dispose(bool d) { if (owner == this) Unhook(); base.Dispose(d); }
        static void Unhook() { if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        void StopRecording() { var f = FindForm(); if (f != null) f.ActiveControl = null; Unhook(); Invalidate(); }
        static IntPtr OnKey(int n, IntPtr wp, IntPtr lp)
        {
            var o = owner; if (n < 0 || o == null) return Native.CallNextHookEx(hook, n, wp, lp);
            var i = (KeyInfo)Marshal.PtrToStructure(lp, typeof(KeyInfo)); if ((i.flags & 0x10) != 0) return Native.CallNextHookEx(hook, n, wp, lp); // sent by a program
            int m = wp.ToInt32(); bool down = m == 0x100 || m == 0x104; var k = (Keys)i.vk;
            switch (k)
            {
                case Keys.LControlKey: case Keys.RControlKey: case Keys.ControlKey: o.c = down; break;
                case Keys.LMenu: case Keys.RMenu: case Keys.Menu: o.a = down; break;
                case Keys.LShiftKey: case Keys.RShiftKey: case Keys.ShiftKey: o.s = down; break;
                case Keys.LWin: case Keys.RWin: o.w = down; break;
                default: if (down) o.BeginInvoke((Action)(() => o.Record(k))); break;
            }
            o.Invalidate(); return (IntPtr)1;
        }
        void Record(Keys k)
        {
            if (!Focused) return; bool any = c || a || s || w;
            key = !any && (k == Keys.Back || k == Keys.Delete || k == Keys.Escape) ? "" : k.ToString();
            if (any && Modifiers != null) Modifiers(c, a, s, w);   // a plain key keeps the chosen modifiers
            StopRecording(); if (Changed != null) Changed(this, EventArgs.Empty);
        }
        protected override bool IsInputKey(Keys keyData) { return true; }
        protected override void OnKeyDown(KeyEventArgs e) { e.Handled = true; e.SuppressKeyPress = true; }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            bool en = Enabled;
            Theme.Fill(g, r, Theme.F(9), Theme.Bg);
            Theme.Stroke(g, r, Theme.F(9), Focused && en ? Theme.Accent : (Hover && en ? Theme.Faint : Theme.Line2), Focused ? 1.5f : 1f);
            if (!en) { Theme.TextCenter(g, key == "" ? "key" : Theme.KeyName(key), Theme.Regular(9f), Theme.Faint, ClientRectangle); return; }
            if (Focused)
            {
                string held = (c ? "Ctrl + " : "") + (a ? "Alt + " : "") + (s ? "Shift + " : "") + (this.w ? "Win + " : "");
                Theme.TextCenter(g, held == "" ? "press keys…" : held + "…", Theme.Regular(9f), Theme.Accent, ClientRectangle); return;
            }
            if (key == "")
            {
                Theme.TextCenter(g, Focused ? "press a key…" : "click to record", Theme.Regular(9f), Focused ? Theme.Accent : Theme.Muted, ClientRectangle);
                return;
            }
            string label = Theme.KeyName(key);
            var sz = Theme.Measure(g, label, Theme.Semi(8.5f));
            float h = Theme.F(22), w = Math.Max(h, sz.Width + Theme.F(14));
            Theme.Keycap(g, label, (Width - w) / 2f, (Height - h) / 2f - Theme.F(1), h, Focused);
        }
    }

    class Stepper : Ctl
    {
        public int Value, Min, Max; public string Prefix = "";
        int hov; // -1 left, 1 right
        public event EventHandler Changed;
        public Stepper(int min, int max, int value) { Min = min; Max = max; Value = value; Cursor = Cursors.Hand; }
        protected override void OnMouseMove(MouseEventArgs e) { int h = e.X < Height ? -1 : e.X > Width - Height ? 1 : 0; if (h != hov) { hov = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hov = 0; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            int v = Value;
            if (e.X < Height) v--; else if (e.X > Width - Height) v++;
            v = Math.Max(Min, Math.Min(Max, v));
            if (v != Value) { Value = v; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
            base.OnMouseDown(e);
        }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            bool en = Enabled;
            Theme.Fill(g, r, Theme.F(9), Theme.Bg);
            Theme.Stroke(g, r, Theme.F(9), Theme.Line2, 1f);
            int hh = Height;
            if (en && hov != 0) Theme.Fill(g, new RectangleF(hov < 0 ? Theme.F(3) : Width - hh + Theme.F(3), Theme.F(3), hh - Theme.F(6), hh - Theme.F(6)), Theme.F(7), Theme.Surface2);
            Color gc = en ? Theme.Muted : Theme.Faint;
            using (var pen = new Pen(gc, Theme.F(1.4f)))
            {
                float cy = Height / 2f, l = hh / 2f, rr = Width - hh / 2f, a = Theme.F(4.5f);
                g.DrawLine(pen, l - a, cy, l + a, cy);
                g.DrawLine(pen, rr - a, cy, rr + a, cy);
                g.DrawLine(pen, rr, cy - a, rr, cy + a);
            }
            Theme.TextCenter(g, Prefix + Value, Theme.Semi(9.5f), en ? Theme.Text : Theme.Faint, new Rectangle(hh, 0, Width - 2 * hh, Height));
        }
    }

    class Slider : Ctl
    {
        public int Value, Min, Max; bool drag;
        public event EventHandler Changed;
        public Slider(int min, int max, int value) { Min = min; Max = max; Value = value; Cursor = Cursors.Hand; }
        float X0 { get { return Theme.F(8); } }
        float X1 { get { return Width - Theme.F(44); } }
        void SetFrom(int x)
        {
            float t = (x - X0) / (X1 - X0);
            int v = Math.Max(Min, Math.Min(Max, (int)Math.Round(Min + t * (Max - Min))));
            if (v != Value) { Value = v; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); }
        }
        protected override void OnMouseDown(MouseEventArgs e) { drag = true; Capture = true; SetFrom(e.X); base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) SetFrom(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; Capture = false; Invalidate(); base.OnMouseUp(e); }
        protected override void Draw(Graphics g)
        {
            float cy = Height / 2f, t = (Value - Min) / (float)(Max - Min), kx = X0 + (X1 - X0) * t;
            using (var p = new Pen(Theme.Line2, Theme.F(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, X0, cy, X1, cy);
            using (var p = new Pen(Theme.Accent, Theme.F(4)) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, X0, cy, kx, cy);
            if (Hover || drag) using (var b = new SolidBrush(Theme.Alpha(Theme.Accent, 50))) g.FillEllipse(b, kx - Theme.F(11), cy - Theme.F(11), Theme.F(22), Theme.F(22));
            using (var b = new SolidBrush(Theme.Text)) g.FillEllipse(b, kx - Theme.F(7), cy - Theme.F(7), Theme.F(14), Theme.F(14));
            Theme.TextCenter(g, Value.ToString(), Theme.Semi(9.5f), Theme.Text, new Rectangle((int)(Width - Theme.F(36)), 0, (int)Theme.F(36), Height));
        }
    }

    class GlyphButton : Ctl
    {
        readonly bool close;
        public GlyphButton(bool close) { this.close = close; }
        protected override void Draw(Graphics g)
        {
            if (Hover) g.Clear(close ? Color.FromArgb(0xC4, 0x2B, 0x1C) : Theme.Surface2);
            float cx = Width / 2f, cy = Height / 2f, a = Theme.F(5);
            using (var p = new Pen(Hover ? Theme.Text : Theme.Muted, Theme.F(1.1f)))
            {
                if (close) { g.DrawLine(p, cx - a, cy - a, cx + a, cy + a); g.DrawLine(p, cx - a, cy + a, cx + a, cy - a); }
                else g.DrawLine(p, cx - a, cy, cx + a, cy);
            }
        }
    }

    // ================================================================ the mouse illustration
    class MouseArt : Ctl
    {
        public Config Cfg;
        public string Selected = "Back";
        string hovered;
        readonly Dictionary<string, float> flash = new Dictionary<string, float>();
        readonly Timer timer;
        public event Action<string> SelectedChanged;

        // logical geometry (96 dpi units)
        const float CX = 300, TOP = 34, BW = 124, BH = 226;
        static float L { get { return CX - BW / 2; } }
        static float R { get { return CX + BW / 2; } }
        static float BOT { get { return TOP + BH; } }

        static readonly string[] Parts = { "Forward", "Back", "Middle" };
        static RectangleF PartRect(string p)
        {
            if (p == "Middle") return new RectangleF(CX - 7, TOP + 24, 14, 40);
            if (p == "Forward") return new RectangleF(L - 9, TOP + 102, 11, 32);
            return new RectangleF(L - 9, TOP + 140, 11, 32);
        }
        // leader: part anchor -> elbow -> label line end; label sits on the line
        static PointF[] Leader(string p)
        {
            if (p == "Middle") return new[] { new PointF(CX + 7, TOP + 44), new PointF(R + 26, TOP + 44), new PointF(R + 50, TOP + 74), new PointF(540, TOP + 74) };
            if (p == "Forward") return new[] { new PointF(L - 9, TOP + 118), new PointF(L - 36, TOP + 118), new PointF(L - 62, TOP + 84), new PointF(28, TOP + 84) };
            return new[] { new PointF(L - 9, TOP + 156), new PointF(L - 36, TOP + 156), new PointF(L - 62, TOP + 204), new PointF(28, TOP + 204) };
        }
        static RectangleF LabelRect(string p)
        {
            var pts = Leader(p); var end = pts[3]; var elbow = pts[2];
            float x0 = Math.Min(end.X, elbow.X), x1 = Math.Max(end.X, elbow.X);
            return new RectangleF(x0, end.Y - 24, x1 - x0, 64);
        }
        static string Title(string p) { return p == "Middle" ? "Wheel click" : p == "Forward" ? "Front side" : "Back side"; }

        public MouseArt()
        {
            Cursor = Cursors.Default;
            timer = new Timer { Interval = 16 };
            timer.Tick += (s, e) =>
            {
                bool any = false;
                foreach (var k in new List<string>(flash.Keys)) { flash[k] = Math.Max(0, flash[k] - 0.035f); if (flash[k] > 0) any = true; }
                if (!any) timer.Stop();
                Invalidate();
            };
        }

        public void Flash(string part) { flash[part] = 1f; timer.Start(); }

        string Hit(Point pt)
        {
            var p = new PointF(pt.X / Theme.Scale, pt.Y / Theme.Scale);
            foreach (var part in Parts)
            {
                var r = PartRect(part); r.Inflate(8, 8);
                if (r.Contains(p) || LabelRect(part).Contains(p)) return part;
            }
            return null;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var h = Hit(e.Location);
            if (h != hovered) { hovered = h; Cursor = h != null ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hovered = null; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            var h = Hit(e.Location);
            if (h != null && h != Selected) { Selected = h; Invalidate(); if (SelectedChanged != null) SelectedChanged(h); }
            base.OnMouseDown(e);
        }

        static GraphicsPath Body()
        {
            var p = new GraphicsPath();
            p.AddBezier(CX, TOP, CX + 50, TOP, R, TOP + 28, R, TOP + 92);
            p.AddBezier(R, TOP + 92, R, TOP + 150, R + 6, BOT - 70, R + 2, BOT - 44);
            p.AddBezier(R + 2, BOT - 44, R - 2, BOT - 6, CX + 30, BOT, CX, BOT);
            p.AddBezier(CX, BOT, CX - 30, BOT, L + 2, BOT - 6, L - 2, BOT - 44);
            p.AddBezier(L - 2, BOT - 44, L - 6, BOT - 70, L, TOP + 150, L, TOP + 92);
            p.AddBezier(L, TOP + 92, L, TOP + 28, CX - 50, TOP, CX, TOP);
            p.CloseFigure();
            return p;
        }

        protected override void Draw(Graphics g)
        {
            float s = Theme.Scale;
            float mcy = TOP + BH / 2;

            // --- shapes, in logical units
            g.ScaleTransform(s, s);

            // dotted field, fading out from the mouse
            using (var b = new SolidBrush(Theme.Line2))
            {
                for (float y = 10; y < Height / s; y += 16)
                    for (float x = 10; x < Width / s; x += 16)
                    {
                        float d = (float)Math.Sqrt((x - CX) * (x - CX) + (y - mcy) * (y - mcy));
                        int a = (int)(150 * (1 - d / 260f));
                        if (a < 8) continue;
                        b.Color = Theme.Alpha(Theme.Line2, a);
                        g.FillEllipse(b, x - 0.9f, y - 0.9f, 1.8f, 1.8f);
                    }
            }
            // soft glow
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(CX - 150, mcy - 140, 300, 280);
                using (var pb = new PathGradientBrush(gp))
                {
                    pb.CenterColor = Theme.Alpha(Theme.Accent, 30);
                    pb.SurroundColors = new[] { Theme.Alpha(Theme.Accent, 0) };
                    g.FillPath(pb, gp);
                }
            }
            // orbit
            using (var pen = new Pen(Theme.Line2, 1f) { DashPattern = new[] { 1f, 5f } })
                g.DrawEllipse(pen, CX - 138, mcy - 138, 276, 276);

            // body
            using (var body = Body())
            {
                using (var lg = new LinearGradientBrush(new PointF(0, TOP), new PointF(0, BOT), Theme.Surface2, Theme.Bg))
                    g.FillPath(lg, body);
                using (var pen = new Pen(Theme.Line2, 1.4f)) g.DrawPath(pen, body);
            }
            using (var pen = new Pen(Theme.Line2, 1.2f))
            {
                g.DrawLine(pen, CX, TOP + 1, CX, TOP + 96);
                g.DrawBezier(pen, L + 1, TOP + 96, L + 34, TOP + 108, R - 34, TOP + 108, R - 1, TOP + 96);
            }
            // subtle top sheen
            using (var pen = new Pen(Theme.Alpha(Theme.Text, 22), 1.2f))
                g.DrawArc(pen, L + 10, TOP + 6, BW - 20, BW - 20, 200, 60);

            // parts + leaders
            foreach (var part in Parts)
            {
                bool sel = part == Selected, hov = part == hovered;
                float fl = flash.ContainsKey(part) ? flash[part] : 0;
                var r = PartRect(part);
                Color stroke = sel ? Theme.Accent : hov ? Theme.Muted : Theme.Line2;
                Color fill = Theme.Lerp(sel ? Theme.AccentDim : Theme.Surface2, Theme.Accent, fl);
                if (fl > 0)
                    using (var b = new SolidBrush(Theme.Alpha(Theme.Accent, (int)(90 * fl))))
                        g.FillEllipse(b, r.X + r.Width / 2 - 22, r.Y + r.Height / 2 - 22, 44, 44);
                Theme.Fill(g, r, r.Width / 2, fill);
                Theme.Stroke(g, r, r.Width / 2, stroke, 1.3f);
                if (part == "Middle")
                    using (var pen = new Pen(Theme.Alpha(stroke, 150), 1f))
                        for (int i = 0; i < 4; i++) g.DrawLine(pen, r.X + 4, r.Y + 10 + i * 6, r.Right - 4, r.Y + 10 + i * 6);

                var pts = Leader(part);
                Color lc = sel ? Theme.Accent : hov ? Theme.Muted : Theme.Line2;
                using (var pen = new Pen(lc, 1f)) g.DrawLines(pen, pts);
                using (var b = new SolidBrush(lc))
                {
                    g.FillEllipse(b, pts[0].X - 2.5f, pts[0].Y - 2.5f, 5, 5);
                    g.FillEllipse(b, pts[3].X - 2f, pts[3].Y - 2f, 4, 4);
                }
            }
            g.ResetTransform();

            // --- text, in device pixels
            foreach (var part in Parts)
            {
                bool sel = part == Selected, hov = part == hovered;
                var pts = Leader(part);
                float lx = Math.Min(pts[2].X, pts[3].X) + (part == "Middle" ? 8 : 0);
                float ly = pts[3].Y;
                Theme.Str(g, Theme.Spaced(Title(part)), Theme.Semi(7.5f), sel ? Theme.Accent : hov ? Theme.Text : Theme.Muted, lx * s, (ly - 19) * s);
                if (Cfg != null) Theme.Caps(g, Cfg.Get(part), lx * s, (ly + 9) * s, false);
            }
        }
    }

    // ================================================================ device panel
    class DevicePanel : Ctl
    {
        public DeviceInfo Info;
        public event EventHandler RefreshClicked;
        RectangleF refreshRect;
        bool refreshHover;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = refreshRect.Contains(e.Location);
            if (h != refreshHover) { refreshHover = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (refreshRect.Contains(e.Location) && RefreshClicked != null) RefreshClicked(this, EventArgs.Empty);
            base.OnMouseDown(e);
        }

        protected override void Draw(Graphics g)
        {
            float s = Theme.Scale;
            var i = Info;
            bool connected = i != null && i.Connection != "Not connected";
            bool awake = i != null && i.MouseAwake && i.Battery >= 0;

            Theme.Str(g, Theme.Spaced("Device"), Theme.Semi(7.5f), Theme.Muted, 0, Theme.F(6));
            Theme.Str(g, "Orochi V2", Theme.Light(22f), Theme.Text, -Theme.F(2), Theme.F(20));
            string sub = i == null ? "looking for the mouse…" : !connected ? "not connected" :
                i.Connection.StartsWith("Bluetooth") ? "Bluetooth" : "2.4 GHz · USB receiver";
            if (connected && !awake) sub += " · asleep";
            using (var b = new SolidBrush(connected && awake ? Theme.Accent : connected ? Theme.Warn : Theme.Faint))
                g.FillEllipse(b, Theme.F(1), Theme.F(68), Theme.F(7), Theme.F(7));
            Theme.Str(g, sub, Theme.Regular(9f), Theme.Muted, Theme.F(14), Theme.F(63));

            // battery ring
            float cx = Theme.F(66), cy = Theme.F(170), r = Theme.F(54), th = Theme.F(7);
            var rect = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
            if (awake)
            {
                using (var p = new Pen(Theme.Line, th)) g.DrawEllipse(p, rect);
                Color c = i.Battery <= 15 ? Theme.Danger : i.Battery <= 30 ? Theme.Warn : Theme.Accent;
                using (var p = new Pen(c, th) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(p, rect, -90, Math.Max(2f, 360f * i.Battery / 100f));
                var num = i.Battery.ToString();
                var f = Theme.Light(24f); var pf = Theme.Regular(10f);
                var ns = Theme.Measure(g, num, f); var ps = Theme.Measure(g, "%", pf);
                float tx = cx - (ns.Width + ps.Width) / 2f;
                Theme.Str(g, num, f, Theme.Text, tx, cy - ns.Height / 2f - Theme.F(2));
                Theme.Str(g, "%", pf, Theme.Muted, tx + ns.Width, cy - Theme.F(4));
                if (i.Battery <= 15)
                    Theme.Str(g, "replace soon", Theme.Regular(8.5f), Theme.Danger, cx - Theme.Measure(g, "replace soon", Theme.Regular(8.5f)).Width / 2f, cy + r + Theme.F(14));
                else
                    Theme.Str(g, "battery", Theme.Regular(8.5f), Theme.Muted, cx - Theme.Measure(g, "battery", Theme.Regular(8.5f)).Width / 2f, cy + r + Theme.F(14));
            }
            else
            {
                using (var p = new Pen(Theme.Line2, Theme.F(1.2f)) { DashPattern = new[] { 1f, 4f } }) g.DrawEllipse(p, rect);
                Theme.TextCenter(g, "—", Theme.Light(20f), Theme.Faint, Rectangle.Round(rect));
                Theme.Str(g, "battery", Theme.Regular(8.5f), Theme.Faint, cx - Theme.Measure(g, "battery", Theme.Regular(8.5f)).Width / 2f, cy + r + Theme.F(14));
            }

            // stats
            float sx = Theme.F(160);
            string[] caps = { "DPI", "Polling", "Firmware" };
            string[] vals = {
                awake && i.Dpi > 0 ? i.Dpi.ToString() : "—",
                awake && i.PollingHz > 0 ? i.PollingHz + " Hz" : "—",
                awake && i.Firmware != null ? i.Firmware : "—" };
            for (int k = 0; k < 3; k++)
            {
                float y = Theme.F(116 + k * 44);
                Theme.Str(g, Theme.Spaced(caps[k]), Theme.Semi(7f), Theme.Muted, sx, y);
                Theme.Str(g, vals[k], Theme.Regular(12f), Theme.Text, sx - Theme.F(1), y + Theme.F(13));
            }

            // refresh
            string rt = "↻  refresh" + (i != null ? "   ·   " + i.Time.ToString("HH:mm") : "");
            var rs = Theme.Measure(g, rt, Theme.Regular(8.5f));
            refreshRect = new RectangleF(0, Theme.F(262), rs.Width + Theme.F(4), rs.Height + Theme.F(6));
            Theme.Str(g, rt, Theme.Regular(8.5f), refreshHover ? Theme.Text : Theme.Faint, 0, Theme.F(265));
        }
    }

    // ================================================================ editor card
    class EditorCard : Ctl
    {
        public string Caption = "", Hint, Note;
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.Fill(g, r, Theme.F(14), Theme.Surface);
            Theme.Stroke(g, r, Theme.F(14), Theme.Line, 1f);
            Theme.Str(g, Theme.Spaced("Editing"), Theme.Semi(7.5f), Theme.Muted, Theme.F(20), Theme.F(16));
            var w = Theme.Measure(g, Theme.Spaced("Editing"), Theme.Semi(7.5f)).Width;
            Theme.Str(g, Caption, Theme.Semi(9.5f), Theme.Text, Theme.F(28) + w, Theme.F(13));
            if (Note != null) Theme.Str(g, Note, Theme.Regular(9f), Theme.Muted, Theme.F(344), Theme.F(56));
            if (Hint == "") return;
            string hint = Hint ?? "tip: with this window focused, pressing a mouse button selects it instead of running its macro";
            var hs = Theme.Measure(g, hint, Theme.Regular(8f));
            Theme.Str(g, hint, Theme.Regular(8f), Theme.Faint, Width - hs.Width - Theme.F(20), Theme.F(15));
        }
    }

    // ================================================================ window
    class SettingsForm : Form
    {
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        readonly Config cfg;
        readonly MouseArt art;
        readonly DevicePanel device;
        readonly EditorCard card;
        readonly Segmented action;
        readonly Chip ctrl, alt, shift, win;
        readonly KeyBox keyBox;
        readonly Stepper repeat;
        readonly Toggle tEnabled, tStart, tAdmin, tLow;
        readonly Action<string> seenHandler;
        readonly Action<DeviceInfo> devHandler;
        bool loading;
        readonly TabStrip tabs;
        readonly List<Control> mousePage = new List<Control>(), padPage = new List<Control>();
        readonly PadArt padArt; readonly PadPanel padPanel; readonly LinkGraph linkGraph; readonly Timer padTimer;
        readonly LineTabs padTabs; readonly List<Control> gamesPage = new List<Control>(), feelPage = new List<Control>(); readonly TryButton[] tries;
        int padTicks; readonly Segmented padMode; readonly Toggle padHide; readonly GameStatus gameStatus;
        static int lastTab; // reopen on the tab that was used last

        static readonly Dictionary<string, string> Pretty = new Dictionary<string, string> {
            { "Back", "Back side button" }, { "Forward", "Front side button" }, { "Middle", "Wheel click" } };

        T Add<T>(T c, float x, float y, float w, float h, Color bg) where T : Control
        {
            c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
            c.BackColor = bg;
            return c;
        }

        public SettingsForm(Config cfg)
        {
            this.cfg = cfg;
            Text = "Grip";
            Icon = App.AppIcon;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            ClientSize = new Size(Theme.S(900), Theme.S(684));
            KeyPreview = true;

            var min = Add(new GlyphButton(false), 808, 0, 46, 38, Theme.Bg);
            var cls = Add(new GlyphButton(true), 854, 0, 46, 38, Theme.Bg);
            min.Click += (s, e) => WindowState = FormWindowState.Minimized;
            cls.Click += (s, e) => Close();
            Controls.Add(min); Controls.Add(cls);
            tabs = Add(new TabStrip("Mouse", "Controller"), 340, 6, 220, 32, Theme.Bg);
            Controls.Add(tabs);

            art = Add(new MouseArt { Cfg = cfg }, 4, 52, 580, 300, Theme.Bg);
            art.SelectedChanged += p => LoadBinding(p);
            Controls.Add(art);

            device = Add(new DevicePanel { Info = App.LastDevice }, 610, 60, 270, 292, Theme.Bg);
            device.RefreshClicked += (s, e) => App.RefreshDevice();
            Controls.Add(device);

            card = Add(new EditorCard(), 24, 366, 852, 104, Theme.Bg);
            Controls.Add(card);
            action = Add(new Segmented("Default", "Keys", "Disabled"), 20, 50, 240, 36, Theme.Surface);
            ctrl = Add(new Chip("Ctrl"), 284, 50, 58, 36, Theme.Surface);
            alt = Add(new Chip("Alt"), 348, 50, 52, 36, Theme.Surface);
            shift = Add(new Chip("Shift"), 406, 50, 60, 36, Theme.Surface);
            win = Add(new Chip("Win"), 472, 50, 54, 36, Theme.Surface);
            keyBox = Add(new KeyBox(), 542, 50, 150, 36, Theme.Surface);
            repeat = Add(new Stepper(1, 50, 1) { Prefix = "× " }, 708, 50, 124, 36, Theme.Surface);
            foreach (Control c in new Control[] { action, ctrl, alt, shift, win, keyBox, repeat }) card.Controls.Add(c);
            action.Changed += (s, e) => { Save(); if (action.SelectedItem == "Keys" && keyBox.Key == "") keyBox.Focus(); };
            ctrl.Changed += (s, e) => Save(); alt.Changed += (s, e) => Save();
            shift.Changed += (s, e) => Save(); win.Changed += (s, e) => Save();
            keyBox.Modifiers += (c, a, sh, w) => { ctrl.Checked = c; alt.Checked = a; shift.Checked = sh; win.Checked = w; };
            keyBox.Changed += (s, e) => Save(); repeat.Changed += (s, e) => Save();

            // pointer column
            var speed = Add(new Slider(1, 20, Clamp(Pointer.Speed, 1, 20)), 150, 516, 274, 32, Theme.Bg);
            speed.Changed += (s, e) => Pointer.Speed = speed.Value;
            var scroll = Add(new Stepper(1, 30, Clamp(Pointer.ScrollLines, 1, 30)), 150, 558, 124, 34, Theme.Bg);
            scroll.Changed += (s, e) => Pointer.ScrollLines = scroll.Value;
            var precision = Add(new Toggle("Enhance pointer precision", null), 24, 604, 400, 32, Theme.Bg);
            precision.Checked = Pointer.Precision;
            precision.Changed += (s, e) => Pointer.Precision = precision.Checked;
            Controls.Add(speed); Controls.Add(scroll); Controls.Add(precision);

            // app column
            tEnabled = Add(new Toggle("Macros enabled", null), 476, 514, 400, 32, Theme.Bg);
            tStart = Add(new Toggle("Start with Windows", null), 476, 550, 400, 32, Theme.Bg);
            tAdmin = Add(new Toggle("Run as administrator", "lets macros reach admin apps like Armoury Crate"), 476, 586, 400, 46, Theme.Bg);
            tLow = Add(new Toggle("Low battery warning", null), 476, 636, 400, 32, Theme.Bg);
            Controls.Add(tEnabled); Controls.Add(tStart); Controls.Add(tAdmin); Controls.Add(tLow);
            SyncToggles();
            tEnabled.Changed += (s, e) => { cfg.Enabled = tEnabled.Checked; cfg.Save(); App.Refresh(); };
            tLow.Changed += (s, e) => { cfg.LowBatteryWarning = tLow.Checked; cfg.Save(); };
            tStart.Changed += (s, e) => { App.ApplyStartup(cfg.RunAsAdmin, tStart.Checked); SyncToggles(); };
            tAdmin.Changed += (s, e) => { App.ApplyStartup(tAdmin.Checked, cfg.StartWithWindows); SyncToggles(); };

            seenHandler = btn => BeginInvoke((Action)(() =>
            {
                art.Flash(btn);
                if (Form.ActiveForm == this && btn != art.Selected) { art.Selected = btn; LoadBinding(btn); art.Invalidate(); }
            }));
            MouseHook.ButtonSeen += seenHandler;
            devHandler = info => { if (IsHandleCreated) BeginInvoke((Action)(() => { device.Info = info; device.Invalidate(); })); };
            App.DeviceUpdated += devHandler;

            Activated += (s, e) => { MouseHook.Inspecting = true; SyncToggles(); };
            Deactivate += (s, e) => MouseHook.Inspecting = false;
            foreach (Control c in Controls) if (c != min && c != cls && c != tabs) mousePage.Add(c);

            padArt = Add(new PadArt(), 4, 52, 580, 410, Theme.Bg);
            padPanel = Add(new PadPanel(), 610, 60, 270, 380, Theme.Bg);
            linkGraph = Add(new LinkGraph(), 24, 496, 402, 176, Theme.Bg);
            padMode = Add(new Segmented("Off", "DualSense", "Xbox"), 476, 524, 400, 36, Theme.Bg);
            padMode.SelectedItem = cfg.PadMode;
            gameStatus = Add(new GameStatus(), 476, 568, 400, 46, Theme.Bg);
            padHide = Add(new Toggle("Hide the real controller", "stops games from seeing two controllers"), 476, 620, 400, 46, Theme.Bg);
            padHide.Checked = cfg.PadHide;
            padMode.Changed += (s, e) => App.SetPadMode(padMode.SelectedItem);
            padHide.Changed += (s, e) => { cfg.PadHide = padHide.Checked; cfg.Save(); App.SyncPad(); };
            padTabs = Add(new LineTabs("Games", "Feel", "Buttons"), 24, 464, 852, 23, Theme.Bg);
            padTabs.Changed += i => ShowPadPage();
            padPage.AddRange(new Control[] { padArt, padPanel, padTabs });
            gamesPage.AddRange(new Control[] { linkGraph, padMode, padHide, gameStatus });

            // what the controller does back
            Action sync = () => { cfg.Save(); App.SyncPad(); };
            var rumble = Add(new Slider(0, 100, Clamp(cfg.PadRumble, 0, 100)), 150, 514, 274, 32, Theme.Bg);
            rumble.Changed += (s, e) => { cfg.PadRumble = rumble.Value; App.SyncPad(); };
            rumble.MouseUp += (s, e) => cfg.Save();
            Func<string, int, float, float, TryButton> tb = (n, ms, x, y) => Add(new TryButton(n, ms) { Latch = ms > 2000 }, x, y, 84, 30, Theme.Bg);
            var trig = Add(new Toggle("Adaptive triggers", null), 24, 618, 402, 28, Theme.Bg);
            trig.Checked = cfg.PadTriggers; trig.Changed += (s, e) => { cfg.PadTriggers = trig.Checked; sync(); };
            // order = request number: 1-2 vibration, 3-5 triggers, 6-8 surfaces, 9 speaker
            tries = new[] { tb("Strong", 20000, 150, 546), tb("Soft", 20000, 242, 546), tb("Resist", 120000, 150, 648), tb("Click", 120000, 242, 648), tb("Buzz", 120000, 334, 648),
                tb("Water", 19700, 150, 582), tb("Sand", 19700, 242, 582), tb("Metal", 19700, 334, 582), tb("Play", 1300, 792, 644) };
            for (int k = 0; k < tries.Length; k++) { int id = k + 1; tries[k].Click += (s, e) => { foreach (var o in tries) if (o != s) o.Off(); if (App.Pad != null) App.Pad.Test(((TryButton)s).On ? id : 0); }; }
            var speaker = Add(new Slider(0, 100, Clamp(cfg.PadSpeaker, 0, 100)), 540, 643, 244, 32, Theme.Bg);
            speaker.Changed += (s, e) => { cfg.PadSpeaker = speaker.Value; App.SyncPad(); }; speaker.MouseUp += (s, e) => cfg.Save();
            var swatch = Add(new Swatches { Value = cfg.PadColor }, 470, 510, 410, 34, Theme.Bg);
            
            var levels = new[] { "Bright", "Medium", "Dim" };
            var bright = Add(new Segmented(levels), 476, 548, 400, 32, Theme.Bg);
            bright.SelectedItem = levels[Clamp(cfg.PadBright, 0, 2)]; 
            var gameLight = Add(new Toggle("Games can change the light", null), 476, 586, 400, 30, Theme.Bg);
            gameLight.Checked = cfg.PadGameLight; gameLight.Changed += (s, e) => { cfg.PadGameLight = gameLight.Checked; sync(); };
            Action mine = () => { cfg.PadColor = swatch.Value; cfg.PadBright = Array.IndexOf(levels, bright.SelectedItem); sync(); };
            swatch.Changed += (s, e) => mine(); bright.Changed += (s, e) => mine();
            var mic = Add(new Toggle("Controller microphone", null), 476, 616, 400, 28, Theme.Bg);
            mic.Checked = cfg.PadMic; mic.Changed += (s, e) => { cfg.PadMic = mic.Checked; sync(); };
            feelPage.AddRange(new Control[] { rumble, trig, speaker, mic, swatch, bright, gameLight }); feelPage.AddRange(tries);
            buttonsPage = Add(new ButtonsPage(cfg, padArt), 24, 492, 852, 186, Theme.Bg); buttonsPage.Visible = false; Controls.Add(buttonsPage);
            foreach (var c in gamesPage) { c.Visible = false; Controls.Add(c); }
            foreach (var c in feelPage) { c.Visible = false; Controls.Add(c); }
            foreach (var c in padPage) { c.Visible = false; Controls.Add(c); }
            padTimer = new Timer { Interval = 15 };
            padTimer.Tick += (s, e) => PadTick();
            tabs.Changed += ShowTab;
            if (lastTab != 0) tabs.Select(lastTab);

            Shown += (s, e) => ActiveControl = null; // don't start with the key box listening
            LoadBinding(art.Selected);
        }

        public void OpenTab(int i) { tabs.Select(i); }

        // The controller process runs while its tab is open, or all the time when games use it.
        void ShowTab(int i)
        {
            lastTab = i; SuspendLayout();
            foreach (var c in mousePage) c.Visible = i == 0;
            foreach (var c in padPage) c.Visible = i == 1;
            ShowPadPage(); ResumeLayout();
            if (i == 1) { App.PadTabOpen(true); padTicks = 0; padTimer.Start(); } else StopPad();
        }
        public void OpenPadPage(int i) { padTabs.Select(i); }
        void ShowPadPage()
        {
            bool on = tabs.Selected == 1; SuspendLayout();
            foreach (var c in gamesPage) c.Visible = on && padTabs.Selected == 0;
            foreach (var c in feelPage) c.Visible = on && padTabs.Selected == 1;
            buttonsPage.Open(on && padTabs.Selected == 2); if (!on || padTabs.Selected != 1) StopTests();
            ResumeLayout(); ActiveControl = null; Invalidate();
        }
        void StopTests() { bool any = false; foreach (var b in tries) { any |= b.On; b.Off(); } if (any && App.Pad != null) App.Pad.Test(0); }
        void StopPad() { if (!padTimer.Enabled) return; StopTests(); padTimer.Stop(); App.PadTabOpen(false); }
        readonly ButtonsPage buttonsPage;
        void PadTick()
        {
            if (App.Pad == null || WindowState == FormWindowState.Minimized) return;
            var s = App.Pad.Read(); padArt.Update(s); if (buttonsPage.Visible && Form.ActiveForm == this) buttonsPage.Pressed(s);
            if (padTicks++ % 10 != 0) return; // numbers and graph refresh about 6 times a second
            if (padMode.SelectedItem != cfg.PadMode) padMode.SelectedItem = cfg.PadMode;
            bool live = s != null && s.Connected; foreach (var b in tries) if (b.Enabled != live) { b.Enabled = live; if (!live) b.Off(); }
            padPanel.Snap = s; padPanel.Invalidate(); linkGraph.Snap = s; linkGraph.Invalidate(); gameStatus.Set(s, cfg.PadMode);
        }

        void SyncToggles()
        {
            tEnabled.Checked = cfg.Enabled; tStart.Checked = cfg.StartWithWindows;
            tAdmin.Checked = cfg.RunAsAdmin; tLow.Checked = cfg.LowBatteryWarning;
        }

        static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }

        void LoadBinding(string part)
        {
            loading = true;
            var b = cfg.Get(part);
            card.Caption = Pretty[part]; card.Invalidate();
            action.SelectedItem = b.Action;
            ctrl.Checked = b.Ctrl; alt.Checked = b.Alt; shift.Checked = b.Shift; win.Checked = b.Win;
            keyBox.Key = b.Key; repeat.Value = Math.Max(1, Math.Min(50, b.Repeat)); repeat.Invalidate();
            UpdateEnabled();
            loading = false;
        }

        void UpdateEnabled()
        {
            bool on = action.SelectedItem == "Keys";
            ctrl.Enabled = alt.Enabled = shift.Enabled = win.Enabled = keyBox.Enabled = repeat.Enabled = on;
        }

        void Save()
        {
            UpdateEnabled();
            if (loading) return;
            var b = cfg.Get(art.Selected);
            b.Action = action.SelectedItem;
            b.Ctrl = ctrl.Checked; b.Alt = alt.Checked; b.Shift = shift.Checked; b.Win = win.Checked;
            b.Key = keyBox.Key; b.Repeat = repeat.Value;
            cfg.Save();
            App.Refresh();
            art.Invalidate();
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.Style |= 0x00020000 | 0x00080000; return cp; } // minimize box + sysmenu (taskbar behaviour)
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); int dark = 1; DwmSetWindowAttribute(Handle, 20, ref dark, 4); } catch { }
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < Theme.S(46)) { ReleaseCapture(); SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); }
            base.OnMouseDown(e);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && !(ActiveControl is KeyBox)) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Prep(g);
            float s = Theme.Scale;

            // title
            g.DrawIcon(new Icon(App.AppIcon, Theme.S(18), Theme.S(18)), new Rectangle(Theme.S(22), Theme.S(12), Theme.S(18), Theme.S(18)));
            Theme.Str(g, "Grip", Theme.Semi(9.5f), Theme.Text, Theme.F(48), Theme.F(12));
            float tw = Theme.Measure(g, "Grip", Theme.Semi(9.5f)).Width;
            if (Startup.IsAdmin()) Theme.Str(g, "·  administrator", Theme.Regular(9f), Theme.Faint, Theme.F(56) + tw, Theme.F(13));

            // section headings
            if (tabs.Selected == 0) using (var pen = new Pen(Theme.Line, 1f)) g.DrawLine(pen, Theme.F(24), Theme.F(486), Theme.F(876), Theme.F(486));
            if (tabs.Selected == 0)
            {
                Theme.Str(g, Theme.Spaced("Pointer"), Theme.Semi(7.5f), Theme.Muted, Theme.F(24), Theme.F(496));
                Theme.Str(g, Theme.Spaced("App"), Theme.Semi(7.5f), Theme.Muted, Theme.F(476), Theme.F(496));
                Theme.Str(g, "Pointer speed", Theme.Regular(9.5f), Theme.Text, Theme.F(24), Theme.F(522));
                Theme.Str(g, "Scroll lines", Theme.Regular(9.5f), Theme.Text, Theme.F(24), Theme.F(565));
                using (var pen = new Pen(Theme.Line, 1f)) g.DrawLine(pen, Theme.F(450), Theme.F(514), Theme.F(450), Theme.F(664));
            }

            if (tabs.Selected == 1)
            {
                if (padTabs.Selected == 2) { }
                else if (padTabs.Selected == 0) Theme.Str(g, Theme.Spaced("Games see"), Theme.Semi(7.5f), Theme.Muted, Theme.F(476), Theme.F(498));
                else
                {
                    var rf = Theme.Regular(9.5f);
                    Theme.Str(g, Theme.Spaced("Haptics and triggers"), Theme.Semi(7.5f), Theme.Muted, Theme.F(24), Theme.F(496));
                    Theme.Str(g, Theme.Spaced("Light"), Theme.Semi(7.5f), Theme.Muted, Theme.F(476), Theme.F(496));
                    Theme.Str(g, "Strength", rf, Theme.Text, Theme.F(24), Theme.F(520));
                    Theme.Str(g, "Vibration", rf, Theme.Muted, Theme.F(24), Theme.F(552));
                    Theme.Str(g, "Surfaces", rf, Theme.Muted, Theme.F(24), Theme.F(588));
                    Theme.Str(g, "Triggers", rf, Theme.Muted, Theme.F(24), Theme.F(654));
                    Theme.Str(g, "Speaker", rf, Theme.Text, Theme.F(476), Theme.F(650));
                }
                if (padTabs.Selected != 2) using (var pen = new Pen(Theme.Line, 1f)) g.DrawLine(pen, Theme.F(450), Theme.F(514), Theme.F(450), Theme.F(664));
            }

            // hairline frame
            using (var pen = new Pen(Theme.Line, 1f)) g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            StopPad();
            MouseHook.Inspecting = false;
            MouseHook.ButtonSeen -= seenHandler;
            App.DeviceUpdated -= devHandler;
            base.OnFormClosed(e);
        }
    }
}
