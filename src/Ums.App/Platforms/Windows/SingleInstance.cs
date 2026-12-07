using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ums.App.WinUI;

/// <summary>
/// Only one copy of the app per Windows user (both copies would write the same ums.db).
/// A second start brings the open window to the front and closes itself.
/// </summary>
internal static class SingleInstance
{
    // "Local\" = this Windows user's session; the database is per user too.
    private const string LockName = @"Local\UnitManagementSystem-SingleInstance";
    private static Mutex? _lock;

    /// <summary>True if this is the first copy. Otherwise the running copy is shown and false is returned.</summary>
    public static bool Claim()
    {
        _lock = new Mutex(initiallyOwned: true, LockName, out bool createdNew);
        if (createdNew) return true;

        try
        {
            using var me = Process.GetCurrentProcess();
            foreach (var other in Process.GetProcessesByName(me.ProcessName))
            {
                using (other)
                {
                    if (other.Id == me.Id) continue;
                    var hwnd = other.MainWindowHandle;
                    if (hwnd == IntPtr.Zero) continue;
                    if (IsIconic(hwnd)) ShowWindow(hwnd, SwRestore);
                    SetForegroundWindow(hwnd);
                    break;
                }
            }
            Ums.App.Data.Log.Info("Second start blocked – existing window brought to front");
        }
        catch (Exception ex)
        {
            Ums.App.Data.Log.Error("Single instance", ex);
        }
        return false;
    }

    private const int SwRestore = 9;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);
}
