// The actual "reach into another app's field and type into it" mechanism —
// the Windows-native counterpart to the browser extension's
// fillCredentialsInPage(), using Windows UI Automation (the same technology
// screen readers use to read other apps' windows) instead of the DOM.
//
// Same security shape as the extension's version: nothing here decrypts or
// touches the vault, it just takes a plaintext value the caller already has
// and hands it to whichever field the caller says to fill. Nothing is sent
// anywhere or persisted — the value goes straight from memory into the
// target field, the same as if it had been typed by hand.
//
// The whole design hinges on ONE thing, worth understanding before reading
// the rest of this file: the field to fill has to be known BEFORE Burn
// Locker's own UI takes focus away from it. An earlier version of this
// tried to capture "what's focused right now" fresh at the moment each
// trigger fired — that worked for the hotkey (nothing steals focus between
// clicking a field and pressing Ctrl+Alt+B) but broke for the tray menu:
// right-clicking the tray icon moves real focus onto Explorer's own
// taskbar window before any of our code runs, so asking "what's focused
// now?" at that point returns the taskbar, not the field the user meant.
// App.xaml.cs now tracks focus continuously instead, via
// Automation.AddAutomationFocusChangedEventHandler, remembering whichever
// element last had focus OUTSIDE Burn Locker itself. Both trigger paths
// just read that remembered value — see App.xaml.cs's OnGlobalFocusChanged
// and _lastExternalFocus.

using System.Windows.Automation;

namespace BurnLocker;

public static class AutofillTarget
{
    /// <summary>
    /// True if the captured field is a password-style (masked) field, per
    /// the control's own IsPassword flag. This is how one trigger knows
    /// whether to fill the username or the password without asking: a
    /// masked field gets the password, anything else gets the username —
    /// a real signal read from the control itself, not a guess.
    /// </summary>
    public static bool IsPasswordField(AutomationElement element)
    {
        try
        {
            return element.Current.IsPassword;
        }
        catch (ElementNotAvailableException)
        {
            return false;
        }
    }

    public enum FillResult
    {
        Filled,
        ElementGone,
        NotSupported,
    }

    /// <summary>
    /// A short, human-readable fingerprint of what was actually captured —
    /// its control type, class name, and AutomationId if it has one. Not
    /// used by the fill logic itself; it exists purely so a NotSupported
    /// result can say WHAT was captured instead of just that it failed.
    /// That matters here specifically because two different trigger paths
    /// (hotkey vs. tray menu — see this file's header comment) capture at
    /// different moments and can end up grabbing different elements even
    /// when the user thinks they did the same thing both times; comparing
    /// these strings is how to tell whether that's what happened, without
    /// needing Accessibility Insights running at the same time.
    /// </summary>
    public static string Describe(AutomationElement? element)
    {
        if (element is null)
        {
            return "(null)";
        }

        try
        {
            AutomationElement.AutomationElementInformation info = element.Current;
            string automationId = string.IsNullOrEmpty(info.AutomationId) ? "-" : info.AutomationId;
            string name = string.IsNullOrEmpty(info.Name) ? "-" : info.Name;
            return $"type={info.ControlType.ProgrammaticName}, class={info.ClassName}, id={automationId}, name=\"{name}\"";
        }
        catch (ElementNotAvailableException)
        {
            return "(element no longer available)";
        }
    }

    /// <summary>
    /// Writes <paramref name="text"/> into the captured field via UI
    /// Automation's ValuePattern — the direct, clean way most modern apps
    /// expose a text field for another program to set (confirmed: Discord;
    /// Steam's fields appear not to implement this pattern at all — see
    /// windows/README.md). If a field doesn't support it, this reports
    /// NotSupported rather than falling back to simulated keystrokes: a
    /// keystroke simulator would need to steal focus back to a window this
    /// code no longer controls the state of, which risks typing into the
    /// wrong place entirely. Narrower, but never wrong.
    ///
    /// (An attempt was made to also try LegacyIAccessiblePattern — UI
    /// Automation's bridge to classic MSAA/IAccessible, which older
    /// custom-drawn controls often implement instead of ValuePattern — as a
    /// fallback for exactly this Steam case. That class exists in full .NET
    /// Framework but isn't present in .NET 8's port of UIAutomationClient,
    /// confirmed on a real build: CS0246, type not found. Reaching it would
    /// mean hand-rolling the raw COM IAccessible interop directly rather
    /// than using the WPF wrapper — real correctness risk without a way to
    /// compile-test it here, so that's a decision to make with Nate rather
    /// than something to just ship.)
    /// </summary>
    public static FillResult Fill(AutomationElement element, string text)
    {
        try
        {
            if (!element.TryGetCurrentPattern(ValuePattern.Pattern, out object patternObj))
            {
                return FillResult.NotSupported;
            }

            ((ValuePattern)patternObj).SetValue(text);
            return FillResult.Filled;
        }
        catch (ElementNotAvailableException)
        {
            return FillResult.ElementGone; // the window/field closed between capture and fill
        }
        catch (InvalidOperationException)
        {
            return FillResult.NotSupported; // a pattern claimed support but rejected the call
        }
    }
}
