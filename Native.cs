using System;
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

        public static void ToForeground(IntPtr window) { SetForegroundWindow(window); }
        public static void AllowOthersToForeground() { AllowSetForegroundWindow(-1); }
    }
}
