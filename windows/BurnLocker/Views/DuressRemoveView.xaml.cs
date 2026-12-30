// Direct equivalent of popup.js's "form-duress-remove" handler.

using System.Windows;
using System.Windows.Controls;
using BurnLocker.Core;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a UserControl class. This alias pins it to the
// WPF one, same disambiguation App.xaml.cs already does for Application.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class DuressRemoveView : UserControl
{
    private readonly MainWindow _owner;

    public DuressRemoveView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    private async void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        string password = MasterPasswordBox.Password;
        ErrorText.Visibility = Visibility.Collapsed;

        try
        {
            await _owner.Vault.RemoveDuressPasswordAsync(password);
            _owner.ShowToast("Duress password removed");
            _owner.ShowSettings();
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

    private void OnCancelClick(object sender, RoutedEventArgs e) => _owner.ShowSettings();

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
