// Controller tab: live line drawing, status panel and connection graph.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Grip
{
    class TabStrip : Ctl
    {
        readonly string[] items; int sel, hov = -1;
        public event Action<int> Changed;
        public int Selected { get { return sel; } }
        public TabStrip(params string[] items) { this.items = items; Cursor = Cursors.Hand; }
        int At(int x) { return Math.Max(0, Math.Min(items.Length - 1, x * items.Length / Math.Max(1, Width))); }
        public void Select(int i) { if (i == sel) return; sel = i; Invalidate(); if (Changed != null) Changed(i); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != hov) { hov = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Select(At(e.X)); base.OnMouseDown(e); }
        protected override void Draw(Graphics g)
        {
            int w = Width / items.Length;
            for (int i = 0; i < items.Length; i++)
            {
                var f = i == sel ? Theme.Semi(9.5f) : Theme.Regular(9.5f);
                Theme.TextCenter(g, items[i], f, i == sel ? Theme.Text : i == hov ? Theme.Text : Theme.Muted, new Rectangle(i * w, 0, w, Height - Theme.S(4)));
                if (i != sel) continue;
                float tw = Theme.Measure(g, items[i], f).Width;
                Theme.Fill(g, new RectangleF(i * w + (w - tw) / 2f, Height - Theme.F(4), tw, Theme.F(2)), Theme.F(1), Theme.Accent);
            }
        }
    }

    // Small caps tabs that sit on a hairline
    class LineTabs : Ctl
    {
        readonly string[] items; int sel, hov = -1; float[] at;
        public event Action<int> Changed; public int Selected { get { return sel; } }
        public LineTabs(params string[] items) { this.items = items; Cursor = Cursors.Hand; at = new float[items.Length + 1]; }
        int At(int x) { for (int i = 0; i < items.Length; i++) if (x < at[i + 1]) return i; return -1; }
        public void Select(int i) { if (i < 0 || i == sel) return; sel = i; Invalidate(); if (Changed != null) Changed(i); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != hov) { hov = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Select(At(e.X)); base.OnMouseDown(e); }
        protected override void Draw(Graphics g)
        {
            using (var pen = new Pen(Theme.Line, 1f)) g.DrawLine(pen, 0, Height - 1, Width, Height - 1);
            float x = 0; var f = Theme.Semi(7.5f);
            for (int i = 0; i < items.Length; i++)
            {
                string t = Theme.Spaced(items[i]); float w = Theme.Measure(g, t, f).Width; at[i] = x;
                Theme.Str(g, t, f, i == sel ? Theme.Accent : i == hov ? Theme.Text : Theme.Muted, x, Theme.F(4));
                if (i == sel) Theme.Fill(g, new RectangleF(x, Height - Theme.F(2), w, Theme.F(2)), 1, Theme.Accent);
                x += w + Theme.F(28); at[i + 1] = x;
            }
        }
    }

    // Button that stays lit while its effect plays
    class TryButton : Ctl
    {
        readonly int ms; readonly Timer t; public bool Latch; public bool On { get { return t.Enabled; } } // Latch: a second click switches it off
        public TryButton(string text, int ms) { Text = text; this.ms = ms; Cursor = Cursors.Hand; t = new Timer(); t.Tick += (s, e) => { t.Stop(); Invalidate(); }; }
        public void Off() { t.Stop(); Invalidate(); }
        protected override void OnClick(EventArgs e) { bool stop = Latch && t.Enabled; t.Stop(); if (!stop) { t.Interval = ms; t.Start(); } Invalidate(); base.OnClick(e); }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1); bool on = t.Enabled && Enabled;
            Theme.Fill(g, r, r.Height / 2, on ? Theme.AccentDim : Hover && Enabled ? Theme.Surface2 : BackColor);
            Theme.Stroke(g, r, r.Height / 2, on ? Theme.Alpha(Theme.Accent, 160) : Enabled ? Theme.Line2 : Theme.Line, 1f);
            Theme.TextCenter(g, Text, Theme.Regular(9f), on ? Theme.Accent : Enabled ? Theme.Text : Theme.Faint, ClientRectangle);
        }
    }

    class Swatches : Ctl
    {
        static readonly int[] Colors = { 0x4ADE80, 0x22D3EE, 0x3B82F6, 0x8B5CF6, 0xEC4899, 0xEF4444, 0xF59E0B, 0xFFFFFF, 0x000000 };
        int hov = -1; public int Value; public event EventHandler Changed;
        public Swatches() { Cursor = Cursors.Hand; }
        float Step { get { return (Width - Theme.F(26)) / (Colors.Length - 1f); } }
        int At(int x) { return Math.Max(0, Math.Min(Colors.Length - 1, (int)Math.Round((x - Theme.F(13)) / Step))); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.X); if (h != hov) { hov = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hov = -1; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Value = Colors[At(e.X)]; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); base.OnMouseDown(e); }
        protected override void Draw(Graphics g)
        {
            for (int i = 0; i < Colors.Length; i++)
            {
                float cx = Theme.F(13) + i * Step, cy = Height / 2f, r = Theme.F(8); var c = Color.FromArgb(255, Color.FromArgb(Colors[i]));
                if (Colors[i] == Value || i == hov) using (var p = new Pen(Colors[i] == Value ? Theme.Text : Theme.Line2, Theme.F(1.4f))) g.DrawEllipse(p, cx - r - Theme.F(4), cy - r - Theme.F(4), 2 * r + Theme.F(8), 2 * r + Theme.F(8));
                using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);
                if (Colors[i] == 0) using (var p = new Pen(Theme.Faint, 1f)) { g.DrawEllipse(p, cx - r, cy - r, 2 * r, 2 * r); g.DrawLine(p, cx - r * 0.7f, cy + r * 0.7f, cx + r * 0.7f, cy - r * 0.7f); }
            }
        }
    }

    class PadArt : Ctl
    {
        PadSnapshot snap; Bitmap back;
        const float CX = 290, DY = 22;
        public string Selected;                    // source being edited, null when not editing
        public Func<string, string> MapText;       // what a source is mapped to, "" when nothing
        public event Action<string> Picked; string hovPart;
        static readonly System.Collections.Generic.Dictionary<string, RectangleF> Parts = new System.Collections.Generic.Dictionary<string, RectangleF> {
            { "L2", new RectangleF(CX - 162, 26 + DY, 64, 30) }, { "R2", new RectangleF(CX + 98, 26 + DY, 64, 30) }, { "L1", new RectangleF(CX - 162, 64 + DY, 64, 12) }, { "R1", new RectangleF(CX + 98, 64 + DY, 64, 12) },
            { "Touchpad", new RectangleF(CX - 72, 100 + DY, 144, 68) }, { "Create", new RectangleF(CX - 90, 104 + DY, 8, 18) }, { "Options", new RectangleF(CX + 82, 104 + DY, 8, 18) }, { "PS", Dot(CX, 200 + DY, 9) }, { "Mute", new RectangleF(CX - 11, 219 + DY, 22, 6) },
            { "Up", new RectangleF(CX - 138, 123 + DY, 16, 20) }, { "Down", new RectangleF(CX - 138, 161 + DY, 16, 20) }, { "Left", new RectangleF(CX - 159, 144 + DY, 20, 16) }, { "Right", new RectangleF(CX - 121, 144 + DY, 20, 16) },
            { "Triangle", Dot(CX + 130, 131 + DY, 10) }, { "Cross", Dot(CX + 130, 173 + DY, 10) }, { "Square", Dot(CX + 109, 152 + DY, 10) }, { "Circle", Dot(CX + 151, 152 + DY, 10) },
            { "L3", Dot(CX - 64, 214 + DY, 30) }, { "R3", Dot(CX + 64, 214 + DY, 30) }, { "FnLeft", new RectangleF(CX - 77, 250 + DY, 26, 10) }, { "FnRight", new RectangleF(CX + 51, 250 + DY, 26, 10) },
            { "PaddleLeft", new RectangleF(CX - 183, 256 + DY, 14, 40) }, { "PaddleRight", new RectangleF(CX + 169, 256 + DY, 14, 40) } };
        static readonly string[] Captioned = { "PaddleLeft", "FnLeft", "FnRight", "PaddleRight" }; const float LY = 350 + DY;
        string Hit(Point pt)
        {
            float x = pt.X / Theme.Scale, y = pt.Y / Theme.Scale; string best = null; float area = 1e9f;
            for (int i = 0; i < 4; i++) { float a = new[] { 30f, 166f, 344f, 480f }[i]; if (x >= a && x <= a + 70 && y >= LY - 6 && y <= LY + 36) return Captioned[i]; }
            foreach (var kv in Parts) { var r = kv.Value; r.Inflate(5, 5); if (r.Contains(x, y) && r.Width * r.Height < area) { area = r.Width * r.Height; best = kv.Key; } }
            return best;
        }
        protected override void OnMouseMove(MouseEventArgs e) { string h = Selected == null ? null : Hit(e.Location); if (h != hovPart) { hovPart = h; Cursor = h == null ? Cursors.Default : Cursors.Hand; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hovPart = null; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { string h = Selected == null ? null : Hit(e.Location); if (h != null && Picked != null) Picked(h); base.OnMouseDown(e); }

        public void Update(PadSnapshot s)
        {
            bool a = s != null && s.Connected, b = snap != null && snap.Connected;
            if (a == b && (!a || s.State.Equals(snap.State))) { snap = s; return; } // nothing moved
            snap = s; Invalidate();
        }

        // Right half as beziers from the top centre to the bottom centre; the left half is mirrored.
        static readonly float[] Half = {
            0, 92,   40, 92, 70, 92, 95, 92,   110, 84, 150, 84, 165, 98,   192, 130, 214, 230, 212, 290,
            211, 324, 180, 330, 163, 304,   146, 276, 130, 256, 112, 252,   80, 247, 40, 248, 0, 248 };
        static GraphicsPath Body()
        {
            int n = Half.Length / 2; var r = new PointF[n]; var l = new PointF[n];
            for (int i = 0; i < n; i++) { r[i] = new PointF(CX + Half[i * 2], Half[i * 2 + 1] + DY); l[n - 1 - i] = new PointF(CX - Half[i * 2], Half[i * 2 + 1] + DY); }
            var p = new GraphicsPath(); p.AddBeziers(r); p.AddBeziers(l); p.CloseFigure(); return p;
        }

        void DrawBack(Graphics g)
        {
            float s = Theme.Scale; g.Clear(Theme.Bg); Theme.Prep(g); g.ScaleTransform(s, s);
            float my = 176 + DY;
            using (var b = new SolidBrush(Theme.Line2))
                for (float y = 10; y < Height / s; y += 16)
                    for (float x = 10; x < Width / s; x += 16)
                    {
                        float dx = (x - CX) * 0.8f, d = (float)Math.Sqrt(dx * dx + (y - my) * (y - my));
                        int a = (int)(150 * (1 - d / 250f)); if (a < 8) continue;
                        b.Color = Theme.Alpha(Theme.Line2, a); g.FillEllipse(b, x - 0.9f, y - 0.9f, 1.8f, 1.8f);
                    }
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(CX - 240, my - 170, 480, 340);
                using (var pb = new PathGradientBrush(gp)) { pb.CenterColor = Theme.Alpha(Theme.Accent, 26); pb.SurroundColors = new[] { Theme.Alpha(Theme.Accent, 0) }; g.FillPath(pb, gp); }
            }
            using (var body = Body())
            {
                using (var lg = new LinearGradientBrush(new PointF(0, 80 + DY), new PointF(0, 332 + DY), Theme.Surface2, Theme.Bg)) g.FillPath(lg, body);
                using (var pen = new Pen(Theme.Line2, 1.4f)) g.DrawPath(pen, body);
            }
            g.ResetTransform();
        }

        static void Part(Graphics g, RectangleF r, float rad, bool on)
        {
            if (on) { var h = r; h.Inflate(5, 5); Theme.Fill(g, h, rad + 5, Theme.Alpha(Theme.Accent, 50)); }
            Theme.Fill(g, r, rad, on ? Theme.Accent : Theme.Surface2);
            Theme.Stroke(g, r, rad, on ? Theme.Accent : Theme.Line2, 1.3f);
        }
        static RectangleF Dot(float x, float y, float r) { return new RectangleF(x - r, y - r, 2 * r, 2 * r); }

        protected override void Draw(Graphics g)
        {
            if (back == null || back.Size != Size)
            {
                if (back != null) back.Dispose();
                back = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
                using (var bg = Graphics.FromImage(back)) DrawBack(bg);
            }
            g.DrawImageUnscaled(back, 0, 0);
            bool live = snap != null && snap.Connected;
            var st = live ? snap.State : new PadState { LX = 128, LY = 128, RX = 128, RY = 128 };
            Func<PadButtons, bool> on = b => (st.Buttons & b) != 0;
            float s = Theme.Scale; g.ScaleTransform(s, s);

            // triggers fill with the pull, shoulders light up
            for (int side = -1; side <= 1; side += 2)
            {
                byte v = side < 0 ? st.L2 : st.R2; float x = CX + side * 130 - 32;
                var tr = new RectangleF(x, 26 + DY, 64, 30);
                Theme.Fill(g, tr, 9, Theme.Surface2);
                if (v > 0)
                {
                    var old = g.Save(); float fh = 30 * v / 255f; // pulled from the top down
                    using (var clip = Theme.Round(tr, 9)) g.SetClip(clip, CombineMode.Intersect);
                    using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, x, 26 + DY, 64, fh);
                    g.Restore(old);
                }
                Theme.Stroke(g, tr, 9, v > 0 ? Theme.Accent : Theme.Line2, 1.3f);
                Part(g, new RectangleF(x, 64 + DY, 64, 12), 6, on(side < 0 ? PadButtons.L1 : PadButtons.R1));
            }

            Part(g, new RectangleF(CX - 72, 100 + DY, 144, 68), 12, on(PadButtons.Touchpad));
            Part(g, new RectangleF(CX - 90, 104 + DY, 8, 18), 4, on(PadButtons.Create));
            Part(g, new RectangleF(CX + 82, 104 + DY, 8, 18), 4, on(PadButtons.Options));
            Part(g, Dot(CX, 200 + DY, 9), 9, on(PadButtons.PS));
            Part(g, new RectangleF(CX - 11, 219 + DY, 22, 6), 3, on(PadButtons.Mute));

            float dx = CX - 130, fx = CX + 130, cy = 152 + DY;
            Part(g, new RectangleF(dx - 8, cy - 29, 16, 20), 5, on(PadButtons.Up));
            Part(g, new RectangleF(dx - 8, cy + 9, 16, 20), 5, on(PadButtons.Down));
            Part(g, new RectangleF(dx - 29, cy - 8, 20, 16), 5, on(PadButtons.Left));
            Part(g, new RectangleF(dx + 9, cy - 8, 20, 16), 5, on(PadButtons.Right));
            Part(g, Dot(fx, cy - 21, 10), 10, on(PadButtons.Triangle));
            Part(g, Dot(fx, cy + 21, 10), 10, on(PadButtons.Cross));
            Part(g, Dot(fx - 21, cy, 10), 10, on(PadButtons.Square));
            Part(g, Dot(fx + 21, cy, 10), 10, on(PadButtons.Circle));
            Glyphs(g, fx, cy, on);

            for (int side = -1; side <= 1; side += 2)
            {
                float x = CX + side * 64, y = 214 + DY;
                byte sx = side < 0 ? st.LX : st.RX, sy = side < 0 ? st.LY : st.RY;
                float ox = (sx - 128) / 128f, oy = (sy - 128) / 128f;
                bool click = on(side < 0 ? PadButtons.L3 : PadButtons.R3), moved = ox * ox + oy * oy > 0.01f;
                Theme.Fill(g, Dot(x, y, 30), 30, Theme.Bg);
                Theme.Stroke(g, Dot(x, y, 30), 30, moved ? Theme.Alpha(Theme.Accent, 150) : Theme.Line2, 1.3f);
                float kx = x + ox * 11, ky = y + oy * 11;
                Theme.Fill(g, Dot(kx, ky, 18), 18, click ? Theme.Accent : Theme.Surface2);
                Theme.Stroke(g, Dot(kx, ky, 18), 18, moved || click ? Theme.Accent : Theme.Line2, 1.3f);
                Theme.Stroke(g, Dot(kx, ky, 12), 12, click ? Theme.Bg : Theme.Line2, 1f);
            }

            // Edge extras: Fn below the sticks, paddles behind the grips (dashed), with captions
            bool edge = snap == null || !snap.Connected || snap.Edge;
            var caps = new[] { "Left paddle", "Left Fn", "Right Fn", "Right paddle" };
            var btn = new[] { PadButtons.PaddleLeft, PadButtons.FnLeft, PadButtons.FnRight, PadButtons.PaddleRight };
            var from = new[] { new PointF(CX - 176, 282 + DY), new PointF(CX - 64, 258 + DY), new PointF(CX + 64, 258 + DY), new PointF(CX + 176, 282 + DY) };
            float ly = LY; var lineEnd = new[] { 30f, 166f, 414f, 550f };
            var elbow = new[] { 100f, 236f, 344f, 480f };
            if (edge)
                for (int i = 0; i < 4; i++)
                {
                    bool p = on(btn[i]); Color c = p ? Theme.Accent : Theme.Line2;
                    using (var pen = new Pen(c, 1f)) g.DrawLines(pen, new[] { from[i], new PointF(elbow[i], ly), new PointF(lineEnd[i], ly) });
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, lineEnd[i] - 2, ly - 2, 4, 4);
                    if (i == 1 || i == 2) Part(g, new RectangleF(from[i].X - 13, from[i].Y - 8, 26, 10), 5, p);
                    else
                    {
                        var r = new RectangleF(from[i].X - 7, from[i].Y - 26, 14, 40);
                        if (p) { Part(g, r, 7, true); continue; }
                        using (var path = Theme.Round(r, 7)) using (var pen = new Pen(Theme.Faint, 1.2f) { DashPattern = new[] { 3f, 3f } }) g.DrawPath(pen, path);
                    }
                }
            if (Selected != null)
                foreach (var kv in Parts)
                {
                    bool sel = kv.Key == Selected, hov = kv.Key == hovPart; var r = kv.Value; float rad = Math.Min(Math.Min(r.Width, r.Height) / 2, 12);
                    if (sel || hov) { r.Inflate(4, 4); Theme.Stroke(g, r, rad + 4, sel ? Theme.Accent : Theme.Faint, 1.5f); }
                    if (MapText != null && MapText(kv.Key) != "" && !PadNames.IsExtra(kv.Key)) using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, kv.Value.Right - 1, kv.Value.Y - 4, 5, 5); // has its own job
                }
            g.ResetTransform();

            if (edge && MapText != null)
                for (int i = 0; i < 4; i++)
                {
                    string t = MapText(btn[i].ToString()); if (t == "") continue; var f = Theme.Regular(8.5f);
                    float tw = Theme.Measure(g, t, f).Width; Theme.Str(g, t, f, Theme.Text, i < 2 ? lineEnd[i] * s : lineEnd[i] * s - tw, (ly + 20) * s);
                }
            if (edge)
                for (int i = 0; i < 4; i++)
                {
                    string t = Theme.Spaced(caps[i]); var f = Theme.Semi(7f);
                    float tx = i < 2 ? lineEnd[i] * s : lineEnd[i] * s - Theme.Measure(g, t, f).Width;
                    Theme.Str(g, t, f, on(btn[i]) ? Theme.Accent : Theme.Muted, tx, (ly + 8) * s);
                }
            for (int side = -1; side <= 1; side += 2)
            {
                byte v = side < 0 ? st.L2 : st.R2; string t = (side < 0 ? "L2" : "R2") + "  " + (v * 100 / 255) + "%"; var f = Theme.Regular(8.5f);
                float x = side < 0 ? (CX - 172) * s - Theme.Measure(g, t, f).Width : (CX + 172) * s;
                Theme.Str(g, t, f, v > 0 ? Theme.Accent : Theme.Faint, x, (32 + DY) * s);
            }
        }

        static void Glyphs(Graphics g, float x, float y, Func<PadButtons, bool> on)
        {
            Func<PadButtons, Pen> pen = b => new Pen(on(b) ? Theme.Bg : Theme.Muted, 1.2f);
            using (var p = pen(PadButtons.Triangle)) g.DrawPolygon(p, new[] { new PointF(x, y - 26), new PointF(x + 4.4f, y - 18.4f), new PointF(x - 4.4f, y - 18.4f) });
            using (var p = pen(PadButtons.Circle)) g.DrawEllipse(p, x + 17, y - 4, 8, 8);
            using (var p = pen(PadButtons.Square)) g.DrawRectangle(p, x - 24.5f, y - 3.5f, 7, 7);
            using (var p = pen(PadButtons.Cross)) { g.DrawLine(p, x - 3.6f, y + 17.4f, x + 3.6f, y + 24.6f); g.DrawLine(p, x - 3.6f, y + 24.6f, x + 3.6f, y + 17.4f); }
        }
    }

    class PadPanel : Ctl
    {
        public PadSnapshot Snap;
        static string Axis(byte v) { float f = (v - 128) / 128f; return (f < 0 ? "\u2212" : "+") + Math.Abs(f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }
        protected override void Draw(Graphics g)
        {
            var p = Snap; bool live = p != null && p.Connected;
            Theme.Str(g, Theme.Spaced("Controller"), Theme.Semi(7.5f), Theme.Muted, 0, Theme.F(6));
            Theme.Str(g, live && !p.Edge ? "DualSense" : "DualSense Edge", Theme.Light(22f), Theme.Text, -Theme.F(2), Theme.F(20));
            string sub = live ? (p.Bluetooth ? "Bluetooth" : "USB cable") + (p.State.PowerState == 1 ? " \u00B7 charging" : p.State.PowerState == 2 ? " \u00B7 fully charged" : "") : p == null ? "starting\u2026" : p.Drops > 0 ? "connection lost, retrying" : "not connected";
            using (var b = new SolidBrush(live ? Theme.Accent : p != null && p.Drops > 0 ? Theme.Warn : Theme.Faint)) g.FillEllipse(b, Theme.F(1), Theme.F(68), Theme.F(7), Theme.F(7));
            Theme.Str(g, sub, Theme.Regular(9f), Theme.Muted, Theme.F(14), Theme.F(63));

            float cx = Theme.F(66), cy = Theme.F(170), r = Theme.F(54), th = Theme.F(7);
            var rect = new RectangleF(cx - r, cy - r, 2 * r, 2 * r); var small = Theme.Regular(8.5f);
            if (live)
            {
                int pct = p.State.BatteryPercent; bool low = pct <= 15 && p.State.PowerState == 0;
                using (var pen = new Pen(Theme.Line, th)) g.DrawEllipse(pen, rect);
                using (var pen = new Pen(low ? Theme.Danger : pct <= 30 ? Theme.Warn : Theme.Accent, th) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawArc(pen, rect, -90, 360f * pct / 100f);
                var f = Theme.Light(24f); var pf = Theme.Regular(10f); var ns = Theme.Measure(g, pct.ToString(), f); float tx = cx - (ns.Width + Theme.Measure(g, "%", pf).Width) / 2f;
                Theme.Str(g, pct.ToString(), f, Theme.Text, tx, cy - ns.Height / 2f - Theme.F(2));
                Theme.Str(g, "%", pf, Theme.Muted, tx + ns.Width, cy - Theme.F(4));
                string t = low ? "charge soon" : "battery";
                Theme.Str(g, t, small, low ? Theme.Danger : Theme.Muted, cx - Theme.Measure(g, t, small).Width / 2f, cy + r + Theme.F(14));
            }
            else
            {
                using (var pen = new Pen(Theme.Line2, Theme.F(1.2f)) { DashPattern = new[] { 1f, 4f } }) g.DrawEllipse(pen, rect);
                Theme.TextCenter(g, "\u2014", Theme.Light(20f), Theme.Faint, Rectangle.Round(rect));
                Theme.Str(g, "press PS to connect", small, Theme.Faint, Theme.F(2), cy + r + Theme.F(14));
            }

            float lps = 0, longest = 0; bool q = live && p.Quality(10, out lps, out longest);
            string[] caps = { "Updates", "Longest gap", "Firmware" };
            string[] vals = { live && p.Rate > 0 ? p.Rate.ToString("0") + " / s" : "\u2014", q ? longest.ToString("0") + " ms" : "\u2014", live && p.Firmware > 0 ? "v" + (p.Firmware >> 8) + "." + (p.Firmware & 0xFF) : "\u2014" };
            for (int k = 0; k < 3; k++)
            {
                float y = Theme.F(116 + k * 44);
                Theme.Str(g, Theme.Spaced(caps[k]), Theme.Semi(7f), Theme.Muted, Theme.F(160), y);
                Theme.Str(g, vals[k], Theme.Regular(12f), Theme.Text, Theme.F(159), y + Theme.F(13));
            }
            string[] sc = { "Left stick", "Right stick" };
            for (int k = 0; k < 2; k++)
            {
                float x = Theme.F(k * 160), y = Theme.F(294);
                Theme.Str(g, Theme.Spaced(sc[k]), Theme.Semi(7f), Theme.Muted, x, y);
                string v = !live ? "\u2014" : k == 0 ? Axis(p.State.LX) + "  " + Axis(p.State.LY) : Axis(p.State.RX) + "  " + Axis(p.State.RY);
                Theme.Str(g, v, Theme.Regular(10.5f), Theme.Text, x - Theme.F(1), y + Theme.F(13));
            }
        }
    }

    class GameStatus : Ctl
    {
        string head = "", sub = ""; Color c = Theme.Faint;
        public void Set(PadSnapshot s, string mode)
        {
            string h, t; Color k = Theme.Faint;
            if (mode == "Off") { h = "Games use your controller directly"; t = "choose DualSense or Xbox for steadier drop handling"; }
            else if (s == null) { h = "Starting\u2026"; t = ""; }
            else if (s.Virtual == 3) { h = "Not working"; t = s.Message; k = Theme.Danger; }
            else if (s.Virtual == 2)
            {
                k = s.Connected ? Theme.Accent : Theme.Warn;
                h = s.Connected ? "Ready" : "Waiting for your controller";
                t = !s.Connected ? "games keep theirs for 5 minutes" : mode == "Xbox" ? "works with nearly every game" : "for games that support the DualSense";
                if (s.Connected && s.Hidden) h += "  \u00B7  real one hidden";
            }
            else if (s.Virtual == 1) { h = "Plugging in\u2026"; t = ""; }
            else { h = "Waiting for your controller"; t = "press PS to connect"; }
            if (h == head && t == sub && k == c) return;
            head = h; sub = t; c = k; Invalidate();
        }
        protected override void Draw(Graphics g)
        {
            using (var b = new SolidBrush(c)) g.FillEllipse(b, 0, Theme.F(8), Theme.F(7), Theme.F(7));
            Theme.Str(g, head, Theme.Regular(9.5f), Theme.Text, Theme.F(16), Theme.F(2));
            Theme.Str(g, sub, Theme.Regular(8.5f), Theme.Muted, Theme.F(16), Theme.F(22));
        }
    }

    class LinkGraph : Ctl
    {
        public PadSnapshot Snap;
        protected override void Draw(Graphics g)
        {
            var p = Snap; bool live = p != null && p.Connected;
            Theme.Str(g, Theme.Spaced("Connection"), Theme.Semi(7.5f), Theme.Muted, 0, Theme.F(2));
            string word = "waiting for the controller", hint = null; Color c = Theme.Faint; float lps, longest;
            if (live)
            {
                word = "measuring\u2026";
                if (p.Quality(10, out lps, out longest))
                {
                    if (lps < 5 && longest < 80) { word = "steady"; c = Theme.Accent; }
                    else
                    {
                        word = lps < 9 ? "slightly uneven" : "uneven"; c = lps < 9 ? Theme.Warn : Theme.Danger;
                        if (p.Bluetooth) hint = "keep Wi-Fi off 2.4 GHz and move closer to the PC";
                    }
                }
            }
            if (p != null && p.Drops > 0) word += "  \u00B7  " + p.Drops + (p.Drops == 1 ? " drop" : " drops");
            var f = Theme.Regular(9f); float ww = Theme.Measure(g, word, f).Width;
            Theme.Str(g, word, f, c, Width - ww, 0);

            float top = Theme.F(30), bottom = Height - Theme.F(30), h = bottom - top, right = Width - Theme.F(44), max = 100;
            foreach (int ms in new[] { 0, 50, 100 })
            {
                float y = bottom - h * ms / max;
                using (var pen = new Pen(Theme.Line, 1f)) g.DrawLine(pen, 0, y, right, y);
                Theme.Str(g, ms + " ms", Theme.Regular(7.5f), Theme.Faint, right + Theme.F(8), y - Theme.F(7));
            }
            if (p != null)
            {
                float w = right / PadSnapshot.Buckets;
                for (int i = 0; i < PadSnapshot.Buckets; i++)
                {
                    float v = p.Gap[(p.Head + i) % PadSnapshot.Buckets]; if (v == 0) continue;
                    if (v < 0) { using (var b = new SolidBrush(Theme.Alpha(Theme.Faint, 40))) g.FillRectangle(b, i * w, top, w + 0.5f, h); continue; }
                    float bh = Math.Max(1, h * Math.Min(v, max) / max);
                    using (var b = new SolidBrush(v <= 40 ? Theme.Alpha(Theme.Accent, 190) : v <= 80 ? Theme.Warn : Theme.Danger)) g.FillRectangle(b, i * w, bottom - bh, Math.Max(1f, w - Theme.F(1)), bh);
                }
            }
            Theme.Str(g, hint ?? "longest wait between updates, last 60 seconds", Theme.Regular(8.5f), hint != null ? Theme.Muted : Theme.Faint, 0, Height - Theme.F(20));
        }
    }
}
