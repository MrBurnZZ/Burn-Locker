// Direct equivalent of popup.js's "form-unlock" handler, including the
// duress-password check that has to run BEFORE a normal unlock attempt —
// see the comment on that block below, copied from the same reasoning in
// popup.js, since it's a security-relevant ordering decision, not just a
// style choice.

using System.Windows;
using System.Windows.Controls;
using BurnLocker.Core;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a UserControl class. This alias pins it to the
// WPF one, same disambiguation App.xaml.cs already does for Application.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class UnlockView : UserControl
{
    private readonly MainWindow _owner;

    public UnlockView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    private async void OnUnlockClick(object sender, RoutedEventArgs e)
    {
        string password = UnlockPasswordBox.Password;
        ErrorText.Visibility = Visibility.Collapsed;

        // Check the duress password BEFORE attempting a normal unlock. The
        // duress password was never used to encrypt anything, so trying to
        // unlock with it would just fail like any other wrong password —
        // this has to run as its own separate check, first. By design there
        // is no visible difference here: a match wipes the vault and
        // quietly falls through to "no vault exists yet," the exact same
        // screen a brand new install shows.
        try
        {
            if (await _owner.Vault.IsDuressPasswordAsync(password))
            {
                await _owner.Vault.WipeAsync();
                _owner.Session.Lock(); // clears the cached session key / idle timer too
                UnlockPasswordBox.Clear();
                _owner.ShowUnlockOrCreate(); // re-checks Vault.ExistsAsync(), which is now false
                return;
            }
        }
        catch
        {
            // Never let a broken duress check be the reason a legitimate
            // unlock doesn't happen — fall through to the normal attempt.
        }

        try
        {
            await _owner.Vault.UnlockAsync(password);
            await _owner.Session.CacheKeyAfterUnlockAsync(password);
            UnlockPasswordBox.Clear();
            _owner.ShowVaultList();
        }
        catch (WrongPasswordException)
        {
            ShowError("Incorrect master password.");
        }
        catch
        {
            ShowError("Something went wrong. Please try again.");
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
