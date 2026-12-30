// The small popup that appears when autofill is triggered (hotkey or tray
// menu — see App.xaml.cs's TriggerAutofillWith): pick which saved entry to
// use, and its username or password (whichever the target field calls for)
// gets written straight into the field that was focused at the moment of
// trigger. See AutofillTarget.cs for why that field has to be captured
// before this window shows up, and passed in already known rather than
// re-discovered here.

using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using BurnLocker.Core;
// UseWindowsForms is on (just for the tray icon's NotifyIcon — see
// BurnLocker.csproj), which pulls System.Windows.Forms into scope too, and
// both namespaces define a Button, a KeyEventArgs, a HorizontalAlignment,
// and (via System.Drawing, which Forms drags in) a Point. These alias to
// the WPF ones, same disambiguation used elsewhere in this project. Point
// is a real mix in OnLoaded below: Cursor.Position (WinForms) hands back a
// System.Drawing.Point in screen pixels, which then gets converted into a
// System.Windows.Point in WPF device-independent units — both types are in
// play in the same few lines, so only the DIP one gets the bare name here.
using Button = System.Windows.Controls.Button;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Point = System.Windows.Point;

namespace BurnLocker.Views;

public partial class AutofillPickerWindow : Window
{
    private readonly MainWindow _owner;
    private readonly AutomationElement _target;
    private readonly bool _isPasswordField;

    // Guards against calling Close() a second time while the first call is
    // still unwinding — see CloseOnce() below for why that happens here
    // specifically (the tray-icon trigger path), not with the hotkey.
    private bool _closing;

    // When this window was constructed — used by OnDeactivated below to
    // ignore a "lost focus" signal that arrives in the first instant after
    // showing. Set in the constructor (not OnLoaded) because it has to be
    // in place before Show() runs, not after.
    private readonly DateTime _createdAt = DateTime.UtcNow;

    public AutofillPickerWindow(MainWindow owner, AutomationElement target, bool isPasswordField)
    {
        InitializeComponent();
        _owner = owner;
        _target = target;
        _isPasswordField = isPasswordField;

        HeaderText.Text = isPasswordField ? "Fill password from:" : "Fill username from:";
        Refresh();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SearchBox.Focus();

        // Best-effort: open near wherever the mouse actually is, so it
        // shows up right next to the field you just triggered it from
        // rather than jumping to screen center. If anything about cursor
        // position or DPI lookup goes wrong, the window simply keeps its
        // WindowStartupLocation="CenterScreen" default instead — never
        // worth risking placing it off-screen entirely over this.
        try
        {
            System.Drawing.Point cursorPx = System.Windows.Forms.Cursor.Position;
            PresentationSource? source = PresentationSource.FromVisual(this);
            Point cursorDip = source is not null
                ? source.CompositionTarget.TransformFromDevice.Transform(new Point(cursorPx.X, cursorPx.Y))
                : new Point(cursorPx.X, cursorPx.Y);

            double left = cursorDip.X + 12;
            double top = cursorDip.Y + 12;

            Rect workArea = SystemParameters.WorkArea;
            if (left + Width > workArea.Right) left = workArea.Right - Width;
            if (top + Height > workArea.Bottom) top = workArea.Bottom - Height;

            Left = Math.Max(workArea.Left, left);
            Top = Math.Max(workArea.Top, top);
        }
        catch
        {
            // Fall back to CenterScreen — see comment above.
        }
    }

    private void Refresh()
    {
        string query = SearchBox.Text.Trim().ToLowerInvariant();
        var entries = _owner.Vault.GetEntries()
            .Where(entry => string.IsNullOrEmpty(query)
                || entry.Title.ToLowerInvariant().Contains(query)
                || entry.Username.ToLowerInvariant().Contains(query))
            .OrderBy(entry => entry.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        EntryListPanel.Children.Clear();

        if (entries.Count == 0)
        {
            EntryListPanel.Children.Add(new TextBlock
            {
                Text = "No matching entries.",
                Style = (Style)FindResource("HintText"),
            });
            return;
        }

        foreach (Entry entry in entries)
        {
            var button = new Button
            {
                Content = string.IsNullOrEmpty(entry.Username) ? entry.Title : $"{entry.Title} ({entry.Username})",
                Style = (Style)FindResource("SecondaryButton"),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 0, 0, 6),
            };
            button.Click += (_, _) => FillAndClose(entry);
            EntryListPanel.Children.Add(button);
        }
    }

    private void FillAndClose(Entry entry)
    {
        string value = _isPasswordField ? entry.Password : entry.Username;
        AutofillTarget.FillResult result = AutofillTarget.Fill(_target, value);
        _owner.Session.ResetIdleTimer();

        CloseOnce();

        string message = result switch
        {
            AutofillTarget.FillResult.Filled => "Filled",
            AutofillTarget.FillResult.ElementGone => "That field isn't there anymore — the window may have closed.",
            // AutofillTarget.Describe(_target) is available here if a future
            // report ever needs the what-got-captured diagnostic that found
            // both the taskbar-focus bugs — see App.xaml.cs's
            // OnGlobalFocusChanged for that fix.
            AutofillTarget.FillResult.NotSupported => "That field doesn't support being filled this way.",
            _ => "Something went wrong.",
        };
        // Via the tray balloon, not _owner.ShowToast — MainWindow is
        // normally hidden at exactly this moment (you're filling into some
        // OTHER app), so a toast inside MainWindow's own content would
        // never actually be seen. See App.ShowNotification's comment.
        _owner.AppRef.ShowNotification(message);
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => Refresh();

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            CloseOnce();
        }
    }

    /// <summary>
    /// Closing on lost focus is deliberate: this is meant to feel like a
    /// context menu, not a normal window — clicking away (back into the
    /// app you were filling into, or anywhere else) should dismiss it
    /// rather than leave it sitting open. The one exception: a deactivation
    /// arriving in the first instant after this window was created is
    /// almost certainly not the user clicking away at all — it's the
    /// tray icon's WinForms right-click menu finishing its own close at
    /// nearly the same moment this WPF window is trying to show itself, and
    /// the two toolkits' activation messages land close enough together
    /// that this window can appear to "steal, then immediately lose" focus
    /// before you ever see it. Ignoring that first brief window of
    /// deactivation keeps the picker from flickering shut before you have
    /// a chance to use it, without weakening the real click-away behavior
    /// (a genuine click elsewhere always arrives well after this).
    /// </summary>
    private void OnDeactivated(object sender, EventArgs e)
    {
        if (DateTime.UtcNow - _createdAt < TimeSpan.FromMilliseconds(300))
        {
            return;
        }
        CloseOnce();
    }

    /// <summary>
    /// Close() isn't safe to call twice — a second call while the first is
    /// still unwinding (or while something else, such as the whole app
    /// shutting down and closing every open window, is already closing
    /// this same window) throws InvalidOperationException ("Cannot ...
    /// Close ... while a Window is closing"). The _closing flag covers the
    /// case where CloseOnce() itself is what's reentrant; the try/catch
    /// covers the case where WPF's own machinery is the one already
    /// closing this window and our Deactivated handler fires as a side
    /// effect of that — at that point there's genuinely nothing left to
    /// do, so the exception is expected and safe to ignore rather than a
    /// sign anything is actually wrong.
    /// </summary>
    private void CloseOnce()
    {
        if (_closing)
        {
            return;
        }
        _closing = true;
        try
        {
            Close();
        }
        catch (InvalidOperationException)
        {
            // Already being closed by someone else — nothing more to do.
        }
    }
}
