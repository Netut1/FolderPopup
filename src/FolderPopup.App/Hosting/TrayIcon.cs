using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace FolderPopup.Presentation;

/// <summary>
/// Значок в области уведомлений (Shell_NotifyIcon) без Windows Forms. Меню рисует сама программа (WPF),
/// поэтому оно в общем стиле, а не родное. После перезапуска Проводника значок возвращается сам.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    const int WM_APP_TRAY = 0x8000 + 1, WM_LBUTTONUP = 0x0202, WM_RBUTTONUP = 0x0205, WM_CONTEXTMENU = 0x007B;
    const int NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NOTIFYICONDATA
    {
        public int cbSize; public IntPtr hWnd; public int uID; public int uFlags; public int uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState; public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA d);

    readonly HwndSource _src;
    readonly int _taskbarCreated = NativeApp.RegisterWindowMessage("TaskbarCreated");
    readonly System.Drawing.Icon? _icon;
    string _tip;
    bool _added;

    public event Action? Open;
    public event Action? ShowMenu;

    public TrayIcon(string tip)
    {
        _tip = tip;
        var p = new HwndSourceParameters("FolderPopup.Tray") { ParentWindow = new IntPtr(-3) /* HWND_MESSAGE */, Width = 0, Height = 0, WindowStyle = 0 };
        _src = new HwndSource(p);
        _src.AddHook(Hook);
        try
        {
            var res = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/app.ico"));
            if (res != null) _icon = new System.Drawing.Icon(res.Stream, 16, 16);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException) { }
        Add();
    }

    NOTIFYICONDATA Data() => new()
    {
        cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = _src.Handle, uID = 1,
        uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP, uCallbackMessage = WM_APP_TRAY,
        hIcon = _icon?.Handle ?? IntPtr.Zero,
        szTip = _tip.Length > 120 ? _tip.Substring(0, 120) : _tip, szInfo = "", szInfoTitle = ""
    };

    void Add() { var d = Data(); _added = Shell_NotifyIcon(NIM_ADD, ref d); }

    public void SetTip(string tip) { _tip = tip; if (_added) { var d = Data(); Shell_NotifyIcon(NIM_MODIFY, ref d); } }

    IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_APP_TRAY)
        {
            int m = (int)(lParam.ToInt64() & 0xFFFF);
            if (m == WM_LBUTTONUP) { handled = true; Open?.Invoke(); }
            else if (m == WM_RBUTTONUP || m == WM_CONTEXTMENU) { handled = true; ShowMenu?.Invoke(); }
        }
        else if (msg == _taskbarCreated && _taskbarCreated != 0) { Add(); }   // Проводник перезапустился
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_added) { var d = Data(); Shell_NotifyIcon(NIM_DELETE, ref d); _added = false; }
        _src.RemoveHook(Hook);
        _src.Dispose();
        _icon?.Dispose();
    }
}
