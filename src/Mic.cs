// The controller's microphone: Opus packets every 10 ms over Bluetooth, handed to Windows through the virtual DualSense.
// It is only switched on while a program is listening.
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Grip
{
    class PadMic
    {
        [DllImport("libopus-0.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr opus_decoder_create(int fs, int ch, out int err);
        [DllImport("libopus-0.dll", CallingConvention = CallingConvention.Cdecl)] static extern int opus_decode(IntPtr d, byte[] x, int n, short[] o, int max, int fec);
        const int Prime = 1920, Max = 9600;           // start with 40 ms in hand, never fall more than 200 ms behind
        readonly object gate = new object(); readonly short[] ring = new short[48000]; int rd, count; bool primed;
        IntPtr dec; readonly short[] buf = new short[480]; readonly byte[] packet = new byte[71]; int last = -1;
        public int Packets, Lost, Gaps;

        public void Init() { int err; dec = opus_decoder_create(48000, 1, out err); }
        public void Reset() { lock (gate) { count = 0; primed = false; last = -1; } }

        // Bluetooth report 0x31 of type 2: counter at 2, 71 bytes of Opus from 3.
        public void Packet(byte[] r)
        {
            if (dec == IntPtr.Zero) return;
            lock (gate)
            {
                int gap = last < 0 ? 0 : (byte)(r[2] - last - 1); last = r[2];
                if (gap > 0 && gap <= 4) for (int i = 0; i < gap; i++) { Lost++; Add(opus_decode(dec, null, 0, buf, 480, 0)); } // smooth over a lost packet
                Buffer.BlockCopy(r, 3, packet, 0, 71); Packets++; Add(opus_decode(dec, packet, 71, buf, 480, 0));
            }
        }
        void Add(int n)
        {
            if (n <= 0) return;
            for (int i = 0; i < n; i++) ring[(rd + count + i) % ring.Length] = buf[i];
            count += n; if (count > Max) { int drop = count - Prime; rd = (rd + drop) % ring.Length; count -= drop; }
        }

#if TEST
        // Tests speak with a sound file instead of the room.
        static byte[] file; static int at;
        static bool FromFile(byte[] o, int bytes)
        {
            string f = Environment.GetEnvironmentVariable("GRIP_TEST_WAV"); if (f == null) return false; if (file == null) { file = File.ReadAllBytes(f); at = 44; }
            for (int i = 0; i + 3 < bytes; i += 4) { bool more = at + 1 < file.Length; o[i] = o[i + 2] = more ? file[at] : (byte)0; o[i + 1] = o[i + 3] = more ? file[at + 1] : (byte)0; if (more) at += 2; }
            return true;
        }
#endif
        // Fills the virtual sound card's 16-bit stereo buffer.
        public void Fill(byte[] o, int bytes, double gain)
        {
#if TEST
            if (FromFile(o, bytes)) return;
#endif
            int n = bytes / 4;
            lock (gate)
            {
                if (!primed && count >= Prime) primed = true;
                for (int i = 0; i < n; i++)
                {
                    int v = 0;
                    if (primed) { if (count == 0) { primed = false; Gaps++; } else { v = (int)(ring[rd] * gain); rd = (rd + 1) % ring.Length; count--; } }
                    v = Math.Max(-32768, Math.Min(32767, v)); o[i * 4] = o[i * 4 + 2] = (byte)v; o[i * 4 + 1] = o[i * 4 + 3] = (byte)(v >> 8);
                }
            }
        }
        public void Report()
        {
            if (Packets > 0) Log.Write("microphone: " + Packets + " packets, " + Lost + " lost, " + Gaps + " gaps");
            Packets = Lost = Gaps = 0;
        }
    }

    // Windows voice typing. It keeps its own choice of microphone (gear menu in its box) and ignores the Windows default.
    static class VoiceMic
    {
        public static Func<bool> Listening = () => false;
        public static Func<bool> KeyboardOpen = () => false;
        static volatile bool parking;
        public static void Toggle()
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    bool start = !Listening();
                    if (start && KeyboardOpen() && !parking) { parking = true; var t = new Thread(Park); t.IsBackground = true; t.Name = "voice-box"; t.Start(); }
                    KeySender.Play(PadExtras.Keys("Dictation"));
                }
                catch (Exception ex) { Log.Write("voice typing: " + ex.Message); }
            });
        }
        // The keyboard is closing: never go on listening with nothing on screen that says so.
        public static void KeyboardClosed() { if (parking && Listening()) Toggle(); }

        // Keeps Windows' own voice box out of sight while the on-screen keyboard shows the state instead.
        static void Park()
        {
            try
            {
                int t0 = Environment.TickCount, lastHeard = t0; bool heard = false;
                while (true)
                {
                    int now = Environment.TickCount; bool on = Listening(); if (on) { heard = true; lastHeard = now; }
                    if (!KeyboardOpen() && !on) break;
                    if (!heard && now - t0 > 5000) { Log.Write("voice typing did not start listening, showing its box"); break; } // it has something to say
                    if (heard && now - lastHeard > 60000) break;
                    Move(5000); Thread.Sleep(now - t0 < 4000 ? 15 : 100);
                }
            }
            catch (Exception ex) { Log.Write("voice box: " + ex.Message); }
            finally { try { Move(0); } catch { } parking = false; }
        }

        [StructLayout(LayoutKind.Sequential)] struct Box { public int L, T, R, B; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        static uint host; static int hostAt = -100000;
        // The box sits in a small frame of its own; the emoji panel and touch keyboard are much larger.
        static void Move(int down)
        {
            if (host == 0 || Environment.TickCount - hostAt > 5000) { hostAt = Environment.TickCount; foreach (var p in Process.GetProcessesByName("TextInputHost")) using (p) host = (uint)p.Id; }
            IntPtr frame = IntPtr.Zero;
            while ((frame = FindWindowEx(IntPtr.Zero, frame, "ApplicationFrameWindow", null)) != IntPtr.Zero)
            {
                IntPtr c = FindWindowEx(frame, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null); uint pid; Box f, b;
                if (c == IntPtr.Zero) continue; GetWindowThreadProcessId(c, out pid); if (pid != host || !GetWindowRect(frame, out f) || !GetWindowRect(c, out b)) continue;
                int w = f.R - f.L, h = f.B - f.T; if (w < 60 || h < 40 || w > 340 * Scale || h > 230 * Scale) continue;
                if ((down > 0) != (f.T > 4000)) SetWindowPos(frame, IntPtr.Zero, f.L, down > 0 ? f.T + down : f.T - 5000, 0, 0, 0x15); // the frame with everything in it; no resize, no reorder, no focus
            }
            if (down == 0) return;
            IntPtr tip = IntPtr.Zero; // its little "Listening..." bubble
            while ((tip = FindWindowEx(IntPtr.Zero, tip, "Xaml_WindowedPopupClass", null)) != IntPtr.Zero)
            {
                uint pid; Box b; GetWindowThreadProcessId(tip, out pid); if (pid != host || !Native.IsWindowVisible(tip) || !GetWindowRect(tip, out b)) continue;
                if (b.T < 5000 && b.R - b.L < 420 * Scale && b.B - b.T < 200 * Scale) SetWindowPos(tip, IntPtr.Zero, b.L, b.T + 5000, 0, 0, 0x15);
            }
        }
        static float Scale { get { return Math.Max(1f, Theme.Scale / Theme.Zoom); } }
    }
}
