using System.Runtime.InteropServices;

namespace PD2Shared.Utils.PInvoke
{
    public static class User32
    {
        // Windowing-related types

        public enum ShowWindowCommand : int
        {
#pragma warning disable format
            SW_HIDE            = 0,
            SW_SHOWNORMAL      = 1,
            SW_NORMAL          = 1,
            SW_SHOWMINIMIZED   = 2,
            SW_SHOWMAXIMIZED   = 3,
            SW_MAXIMIZE        = 3,
            SW_SHOWNOACTIVATE  = 4,
            SW_SHOW            = 5,
            SW_MINIMIZE        = 6,
            SW_SHOWMINNOACTIVE = 7,
            SW_SHOWNA          = 8,
            SW_RESTORE         = 9,
            SW_SHOWDEFAULT     = 10,
            SW_FORCEMINIMIZE   = 11,
            SW_MAX             = 11,
#pragma warning restore format
        }

        private static class DllImports
        {
            private const string LibFileName = "user32.dll";

            // Windowing

            [DllImport(LibFileName, ExactSpelling = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

            public static bool ShowWindowAsync(IntPtr hWnd, ShowWindowCommand showWindowCommand)
            {
                return ShowWindowAsync(hWnd, (int)showWindowCommand);
            }
        }

        // Windowing

        public static bool ShowWindowAsync(IntPtr hWnd, ShowWindowCommand showWindowCommand)
        {
            return DllImports.ShowWindowAsync(hWnd, showWindowCommand);
        }
    }
}
