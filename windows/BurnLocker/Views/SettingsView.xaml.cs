// Settings screen. Folds together what the browser extension spreads across
// a few different popup views (appearance, a separate "security hub" for
// duress password status, and the delete-vault confirmation's entry point)
// into one screen, since a full-size desktop window has room for it — the
// actual duress setup/remove and delete-vault CONFIRMATION flows are still
// their own screens (DuressSetupView/DuressRemoveView/BurnConfirmView),
// same as the extension, since those need their own password fields.

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Resources;
using BurnLocker.Core;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a UserControl class. This alias pins it to the
// WPF one, same disambiguation App.xaml.cs already does for Application.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class SettingsView : UserControl
{
    private readonly MainWindow _owner;
    private bool _suppressThemeEvent;

    public SettingsView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;

        // Setting SelectedIndex fires OnThemeChanged; suppress it here so
        // just opening Settings doesn't re-save/re-apply the theme that's
        // already active.
        _suppressThemeEvent = true;
        ThemeCombo.SelectedIndex = (int)_owner.Settings.Theme;
        _suppressThemeEvent = false;

        AutoStartToggle.IsChecked = _owner.Settings.LaunchAtSignIn;

        _ = RefreshDuressStatusAsync();
    }

    private async System.Threading.Tasks.Task RefreshDuressStatusAsync()
    {
        bool hasDuress = await _owner.Vault.HasDuressPasswordAsync();
        DuressStatusText.Text = hasDuress
            ? "A duress password is currently set."
            : "No duress password is set.";
        SetupDuressButton.Visibility = hasDuress ? Visibility.Collapsed : Visibility.Visible;
        RemoveDuressButton.Visibility = hasDuress ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressThemeEvent)
        {
            return;
        }

        var preference = (ThemePreference)ThemeCombo.SelectedIndex;
        _owner.Settings.Theme = preference;
        _owner.Settings.Save();
        _owner.AppRef.ApplyTheme(preference);
    }

    private void OnAutoStartToggled(object sender, RoutedEventArgs e)
    {
        bool enabled = AutoStartToggle.IsChecked == true;
        AutoStartManager.SetEnabled(enabled);
        _owner.Settings.LaunchAtSignIn = enabled;
        _owner.Settings.Save();
    }

    private void OnSetupDuressClick(object sender, RoutedEventArgs e) => _owner.ShowDuressSetup();

    private void OnRemoveDuressClick(object sender, RoutedEventArgs e) => _owner.ShowDuressRemove();

    private void OnDeleteVaultClick(object sender, RoutedEventArgs e) => _owner.ShowBurnConfirm();

    private void OnTermsOfServiceClick(object sender, RoutedEventArgs e) =>
        OpenLegalDocument("Legal/TermsOfService.html", "BurnLocker-TermsOfService.html");

    private void OnPrivacyPolicyClick(object sender, RoutedEventArgs e) =>
        OpenLegalDocument("Legal/PrivacyPolicy.html", "BurnLocker-PrivacyPolicy.html");

    /// <summary>
    /// Opens one of the legal documents bundled into this app (see
    /// BurnLocker.csproj's &lt;Resource Include="Legal\*.html" /&gt;) in the
    /// user's default browser. Same reasoning as the tray icon in
    /// App.xaml.cs's SetUpTrayIcon(): these are compiled into the assembly
    /// as embedded resources rather than shipped as loose files next to the
    /// .exe, since nothing copies a Legal\ folder alongside a single-file
    /// publish. A WPF app has no "open this in a browser tab" of its own —
    /// unlike the extension/webapp, which just open these as a second
    /// browser tab — so this extracts the bytes to a temp file first and
    /// hands that file to the user's default browser via the shell.
    /// </summary>
    private static void OpenLegalDocument(string resourcePath, string tempFileName)
    {
        try
        {
            StreamResourceInfo info = System.Windows.Application.GetResourceStream(new System.Uri(resourcePath, System.UriKind.Relative))
                ?? throw new System.InvalidOperationException($"{resourcePath} is missing from the build — check BurnLocker.csproj's <Resource> entries.");

            string tempPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), tempFileName);
            using (info.Stream)
            using (var fileStream = System.IO.File.Create(tempPath))
            {
                info.Stream.CopyTo(fileStream);
            }

            Process.Start(new ProcessStartInfo(tempPath) { UseShellExecute = true });
        }
        catch (System.Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"Couldn't open that document: {ex.Message}",
                "Burn Locker",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e) => _owner.ShowVaultList();
}
