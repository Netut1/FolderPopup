using System;
using System.Runtime.InteropServices;

namespace FolderPopup.Infrastructure.Windows
{
    /// <summary>Глаголы оболочки Windows для файла: «Свойства». Окно живёт в нашем процессе, пока он работает.</summary>
    public static class ShellVerbs
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHELLEXECUTEINFO
        {
            public int cbSize; public uint fMask; public IntPtr hwnd;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpVerb;
            [MarshalAs(UnmanagedType.LPWStr)] public string lpFile;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpParameters;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpDirectory;
            public int nShow; public IntPtr hInstApp; public IntPtr lpIDList;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpClass;
            public IntPtr hkeyClass; public uint dwHotKey; public IntPtr hIconOrMonitor; public IntPtr hProcess;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool ShellExecuteExW(ref SHELLEXECUTEINFO info);

        const uint SEE_MASK_INVOKEIDLIST = 0x0C, SEE_MASK_NOASYNC = 0x100, SEE_MASK_FLAG_NO_UI = 0x400;

        /// <summary>Открывает окно «Свойства». Вызывать из потока с циклом сообщений (интерфейсного).</summary>
        public static bool ShowProperties(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || path.IndexOf('\0') >= 0) return false;
            var info = new SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(),
                fMask = SEE_MASK_INVOKEIDLIST | SEE_MASK_FLAG_NO_UI,
                lpVerb = "properties",
                lpFile = path.TrimEnd('\\'),
                nShow = 5
            };
            return ShellExecuteExW(ref info);
        }
    }
}
