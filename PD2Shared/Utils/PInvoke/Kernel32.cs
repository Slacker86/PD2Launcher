using System.Runtime.InteropServices;
using System.Text;

namespace PD2Shared.Utils.PInvoke
{
    public static class Kernel32
    {
        public static readonly IntPtr INVALID_HANDLE_VALUE = new(-1);

        // Console-related types

        public enum StdHandle : uint
        {
#pragma warning disable format
            STD_INPUT_HANDLE  = unchecked((uint)-10),
            STD_OUTPUT_HANDLE = unchecked((uint)-11),
            STD_ERROR_HANDLE  = unchecked((uint)-12),
#pragma warning restore format
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct COORD
        {
            public short X;
            public short Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SMALL_RECT
        {
            public short Left;
            public short Top;
            public short Right;
            public short Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public class CONSOLE_SCREEN_BUFFER_INFO
        {
            public COORD dwSize;
            public COORD dwCursorPosition;
            public ushort wAttributes;
            public SMALL_RECT srWindow;
            public COORD dwMaximumWindowSize;
        }

        private static class DllImports
        {
            private const string LibFileName = "kernel32.dll";

            // DLL-related

            [DllImport(LibFileName, SetLastError = true, CharSet = CharSet.Unicode)]
            public static extern IntPtr GetModuleHandle(string? lpModuleName);

            [DllImport(LibFileName, SetLastError = true, CharSet = CharSet.Unicode)]
            public static extern uint GetModuleFileName(
                [In] IntPtr hModule,
                [Out] StringBuilder lpFilename,
                [In][MarshalAs(UnmanagedType.U4)] uint nSize
            );

            [DllImport(LibFileName, SetLastError = true, CharSet = CharSet.Unicode)]
            public static extern IntPtr LoadLibrary(string libFileName);

            [DllImport(LibFileName, SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool FreeLibrary(IntPtr hLibModule);

            // Console-related

            [DllImport(LibFileName, SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool AllocConsole();

            [DllImport(LibFileName, SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool FreeConsole();

            [DllImport(LibFileName, SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetConsoleOutputCP([In] uint wCodePageID);

            [DllImport(LibFileName, SetLastError = true, CharSet = CharSet.Unicode)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool SetConsoleTitle(string lpConsoleTitle);

            [DllImport(LibFileName)]
            public static extern IntPtr GetConsoleWindow();

            [DllImport(LibFileName, SetLastError = true)]
            private static extern IntPtr GetStdHandle(uint nStdHandle);

            public static IntPtr GetStdHandle(StdHandle stdHandle)
            {
                return GetStdHandle((uint)stdHandle);
            }

            [DllImport(LibFileName, SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            public static extern bool GetConsoleScreenBufferInfo(
                [In] IntPtr hConsoleOutput,
                [Out] CONSOLE_SCREEN_BUFFER_INFO lpConsoleScreenBufferInfo
            );

            [DllImport(LibFileName, SetLastError = true)]
            public static extern bool SetConsoleScreenBufferSize(
                [In] IntPtr hConsoleOutput,
                [In] COORD dwSize
            );
        }

        // DLL-related

        public static IntPtr GetModuleHandle(string? moduleName)
        {
            return DllImports.GetModuleHandle(moduleName);
        }

        public static string? GetModuleFileName(IntPtr hModule)
        {
            var moduleNameBuilder = new StringBuilder(Win32.LongPathMaxPath);

            if (DllImports.GetModuleFileName(hModule, moduleNameBuilder, Win32.LongPathMaxPath) == 0)
            {
                return null;
            }

            return moduleNameBuilder.ToString();
        }

        public static IntPtr LoadLibrary(string libFileName)
        {
            return DllImports.LoadLibrary(libFileName);
        }

        public static bool FreeLibrary(IntPtr hLibModule)
        {
            return DllImports.FreeLibrary(hLibModule);
        }

        // Console-related

        public static bool AllocConsole()
        {
            return DllImports.AllocConsole();
        }

        public static bool FreeConsole()
        {
            return DllImports.FreeConsole();
        }

        public static bool SetConsoleOutputCP(int codePageId)
        {
            return DllImports.SetConsoleOutputCP((uint)codePageId);
        }

        public static bool SetConsoleTitle(string consoleTitle)
        {
            return DllImports.SetConsoleTitle(consoleTitle);
        }

        public static IntPtr GetConsoleWindow()
        {
            return DllImports.GetConsoleWindow();
        }

        public static IntPtr GetStdHandle(StdHandle stdHandle)
        {
            return DllImports.GetStdHandle(stdHandle);
        }

        public static bool GetConsoleScreenBufferInfo(IntPtr hConsoleOutput, CONSOLE_SCREEN_BUFFER_INFO consoleScreenBufferInfo)
        {
            return DllImports.GetConsoleScreenBufferInfo(hConsoleOutput, consoleScreenBufferInfo);
        }

        public static bool SetConsoleScreenBufferSize(IntPtr hConsoleOutput, COORD size)
        {
            return DllImports.SetConsoleScreenBufferSize(hConsoleOutput, size);
        }
    }
}
