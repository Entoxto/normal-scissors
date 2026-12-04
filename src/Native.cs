using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;

namespace NormalScissors
{
    internal static class Native
    {
        private const uint MouseInputType = 0;
        private const uint LeftDownInput = 0x0002;
        private const uint LeftUpInput = 0x0004;
        private const uint WheelInput = 0x0800;
        public const int HotkeyMessage = 0x0312;
        public const int MouseMove = 0x0200;
        public const int LeftDown = 0x0201;
        public const int LeftUp = 0x0202;
        public const int RightDown = 0x0204;
        public const int RightUp = 0x0205;
        public const int MouseWheel = 0x020A;
        public const int KeyDown = 0x0100;
        public const int KeyUp = 0x0101;
        public const int SystemKeyDown = 0x0104;
        public const int SystemKeyUp = 0x0105;
        public const int Transparent = 0x20;
        public const int Layered = 0x80000;
        public const int ToolWindow = 0x80;
        public const int NoActivate = 0x08000000;
        private static readonly UIntPtr InputMarker = new UIntPtr(0x4E534352);

        [StructLayout(LayoutKind.Sequential)]
        public struct MouseEvent
        {
            public Point Position;
            public uint Data;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;

            public int WheelDelta { get { return (short)(Data >> 16); } }
            public bool IsForwarded { get { return ExtraInfo == InputMarker; } }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint Type;
            public MouseInput Mouse;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int X;
            public int Y;
            public int Data;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        public delegate IntPtr InputHook(int code, IntPtr message, IntPtr data);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int type, InputHook callback, IntPtr module, uint threadId);

        [DllImport("user32.dll")]
        public static extern bool UnhookWindowsHookEx(IntPtr handle);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr handle, int code, IntPtr message, IntPtr data);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string name);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr window, int id);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int key);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint count, ref Input input, int size);

        [DllImport("user32.dll", EntryPoint = "SendInput", SetLastError = true)]
        private static extern uint SendInputs(uint count, [In] Input[] input, int size);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(Point point);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        public static extern int DwmFlush();

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetDC(IntPtr window);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr window, IntPtr context);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height,
            IntPtr source, int sourceX, int sourceY, uint operation);

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(ref Guid folderId, uint flags, IntPtr token, out IntPtr path);

        public static IntPtr InstallMouseHook(InputHook callback)
        {
            return SetWindowsHookEx(14, callback, GetModuleHandle(null), 0);
        }

        public static IntPtr InstallKeyboardHook(InputHook callback)
        {
            return SetWindowsHookEx(13, callback, GetModuleHandle(null), 0);
        }

        public static bool ForwardWheel(int delta)
        {
            Input input = MouseInputFor(WheelInput, delta);
            return SendInput(1, ref input, Marshal.SizeOf(typeof(Input))) == 1;
        }

        public static bool ForwardClick()
        {
            var input = new[] { MouseInputFor(LeftDownInput, 0), MouseInputFor(LeftUpInput, 0) };
            return SendInputs((uint)input.Length, input, Marshal.SizeOf(typeof(Input))) == input.Length;
        }

        public static bool IsKeyDown(int key)
        {
            return GetAsyncKeyState(key) < 0;
        }

        public static bool ExcludeCaptureWindow(IntPtr window)
        {
            return Environment.OSVersion.Version.Build >= 19041 && SetWindowDisplayAffinity(window, 0x11);
        }

        private static Input MouseInputFor(uint flags, int data)
        {
            return new Input
            {
                Type = MouseInputType,
                Mouse = new MouseInput { Data = data, Flags = flags, ExtraInfo = InputMarker }
            };
        }

        public static void SetWindowAppearance(IntPtr window, Color surface, Color text, Color edge, bool dark)
        {
            int enabled = dark ? 1 : 0;
            int round = 2;
            int caption = ColorTranslator.ToWin32(surface);
            int label = ColorTranslator.ToWin32(text);
            int border = ColorTranslator.ToWin32(edge);
            DwmSetWindowAttribute(window, 20, ref enabled, sizeof(int));
            DwmSetWindowAttribute(window, 33, ref round, sizeof(int));
            DwmSetWindowAttribute(window, 34, ref border, sizeof(int));
            DwmSetWindowAttribute(window, 35, ref caption, sizeof(int));
            DwmSetWindowAttribute(window, 36, ref label, sizeof(int));
        }

        public static bool PostWheel(IntPtr target, Point position, int delta)
        {
            int coordinates = (ushort)position.X | ((int)(ushort)position.Y << 16);
            return PostMessage(target, MouseWheel, new IntPtr(delta << 16), new IntPtr(coordinates));
        }

        public static void CopyScreen(Graphics graphics, Rectangle area)
        {
            IntPtr source = GetDC(IntPtr.Zero);
            if (source == IntPtr.Zero) throw new Win32Exception();
            try
            {
                IntPtr target = graphics.GetHdc();
                try
                {
                    // SRCCOPY | CAPTUREBLT includes layered windows on the desktop.
                    if (!BitBlt(target, 0, 0, area.Width, area.Height, source, area.X, area.Y, 0x40CC0020))
                        throw new Win32Exception();
                }
                finally { graphics.ReleaseHdc(target); }
            }
            finally { ReleaseDC(IntPtr.Zero, source); }
        }

        public static string DownloadsFolder()
        {
            var folderId = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr path;
            int result = SHGetKnownFolderPath(ref folderId, 0x4000, IntPtr.Zero, out path);
            try
            {
                if (result == 0 && path != IntPtr.Zero) return Marshal.PtrToStringUni(path);
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
            finally
            {
                Marshal.FreeCoTaskMem(path);
            }
        }
    }
}
