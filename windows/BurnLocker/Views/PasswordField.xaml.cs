// A password entry field with a "Show"/"Hide" toggle. Every password field
// in the app used to be a bare PasswordBox (which never lets you see what
// you typed) except the saved-entry password field in EntryFormView, which
// had its own Show/Hide toggle built directly into that view. This control
// pulls that same toggle out so every password field — master password,
// duress password, export/import password — behaves the same way, without
// duplicating the PasswordBox/TextBox-swap logic in every view.

using System.Windows;
using System.Windows.Controls;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a UserControl class. This alias pins it to the
// WPF one, same disambiguation every other view in this folder already uses.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class PasswordField : UserControl
{
    public PasswordField()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Raised whenever the value changes (typing, pasting, or the Password
    /// setter). Used by the strength meter so it can follow the field live.
    /// </summary>
    public event Action? PasswordChanged;

    private void OnHiddenChanged(object sender, RoutedEventArgs e)
    {
        if (Hidden.Visibility == Visibility.Visible)
        {
            PasswordChanged?.Invoke();
        }
    }

    private void OnVisibleChanged(object sender, TextChangedEventArgs e)
    {
        if (Visible.Visibility == Visibility.Visible)
        {
            PasswordChanged?.Invoke();
        }
    }

    /// <summary>
    /// The current value, read from whichever of the two boxes is
    /// currently showing. Setting it fills both boxes (so the value is
    /// there whichever way the user next toggles) without changing which
    /// one is visible.
    /// </summary>
    public string Password
    {
        get => Visible.Visibility == Visibility.Visible ? Visible.Text : Hidden.Password;
        set
        {
            Hidden.Password = value;
            Visible.Text = value;
        }
    }

    /// <summary>
    /// Wipes the value from both boxes and resets the toggle back to
    /// hidden. Call this anywhere a view used to do
    /// <c>SomePasswordBox.Password = ""</c> right after using the value —
    /// same intent (don't leave the master password sitting in memory any
    /// longer than necessary), just also resetting the Show/Hide state.
    /// </summary>
    public void Clear()
    {
        Hidden.Password = string.Empty;
        Visible.Text = string.Empty;
        Visible.Visibility = Visibility.Collapsed;
        Hidden.Visibility = Visibility.Visible;
        ToggleButton.Content = "Show";
    }

    private void OnToggleClick(object sender, RoutedEventArgs e)
    {
        bool currentlyShowing = Visible.Visibility == Visibility.Visible;
        if (currentlyShowing)
        {
            Hidden.Password = Visible.Text;
            Visible.Visibility = Visibility.Collapsed;
            Hidden.Visibility = Visibility.Visible;
            ToggleButton.Content = "Show";
        }
        else
        {
            Visible.Text = Hidden.Password;
            Hidden.Visibility = Visibility.Collapsed;
            Visible.Visibility = Visibility.Visible;
            ToggleButton.Content = "Hide";
        }
    }
}
