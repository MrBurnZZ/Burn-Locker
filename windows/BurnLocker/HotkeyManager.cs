// Registers ONE system-wide keyboard shortcut using the plain Win32 API
// (RegisterHotKey) — WPF has no built-in way to hear a key combo pressed
// while some OTHER app has focus; its own input events only fire while a
// WPF window of ours is the one with focus. This is the same category of
// "reach outside our own window" mechanism as the tray icon: not something
// WPF does natively, so it drops down to raw Windows APIs, same as
// AutoStartManager.cs does for the registry.
//
// Hosted on MainWindow's window handle (HWND) rather than a separate hidden
// window, because that HWND already exists and keeps receiving Windows
// messages even while the window is hidden in the tray — RegisterHotKey
// just needs *a* window handle to deliver its WM_HOTKEY message to, it
// doesn't require that window to be visible.

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace BurnLocker;

public sealed class HotkeyManager : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyId = 0xB19; // arbitrary, just needs to be unique within this app

    // fsModifiers flags for RegisterHotKey — see the Win32 docs; MOD_CONTROL + MOD_ALT.
    private const uint ModControl = 0x0002;
    private const uint ModAlt = 0x0001;
    private const uint VkB = 0x42; // virtual-key code for 'B' — Ctrl+Alt+B, "Burn Locker"

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly HwndSource _hwndSource;
    private readonly bool _registered;

    /// <summary>
    /// False means RegisterHotKey failed — almost always because some other
    /// running app already claimed Ctrl+Alt+B. The caller is responsible for
    /// telling the user, since this class has no UI of its own; see
    /// App.xaml.cs's OnStartup, which shows a tray balloon when this is
    /// false rather than letting the hotkey fail completely silently.
    /// </summary>
    public bool IsRegistered => _registered;

    /// <summary>Raised on the UI thread whenever the hotkey is pressed, anywhere on the system.</summary>
    public event Action? Pressed;

    public HotkeyManager(Window window)
    {
        // EnsureHandle forces the HWND to exist right now, even if the
        // window hasn't been shown yet — RegisterHotKey needs a real handle
        // to attach to.
        IntPtr hwnd = new WindowInteropHelper(window).EnsureHandle();
        _hwndSource = HwndSource.FromHwnd(hwnd)
            ?? throw new InvalidOperationException("Could not get a message source for the main window.");
        _hwndSource.AddHook(WndProc);

        _registered = RegisterHotKey(hwnd, HotkeyId, ModControl | ModAlt, VkB);
        // A false return means Ctrl+Alt+B is already claimed by another
        // running app — not fatal, just means this particular trigger won't
        // fire silently. The tray menu's "Fill into active window" item
        // works either way, so autofill isn't entirely lost if this happens.
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            Pressed?.Invoke();
            handled = true;
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_registered)
        {
            UnregisterHotKey(_hwndSource.Handle, HotkeyId);
        }
        _hwndSource.RemoveHook(WndProc);
    }
}
