// Mouse mode: the controller moves the pointer. Games and Steam get a controller with nothing pressed meanwhile.
using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Grip
{
    class PadMouse
    {
        [DllImport("user32.dll")] static extern void mouse_event(uint flags, int x, int y, int data, IntPtr extra);
        public Action<int, int> Move = (x, y) => mouse_event(1, x, y, 0, IntPtr.Zero);
        public Action<int> Wheel = n => mouse_event(0x800, 0, 0, n, IntPtr.Zero), HWheel = n => mouse_event(0x1000, 0, 0, n, IntPtr.Zero);
        public Action<bool, bool> Button = (right, down) => mouse_event(right ? (down ? 8u : 16u) : (down ? 2u : 4u), 0, 0, 0, IntPtr.Zero);
        public Action<Keys> Key = k => KeySender.Play(new Binding { Action = "Keys", Key = k.ToString() });
        public Action<int> Tick = n => { };
        const double TopSpeed = 1500, Scroll = 1500;      // pixels and wheel units per second with a stick pushed all the way
        const int Silence = 150;                          // no news from the controller for this long: let go of everything
        readonly object gate = new object(); volatile bool on, letGo; PadState s; int beat; bool fresh, left, right;
        int touchId = -1, tx, ty; double mx, my, touchX, touchY, wy, wx; PadButtons before; int arrowAt; PadButtons arrow;
        public bool On { get { return on; } }

        public void Toggle()
        {
            lock (gate)
            {
                if (on) { on = false; letGo = true; Release(); Log.Write("mouse mode off"); Tick(30); return; }
                s = Middle(); fresh = true; touchId = -1; mx = my = touchX = touchY = wx = wy = 0; before = 0; arrow = 0; beat = Environment.TickCount; on = true; letGo = false;
            }
            Log.Write("mouse mode on"); Tick(60);
            var t = new Thread(Loop); t.IsBackground = true; t.Priority = ThreadPriority.AboveNormal; t.Name = "pad-mouse"; t.Start();
        }
        static PadState Middle() { return new PadState { LX = 128, LY = 128, RX = 128, RY = 128 }; }
        void Release() { if (left) Button(false, false); if (right) Button(true, false); left = right = false; }
        public void Stop() { lock (gate) { on = false; Release(); } }

        // True while the mouse has the controller. busy: the on-screen keyboard has it, so the pointer rests.
        public bool Take(PadState now, byte[] usb, bool busy)
        {
            if (!on) { if (letGo && now.Buttons == 0 && now.L2 == 0 && now.R2 == 0) letGo = false; return letGo; }
            lock (gate)
            {
                beat = Environment.TickCount;
                if (busy) { Release(); s = Middle(); touchId = -1; fresh = true; before = now.Buttons; return true; }
                if (fresh) { if (now.Buttons != 0) return true; fresh = false; }      // the press that switched it on
                s = now; bool l = (now.Buttons & (PadButtons.Cross | PadButtons.Touchpad)) != 0 || now.R2 > 100, r = (now.Buttons & PadButtons.Circle) != 0 || now.L2 > 100;
                if (l != left) { left = l; Button(false, l); }
                if (r != right) { right = r; Button(true, r); }
                // a finger on the touchpad works like on a laptop
                bool finger = (usb[33] & 0x80) == 0; int id = usb[33] & 0x7F, x = usb[34] | (usb[35] & 0x0F) << 8, y = usb[35] >> 4 | usb[36] << 4;
                if (finger && id == touchId) { double k = 0.75 + Math.Min(1.0, (Math.Abs(x - tx) + Math.Abs(y - ty)) / 14.0); touchX += (x - tx) * k; touchY += (y - ty) * k; }
                touchId = finger ? id : -1; tx = x; ty = y;
                var fresh2 = now.Buttons & ~before; before = now.Buttons;
                if ((fresh2 & PadButtons.Options) != 0) Key(Keys.Return); if ((fresh2 & PadButtons.Square) != 0) Key(Keys.Back); if ((fresh2 & PadButtons.Triangle) != 0) Key(Keys.Escape);
            }
            return true;
        }

        static double Curve(int v, double dead) { double x = (v - 128) / 127.0, a = Math.Abs(x); if (a <= dead) return 0; a = Math.Min(1, (a - dead) / (1 - dead)); return Math.Sign(x) * (0.25 * a + 0.75 * a * a * a); }
        void Loop()
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
            while (on)
            {
                Thread.Sleep(6); double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.05, now - last); last = now;
                lock (gate)
                {
                    if (!on) return;
                    if (Environment.TickCount - beat > Silence) { Release(); s = Middle(); touchX = touchY = 0; arrow = 0; continue; }
                    double speed = TopSpeed * ((s.Buttons & PadButtons.R1) != 0 ? 0.3 : 1) * ((s.Buttons & PadButtons.L1) != 0 ? 1.8 : 1);
                    mx += Curve(s.LX, 0.10) * speed * dt + touchX; my += Curve(s.LY, 0.10) * speed * dt + touchY; touchX = touchY = 0;
                    int ix = (int)mx, iy = (int)my; if (ix != 0 || iy != 0) { mx -= ix; my -= iy; Move(ix, iy); }
                    wy -= Curve(s.RY, 0.18) * Scroll * dt; wx += Curve(s.RX, 0.18) * Scroll * dt;
                    int a = (int)(wy / 30) * 30, b = (int)(wx / 30) * 30; if (a != 0) { wy -= a; Wheel(a); } if (b != 0) { wx -= b; HWheel(b); }
                    var dir = s.Buttons & (PadButtons.Up | PadButtons.Down | PadButtons.Left | PadButtons.Right); int t = Environment.TickCount;
                    if (dir != arrow) { arrow = dir; arrowAt = t + 300; if (dir != 0) Arrow(dir); } else if (dir != 0 && t - arrowAt >= 0) { arrowAt = t + 70; Arrow(dir); }
                }
            }
        }
        void Arrow(PadButtons d) { Key((d & PadButtons.Up) != 0 ? Keys.Up : (d & PadButtons.Down) != 0 ? Keys.Down : (d & PadButtons.Left) != 0 ? Keys.Left : Keys.Right); }
    }
}
