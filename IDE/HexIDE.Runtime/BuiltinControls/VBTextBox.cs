using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

public class VBTextBox : TextBox
{
    /// <summary>Whether a Tab that sent this box a KeyDown is still down.</summary>
    internal bool TabIsDown { get; set; }

    protected override Type StyleKeyOverride => VbBorderStyle == 0 ? typeof(TextBox) : typeof(VBTextBox);

    internal static readonly StyledProperty<VBAppearance> AppearanceProperty =
        AvaloniaProperty.Register<VBTextBox, VBAppearance>(nameof(Appearance), VBAppearance._3D);

    internal VBAppearance Appearance
    {
        get => GetValue(AppearanceProperty);
        set => SetValue(AppearanceProperty, value);
    }

    static VBTextBox()
    {
        KeepSelection<VBTextBox>();
        AppearanceProperty.Changed.AddClassHandler<VBTextBox>((box, _) =>
        {
            if (box.VbBorderStyle != 0)
                box.Theme = box.Appearance == VBAppearance._3D ? null
                    : Application.Current?.FindResource("FlatVBTextBox") as ControlTheme;
        });
        TextProperty.Changed.AddClassHandler<VBTextBox>((textBox, e) =>
        {
            textBox.ExecuteSub(TextBoxComponentClass.ChangeEvent);
        });
        // Before Click, so MouseUp comes first, as VB6 raises them (#974).
        AttachedEvents.AttachMouse<VBTextBox>(AttachedEvents.DblClick.InPlaceOfMouseDown);
        AttachedEvents.AttachClick<VBTextBox>();
        // A TextBox raises GotFocus and LostFocus, as SetFocus's are measured to come (#1061).
        AttachedEvents.AttachFocusEvents<VBTextBox>();
        TextBoxKeyEvents.Attach();
    }

    public VBTextBox()
    {
        Padding = new Thickness(1);
        ApplyLayout(false, 0);
    }

    /// <summary>
    /// A selection stays when the focus leaves, and isn't drawn until it's back unless HideSelection is False (measured,
    /// docs/vb6-fidelity-oracle/a-text-boxs-selection-and-the-focus.md). Avalonia clears it.
    /// </summary>
    internal static void KeepSelection<T>() where T : TextBox
    {
        ClearSelectionOnLostFocusProperty.OverrideDefaultValue<T>(false);
        IsInactiveSelectionHighlightEnabledProperty.OverrideDefaultValue<T>(false);
    }

    /// <summary>
    /// Avalonia selects all the text of a one-line box on Tab, so the next letter typed would replace it. VB6 leaves the caret and the
    /// selection as they were (measured). This runs before the program's GotFocus, which often selects all itself.
    /// </summary>
    internal static void KeepCaret(TextBox box, FocusChangedEventArgs e, Action<FocusChangedEventArgs> gotFocus)
    {
        var (start, end) = (box.SelectionStart, box.SelectionEnd);
        gotFocus(e);
        if (e.NavigationMethod != NavigationMethod.Tab)
            return;
        box.CaretIndex = start;
        (box.SelectionStart, box.SelectionEnd) = (start, end);
    }

    protected override void OnGotFocus(FocusChangedEventArgs e) => KeepCaret(this, e, base.OnGotFocus);

    // BorderStyle 0 keeps the stock drawing: its edge has not been measured (#918).
    internal int VbBorderStyle { get; init; } = 1;

    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (e.Handled || string.IsNullOrEmpty(e.Text))
            return;
        if (e.Text.Any(character => character > 127))
        {
            base.OnTextInput(e);
            return;
        }
        e.Handled = true;
        foreach (var character in e.Text)
            TextBoxKeyEvents.Deliver(this, ComponentBaseClass.KeyPressEvent, character, null, ascii =>
            {
                if (ascii is < 0 or > 127)
                    throw new NotImplementedException("Non-ASCII KeyAscii conversion is not implemented (#2325)");
                if (ascii != 0)
                    base.OnTextInput(new TextInputEventArgs { Text = ((char)ascii).ToString() });
            });
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // VB6 copies the selection on Cut in a locked TextBox (#5300).
        if (!e.Handled && IsReadOnly && Application.Current?.PlatformSettings?.HotkeyConfiguration.Cut
                .Any(gesture => gesture.Matches(e)) == true)
        {
            if (CanCopy)
                Copy();
            e.Handled = true;
            return;
        }
        var dialogAscii = (e.KeyModifiers, e.Key) switch
        {
            (KeyModifiers.None or KeyModifiers.Shift, Key.Enter) => 13,
            (KeyModifiers.None or KeyModifiers.Shift, Key.Escape) => 27,
            (KeyModifiers.Control, Key.Enter) => 10,
            _ => 0,
        };
        if (!e.Handled && dialogAscii != 0)
        {
            e.Handled = true;
            TextBoxKeyEvents.Deliver(this, ComponentBaseClass.KeyPressEvent, dialogAscii, null, ascii =>
            {
                if (ascii is < 0 or > 127)
                    throw new NotImplementedException("Non-ASCII KeyAscii conversion is not implemented (#2325)");
                if (ascii == 13 || ascii == 10 && dialogAscii == 10)
                {
                    if (MultiLine)
                        base.OnKeyDown(new KeyEventArgs { Key = Key.Enter, RoutedEvent = KeyDownEvent });
                }
                else if (ascii is not (0 or 27))
                    base.OnTextInput(new TextInputEventArgs { Text = ((char)ascii).ToString() });
            });
            return;
        }
        if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            return;
        }
        if (!MultiLine && e.KeyModifiers == KeyModifiers.None && e.Key is Key.Home or Key.End)
        {
            // Avalonia's ClearSelection returns to the old anchor when End leaves CaretIndex unchanged (#2423).
            var position = e.Key == Key.Home ? 0 : Text?.Length ?? 0;
            SetCurrentValue(CaretIndexProperty, position);
            SetCurrentValue(SelectionStartProperty, position);
            SetCurrentValue(SelectionEndProperty, position);
            e.Handled = true;
            return;
        }
        var keyAscii = (e.KeyModifiers, e.Key) switch
        {
            (KeyModifiers.Control, Key.Back) => 127,
            (_, Key.Back) => 8,
            (KeyModifiers.Control, Key.OemOpenBrackets) => 27,
            (KeyModifiers.Control, Key.OemPipe or Key.OemQuotes) => 28,
            (KeyModifiers.Control, Key.OemCloseBrackets) => 29,
            // Keep Ctrl+C/V/X/Y/Z/H/I/J/M as they were. The effect of swallowing them was not measured (#2325).
            (KeyModifiers.Control, >= Key.A and <= Key.Z
                and not (Key.C or Key.V or Key.X or Key.Y or Key.Z or Key.H or Key.I or Key.J or Key.M)) => 1 + e.Key - Key.A,
            _ => 0,
        };
        if (!e.Handled && keyAscii != 0)
        {
            e.Handled = true;
            TextBoxKeyEvents.Deliver(this, ComponentBaseClass.KeyPressEvent, keyAscii, null, ascii =>
            {
                if (ascii is < 0 or > 127)
                    throw new NotImplementedException("Non-ASCII KeyAscii conversion is not implemented (#2325)");
                if (ascii == 0)
                    return;
                if (ascii == 8 || ascii == 1 || ascii == keyAscii)
                {
                    e.Handled = false;
                    base.OnKeyDown(e);
                }
                else
                    base.OnTextInput(new TextInputEventArgs { Text = ((char)ascii).ToString() });
            });
            return;
        }
        base.OnKeyDown(e);
    }

    private TextPresenter? textPresenter;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        textPresenter = e.NameScope.Find<TextPresenter>("PART_TextPresenter");
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var desired = base.MeasureOverride(availableSize);
        if (!MultiLine && textPresenter is not null)
        {
            // The default Windows font needs more than the 15 px a fixed inset left at 285 twips (#914).
            var inset = Math.Clamp(Math.Floor((availableSize.Height - BorderThickness.Top - BorderThickness.Bottom
                - textPresenter.TextLayout.Height) / 2), 0, 1);
            var padding = new Thickness(1, inset);
            if (Padding != padding)
            {
                Padding = padding;
                desired = base.MeasureOverride(availableSize);
            }
        }
        return desired;
    }

    /// <summary>Whether the box holds several lines: read-only at run time, as in VB6 (#1340).</summary>
    public bool MultiLine { get; private set; }

    /// <summary>The scroll bars it asks for: 0 none, 1 horizontal, 2 vertical, 3 both. Read-only at run time (#1340).</summary>
    public int ScrollBars { get; private set; }

    /// <summary>
    /// Lays the box out as its MultiLine and ScrollBars say. Measured on vb6.exe, native and p-code agreeing (the oracle's
    /// "A TextBox's MultiLine and ScrollBars"):
    /// <list type="bullet">
    /// <item>A single-line box has no scroll bars, whatever ScrollBars says, and scrolls sideways as the caret goes.</item>
    /// <item>A MultiLine box wraps unless it has a horizontal scroll bar, and scrolls down as lines are added.</item>
    /// <item>Enter breaks a MultiLine box's line with CR LF, the only line break VB6 knows, so on every host.</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// VB6 draws a scroll bar it asks for even when there is nothing to scroll, so a bar here is Visible rather than Auto.
    /// Where VB6 has none, a direction the box still scrolls in is Hidden, and one it never does is Disabled, which also
    /// stops a single-line box showing part of a vertical bar (#914).
    /// </remarks>
    internal void ApplyLayout(bool multiLine, int scrollBars)
    {
        MultiLine = multiLine;
        ScrollBars = scrollBars;
        var horizontal = multiLine && scrollBars is 1 or 3;
        var vertical = multiLine && scrollBars is 2 or 3;
        AcceptsReturn = multiLine;
        NewLine = "\r\n";
        TextWrapping = multiLine && !horizontal ? TextWrapping.Wrap : TextWrapping.NoWrap;
        ScrollViewer.SetHorizontalScrollBarVisibility(this,
            horizontal ? ScrollBarVisibility.Visible : multiLine ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden);
        ScrollViewer.SetVerticalScrollBarVisibility(this,
            vertical ? ScrollBarVisibility.Visible : multiLine ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Disabled);
    }
}
