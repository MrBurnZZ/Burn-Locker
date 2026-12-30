// Password strength meter: a five-step bar, a "Label · about N bits" line and
// (optionally) a short list of tips. Mirrors createStrengthMeter() in
// core/tools-ui.js. The estimate itself comes from Tools.EstimateStrength.

using System.Windows;
using BurnLocker.Core;
// UseWindowsForms pulls System.Windows.Forms into scope too; pin UserControl to WPF's.
using UserControl = System.Windows.Controls.UserControl;

namespace BurnLocker.Views;

public partial class StrengthMeter : UserControl
{
    // Same five steps as the web meter (--strength-0..4): red to green.
    // Fully qualified: UseWindowsForms also brings System.Drawing's Brush/Color into scope.
    private static readonly System.Windows.Media.Brush[] ScoreBrushes =
    {
        Mk(0xD6, 0x45, 0x45),
        Mk(0xE0, 0x8A, 0x2E),
        Mk(0xC9, 0xA2, 0x27),
        Mk(0x4C, 0x9F, 0x5B),
        Mk(0x2E, 0x8B, 0x57),
    };

    private static System.Windows.Media.Brush Mk(byte r, byte g, byte b)
    {
        var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    public StrengthMeter()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Re-scores <paramref name="password"/> and redraws. An empty password hides
    /// the meter. <paramref name="bitsOverride"/> is for generated passphrases,
    /// whose exact entropy is known and better than the pattern estimate.
    /// </summary>
    public void Update(string? password, double? bitsOverride = null, bool showTips = true)
    {
        if (string.IsNullOrEmpty(password))
        {
            Clear();
            return;
        }

        StrengthResult r = Tools.EstimateStrength(password);
        double bits = bitsOverride ?? r.Bits;
        int score = Math.Max(0, Math.Min(4, r.Score));

        Root.Visibility = Visibility.Visible;
        Fill.Background = ScoreBrushes[score];
        FillColumn.Width = new GridLength(score + 1, GridUnitType.Star);
        RestColumn.Width = new GridLength(4 - score, GridUnitType.Star);
        LabelText.Text = r.Label + " · about " + Math.Round(bits).ToString("0") + " bits";

        if (showTips && score < 4 && r.Tips.Count > 0)
        {
            TipsText.Text = string.Join("\n", r.Tips.Select(t => "• " + t));
            TipsText.Visibility = Visibility.Visible;
        }
        else
        {
            TipsText.Text = string.Empty;
            TipsText.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>Hides the meter and drops its text.</summary>
    public void Clear()
    {
        Root.Visibility = Visibility.Collapsed;
        LabelText.Text = string.Empty;
        TipsText.Text = string.Empty;
        FillColumn.Width = new GridLength(0, GridUnitType.Star);
        RestColumn.Width = new GridLength(1, GridUnitType.Star);
    }
}
