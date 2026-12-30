// Length slider + character-type checkboxes for the password generator.
// Used by the Tools screen and by the inline generator on the add/edit form,
// both bound to the same PasswordOptions object so a change made in one place
// carries over to the other (same as passwordOpts in core/tools-ui.js).
// The options hold no secrets and live only in memory.

using System.Windows;
using BurnLocker.Core;
// UseWindowsForms pulls System.Windows.Forms into scope too; pin UserControl to WPF's.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class PasswordOptionsPanel : UserControl
{
    /// <summary>Shared by every generator panel in this process; never written to disk.</summary>
    public static readonly PasswordOptions Shared = new PasswordOptions();

    private readonly bool _ready;

    /// <summary>Raised after any option changes, so the host can regenerate.</summary>
    public event Action? Changed;

    public PasswordOptionsPanel()
    {
        InitializeComponent();
        LengthSlider.Value = Shared.Length;
        LengthValue.Text = Shared.Length.ToString();
        UpperBox.IsChecked = Shared.Uppercase;
        LowerBox.IsChecked = Shared.Lowercase;
        NumbersBox.IsChecked = Shared.Numbers;
        SymbolsBox.IsChecked = Shared.Symbols;
        MaxSymbolsSlider.Value = Shared.MaxSymbols;
        MaxSymbolsValue.Text = Shared.MaxSymbols.ToString();
        AmbiguousBox.IsChecked = Shared.AvoidAmbiguous;
        SyncMaxSymbols();
        _ready = true;
    }

    private void OnLengthChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready)
        {
            return;
        }

        Shared.Length = (int)Math.Round(LengthSlider.Value);
        LengthValue.Text = Shared.Length.ToString();
        Changed?.Invoke();
    }

    private void OnMaxSymbolsChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_ready)
        {
            return;
        }

        Shared.MaxSymbols = (int)Math.Round(MaxSymbolsSlider.Value);
        MaxSymbolsValue.Text = Shared.MaxSymbols.ToString();
        Changed?.Invoke();
    }

    /// <summary>The limit means nothing with symbols off, or when they are the only type.</summary>
    private void SyncMaxSymbols() =>
        MaxSymbolsRow.IsEnabled = Shared.Symbols && (Shared.Uppercase || Shared.Lowercase || Shared.Numbers);

    private void OnTypeClick(object sender, RoutedEventArgs e)
    {
        Shared.Uppercase = UpperBox.IsChecked == true;
        Shared.Lowercase = LowerBox.IsChecked == true;
        Shared.Numbers = NumbersBox.IsChecked == true;
        Shared.Symbols = SymbolsBox.IsChecked == true;
        Shared.AvoidAmbiguous = AmbiguousBox.IsChecked == true;

        // Never allow every character type to be off: put the one just clicked back on.
        if (!(Shared.Uppercase || Shared.Lowercase || Shared.Numbers || Shared.Symbols)
            && sender is System.Windows.Controls.CheckBox box)
        {
            box.IsChecked = true;
            Shared.Uppercase = UpperBox.IsChecked == true;
            Shared.Lowercase = LowerBox.IsChecked == true;
            Shared.Numbers = NumbersBox.IsChecked == true;
            Shared.Symbols = SymbolsBox.IsChecked == true;
        }

        SyncMaxSymbols();
        Changed?.Invoke();
    }
}
