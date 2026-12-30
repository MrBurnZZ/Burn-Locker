using System.Windows;
using System.Windows.Automation;
using System.Windows.Resources;
using System.Windows.Threading;
using BurnLocker.Core;
using BurnLocker.Views;
using Application = System.Windows.Application; // disambiguate from System.Windows.Forms.Application (see BurnLocker.csproj: UseWindowsForms is on, just for the tray icon)

namespace BurnLocker;

public partial class App : Application
{
    private System.Windows.Forms.NotifyIcon? _trayIcon;
    private HotkeyManager? _hotkeyManager;

    // Continuously updated to whatever last had UI Automation focus OUTSIDE
    // Burn Locker itself — see OnGlobalFocusChanged for why this replaced
    // trying to capture focus fresh at the moment of each trigger. Kept as
    // a field (rather than a local) specifically so both trigger paths
    // (hotkey and tray menu) can just read whatever's currently here.
    private AutomationElement? _lastExternalFocus;

    // The delegate passed to Automation.AddAutomationFocusChangedEventHandler
    // has to be kept alive in a field — Automation.Remove...Handler needs
    // the SAME delegate instance back to unregister it, and a handler that's
    // never unregistered keeps this whole App object (and everything it
    // references) alive for the life of the process even after Shutdown().
    private AutomationFocusChangedEventHandler? _focusChangedHandler;

    public SessionController Session { get; private set; } = null!;
    public MainWindow MainWindow2 { get; private set; } = null!; // named to avoid clashing with Application.MainWindow

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Without this, a startup failure is completely silent when the app
        // isn't launched from a debugger: no window, no console output
        // (there's no console — see OutputType=WinExe), nothing. This turns
        // that into an actual error message before the process gives up, so
        // "it did nothing" always comes with a reason.
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        AppSettings settings = AppSettings.Load();
        ApplyTheme(settings.Theme);

        var storage = new FileVaultStorage(); // defaults to %LOCALAPPDATA%\BurnLocker\vault.json
        var vault = new Vault(storage);
        Session = new SessionController(vault, settings);
        Session.IdleLocked += () => MainWindow2.Dispatcher.Invoke(() => MainWindow2.ShowUnlockOrCreate());

        SetUpTrayIcon();

        MainWindow2 = new MainWindow(this);
        MainWindow2.Show();

        // Phase 2: system-wide autofill, manual/on-demand only (see the
        // roadmap's "Phase 2 decisions locked in"). Needs MainWindow2's
        // window handle to already exist, so this has to come after Show().
        _hotkeyManager = new HotkeyManager(MainWindow2);
        _hotkeyManager.Pressed += () => TriggerAutofillWith(_lastExternalFocus);

        // Tracks _lastExternalFocus continuously instead of trying to grab
        // "what's focused" fresh at the moment of each trigger. That
        // on-demand approach worked for the hotkey (no mouse or window
        // interaction happens between clicking a field and pressing it) but
        // broke for the tray icon: right-clicking it moves real UI
        // Automation focus onto Explorer's own taskbar/notification-area
        // window BEFORE our code runs, so asking "what's focused now?" at
        // that point returns the taskbar, not whatever field the user was
        // just in — confirmed on a real build, where that showed up as
        // "That field doesn't support being filled this way" with the
        // captured element identifying itself as a WindowsForms10 taskbar
        // window. Subscribing to every focus change and remembering the
        // last one that wasn't inside Burn Locker itself sidesteps the
        // problem entirely: by the time either trigger fires, the field the
        // user meant is already sitting in this field, however they got to
        // triggering autofill.
        Automation.AddAutomationFocusChangedEventHandler(
            _focusChangedHandler = OnGlobalFocusChanged);

        if (!_hotkeyManager.IsRegistered)
        {
            // Some other running app already has Ctrl+Alt+B — RegisterHotKey
            // fails silently otherwise, which would make the hotkey look
            // like it's just doing nothing with no way to tell why. The
            // tray menu's "Fill into active window" still works regardless.
            ShowNotification(
                "Ctrl+Alt+B is already in use by another app, so that shortcut won't trigger autofill. " +
                "Use the tray icon's \"Fill into active window\" instead.",
                System.Windows.Forms.ToolTipIcon.Warning);
        }
    }

    /// <summary>
    /// Swaps the single "theme" merged dictionary (see App.xaml) for
    /// Light.xaml or Dark.xaml. ThemePreference.System reads Windows' own
    /// current light/dark setting once, at startup — later Windows-theme
    /// changes aren't followed live, matching the extension/webapp's own
    /// "defaults to your OS setting, then remembers your explicit choice"
    /// behavior rather than a fully live-following theme.
    /// </summary>
    public void ApplyTheme(ThemePreference preference)
    {
        bool useDark = preference switch
        {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            _ => SystemIsInDarkMode(),
        };

        var themeDictionary = new ResourceDictionary
        {
            Source = new Uri(useDark ? "Themes/Dark.xaml" : "Themes/Light.xaml", UriKind.Relative),
        };

        ResourceDictionary appResources = Resources;
        // Remove any previously-applied theme dictionary (identified by
        // having a "WindowBackgroundBrush" key — every theme dictionary
        // defines one, Styles.xaml never does) before adding the new one.
        for (int i = appResources.MergedDictionaries.Count - 1; i >= 0; i--)
        {
            if (appResources.MergedDictionaries[i].Contains("WindowBackgroundBrush"))
            {
                appResources.MergedDictionaries.RemoveAt(i);
            }
        }

        appResources.MergedDictionaries.Add(themeDictionary);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        System.Windows.MessageBox.Show(
            $"Burn Locker hit an unexpected error and has to close:\n\n{e.Exception}",
            "Burn Locker — Unexpected Error",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
        Shutdown();
    }

    private static bool SystemIsInDarkMode()
    {
        try
        {
            using Microsoft.Win32.RegistryKey? key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            object? value = key?.GetValue("AppsUseLightTheme");
            // AppsUseLightTheme: 0 = dark, 1 = light. Missing (very old
            // Windows builds) defaults to light, same as the key's own
            // historical default.
            return value is int i && i == 0;
        }
        catch
        {
            return false; // if we can't tell, default to light rather than guessing dark
        }
    }

    /// <summary>
    /// Fires on the UI thread whenever UI Automation focus changes ANYWHERE
    /// on the system — not just in apps we care about, so this needs to
    /// stay cheap. Records the new focus only when it's a real external
    /// app, filtering out two things: our own process (MainWindow, the
    /// tray menu, the picker itself constantly grab and release focus as
    /// you use them) and explorer.exe. That second one isn't obvious but
    /// matters a lot here — confirmed on a real build (twice): a tray
    /// icon's right-click menu is actually hosted by Windows Explorer, not
    /// by the app that owns the icon, so right-clicking it moves real UI
    /// Automation focus onto explorer.exe's own taskbar window (class
    /// Shell_TrayWnd) — a DIFFERENT process from Burn Locker, so the
    /// "ignore our own process" check alone let it straight through and
    /// overwrote the very thing this is supposed to be protecting.
    /// </summary>
    private void OnGlobalFocusChanged(object sender, AutomationFocusChangedEventArgs e)
    {
        if (sender is not AutomationElement element)
        {
            return;
        }

        try
        {
            int pid = element.Current.ProcessId;
            if (pid == Environment.ProcessId)
            {
                return; // focus moved somewhere inside Burn Locker itself — ignore
            }

            using System.Diagnostics.Process process = System.Diagnostics.Process.GetProcessById(pid);
            if (string.Equals(process.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase))
            {
                // The taskbar, its tray-icon flyouts, and (on most Windows
                // versions) the Start menu and notification center all run
                // inside explorer.exe — none of that is a real app the user
                // is filling into, it's Windows' own shell chrome.
                return;
            }
        }
        catch (ElementNotAvailableException)
        {
            return;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return; // the process behind that pid already exited
        }

        _lastExternalFocus = element;
    }

    private void SetUpTrayIcon()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Open Burn Locker", null, (_, _) => ShowMainWindow());
        menu.Items.Add("Fill into active window", null, (_, _) => TriggerAutofillWith(_lastExternalFocus));
        menu.Items.Add("Lock", null, (_, _) => { Session.Lock(); MainWindow2.ShowUnlockOrCreate(); });
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApplication());

        // Load the icon from the "Resource" embedded in this assembly at
        // build time (see BurnLocker.csproj's <Resource Include="Assets\icon.ico" />)
        // rather than opening "Assets/icon.ico" as a loose file. A relative
        // file path only works by coincidence — it depends on the process's
        // current working directory happening to be wherever Assets\ physically
        // sits — and breaks for good once this ships as the single
        // self-contained .exe the roadmap calls for, since nothing copies
        // Assets\ next to a published exe. Reading it as an embedded
        // resource works the same way in dotnet run, a Debug build, and a
        // single-file Release publish, since it's baked into the assembly
        // either way.
        StreamResourceInfo iconStreamInfo = GetResourceStream(new Uri("Assets/icon.ico", UriKind.Relative))
            ?? throw new InvalidOperationException("Assets/icon.ico is missing from the build — check BurnLocker.csproj's <Resource> entry.");

        using (iconStreamInfo.Stream)
        {
            _trayIcon = new System.Windows.Forms.NotifyIcon
            {
                Icon = new System.Drawing.Icon(iconStreamInfo.Stream),
                Text = "Burn Locker",
                Visible = true,
                ContextMenuStrip = menu,
            };
        }
        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
    }

    /// <summary>
    /// Shared by both autofill entry points (the hotkey and the tray menu
    /// item) — <paramref name="target"/> is always _lastExternalFocus, kept
    /// continuously up to date by OnGlobalFocusChanged rather than captured
    /// fresh here, which is what makes this safe to call after Burn
    /// Locker's own UI (the tray menu, in particular) has already taken
    /// focus away from whatever field the user meant.
    /// </summary>
    private void TriggerAutofillWith(AutomationElement? target)
    {
        if (target is null)
        {
            // Either nothing had keyboard focus at all, or whatever did
            // isn't something UI Automation could see (the window under
            // the cursor doesn't expose an accessibility tree). This used
            // to just return here with zero feedback — indistinguishable
            // from the hotkey not firing at all — which is exactly the
            // "I pressed it and nothing happened" case. Now it says so.
            ShowNotification("Nothing fillable was focused. Click into the field you want to fill, then try again.");
            return;
        }

        if (!Session.Vault.Unlocked)
        {
            // Bring Burn Locker to the front so the vault can be unlocked
            // first, rather than silently doing nothing — filling requires
            // decrypted entries, which don't exist while locked.
            ShowMainWindow();
            return;
        }

        bool isPasswordField = AutofillTarget.IsPasswordField(target);
        var picker = new AutofillPickerWindow(MainWindow2, target, isPasswordField);
        picker.Show();
        picker.Activate();
    }

    /// <summary>
    /// Feedback for the autofill feature that's reliably visible regardless
    /// of whether MainWindow is shown — which, for this feature, it
    /// normally isn't (you're triggering it while some OTHER app, like
    /// Discord, has focus, and Burn Locker is sitting in the tray).
    /// MainWindow's own ShowToast only appears inside its own window
    /// content, so it's invisible exactly when autofill is actually being
    /// used; a tray balloon has no such dependency.
    /// </summary>
    public void ShowNotification(string message, System.Windows.Forms.ToolTipIcon icon = System.Windows.Forms.ToolTipIcon.Info)
    {
        _trayIcon?.ShowBalloonTip(3000, "Burn Locker", message, icon);
    }

    private void ShowMainWindow()
    {
        MainWindow2.Show();
        MainWindow2.WindowState = WindowState.Normal;
        MainWindow2.Activate();
        MainWindow2.OnShownFromTray();
    }

    /// <summary>The ONLY path that actually exits the process — see App.xaml's ShutdownMode.</summary>
    public void ExitApplication()
    {
        Session.Lock(); // clear the cached key from memory before the process goes away
        _hotkeyManager?.Dispose();
        if (_focusChangedHandler is not null)
        {
            Automation.RemoveAutomationFocusChangedEventHandler(_focusChangedHandler);
        }
        _trayIcon!.Visible = false;
        _trayIcon.Dispose();
        Shutdown();
    }
}
