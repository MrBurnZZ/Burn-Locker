// Direct equivalent of popup.js's "form-import" handler, except the file
// comes from a real Windows OpenFileDialog instead of an <input type=file>.

using System.Collections.Generic;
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
// System.Windows.Forms also has its own OpenFileDialog — pin this to the
// Microsoft.Win32 one, the lightweight dialog wrapper meant for WPF apps
// (no WinForms dependency needed just to show an open dialog).
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace BurnLocker.Views;

public partial class ImportView : UserControl
{
    private static readonly JsonSerializerOptions ImportJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly MainWindow _owner;
    private string? _selectedFilePath;

    public ImportView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
    }

    private void OnChooseFileClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Vault export (*.json)|*.json|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog() == true)
        {
            _selectedFilePath = dialog.FileName;
            FileNameText.Text = System.IO.Path.GetFileName(_selectedFilePath);
        }
    }

    private async void OnImportClick(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;

        if (_selectedFilePath is null)
        {
            ShowError("Choose an export file first.");
            return;
        }

        string password = ImportPasswordField.Password;

        try
        {
            string json = System.IO.File.ReadAllText(_selectedFilePath);
            ExportFile? exported = JsonSerializer.Deserialize<ExportFile>(json, ImportJsonOptions);
            if (exported is null)
            {
                ShowError("That file doesn't look like a valid export.");
                return;
            }

            ImportResult result = await _owner.Vault.ImportEntriesAsync(exported, password);
            _owner.Session.ResetIdleTimer();
            _owner.ShowToast(SummarizeImport(result));
            _owner.ShowVaultList();
        }
        catch (WrongPasswordException)
        {
            ShowError("Incorrect password for that export file.");
        }
        catch (JsonException)
        {
            ShowError("That file doesn't look like a valid export.");
        }
        catch (System.InvalidOperationException ex)
        {
            ShowError(ex.Message);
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

    /// <summary>Turns { Added, Updated, Skipped } into one readable line — same phrasing as popup.js's summarizeImport().</summary>
    private static string SummarizeImport(ImportResult result)
    {
        var parts = new List<string>();
        if (result.Added > 0) parts.Add($"{result.Added} added");
        if (result.Updated > 0) parts.Add($"{result.Updated} updated");
        if (result.Skipped > 0) parts.Add($"{result.Skipped} already up to date");
        return parts.Count > 0 ? string.Join(", ", parts) : "Nothing new to import";
    }
}
