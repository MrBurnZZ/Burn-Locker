// Add/edit-login screen. Direct equivalent of popup.js's openEntryForm() +
// "form-entry" submit handler, including the "generate briefly shows the
// password so you can see what you got" behavior.

using System.Windows;
using System.Windows.Controls;
using BurnLocker.Core;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a UserControl class. This alias pins it to the
// WPF one, same disambiguation App.xaml.cs already does for Application.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class EntryFormView : UserControl
{
    private readonly MainWindow _owner;
    private readonly Entry? _editingEntry;

    public EntryFormView(MainWindow owner, Entry? entry)
    {
        InitializeComponent();
        _owner = owner;
        _editingEntry = entry;

        HeadingText.Text = entry is null ? "Add login" : "Edit login";
        DeleteButton.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;

        if (entry is not null)
        {
            TitleBox.Text = entry.Title;
            UsernameBox.Text = entry.Username;
            PasswordHidden.Password = entry.Password;
            PasswordVisible.Text = entry.Password;
            UrlBox.Text = entry.Url;
            NotesBox.Text = entry.Notes;
        }

        GeneratorOptions.Changed += RegenerateInline;
        UpdateEntryStrength();
    }

    private void OnPasswordInputChanged(object sender, RoutedEventArgs e)
    {
        if (PasswordHidden.Visibility == Visibility.Visible)
        {
            UpdateEntryStrength();
        }
    }

    private void OnPasswordTextChanged(object sender, TextChangedEventArgs e)
    {
        if (PasswordVisible.Visibility == Visibility.Visible)
        {
            UpdateEntryStrength();
        }
    }

    private void UpdateEntryStrength()
    {
        EntryStrength.Update(CurrentPassword);
        _owner.Session.ResetIdleTimer();
    }

    /// <summary>Whichever of the two password controls is currently showing holds the value to save.</summary>
    private string CurrentPassword => PasswordVisible.Visibility == Visibility.Visible
        ? PasswordVisible.Text
        : PasswordHidden.Password;

    private void OnToggleShowClick(object sender, RoutedEventArgs e)
    {
        bool currentlyShowing = PasswordVisible.Visibility == Visibility.Visible;
        if (currentlyShowing)
        {
            PasswordHidden.Password = PasswordVisible.Text;
            PasswordVisible.Visibility = Visibility.Collapsed;
            PasswordHidden.Visibility = Visibility.Visible;
            ToggleShowButton.Content = "Show";
        }
        else
        {
            PasswordVisible.Text = PasswordHidden.Password;
            PasswordHidden.Visibility = Visibility.Collapsed;
            PasswordVisible.Visibility = Visibility.Visible;
            ToggleShowButton.Content = "Hide";
        }
    }

    // The Generate link opens (or closes) the inline generator panel. The
    // password field itself is only changed by "Use this password".
    private void OnGenerateClick(object sender, RoutedEventArgs e)
    {
        if (GeneratorPanel.Visibility == Visibility.Visible)
        {
            CloseGenerator();
            return;
        }

        GeneratorPanel.Visibility = Visibility.Visible;
        RegenerateInline();
    }

    private void RegenerateInline()
    {
        string generated = Tools.GeneratePassword(PasswordOptionsPanel.Shared);
        GeneratedBox.Text = generated;
        GeneratedMeter.Update(generated, null, showTips: false);
        _owner.Session.ResetIdleTimer();
    }

    private void OnRegenerateClick(object sender, RoutedEventArgs e) => RegenerateInline();

    private void OnCloseGeneratorClick(object sender, RoutedEventArgs e) => CloseGenerator();

    private void CloseGenerator()
    {
        GeneratorPanel.Visibility = Visibility.Collapsed;
        GeneratedBox.Text = string.Empty;
        GeneratedMeter.Clear();
    }

    private void OnUseGeneratedClick(object sender, RoutedEventArgs e)
    {
        string generated = GeneratedBox.Text;
        if (string.IsNullOrEmpty(generated))
        {
            return;
        }

        PasswordVisible.Text = generated;
        PasswordHidden.Password = generated;
        // Show it so you can see what was generated, same as the extension.
        PasswordHidden.Visibility = Visibility.Collapsed;
        PasswordVisible.Visibility = Visibility.Visible;
        ToggleShowButton.Content = "Hide";
        CloseGenerator();
        UpdateEntryStrength();
    }

    private async void OnSaveClick(object sender, RoutedEventArgs e)
    {
        string title = TitleBox.Text.Trim();
        string username = UsernameBox.Text.Trim();
        string password = CurrentPassword;
        string url = UrlBox.Text.Trim();
        string notes = NotesBox.Text.Trim();

        if (_editingEntry is not null)
        {
            await _owner.Vault.UpdateEntryAsync(_editingEntry.Id, entry =>
            {
                entry.Title = title;
                entry.Username = username;
                entry.Password = password;
                entry.Url = url;
                entry.Notes = notes;
            });
        }
        else
        {
            await _owner.Vault.AddEntryAsync(title, username, password, url, notes);
        }

        _owner.Session.ResetIdleTimer();
        _owner.ShowVaultList();
    }

    private async void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        if (_editingEntry is null)
        {
            return;
        }

        await _owner.Vault.DeleteEntryAsync(_editingEntry.Id);
        _owner.Session.ResetIdleTimer();
        _owner.ShowVaultList();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => _owner.ShowVaultList();
}
