// First-run screen: pick a master password and create an empty vault.
// Direct equivalent of popup.js's "form-create" handler.

using System.Windows;
using System.Windows.Controls;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a UserControl class. This alias pins it to the
// WPF one, same disambiguation App.xaml.cs already does for Application.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class CreateVaultView : UserControl
{
    private readonly MainWindow _owner;

    public CreateVaultView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    private async void OnCreateClick(object sender, RoutedEventArgs e)
    {
        string password = MasterPasswordBox.Password;
        string confirm = ConfirmPasswordBox.Password;

        if (password != confirm)
        {
            ShowError("Passwords don't match.");
            return;
        }
        if (password.Length < 8)
        {
            ShowError("Use at least 8 characters — longer is better.");
            return;
        }

        ErrorText.Visibility = Visibility.Collapsed;
        await _owner.Vault.CreateAsync(password);
        // Cache the key right away so closing to tray and reopening doesn't
        // immediately ask for the password again — same as the extension
        // caching a session key straight after create()/unlock().
        await _owner.Session.CacheKeyAfterUnlockAsync(password);
        _owner.ShowVaultList();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
