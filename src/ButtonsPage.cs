// Buttons page of the Controller tab: profiles, stick deadzones and what each button does.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace Grip
{
    class DarkMenu : ToolStripProfessionalRenderer
    {
        class Colors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground { get { return Theme.Surface; } }
            public override Color ImageMarginGradientBegin { get { return Theme.Surface; } }
            public override Color ImageMarginGradientMiddle { get { return Theme.Surface; } }
            public override Color ImageMarginGradientEnd { get { return Theme.Surface; } }
            public override Color MenuItemSelected { get { return Theme.Line2; } }
            public override Color MenuItemBorder { get { return Theme.Line2; } }
            public override Color MenuBorder { get { return Theme.Line2; } }
            public override Color SeparatorDark { get { return Theme.Line2; } }
            public override Color SeparatorLight { get { return Theme.Surface; } }
        }
        public DarkMenu() : base(new Colors()) { RoundedEdges = false; }
        public static ContextMenuStrip Create() { return new ContextMenuStrip { Renderer = new DarkMenu(), Font = Theme.Regular(9.5f), ForeColor = Theme.Text, BackColor = Theme.Surface, ShowImageMargin = false }; }
        public static void Add(ContextMenuStrip m, string text, bool current, Action pick) { m.Items.Add(new ToolStripMenuItem(text.Replace("&", "&&"), null, (s, e) => pick()) { ForeColor = current ? Theme.Accent : Theme.Text }); }
    }

    class DropButton : Ctl
    {
        public DropButton() { Cursor = Cursors.Hand; }
        public void Show(ContextMenuStrip m) { m.Show(this, new Point(0, Height + Theme.S(2))); }
        protected override void Draw(Graphics g)
        {
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            Theme.Fill(g, r, Theme.F(9), Theme.Bg); Theme.Stroke(g, r, Theme.F(9), Hover ? Theme.Faint : Theme.Line2, 1f);
            TextRenderer.DrawText(g, Text, Theme.Regular(9.5f), new Rectangle(Theme.S(12), 0, Width - Theme.S(40), Height), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            float x = Width - Theme.F(18), y = Height / 2f;
            using (var p = new Pen(Theme.Muted, Theme.F(1.4f))) g.DrawLines(p, new[] { new PointF(x - Theme.F(4), y - Theme.F(2)), new PointF(x, y + Theme.F(2)), new PointF(x + Theme.F(4), y - Theme.F(2)) });
        }
    }

    class ButtonsPage : Ctl
    {
        readonly Config cfg; readonly PadArt art; readonly EditorCard card;
        readonly DropButton profile, target; readonly TryButton add, remove; readonly Slider deadL, deadR; readonly Segmented action, combo;
        readonly Chip ctrl, alt, shift, win; readonly KeyBox keyBox; readonly Stepper repeat;
        static readonly string[] Labels = { "Default", "Button", "Keys", "More", "Off" }, Stored = { "Default", "Button", "Keys", "More", "Disabled" }, Combos = { "Alone", "+ left paddle", "+ right paddle" };
        PadProfile cur; string source = "FnLeft"; bool loading; PadButtons last;

        T Put<T>(Control parent, T c, float x, float y, float w, float h, Color bg) where T : Control
        { c.Bounds = new Rectangle(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h)); c.BackColor = bg; parent.Controls.Add(c); return c; }

        public ButtonsPage(Config cfg, PadArt art)
        {
            this.cfg = cfg; this.art = art; cur = cfg.PadProfiles[0];
            profile = Put(this, new DropButton(), 0, 22, 226, 32, Theme.Bg);
            add = Put(this, new TryButton("Add game", 150), 236, 22, 92, 32, Theme.Bg);
            remove = Put(this, new TryButton("Remove", 150), 336, 22, 78, 32, Theme.Bg);
            deadL = Put(this, new Slider(0, 30, 0), 566, 18, 286, 28, Theme.Bg);
            deadR = Put(this, new Slider(0, 30, 0), 566, 48, 286, 28, Theme.Bg);
            card = Put(this, new EditorCard(), 0, 88, 852, 96, Theme.Bg);
            action = Put(card, new Segmented(Labels), 20, 46, 304, 36, Theme.Surface);
            target = Put(card, new DropButton(), 332, 46, 220, 36, Theme.Surface);
            ctrl = Put(card, new Chip("Ctrl"), 332, 46, 54, 36, Theme.Surface); alt = Put(card, new Chip("Alt"), 391, 46, 48, 36, Theme.Surface);
            shift = Put(card, new Chip("Shift"), 444, 46, 58, 36, Theme.Surface); win = Put(card, new Chip("Win"), 507, 46, 52, 36, Theme.Surface);
            keyBox = Put(card, new KeyBox(), 571, 46, 134, 36, Theme.Surface); repeat = Put(card, new Stepper(1, 50, 1) { Prefix = "\u00D7 " }, 715, 46, 117, 36, Theme.Surface);
            combo = Put(card, new Segmented(Combos), 502, 8, 330, 30, Theme.Surface);

            profile.Click += (s, e) =>
            {
                var m = DarkMenu.Create();
                foreach (var p in cfg.PadProfiles) { var q = p; DarkMenu.Add(m, p.Name + (p.Exe == "" ? "" : "   \u00B7   " + p.Exe), p == cur, () => Edit(q)); }
                profile.Show(m);
            };
            add.Click += (s, e) => AddMenu();
            remove.Click += (s, e) => { if (cur == cfg.PadProfiles[0]) return; cfg.PadProfiles.Remove(cur); Edit(cfg.PadProfiles[0]); Save(); };
            deadL.Changed += (s, e) => { cur.DeadLeft = deadL.Value; App.PadProfileTick(true); }; deadL.MouseUp += (s, e) => cfg.Save();
            deadR.Changed += (s, e) => { cur.DeadRight = deadR.Value; App.PadProfileTick(true); }; deadR.MouseUp += (s, e) => cfg.Save();
            target.Click += (s, e) =>
            {
                var m = DarkMenu.Create();
                if (action.SelectedItem == "More")
                {
                    var now = cur.Get(Full);
                    foreach (var n in PadExtras.Names) { var q = n; DarkMenu.Add(m, PadExtras.Pretty(n), now.Action == "More" && now.Target == n, () => { var x = cur.Get(Full); x.Action = "More"; x.Target = q; Load(); Save(); }); }
                    m.Items.Add(new ToolStripSeparator());
                    DarkMenu.Add(m, "On-screen keyboard", now.Action == "Keyboard", () => { var x = cur.Get(Full); x.Action = "Keyboard"; x.Target = ""; Load(); Save(); });
                    target.Show(m); return;
                }
                foreach (var n in PadNames.Targets) { var q = n; DarkMenu.Add(m, PadNames.Pretty(n), cur.Find(Full) != null && cur.Find(Full).Target == n, () => { cur.Get(Full).Target = q; Load(); Save(); }); }
                target.Show(m);
            };
            action.Changed += (s, e) => { Store(); if (action.SelectedItem == "Keys" && keyBox.Key == "") keyBox.Focus(); };
            keyBox.Modifiers += (c, a, sh, w) => { loading = true; ctrl.Checked = c; alt.Checked = a; shift.Checked = sh; win.Checked = w; loading = false; };
            EventHandler st = (s, e) => Store();
            ctrl.Changed += st; alt.Changed += st; shift.Changed += st; win.Changed += st; keyBox.Changed += st; repeat.Changed += st;
            combo.Changed += (s, e) => Load();
            art.Picked += p => Pick(p, 0);
            art.MapText = p => { string t = PadNames.Describe(cur.Find(p)); if (p.StartsWith("Fn") && (Set(p + "+PaddleLeft") || Set(p + "+PaddleRight"))) t = t == "" ? "combos" : t + "  +"; return t; };
        }
        bool Set(string s) { var m = cur.Find(s); return m != null && m.IsSet; }
        bool IsFn { get { return source.StartsWith("Fn"); } }
        string Full { get { int i = Array.IndexOf(Combos, combo.SelectedItem); return IsFn && i > 0 ? source + (i == 1 ? "+PaddleLeft" : "+PaddleRight") : source; } }

        public void Open(bool on)
        {
            Visible = on; art.Selected = on ? source : null; art.Invalidate();
            App.PadEditing = on ? cur : null; if (on) { last = 0; Edit(cfg.PadProfiles.Contains(cur) ? cur : cfg.PadProfiles[0]); }
        }
        void Edit(PadProfile p)
        {
            cur = p; App.PadEditing = p; loading = true; profile.Text = p.Name; profile.Invalidate(); remove.Enabled = p != cfg.PadProfiles[0];
            deadL.Value = Math.Min(30, p.DeadLeft); deadR.Value = Math.Min(30, p.DeadRight); deadL.Invalidate(); deadR.Invalidate(); loading = false; Load(); Invalidate(); App.PadProfileTick(true);
        }
        void Pick(string s, int with) { source = s; art.Selected = s; combo.SelectedItem = Combos[with]; Load(); }

        // Pressing a button on the controller selects it, like on the Mouse tab.
        public void Pressed(PadSnapshot s)
        {
            var now = s != null && s.Connected ? s.State.Buttons : 0; var fresh = now & ~last; last = now; if (fresh == 0 || KeyBox.Recording) return;
            foreach (PadButtons b in Enum.GetValues(typeof(PadButtons)))
            {
                if (b == 0 || (fresh & b) == 0) continue;
                bool paddle = b == PadButtons.PaddleLeft || b == PadButtons.PaddleRight; int with = b == PadButtons.PaddleLeft ? 1 : 2;
                if (paddle && (now & PadButtons.FnLeft) != 0) Pick("FnLeft", with); else if (paddle && (now & PadButtons.FnRight) != 0) Pick("FnRight", with); else Pick(b.ToString(), 0);
                return;
            }
        }

        void Load()
        {
            loading = true; var m = cur.Find(Full) ?? new PadMap { Button = Full };
            action.SelectedItem = m.Action == "Keyboard" ? "More" : Labels[Math.Max(0, Array.IndexOf(Stored, m.Action))];
            ctrl.Checked = m.Ctrl; alt.Checked = m.Alt; shift.Checked = m.Shift; win.Checked = m.Win; keyBox.Key = m.Key; repeat.Value = Math.Max(1, Math.Min(50, m.Repeat)); repeat.Invalidate();
            Arrange(); loading = false;
        }
        void Arrange()
        {
            string act = action.SelectedItem; bool k = act == "Keys"; target.Visible = act == "Button" || act == "More"; var now = cur.Find(Full); string tg = now == null ? "" : now.Target;
            target.Text = act == "More" ? (now != null && now.Action == "Keyboard" ? "On-screen keyboard" : PadExtras.Index(tg) >= 0 ? PadExtras.Pretty(tg) : "choose what it does") : string.IsNullOrEmpty(tg) || PadExtras.Index(tg) >= 0 ? "choose a button" : PadNames.Pretty(tg); target.Invalidate();
            foreach (var c in new Control[] { ctrl, alt, shift, win, keyBox, repeat }) c.Visible = k;
            card.Note = null;
            combo.Visible = IsFn; card.Caption = PadNames.Pretty(source); card.Hint = IsFn ? "" : "press a button on the controller, or click it above, to choose it"; card.Invalidate(); art.Invalidate();
        }
        void Store()
        {
            if (loading) return; var m = cur.Get(Full); string to = Stored[Array.IndexOf(Labels, action.SelectedItem)];
            if (to == "More" ? PadExtras.Index(m.Target) < 0 : to == "Button" && PadExtras.Index(m.Target) >= 0) m.Target = "";
            if (!(to == "More" && m.Action == "Keyboard")) m.Action = to;
            m.Ctrl = ctrl.Checked; m.Alt = alt.Checked; m.Shift = shift.Checked; m.Win = win.Checked; m.Key = keyBox.Key; m.Repeat = repeat.Value;
            if (m.Action == "Default") cur.Maps.Remove(m); Arrange(); Save();
        }
        void Save() { cfg.Save(); App.PadProfileTick(true); App.SyncPad(); }

        void AddMenu()
        {
            var m = DarkMenu.Create(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Grip", "explorer", "ApplicationFrameHost", "TextInputHost", "SystemSettings" };
            foreach (var p in cfg.PadProfiles) if (p.Exe != "") seen.Add(p.Exe);
            foreach (var p in Process.GetProcesses())
                using (p)
                    try
                    {
                        string title = p.MainWindowTitle, exe = p.ProcessName; if (title == "" || !seen.Add(exe)) continue;
                        if (title.Length > 44) title = title.Substring(0, 43) + "\u2026"; string n = title; DarkMenu.Add(m, title + "   \u00B7   " + exe, false, () => AddGame(n, exe));
                    }
                    catch { }
            if (m.Items.Count > 0) m.Items.Add(new ToolStripSeparator());
            DarkMenu.Add(m, "Choose a program file\u2026", false, () =>
            {
                using (var d = new OpenFileDialog { Filter = "Programs|*.exe", Title = "Choose the game" })
                    if (d.ShowDialog(FindForm()) == DialogResult.OK) { string n = Path.GetFileNameWithoutExtension(d.FileName); AddGame(n, n); }
            });
            m.Show(add, new Point(0, add.Height + Theme.S(2)));
        }
        void AddGame(string name, string exe)
        {
            foreach (var p in cfg.PadProfiles) if (string.Equals(p.Exe, exe, StringComparison.OrdinalIgnoreCase)) { Edit(p); return; }
            var js = new System.Web.Script.Serialization.JavaScriptSerializer(); var n = js.Deserialize<PadProfile>(js.Serialize(cur)); // start from what is on screen
            n.Name = name; n.Exe = exe; cfg.PadProfiles.Add(n); Edit(n); Save();
        }

        protected override void Draw(Graphics g)
        {
            var f = Theme.Regular(9.5f); var h = Theme.Semi(7.5f);
            Theme.Str(g, Theme.Spaced("Profile"), h, Theme.Muted, 0, Theme.F(4));
            Theme.Str(g, cur.Exe == "" ? "used unless a game has its own profile" : "used while " + cur.Exe + " is in front", Theme.Regular(8.5f), Theme.Faint, 0, Theme.F(60));
            Theme.Str(g, Theme.Spaced("Stick deadzone"), h, Theme.Muted, Theme.F(452), Theme.F(4));
            Theme.Str(g, "Left stick", f, Theme.Text, Theme.F(452), Theme.F(23)); Theme.Str(g, "Right stick", f, Theme.Text, Theme.F(452), Theme.F(53));
        }
    }
}
