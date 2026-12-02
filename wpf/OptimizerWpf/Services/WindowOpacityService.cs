using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace OptimizerWpf.Services
{
    // 6.1.0 - ΠΡΑΓΜΑΤΙΚΗ διαφάνεια παραθύρου με ΚΑΝΟΝΙΚΟ πλαίσιο των Windows, ίδια τεχνική με το MotionDesk
    // Studio (WinForms Form.Opacity). Το Form.Opacity δεν είναι τίποτα άλλο από WS_EX_LAYERED +
    // SetLayeredWindowAttributes(LWA_ALPHA) πάνω στο HWND - το κάνουμε ακριβώς το ίδιο εδώ, ώστε το
    // WPF παράθυρο να μην χρειάζεται πια AllowsTransparency="True" (που ανάγκαζε WindowStyle="None",
    // δηλ. παράθυρο χωρίς πλαίσιο/γραμμή τίτλου) ούτε το Window.Opacity (που χωρίς AllowsTransparency
    // απλά "σκούραινε" το περιεχόμενο αντί να δείχνει ό,τι υπάρχει πίσω - το bug που είχε αναφερθεί).
    public static class WindowOpacityService
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_LAYERED = 0x00080000;
        private const uint LWA_ALPHA = 0x2;

        [DllImport("user32.dll", SetLastError = true)] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool GetLayeredWindowAttributes(IntPtr hwnd, out uint crKey, out byte bAlpha, out uint dwFlags);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

        // Μετά από αλλαγή extended style τα Windows ΔΕΝ την εφαρμόζουν πάντα χωρίς SWP_FRAMECHANGED.
        private const uint SWP_FLAGS = 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020; // NOSIZE|NOMOVE|NOZORDER|NOACTIVATE|FRAMECHANGED

        public static int ClampPercent(int percent) => Math.Clamp(percent, 60, 100);

        public static byte ToAlpha(int percent) => (byte)Math.Round(ClampPercent(percent) * 255 / 100.0);

        // Ασφαλές να καλείται πριν υπάρξει HWND (απλά δεν κάνει τίποτα) - ο caller το ξανακαλεί στο
        // SourceInitialized. 100% αφαιρεί εντελώς το layered στυλ (καμία επιβάρυνση απόδοσης).
        // Επιστρέφει true αν το αποτέλεσμα επιβεβαιώθηκε (το alpha διαβάζεται πίσω από το Windows).
        public static bool Apply(Window window, int percent)
        {
            try
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                if (hwnd == IntPtr.Zero) return false;
                var ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                if (ClampPercent(percent) >= 100)
                {
                    if ((ex & WS_EX_LAYERED) != 0)
                    {
                        SetWindowLong(hwnd, GWL_EXSTYLE, ex & ~WS_EX_LAYERED);
                        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_FLAGS);
                    }
                    return (GetWindowLong(hwnd, GWL_EXSTYLE) & WS_EX_LAYERED) == 0;
                }
                if ((ex & WS_EX_LAYERED) == 0)
                {
                    SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_LAYERED);
                    SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_FLAGS);
                }
                var alpha = ToAlpha(percent);
                if (SetLayeredWindowAttributes(hwnd, 0, alpha, LWA_ALPHA) &&
                    GetLayeredWindowAttributes(hwnd, out _, out var applied, out var flags) &&
                    (flags & LWA_ALPHA) != 0 && applied == alpha) return true;
                // Restore original style if we introduced layered composition
                // but could not verify the requested opacity.
                if ((ex & WS_EX_LAYERED) == 0)
                {
                    SetWindowLong(hwnd, GWL_EXSTYLE, ex);
                    SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_FLAGS);
                }
                return false;
            }
            catch { return false; /* best-effort: χωρίς διαφάνεια το παράθυρο απλά μένει αδιαφανές */ }
        }
    }
}
