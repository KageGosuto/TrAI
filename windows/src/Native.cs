using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace TrAI
{
    static class Native
    {
        public const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        public static readonly IntPtr OwnTag = new IntPtr(0x54524131), ReplayTag = new IntPtr(0x54524132);

        public delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);

        [StructLayout(LayoutKind.Sequential)] public struct KBD { public uint vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Explicit)] struct UNION { [FieldOffset(0)] public KEYBDINPUT k; [FieldOffset(0)] public MOUSEINPUT m; }
        [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; UNION u; internal static INPUT Key(ushort vk, ushort scan, uint flags, IntPtr tag) { var i = new INPUT { type = 1 }; i.u.k = new KEYBDINPUT { vk = vk, scan = scan, flags = flags, extra = tag }; return i; } }
        [StructLayout(LayoutKind.Sequential)] struct GUITHREADINFO { public int size, flags; public IntPtr active, focus, capture, menu, move, caret; public RECT rc; }

        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc p, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] i, int size);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(uint tid);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] public static extern short GetKeyState(int vk);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ToUnicodeEx(uint vk, uint sc, byte[] state, StringBuilder buf, int len, uint flags, IntPtr hkl);
        [DllImport("user32.dll")] public static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint tid, ref GUITHREADINFO i);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, string l);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        delegate bool EnumProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder s, ref int n);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string n);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string ids);
        public static void DarkScrollbars(IntPtr h) { try { SetWindowTheme(h, "DarkMode_Explorer", null); } catch { } }

        public static void RoundCorners(IntPtr h)
        {
            try { int v = 2; DwmSetWindowAttribute(h, 33, ref v, 4); v = 1; DwmSetWindowAttribute(h, 20, ref v, 4); } catch { }
        }

        /// <summary>Lower-case exe name, without extension, of the app that owns a window.</summary>
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int max);
        public static string TitleOf(IntPtr h) { var s = new System.Text.StringBuilder(300); GetWindowText(h, s, 300); return s.ToString(); }

        public static string AppOf(IntPtr hwnd)
        {
            uint pid; GetWindowThreadProcessId(hwnd, out pid);
            var cls = new StringBuilder(128); GetClassName(hwnd, cls, 128);
            if (cls.ToString() == "ApplicationFrameWindow")
            {
                uint outer = pid;
                EnumChildWindows(hwnd, (c, l) => { uint p; GetWindowThreadProcessId(c, out p); if (p != outer) { pid = p; return false; } return true; }, IntPtr.Zero);
            }
            IntPtr proc = OpenProcess(0x1000, false, pid);
            if (proc == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(1024); int n = 1024;
                return QueryFullProcessImageName(proc, 0, sb, ref n) ? Path.GetFileNameWithoutExtension(sb.ToString()).ToLowerInvariant() : "";
            }
            finally { CloseHandle(proc); }
        }

        public static IntPtr LayoutOf(IntPtr hwnd) { uint pid; return GetKeyboardLayout(GetWindowThreadProcessId(hwnd, out pid)); }

        /// <summary>&gt;0: characters typed, &lt;0: a dead key (accent waiting for a letter), 0: nothing.</summary>
        public static int KeyToText(uint vk, uint scan, bool shift, bool ctrl, bool alt, bool caps, IntPtr hkl, out string text)
        {
            var state = new byte[256];
            if (shift) state[0x10] = state[0xA0] = 0x80;
            if (ctrl) state[0x11] = state[0xA2] = 0x80;
            if (alt) state[0x12] = state[0xA5] = 0x80;
            if (caps) state[0x14] = 1;
            var sb = new StringBuilder(8);
            int n = ToUnicodeEx(vk, scan, state, sb, 8, 4, hkl); // 4 = leave the real keyboard state alone
            text = n != 0 && sb.Length > 0 ? sb.ToString(0, Math.Min(sb.Length, Math.Abs(n))) : "";
            return n;
        }

        public static Rectangle CaretOf(IntPtr hwnd)
        {
            uint pid; var gi = new GUITHREADINFO { size = Marshal.SizeOf(typeof(GUITHREADINFO)) };
            if (!GetGUIThreadInfo(GetWindowThreadProcessId(hwnd, out pid), ref gi) || gi.caret == IntPtr.Zero) return Rectangle.Empty;
            var p = new POINT { X = gi.rc.L, Y = gi.rc.T };
            ClientToScreen(gi.caret, ref p);
            return new Rectangle(p.X, p.Y, 1, Math.Max(1, gi.rc.B - gi.rc.T));
        }

        /// <summary>True for a classic Windows password box in the app in front.</summary>
        public static bool FocusIsPasswordEdit()
        {
            uint pid; var gi = new GUITHREADINFO { size = Marshal.SizeOf(typeof(GUITHREADINFO)) };
            if (!GetGUIThreadInfo(GetWindowThreadProcessId(GetForegroundWindow(), out pid), ref gi) || gi.focus == IntPtr.Zero) return false;
            var cls = new StringBuilder(128); GetClassName(gi.focus, cls, 128); IntPtr res;
            if (cls.ToString().IndexOf("edit", StringComparison.OrdinalIgnoreCase) < 0) return false;
            return SendMessageTimeout(gi.focus, 0xD2, IntPtr.Zero, IntPtr.Zero, 2, 300, out res) != IntPtr.Zero && res != IntPtr.Zero; // EM_GETPASSWORDCHAR
        }

        static readonly HashSet<int> Extended = new HashSet<int> { 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2D, 0x2E, 0x5B, 0x5C, 0xA3, 0xA5 };

        public static void AddKey(List<INPUT> l, int vk, bool down, IntPtr tag, uint scan = 0, bool ext = false)
        {
            l.Add(INPUT.Key((ushort)vk, (ushort)scan, (down ? 0u : 2u) | (ext || Extended.Contains(vk) ? 1u : 0u), tag));
        }
        public static void AddPress(List<INPUT> l, int vk, IntPtr tag) { AddKey(l, vk, true, tag); AddKey(l, vk, false, tag); }

        public static void AddText(List<INPUT> l, string text, IntPtr tag)
        {
            foreach (char c in text)
            {
                if (c == '\r') continue;
                if (c == '\n') { AddKey(l, 0xA0, true, tag); AddPress(l, 0x0D, tag); AddKey(l, 0xA0, false, tag); continue; }
                l.Add(INPUT.Key(0, c, 4, tag)); l.Add(INPUT.Key(0, c, 6, tag));
            }
        }
        public static void Send(List<INPUT> l) { if (l.Count > 0) SendInput((uint)l.Count, l.ToArray(), Marshal.SizeOf(typeof(INPUT))); }
    }
}
