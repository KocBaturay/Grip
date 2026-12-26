// DualSense / DualSense Edge protocol over Windows HID (Bluetooth and USB). C# 5.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Grip
{
    [Flags]
    public enum PadButtons : uint
    {
        None = 0,
        Square = 1 << 4, Cross = 1 << 5, Circle = 1 << 6, Triangle = 1 << 7,
        L1 = 1 << 8, R1 = 1 << 9, L2 = 1 << 10, R2 = 1 << 11, Create = 1 << 12, Options = 1 << 13, L3 = 1 << 14, R3 = 1 << 15,
        PS = 1 << 16, Touchpad = 1 << 17, Mute = 1 << 18,
        FnLeft = 1 << 20, FnRight = 1 << 21, PaddleLeft = 1 << 22, PaddleRight = 1 << 23,
        Up = 1 << 24, Right = 1 << 25, Down = 1 << 26, Left = 1 << 27
    }

    public struct PadState
    {
        public byte LX, LY, RX, RY, L2, R2, Seq;
        public PadButtons Buttons;
        public int BatteryPercent;   // 5..100 in steps of 10
        public int PowerState;       // 0 discharging, 1 charging, 2 full, other = error
    }

    public class DualSenseDevice : IDisposable
    {
        public const ushort VID = 0x054C, PID_DS = 0x0CE6, PID_EDGE = 0x0DF2;

        [StructLayout(LayoutKind.Sequential)] struct IfaceData { public uint cbSize; public Guid Guid; public uint Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct Attr { public uint Size; public ushort Vid, Pid, Ver; }
        [StructLayout(LayoutKind.Sequential)]
        struct Caps
        {
            public ushort Usage, UsagePage, InLen, OutLen, FeatLen;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 27)] public ushort[] Rest;
        }
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] static extern bool HidD_GetAttributes(SafeFileHandle h, ref Attr a);
        [DllImport("hid.dll")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr p);
        [DllImport("hid.dll")] static extern bool HidD_FreePreparsedData(IntPtr p);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr p, ref Caps c);
        [DllImport("hid.dll", SetLastError = true)] static extern bool HidD_GetFeature(SafeFileHandle h, byte[] b, int len);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)] static extern bool HidD_GetSerialNumberString(SafeFileHandle h, System.Text.StringBuilder s, int bytes);
        [DllImport("hid.dll")] static extern bool HidD_SetNumInputBuffers(SafeFileHandle h, uint n);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr en, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr dev, ref Guid g, uint i, ref IfaceData d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref IfaceData d, IntPtr detail, uint size, out uint req, IntPtr dev);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string n, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr t);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, byte[] b, int len, out int got, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteFile(SafeFileHandle h, byte[] b, int len, out int put, IntPtr ov);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(SafeFileHandle h, IntPtr ov);

        public string Path; public ushort Pid; public bool Bluetooth; public int InLen, OutLen, FeatLen;
        SafeFileHandle rd, wr; int seq;

        // Path of the first present device with this interface, e.g. a driver's control device.
        public static string FindInterface(Guid g)
        {
            IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            try
            {
                var d = new IfaceData(); d.cbSize = (uint)Marshal.SizeOf(typeof(IfaceData));
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, 0, ref d)) return null;
                uint req; SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out req, IntPtr.Zero);
                if (req == 0) return null;
                IntPtr buf = Marshal.AllocHGlobal((int)req);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    return SetupDiGetDeviceInterfaceDetail(set, ref d, buf, req, out req, IntPtr.Zero) ? Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4)) : null;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        // Input report in USB layout (64 bytes), whatever the connection.
        public void ToUsb(byte[] b, byte[] usb) { Buffer.BlockCopy(b, Bluetooth ? 2 : 1, usb, 1, 63); usb[0] = 1; }

        // Finds and opens the first physical pad. Null when there is none; reason says why.
        public static DualSenseDevice Open(out string reason) { return Open(out reason, false); }
        public static DualSenseDevice Open(out string reason, bool ownVirtual) // ownVirtual: for tests, open our virtual pad instead
        {
            reason = "no DualSense found";
            Guid g; HidD_GetHidGuid(out g);
            IntPtr set = SetupDiGetClassDevs(ref g, IntPtr.Zero, IntPtr.Zero, 0x12);
            try
            {
                for (uint i = 0; ; i++)
                {
                    var d = new IfaceData(); d.cbSize = (uint)Marshal.SizeOf(typeof(IfaceData));
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref d)) break;
                    uint req; SetupDiGetDeviceInterfaceDetail(set, ref d, IntPtr.Zero, 0, out req, IntPtr.Zero);
                    if (req == 0) continue;
                    string path;
                    IntPtr buf = Marshal.AllocHGlobal((int)req);
                    try
                    {
                        Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref d, buf, req, out req, IntPtr.Zero)) continue;
                        path = Marshal.PtrToStringUni(new IntPtr(buf.ToInt64() + 4));
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                    if (path.IndexOf("054c", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    var a = new Attr(); var c = new Caps(); bool ok = false;
                    using (var h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                    {
                        if (h.IsInvalid) { reason = "found but not accessible, error " + Marshal.GetLastWin32Error(); continue; }
                        a.Size = (uint)Marshal.SizeOf(typeof(Attr));
                        IntPtr pp;
                        if (HidD_GetAttributes(h, ref a) && a.Vid == VID && (a.Pid == PID_DS || a.Pid == PID_EDGE) && HidD_GetPreparsedData(h, out pp))
                        { HidP_GetCaps(pp, ref c); HidD_FreePreparsedData(pp); ok = c.UsagePage == 1 && c.Usage == 5; }
                        var sn = new System.Text.StringBuilder(128);
                        if (ok) ok = (HidD_GetSerialNumberString(h, sn, 254) && sn.ToString().StartsWith("MMVPAD")) == ownVirtual; // never use our own virtual pad as input
                    }
                    if (!ok) continue;

                    var dev = new DualSenseDevice { Path = path, Pid = a.Pid, InLen = c.InLen, OutLen = c.OutLen, FeatLen = c.FeatLen };
                    dev.Bluetooth = path.IndexOf("{00001124", StringComparison.OrdinalIgnoreCase) >= 0;
                    // separate synchronous handles, so a blocked read never delays a write
                    dev.rd = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    int e1 = Marshal.GetLastWin32Error();
                    dev.wr = CreateFile(path, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (dev.rd.IsInvalid || dev.wr.IsInvalid) { reason = "could not open for reading/writing, error " + e1; dev.Dispose(); continue; }
                    HidD_SetNumInputBuffers(dev.rd, 64);
                    reason = null;
                    return dev;
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return null;
        }

        // Reading 0x05 also switches a Bluetooth pad from short 0x01 reports to full 0x31 reports.
        public byte[] GetFeature(byte id, out int error)
        {
            var b = new byte[FeatLen]; b[0] = id;
            bool ok = HidD_GetFeature(wr, b, b.Length);
            error = ok ? 0 : Marshal.GetLastWin32Error();
            return ok ? b : null;
        }

        // Blocks. Returns 0 or the Win32 error (1167 = device gone).
        public int Read(byte[] buf) { int n; return ReadFile(rd, buf, InLen, out n, IntPtr.Zero) ? 0 : Marshal.GetLastWin32Error(); }

        // Pads to the length Windows wants; the driver sends only the size declared for that report id.
        public int Write(byte[] report)
        {
            var b = report;
            if (b.Length < OutLen) { b = new byte[OutLen]; Buffer.BlockCopy(report, 0, b, 0, report.Length); }
            int n; return WriteFile(wr, b, b.Length, out n, IntPtr.Zero) ? 0 : Marshal.GetLastWin32Error();
        }
        public byte NextSeq() { return (byte)((System.Threading.Interlocked.Increment(ref seq) & 0x0F) << 4); }

        public bool Parse(byte[] b, out PadState s)
        {
            s = new PadState();
            int o; // offset of LX
            if (Bluetooth) { if (b[0] != 0x31 || (b[1] & 0x01) == 0) return false; o = 2; }
            else { if (b[0] != 0x01) return false; o = 1; }
            s.LX = b[o]; s.LY = b[o + 1]; s.RX = b[o + 2]; s.RY = b[o + 3]; s.L2 = b[o + 4]; s.R2 = b[o + 5]; s.Seq = b[o + 6];
            uint v = (uint)(b[o + 7] & 0xF0) | (uint)b[o + 8] << 8 | (uint)(b[o + 9] & 0xF7) << 16;
            int hat = b[o + 7] & 0x0F;
            if (hat == 7 || hat == 0 || hat == 1) v |= (uint)PadButtons.Up;
            if (hat >= 1 && hat <= 3) v |= (uint)PadButtons.Right;
            if (hat >= 3 && hat <= 5) v |= (uint)PadButtons.Down;
            if (hat >= 5 && hat <= 7) v |= (uint)PadButtons.Left;
            s.Buttons = (PadButtons)v;
            byte p = b[o + 52];
            s.BatteryPercent = Math.Min(100, (p & 0x0F) * 10 + 5);
            s.PowerState = p >> 4;
            if (s.PowerState == 2) s.BatteryPercent = 100; // fully charged; the level itself often stays one step lower
            return true;
        }

        // 47-byte output state -> plain Bluetooth report 0x31
        public byte[] StateReport(byte[] state)
        {
            if (!Bluetooth) { var u = new byte[48]; u[0] = 0x02; Buffer.BlockCopy(state, 0, u, 1, 47); return u; }
            var r = new byte[78];
            r[0] = 0x31; r[1] = NextSeq(); r[2] = 0x10;
            Buffer.BlockCopy(state, 0, r, 3, 47);
            Crc32.Seal(r, 0xA2);
            return r;
        }

        public void Dispose()
        {
            if (rd != null) { if (!rd.IsInvalid) CancelIoEx(rd, IntPtr.Zero); rd.Dispose(); }
            if (wr != null) wr.Dispose();
        }
    }

    public static class Crc32
    {
        static readonly uint[] table = Make();
        static uint[] Make()
        {
            var t = new uint[256];
            for (uint i = 0; i < 256; i++) { uint c = i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; t[i] = c; }
            return t;
        }
        public static uint Compute(byte prefix, byte[] b, int len)
        {
            uint c = 0xFFFFFFFF;
            c = table[(c ^ prefix) & 0xFF] ^ (c >> 8);
            for (int i = 0; i < len; i++) c = table[(c ^ b[i]) & 0xFF] ^ (c >> 8);
            return ~c;
        }
        public static void Seal(byte[] r, byte prefix)
        {
            uint c = Compute(prefix, r, r.Length - 4); int o = r.Length - 4;
            r[o] = (byte)c; r[o + 1] = (byte)(c >> 8); r[o + 2] = (byte)(c >> 16); r[o + 3] = (byte)(c >> 24);
        }
        public static bool Check(byte[] r, int len, byte prefix) { return Compute(prefix, r, len - 4) == BitConverter.ToUInt32(r, len - 4); }
    }
}
