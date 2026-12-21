using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ArcticFoxHub;

public partial class MainWindow
{
    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint ABM_GETAUTOHIDEBAREX = 0x0B;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        public int Size;
        public IntPtr Window;
        public uint Callback, Edge;
        public NativeRect Bounds;
        public IntPtr Parameter;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public System.Drawing.Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("shell32.dll")]
    private static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ((HwndSource)PresentationSource.FromVisual(this)).AddHook(ConstrainMaximizedWindow);
    }

    private static IntPtr ConstrainMaximizedWindow(IntPtr hwnd, int message, IntPtr wParam,
        IntPtr lParam, ref bool handled)
    {
        if (message != WM_GETMINMAXINFO) return IntPtr.Zero;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref info))
            return IntPtr.Zero;

        // Windows reports the whole monitor as usable when the taskbar auto-hides.
        // Leave two physical pixels on its edge for the shell to receive pointer input.
        var work = info.Work;
        var screen = info.Monitor;
        for (uint edge = 0; edge < 4; edge++)
        {
            var bar = new AppBarData { Size = Marshal.SizeOf<AppBarData>(), Bounds = screen, Edge = edge };
            if (SHAppBarMessage(ABM_GETAUTOHIDEBAREX, ref bar) == UIntPtr.Zero) continue;
            switch (edge)
            {
                case 0: work.Left = Math.Max(work.Left, screen.Left + 2); break;
                case 1: work.Top = Math.Max(work.Top, screen.Top + 2); break;
                case 2: work.Right = Math.Min(work.Right, screen.Right - 2); break;
                case 3: work.Bottom = Math.Min(work.Bottom, screen.Bottom - 2); break;
            }
        }

        var bounds = Marshal.PtrToStructure<MinMaxInfo>(lParam);
        bounds.MaxPosition = new(work.Left - screen.Left, work.Top - screen.Top);
        bounds.MaxSize = new(work.Right - work.Left, work.Bottom - work.Top);
        Marshal.StructureToPtr(bounds, lParam, false);
        // Let WPF continue processing track size limits for normal resizing.
        return IntPtr.Zero;
    }
}
