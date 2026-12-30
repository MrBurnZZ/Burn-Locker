// Delete-vault confirmation. Direct equivalent of popup.js's
// "form-burn-confirm" handler: re-verifies the master password (never
// trusts that the window being open at all means this is authorized) before
// calling Vault.WipeAsync().

using System.Windows;
using System.Windows.Controls;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a UserControl class. This alias pins it to the
// WPF one, same disambiguation App.xaml.cs already does for Application.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class BurnConfirmView : UserControl
{
    private readonly MainWindow _owner;

    public BurnConfirmView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    private async void OnConfirmClick(object sender, RoutedEventArgs e)
    {
        string password = MasterPasswordBox.Password;
        ErrorText.Visibility = Visibility.Collapsed;

        try
        {
            bool correct = await _owner.Vault.VerifyMasterPasswordAsync(password);
            if (!correct)
            {
                ShowError("Incorrect master password.");
                return;
            }

            await _owner.Vault.WipeAsync();
            _owner.Session.Lock(); // clears the cached session key / idle timer too
            MasterPasswordBox.Clear();
            _owner.ShowUnlockOrCreate(); // same screen a brand new install shows
        }
        catch
        {
            ShowError("Something went wrong. Please try again.");
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => _owner.ShowSettings();

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
