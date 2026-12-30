// Direct equivalent of popup.js's "form-export" handler, except the output
// goes through a real Windows SaveFileDialog instead of triggering a
// browser download.
//
// The JSON keys written here MUST stay camelCase (format/version/salt/...)
// to match what core/crypto.js and core/vault.js write — that's what makes
// an exported file interchangeable with the browser extension and webapp.
// Crypto.cs already uses camelCase for the live vault file; this uses the
// same JsonSerializerOptions for the same reason.

using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using BurnLocker.Core;
using Microsoft.Win32;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a UserControl class. This alias pins it to the
// WPF one, same disambiguation App.xaml.cs already does for Application.
using UserControl = System.Windows.Controls.UserControl;
// System.Windows.Forms also has its own SaveFileDialog — pin this to the
// Microsoft.Win32 one, the lightweight dialog wrapper meant for WPF apps
// (no WinForms dependency needed just to show a save dialog).
using SaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace BurnLocker.Views;

public partial class ExportView : UserControl
{
    private static readonly JsonSerializerOptions ExportJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly MainWindow _owner;

    public ExportView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        string password = MasterPasswordBox.Password;
        ErrorText.Visibility = Visibility.Collapsed;

        try
        {
            ExportFile export = await _owner.Vault.ExportEntriesAsync(password);

            var dialog = new SaveFileDialog
            {
                FileName = $"burn-locker-export-{System.DateTime.Now:yyyy-MM-dd}.json",
                Filter = "Vault export (*.json)|*.json",
                DefaultExt = ".json",
            };
            if (dialog.ShowDialog() != true)
            {
                return; // user cancelled the save dialog — not an error
            }

            string json = JsonSerializer.Serialize(export, ExportJsonOptions);
            System.IO.File.WriteAllText(dialog.FileName, json);

            _owner.Session.ResetIdleTimer();
            _owner.ShowToast("Export saved");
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

    private void OnCancelClick(object sender, RoutedEventArgs e) => _owner.ShowVaultList();

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
