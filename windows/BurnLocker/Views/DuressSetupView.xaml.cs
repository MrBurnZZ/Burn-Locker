// Direct equivalent of popup.js's "form-duress-setup" handler.

using System.Windows;
using System.Windows.Controls;
using BurnLocker.Core;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a UserControl class. This alias pins it to the
// WPF one, same disambiguation App.xaml.cs already does for Application.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class DuressSetupView : UserControl
{
    private readonly MainWindow _owner;

    public DuressSetupView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    private async void OnSetClick(object sender, RoutedEventArgs e)
    {
        string masterPassword = MasterPasswordBox.Password;
        string duressPassword = DuressPasswordBox.Password;
        string confirmPassword = ConfirmPasswordBox.Password;
        ErrorText.Visibility = Visibility.Collapsed;

        if (duressPassword != confirmPassword)
        {
            ShowError("Duress passwords don't match.");
            return;
        }

        try
        {
            await _owner.Vault.SetDuressPasswordAsync(masterPassword, duressPassword);
            _owner.ShowToast("Duress password set");
            _owner.ShowSettings();
        }
        catch (WrongPasswordException)
        {
            ShowError("Incorrect master password.");
        }
        catch (ArgumentException ex)
        {
            ShowError(ex.Message);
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
