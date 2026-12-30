// The main "logged in" screen. Builds each entry row in code rather than
// with a data-bound ItemsControl/DataTemplate — deliberately, to keep this
// close to how popup.js's renderEntryList() works (build a DOM node per
// entry, wire its buttons, append it), rather than introducing WPF's
// data-binding/MVVM machinery just for this one screen.
//
// One deliberate difference from the extension: there's no "Fill into this
// page" button here, and no "This site" badge — those both depend on
// knowing which browser tab/site you're looking at, which a desktop app
// has no equivalent of. System-wide autofill is Phase 2 of the roadmap,
// gated on this Phase 1 app shipping and proving stable first.

using System.Linq;
using System.Windows;
using System.Windows.Controls;
using BurnLocker.Core;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too.
// This file builds its entry rows out of plain WPF controls in code (see
// BuildEntryRow below), so three names need pinning to their WPF versions —
// both namespaces define a UserControl, a Button, and an Orientation enum.
// Same disambiguation App.xaml.cs already does for Application.
using UserControl = System.Windows.Controls.UserControl;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;

namespace BurnLocker.Views;

public partial class VaultListView : UserControl
{
    private readonly MainWindow _owner;

    public VaultListView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        Refresh();
    }

    private void Refresh()
    {
        string query = SearchBox.Text.Trim().ToLowerInvariant();

        var entries = _owner.Vault.GetEntries()
            .Where(entry => string.IsNullOrEmpty(query)
                || entry.Title.ToLowerInvariant().Contains(query)
                || entry.Username.ToLowerInvariant().Contains(query))
            .OrderBy(entry => entry.Title, System.StringComparer.OrdinalIgnoreCase)
            .ToList();

        EntryListPanel.Children.Clear();
        EmptyState.Visibility = entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

        foreach (Entry entry in entries)
        {
            EntryListPanel.Children.Add(BuildEntryRow(entry));
        }
    }

    private Border BuildEntryRow(Entry entry)
    {
        var titleText = new TextBlock { Text = entry.Title, FontWeight = FontWeights.SemiBold };
        var usernameText = new TextBlock
        {
            Text = string.IsNullOrEmpty(entry.Username) ? "(no username)" : entry.Username,
            Style = (Style)FindResource("HintText"),
            Margin = new Thickness(0),
        };

        var infoPanel = new StackPanel();
        infoPanel.Children.Add(titleText);
        infoPanel.Children.Add(usernameText);

        var copyUserButton = new Button { Content = "User", Style = (Style)FindResource("SecondaryButton") };
        copyUserButton.Click += (_, _) => CopyToClipboard(entry.Username, "Username copied");

        var copyPasswordButton = new Button { Content = "Pass", Style = (Style)FindResource("SecondaryButton") };
        copyPasswordButton.Click += (_, _) => CopyToClipboard(entry.Password, "Password copied");

        var editButton = new Button { Content = "Edit", Style = (Style)FindResource("SecondaryButton"), Margin = new Thickness(0) };
        editButton.Click += (_, _) => _owner.ShowEntryForm(entry);

        var actionsPanel = new StackPanel { Orientation = Orientation.Horizontal };
        actionsPanel.Children.Add(copyUserButton);
        actionsPanel.Children.Add(copyPasswordButton);
        actionsPanel.Children.Add(editButton);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(infoPanel, 0);
        Grid.SetColumn(actionsPanel, 1);
        row.Children.Add(infoPanel);
        row.Children.Add(actionsPanel);

        return new Border
        {
            Background = (System.Windows.Media.Brush)FindResource("SurfaceBrush"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("AppBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 10, 8, 10),
            Margin = new Thickness(0, 0, 0, 8),
            Child = row,
        };
    }

    private void CopyToClipboard(string text, string message)
    {
        try
        {
            System.Windows.Clipboard.SetText(text ?? "");
            _owner.ShowToast(message);
            _owner.Session.ResetIdleTimer();
        }
        catch
        {
            _owner.ShowToast("Could not copy — clipboard access blocked");
        }
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => Refresh();

    private void OnAddClick(object sender, RoutedEventArgs e) => _owner.ShowEntryForm(null);

    private void OnExportClick(object sender, RoutedEventArgs e) => _owner.ShowExport();

    private void OnImportClick(object sender, RoutedEventArgs e) => _owner.ShowImport();

    private void OnToolsClick(object sender, RoutedEventArgs e) => _owner.ShowTools();

    private void OnSettingsClick(object sender, RoutedEventArgs e) => _owner.ShowSettings();

    private void OnLockClick(object sender, RoutedEventArgs e)
    {
        _owner.Session.Lock();
        _owner.ShowUnlockOrCreate();
    }
}
