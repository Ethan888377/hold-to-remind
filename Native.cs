// Copyright (C) 2026 Ethan
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace HoldToRemind
{
    static class Native
    {
        public const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
        const uint KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2;
        static readonly UIntPtr Own = new UIntPtr(0x5652454D);   // marks the keys sent by this program

        [StructLayout(LayoutKind.Sequential)]
        struct KeyInfo { public uint Key, Scan, Flags, Time; public UIntPtr Extra; }
        delegate IntPtr HookProc(int code, IntPtr message, ref KeyInfo info);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int type, HookProc proc, IntPtr module, uint thread);
        [DllImport("user32.dll")]
        static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, ref KeyInfo info);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int process);
        [DllImport("user32.dll")]
        static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);

        [StructLayout(LayoutKind.Sequential)]
        struct Pair { public int X, Y; public Pair(int x, int y) { X = x; Y = y; } }
        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();
        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")]
        static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        static extern bool SystemParametersInfo(uint action, uint size, ref int value, uint flags);
        [DllImport("dwmapi.dll")]
        static extern int DwmFlush();
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Pair at, ref Pair size, IntPtr source, ref Pair from, int key, ref int blend, int flags);
        [DllImport("user32.dll")]
        static extern bool SetLayeredWindowAttributes(IntPtr window, int key, byte alpha, int flags);
        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important, Color; }
        [DllImport("gdi32.dll")]
        static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")]
        static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr o);

        static IntPtr hook;
        static HookProc proc;   // kept here so that it is not collected while Windows uses it
        static HoldKey target;

        // Windows can drop a hook without saying so: calling this again puts it back
        public static bool Watch(HoldKey key)
        {
            target = key;
            if (proc == null) proc = OnKey;
            Unwatch();
            hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);   // WH_KEYBOARD_LL
            return hook != IntPtr.Zero;
        }

        public static void Unwatch()
        {
            if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }

        static IntPtr OnKey(int code, IntPtr message, ref KeyInfo info)
        {
            if (code == 0 && info.Extra != Own)
            {
                int m = message.ToInt32();
                bool down = m == WM_KEYDOWN || m == WM_SYSKEYDOWN;
                // Only a key pressed by hand makes a combination
                bool byProgram = (info.Flags & 0x10) != 0;
                if ((!byProgram || info.Key == target.Key) && target.OnKey((int)info.Key, (int)info.Scan, (info.Flags & 1) != 0, down)) return new IntPtr(1);
            }
            return CallNextHookEx(hook, code, message, ref info);
        }

        public static void Send(int key, int scan, bool extended, bool down)
        {
            keybd_event((byte)key, (byte)scan, (extended ? KEYEVENTF_EXTENDEDKEY : 0) | (down ? 0 : KEYEVENTF_KEYUP), Own);
        }

        public static bool ModifierDown()
        {
            foreach (int key in new int[] { 0x10, 0x11, 0x12, 0x5B, 0x5C })   // Shift, Ctrl, Alt, Win
                if (GetAsyncKeyState(key) < 0) return true;
            return false;
        }

        public static bool MouseDown()
        {
            return GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0;
        }

        // Windows settings > Accessibility > Visual effects > Animation effects
        public static bool AnimationsOn
        {
            get
            {
                int on = 1;
                return !SystemParametersInfo(0x1042, 0, ref on, 0) || on != 0;     // SPI_GETCLIENTAREAANIMATION
            }
        }

        // How solid a layered window is, 0 to 255
        public static void SetAlpha(IntPtr window, byte alpha) { SetLayeredWindowAttributes(window, 0, alpha, 2); }

        public static void PutInFront(IntPtr window) { SetWindowPos(window, new IntPtr(-1), 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40 | 0x200); }    // TOPMOST; NOSIZE, NOMOVE, NOACTIVATE, SHOWWINDOW, NOOWNERZORDER

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
        // From now on Windows keeps it in front of its owner
        public static void SetOwner(IntPtr window, IntPtr owner) { SetWindowLongPtr(window, -8, owner); }      // GWLP_HWNDPARENT

        // Moves a window right behind another one, without activating it
        public static void PutBehind(IntPtr window, IntPtr front, int x, int y, bool visible)
        {
            SetWindowPos(window, front, x, y, 0, 0, 0x1 | 0x10 | 0x200 | (visible ? 0x40u : 0x80u));    // NOSIZE, NOACTIVATE, NOOWNERZORDER, SHOWWINDOW or HIDEWINDOW
        }

        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr window, int how);
        public static void Restore(IntPtr window) { if (IsIconic(window)) ShowWindow(window, 4); }      // SW_SHOWNOACTIVATE

        public static bool HideFromCapture(IntPtr window, bool hide)
        {
            if (!SetWindowDisplayAffinity(window, hide ? 0x11u : 0)) return false;   // WDA_EXCLUDEFROMCAPTURE
            if (hide) { DwmFlush(); DwmFlush(); }
            return true;
        }

        public static void ToForeground(IntPtr window) { SetForegroundWindow(window); }
        public static void AllowOthersToForeground() { AllowSetForegroundWindow(-1); }

        // The icon of a program that is ended by force can stay at the bottom right of the screen: take it away before
        public static void RemoveIcons(string program)
        {
            foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcessesByName(program))
                using (p)
                {
                    int wanted = p.Id;
                    EnumWindows(delegate(IntPtr window, IntPtr nothing)
                    {
                        int owner;
                        GetWindowThreadProcessId(window, out owner);
                        if (owner != wanted) return true;
                        for (int id = 1; id <= 2; id++)     // .NET counts them from 1
                        {
                            IconData data = new IconData();
                            data.Size = Marshal.SizeOf(typeof(IconData));
                            data.Window = window;
                            data.Id = id;
                            Shell_NotifyIcon(2, ref data);      // NIM_DELETE
                        }
                        return true;
                    }, IntPtr.Zero);
                }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct IconData
        {
            public int Size;
            public IntPtr Window;
            public int Id, Flags, Message;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string Tip;
        }
        delegate bool WindowProc(IntPtr window, IntPtr data);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern bool Shell_NotifyIcon(int what, ref IconData data);
        [DllImport("user32.dll")]
        static extern bool EnumWindows(WindowProc each, IntPtr data);
        [DllImport("user32.dll")]
        static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("gdi32.dll")]
        static extern bool GdiFlush();

        // A picture with transparency for a layered window. Letters drawn on it look the same as on the screen.
        public class Canvas : IDisposable
        {
            readonly IntPtr memory, bitmap, before, bits;
            public readonly int Width, Height;

            public Canvas(int width, int height)
            {
                Width = width;
                Height = height;
                BitmapInfo info = new BitmapInfo();
                info.Size = 40;
                info.Width = width;
                info.Height = -height;      // the first row is the top one
                info.Planes = 1;
                info.Bits = 32;
                memory = CreateCompatibleDC(IntPtr.Zero);
                bitmap = CreateDIBSection(memory, ref info, 0, out bits, IntPtr.Zero, 0);
                before = SelectObject(memory, bitmap);
            }

            public System.Drawing.Graphics Draw() { return System.Drawing.Graphics.FromHdc(memory); }

            public int[] Read()
            {
                GdiFlush();
                int[] pixels = new int[Width * Height];
                Marshal.Copy(bits, pixels, 0, pixels.Length);
                return pixels;
            }

            // Pixels: alpha, red, green and blue, already multiplied by alpha
            public void Show(IntPtr window, int x, int y, int[] pixels, float alpha)
            {
                Marshal.Copy(pixels, 0, bits, Width * Height);
                Pair at = new Pair(x, y), size = new Pair(Width, Height), from = new Pair(0, 0);
                int blend = 0x01000000 | (int)(255 * Math.Max(0, Math.Min(1, alpha))) << 16;     // AC_SRC_ALPHA, AC_SRC_OVER
                UpdateLayeredWindow(window, IntPtr.Zero, ref at, ref size, memory, ref from, 0, ref blend, 2);
            }

            public void Dispose()
            {
                SelectObject(memory, before);
                DeleteObject(bitmap);
                DeleteDC(memory);
            }
        }
    }
}
