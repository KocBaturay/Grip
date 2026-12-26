# Draws the Grip icon (two hands around a core) and writes src\app.ico plus docs\icon.png.
# Drawn four to eight times larger and scaled down, so it stays clean at tray size.
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Drawing2D; using System.Drawing.Imaging; using System.IO;
public static class GripIcon
{
    static Color C(int v) { return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255); }

    public static Bitmap Draw(int s)
    {
        int k = s < 64 ? 8 : 4, S = s * k; var big = new Bitmap(S, S, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(big))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.ScaleTransform(S, S);
            using (var t = new GraphicsPath())
            {
                float a = 0.01f, z = 0.98f, d = 0.45f; t.AddArc(a, a, d, d, 180, 90); t.AddArc(a + z - d, a, d, d, 270, 90); t.AddArc(a + z - d, a + z - d, d, d, 0, 90); t.AddArc(a, a + z - d, d, d, 90, 90); t.CloseFigure();
                using (var b = new LinearGradientBrush(new PointF(0, 0), new PointF(0, 1), C(0x272D2B), C(0x0E1110))) g.FillPath(b, t);
            }
            float fat = s <= 24 ? 1.16f : 1f;
            using (var green = new LinearGradientBrush(new PointF(0, 0.15f), new PointF(0, 0.88f), C(0x86F5A0), C(0x16A34A)))
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i <= 120; i++) // a round brush that grows along the curve
                    {
                        float t = i / 120f; double a = (-90 + 150 * t) * Math.PI / 180; float r = fat * (0.105f + 0.07f * t) / 2;
                        float x = 0.5f + side * (0.105f + 0.235f * (float)Math.Cos(a)), y = 0.5f + 0.255f * (float)Math.Sin(a);
                        g.FillEllipse(green, x - r, y - r, 2 * r, 2 * r);
                    }
            float c = 0.08f * fat; using (var b = new SolidBrush(C(0xF3F7F4))) g.FillEllipse(b, 0.5f - c, 0.5f - c, 2 * c, 2 * c);
        }
        var o = new Bitmap(s, s, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(o)) using (var ia = new ImageAttributes())
        { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(big, new Rectangle(0, 0, s, s), 0, 0, S, S, GraphicsUnit.Pixel, ia); }
        big.Dispose(); return o;
    }

    public static void Save(string ico, string png)
    {
        var frames = new List<KeyValuePair<int, byte[]>>();
        foreach (int s in new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 })
            using (var b = Draw(s)) using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); frames.Add(new KeyValuePair<int, byte[]>(s, m.ToArray())); if (s == 256) b.Save(png, ImageFormat.Png); }
        using (var w = new BinaryWriter(File.Create(ico)))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)frames.Count); int at = 6 + 16 * frames.Count;
            foreach (var f in frames) { byte d = (byte)(f.Key == 256 ? 0 : f.Key); w.Write(d); w.Write(d); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(f.Value.Length); w.Write(at); at += f.Value.Length; }
            foreach (var f in frames) w.Write(f.Value);
        }
    }
}
'@
New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot "docs") | Out-Null
[GripIcon]::Save((Join-Path $PSScriptRoot "src\app.ico"), (Join-Path $PSScriptRoot "docs\icon.png"))
Write-Host "Wrote src\app.ico and docs\icon.png"
