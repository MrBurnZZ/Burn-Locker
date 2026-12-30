// MainWindow is the app's navigation "controller" — the direct equivalent
// of popup.js's showView(id) plus all the click handlers that decide which
// view comes next. Every individual screen (Views/*.xaml) is a plain
// UserControl that knows nothing about any other screen; it just gets a
// reference to this window (as "owner") and calls one of the ShowXxx()
// methods below when it's done. That keeps the "what happens after Save",
// "what happens after Cancel" decisions in one place, the same way
// popup.js's showView() calls are the one place that logic lives there too.

using System.Windows;
using System.Windows.Threading;
using BurnLocker.Core;
using BurnLocker.Views;

namespace BurnLocker;

public partial class MainWindow : Window
{
    private readonly App _app;
    private readonly DispatcherTimer _toastTimer;

    public MainWindow(App app)
    {
        InitializeComponent();
        _app = app;

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            ToastBar.Visibility = Visibility.Collapsed;
        };

        // Hide to tray instead of actually closing — see App.xaml's
        // ShutdownMode="OnExplicitShutdown". The only real exit path is the
        // tray menu's "Exit" item (App.ExitApplication).
        Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
        };

        ShowUnlockOrCreate();
    }

    public Vault Vault => _app.Session.Vault;
    public SessionController Session => _app.Session;
    public AppSettings Settings => _app.Session.Settings;
    public App AppRef => _app;

    /// <summary>Briefly shows a status line at the bottom of the window — the equivalent of popup.js's showToast().</summary>
    public void ShowToast(string message)
    {
        ToastText.Text = message;
        ToastBar.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private void Navigate(System.Windows.Controls.UserControl view) => HostContent.Content = view;

    /// <summary>
    /// Routes to whichever screen makes sense when there's no unlocked
    /// session to show: Create (no vault on this device yet) or Unlock (one
    /// exists but isn't open). Called at startup, after every Lock, and
    /// after a wipe — same "figure out where we are" logic as popup.js's
    /// init(), just re-run instead of only running once.
    /// </summary>
    public async void ShowUnlockOrCreate()
    {
        bool exists = await Vault.ExistsAsync();
        Navigate(exists ? new UnlockView(this) : new CreateVaultView(this));
    }

    /// <summary>
    /// Called when the window is brought back from the tray (double-click,
    /// or the "Open Burn Locker" menu item). If the vault is already
    /// unlocked in-process, just show it; otherwise try the cached session
    /// key before falling back to asking for the master password again —
    /// the same "reopening the popup" flow tryRestoreSession() gives the
    /// browser extension.
    /// </summary>
    public async void OnShownFromTray()
    {
        if (Vault.Unlocked)
        {
            ShowVaultList();
            return;
        }

        bool restored = await Session.TryRestoreSessionAsync();
        if (restored)
        {
            ShowVaultList();
        }
        else
        {
            ShowUnlockOrCreate();
        }
    }

    public void ShowVaultList() => Navigate(new VaultListView(this));

    public void ShowEntryForm(Entry? entry) => Navigate(new EntryFormView(this, entry));

    public void ShowSettings() => Navigate(new SettingsView(this));

    public void ShowTools() => Navigate(new ToolsView(this));

    public void ShowBurnConfirm() => Navigate(new BurnConfirmView(this));

    public void ShowDuressSetup() => Navigate(new DuressSetupView(this));

    public void ShowDuressRemove() => Navigate(new DuressRemoveView(this));

    public void ShowExport() => Navigate(new ExportView(this));

    public void ShowImport() => Navigate(new ImportView(this));
}
