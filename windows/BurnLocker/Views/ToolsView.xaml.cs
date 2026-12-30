// Tools screen: password generator, passphrase generator, username generator
// and password-strength tester. Mirrors mountToolsView() in core/tools-ui.js.
// Nothing is persisted: generated values and the tested password live only in
// this view's controls, and views are recreated on every navigation, so
// leaving (or locking) discards them. The generator options are the only
// state that outlives the view, and they hold no secrets.

using System.Windows;
using System.Windows.Controls;
using BurnLocker.Core;
// UseWindowsForms pulls System.Windows.Forms into scope too; pin UserControl to WPF's.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class ToolsView : UserControl
{
    private readonly MainWindow _owner;
    private readonly bool _ready;

    private readonly PassphraseOptions _passphraseOptions = new PassphraseOptions { Words = 5, Capitalize = true, IncludeNumber = false, Separator = "-" };
    private readonly UsernameOptions _usernameOptions = new UsernameOptions { Style = UsernameStyle.Words, Separator = "", Capitalize = false, Digits = 2, Length = 10 };

    public ToolsView(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;

        // Passphrase controls reflect the defaults above.
        WordsSlider.Value = _passphraseOptions.Words;
        WordsValue.Text = _passphraseOptions.Words.ToString();
        PassphraseSeparator.SelectedIndex = 0;
        PassphraseCaps.IsChecked = _passphraseOptions.Capitalize;
        PassphraseNumber.IsChecked = _passphraseOptions.IncludeNumber;
        PassphraseHint.Text = "Words come from the EFF large wordlist ("
            + Wordlists.EffWords.Length.ToString("N0", System.Globalization.CultureInfo.InvariantCulture)
            + " words, about " + Math.Log2(Wordlists.EffWords.Length).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
            + " bits each).";

        // Username controls.
        UsernameStyleCombo.SelectedIndex = 0;
        UsernameSeparator.SelectedIndex = 0;
        UsernameLengthSlider.Value = _usernameOptions.Length;
        UsernameLengthValue.Text = _usernameOptions.Length.ToString();
        UsernameDigitsSlider.Value = _usernameOptions.Digits;
        UsernameDigitsValue.Text = _usernameOptions.Digits.ToString();
        UsernameCaps.IsChecked = _usernameOptions.Capitalize;

        PasswordOptionsControl.Changed += RegeneratePassword;
        StrengthField.PasswordChanged += OnStrengthInput;

        _ready = true;
        UpdateUsernameRows();
        ShowTab("password");
    }

    // ------------------------------------------------------------- tabs

    private void OnTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button b && b.Tag is string id)
        {
            ShowTab(id);
        }
    }

    private void ShowTab(string id)
    {
        _owner.Session.ResetIdleTimer();

        PasswordPanel.Visibility = id == "password" ? Visibility.Visible : Visibility.Collapsed;
        PassphrasePanel.Visibility = id == "passphrase" ? Visibility.Visible : Visibility.Collapsed;
        UsernamePanel.Visibility = id == "username" ? Visibility.Visible : Visibility.Collapsed;
        StrengthPanel.Visibility = id == "strength" ? Visibility.Visible : Visibility.Collapsed;

        StyleTab(PasswordTab, id == "password");
        StyleTab(PassphraseTab, id == "passphrase");
        StyleTab(UsernameTab, id == "username");
        StyleTab(StrengthTab, id == "strength");

        // Generate on first view of a tab, same as the web version.
        if (id == "password" && string.IsNullOrEmpty(PasswordOut.Text)) RegeneratePassword();
        if (id == "passphrase" && string.IsNullOrEmpty(PassphraseOut.Text)) RegeneratePassphrase();
        if (id == "username" && string.IsNullOrEmpty(UsernameOut.Text)) RegenerateUsername();
    }

    private void StyleTab(System.Windows.Controls.Button tab, bool selected)
    {
        tab.Style = (Style)FindResource(selected ? "PrimaryButton" : "SecondaryButton");
    }

    /// <summary>XAML can't reliably carry a blank or whitespace-only Tag, so those use words.</summary>
    private static string SeparatorFromTag(string tag) => tag switch
    {
        "none" => "",
        "space" => " ",
        _ => tag,
    };

    // ---------------------------------------------------------- password

    private void RegeneratePassword()
    {
        string pw = Tools.GeneratePassword(PasswordOptionsPanel.Shared);
        PasswordOut.Text = pw;
        PasswordMeter.Update(pw, null, showTips: false);
        _owner.Session.ResetIdleTimer();
    }

    private void OnPasswordGenerate(object sender, RoutedEventArgs e) => RegeneratePassword();

    private void OnPasswordCopy(object sender, RoutedEventArgs e) => CopyValue(PasswordOut.Text, "Password copied");

    // -------------------------------------------------------- passphrase

    private void RegeneratePassphrase()
    {
        PassphraseResult r = Tools.GeneratePassphrase(_passphraseOptions);
        PassphraseOut.Text = r.Text;
        // Exact entropy of the generator, not the pattern estimate.
        PassphraseMeter.Update(r.Text, r.Bits, showTips: false);
        _owner.Session.ResetIdleTimer();
    }

    private void OnPassphraseGenerate(object sender, RoutedEventArgs e) => RegeneratePassphrase();

    private void OnPassphraseCopy(object sender, RoutedEventArgs e) => CopyValue(PassphraseOut.Text, "Passphrase copied");

    private void OnPassphraseOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        _passphraseOptions.Words = (int)Math.Round(WordsSlider.Value);
        WordsValue.Text = _passphraseOptions.Words.ToString();
        _passphraseOptions.Capitalize = PassphraseCaps.IsChecked == true;
        _passphraseOptions.IncludeNumber = PassphraseNumber.IsChecked == true;
        if (PassphraseSeparator.SelectedItem is ComboBoxItem item && item.Tag is string sep)
        {
            _passphraseOptions.Separator = SeparatorFromTag(sep);
        }

        RegeneratePassphrase();
    }

    // ---------------------------------------------------------- username

    private void RegenerateUsername()
    {
        string name = Tools.GenerateUsername(_usernameOptions);
        UsernameOut.Text = name;
        if (_usernameOptions.Style == UsernameStyle.Alias)
        {
            UsernameHint.Text = "Add this tag to your own email address, e.g. you+" + name + "@example.com, to give each site its own alias.";
            UsernameHint.Visibility = Visibility.Visible;
        }
        else
        {
            UsernameHint.Text = string.Empty;
            UsernameHint.Visibility = Visibility.Collapsed;
        }

        _owner.Session.ResetIdleTimer();
    }

    private void UpdateUsernameRows()
    {
        bool random = _usernameOptions.Style == UsernameStyle.Random;
        UsernameLengthRow.Visibility = random ? Visibility.Visible : Visibility.Collapsed;
        UsernameSeparatorRow.Visibility = random ? Visibility.Collapsed : Visibility.Visible;
        UsernameDigitsRow.Visibility = random ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnUsernameGenerate(object sender, RoutedEventArgs e) => RegenerateUsername();

    private void OnUsernameCopy(object sender, RoutedEventArgs e) => CopyValue(UsernameOut.Text, "Username copied");

    private void OnUsernameOptionChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        if (UsernameStyleCombo.SelectedItem is ComboBoxItem styleItem && styleItem.Tag is string style)
        {
            _usernameOptions.Style = style == "random" ? UsernameStyle.Random
                : style == "alias" ? UsernameStyle.Alias
                : UsernameStyle.Words;
        }

        if (UsernameSeparator.SelectedItem is ComboBoxItem sepItem && sepItem.Tag is string sep)
        {
            _usernameOptions.Separator = SeparatorFromTag(sep);
        }

        _usernameOptions.Length = (int)Math.Round(UsernameLengthSlider.Value);
        _usernameOptions.Digits = (int)Math.Round(UsernameDigitsSlider.Value);
        _usernameOptions.Capitalize = UsernameCaps.IsChecked == true;
        UsernameLengthValue.Text = _usernameOptions.Length.ToString();
        UsernameDigitsValue.Text = _usernameOptions.Digits.ToString();

        UpdateUsernameRows();
        RegenerateUsername();
    }

    // ---------------------------------------------------------- strength

    private void OnStrengthInput()
    {
        StrengthMeterControl.Update(StrengthField.Password);
        _owner.Session.ResetIdleTimer();
    }

    // ------------------------------------------------------------ shared

    private void CopyValue(string text, string message)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        try
        {
            System.Windows.Clipboard.SetText(text);
            _owner.ShowToast(message);
            _owner.Session.ResetIdleTimer();
        }
        catch
        {
            _owner.ShowToast("Could not copy — clipboard access blocked");
        }
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        // Drop everything generated or typed before leaving.
        PasswordOut.Text = string.Empty;
        PassphraseOut.Text = string.Empty;
        UsernameOut.Text = string.Empty;
        StrengthField.Clear();
        PasswordMeter.Clear();
        PassphraseMeter.Clear();
        StrengthMeterControl.Clear();
        _owner.ShowVaultList();
    }
}
