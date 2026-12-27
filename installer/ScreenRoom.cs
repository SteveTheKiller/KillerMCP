using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace KillerMCP.Setup
{
    /// <summary>
    /// Keeps a setup window and its buttons above the taskbar. Windows centers it once, and it grows downward when a
    /// message gets longer, so it is moved up then. What still does not fit scrolls inside the message.
    /// </summary>
    internal static class ScreenRoom
    {
        // The part of the screen the taskbar leaves free, in the window's own units.
        internal static Func<Window, Rect> Area = WorkArea;

        /// <param name="shadow">The transparent edge around the visible window, which may leave the screen.</param>
        internal static void Attach(Window window, double shadow)
        {
            window.MaxHeight = Area(window).Height + 2 * shadow;
            window.SourceInitialized += (_, _) => window.MaxHeight = Area(window).Height + 2 * shadow;
            window.Loaded += (_, _) => Keep();
            window.SizeChanged += (_, _) => { if (window.IsLoaded) Keep(); };

            void Keep()
            {
                Rect area = Area(window);
                double top = Top(window.Top, window.ActualHeight, shadow, area.Top, area.Bottom);
                if (top != window.Top) window.Top = top;
            }
        }

        /// <summary>Makes a message a tab stop while it scrolls. The arrow and page keys then work by themselves.</summary>
        internal static void ScrollByKeyboard(ScrollViewer message) =>
            message.ScrollChanged += (_, _) => message.Focusable = message.IsTabStop = message.ScrollableHeight > 0;

        internal static double Top(double top, double height, double shadow, double areaTop, double areaBottom) =>
            Math.Max(areaTop - shadow, Math.Min(top, areaBottom + shadow - height));

        private static Rect WorkArea(Window window)
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (handle == IntPtr.Zero || !GetMonitorInfo(MonitorFromWindow(handle, 2), ref monitor)) return SystemParameters.WorkArea;
            DpiScale scale = VisualTreeHelper.GetDpi(window);
            return new Rect(monitor.Left / scale.DpiScaleX, monitor.Top / scale.DpiScaleY,
                (monitor.Right - monitor.Left) / scale.DpiScaleX, (monitor.Bottom - monitor.Top) / scale.DpiScaleY);
        }

        // MONITORINFO. The first rectangle is the whole monitor, the second its work area.
        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size, ScreenLeft, ScreenTop, ScreenRight, ScreenBottom, Left, Top, Right, Bottom, Flags;
        }

        [DllImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern IntPtr MonitorFromWindow(IntPtr window, int flags);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }
}
