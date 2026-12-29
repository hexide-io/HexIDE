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

    protected override Type StyleKeyOverride => typeof(VBTextBox);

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
        AppearanceProperty.Changed.AddClassHandler<VBTextBox>((box, _) => box.ApplyBorder());
        TextProperty.Changed.AddClassHandler<VBTextBox>((textBox, e) =>
        {
            textBox.held.Changed();
        });
        // Before Click, so MouseUp comes first, as VB6 raises them (#974).
        AttachedEvents.AttachMouse<VBTextBox>(AttachedEvents.DblClick.InPlaceOfMouseDown);
        AttachedEvents.AttachClick<VBTextBox>();
        // A TextBox raises GotFocus and LostFocus, as SetFocus's are measured to come (#1061).
        AttachedEvents.AttachFocusEvents<VBTextBox>();
        TextBoxKeyEvents.Attach();
    }

    private readonly HeldChange held;

    public VBTextBox()
    {
        held = new HeldChange(() => this.ExecuteSub(TextBoxComponentClass.ChangeEvent));
        held.WatchClipboard(this);
        ApplyBorder();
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

    private string vbPasswordChar = "";

    /// <summary>
    /// PasswordChar: nothing, or the one character that's drawn for each of the text's, in a MultiLine box as well (measured, #8898). Text and
    /// SelText stay the real text, and Copy and Cut do nothing, which is Avalonia's own rule too.
    /// </summary>
    internal string VbPasswordChar
    {
        get => vbPasswordChar;
        set
        {
            vbPasswordChar = value;
            // Drawn as itself, a carriage return would break the line at each character. How VB6 draws one isn't measured; a space hides the text too.
            PasswordChar = value.Length == 0 ? default : char.IsControl(value[0]) ? ' ' : value[0];
        }
    }

    private int borderStyle = 1;
    private int alignment;

    // The pixels VB6 leaves free beside the text as it makes the box: none without a border. They stay when code changes BorderStyle (measured, #8901).
    private int margin = 1;

    /// <summary>BorderStyle as the box is made with it: 0, nothing but the back colour, or 1.</summary>
    internal int VbBorderStyle
    {
        get => borderStyle;
        set
        {
            borderStyle = value == 0 ? 0 : 1;
            margin = borderStyle;
            ApplyBorder();
        }
    }

    /// <summary>Alignment as the box is made with it: 0 left, 1 right, 2 centre. Each line is placed by itself, and one wider than the box shows its beginning.</summary>
    internal int VbAlignment
    {
        get => alignment;
        set
        {
            alignment = value is 1 or 2 ? value : 0;
            TextAlignment = alignment switch { 1 => TextAlignment.Right, 2 => TextAlignment.Center, _ => TextAlignment.Left };
            ApplyLayout(MultiLine, ScrollBars);
        }
    }

    /// <summary>The form's own Text.</summary>
    internal string SavedText { get; init; } = "";

    /// <summary>What code's BorderStyle does: VB6 keeps the window, so the text's margin stays, and no event is raised (measured, #8901).</summary>
    internal void SetBorderStyle(int value)
    {
        if (value == borderStyle)
            return;
        // A flat border counts as part of the margin until code changes it.
        if (margin == 1 && Appearance == VBAppearance.Flat)
            margin = 2;
        borderStyle = value;
        ApplyBorder();
    }

    /// <summary>
    /// What code's Alignment does. VB6 makes the window again, with the form's own Text at first, so the selection goes to 0 and Change is raised: always in a
    /// one-line box, and in a MultiLine one when its text isn't the form's (measured, #8901). VB6 raises it once more before that, while Text reads
    /// as the form's. That's left out.
    /// </summary>
    internal void SetAlignment(int value)
    {
        if (value == alignment)
            return;
        VbAlignment = value;
        VbBorderStyle = borderStyle;
        AvaloniaInterop.TextBoxMembers.MoveToStart(this);
        if (!MultiLine || (Text ?? "") != SavedText)
            this.ExecuteSub(TextBoxComponentClass.ChangeEvent);
    }

    private void ApplyBorder()
    {
        Theme = borderStyle == 0 ? Named("FlatVBTextBoxWithoutBorder") : Appearance == VBAppearance._3D ? null : Named("FlatVBTextBox");
        Padding = new Thickness(margin);

        static ControlTheme? Named(string key) => Application.Current?.FindResource(key) as ControlTheme;
    }

    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (e.Handled || string.IsNullOrEmpty(e.Text))
            return;
        TextBoxKeyEvents.DeliverText(this, e, (code, changed, completed) =>
            TextBoxKeyEvents.Deliver(this, ComponentBaseClass.KeyPressEvent, code, null, completed, changed), TypeKeyText);
        if (!e.Handled)
            held.Edit(() => base.OnTextInput(e));
    }

    /// <summary>Changes the text and the selection from code, and then raises Change, if the text is another one.</summary>
    internal void Edit(Action edit) => held.Edit(edit);

    private void TypeKeyText(string text)
    {
        // Avalonia truncates input at MaxLength in UTF-16 units. A preserved pair must fit as a whole (#7939).
        if (text.Length == 2 && char.IsSurrogatePair(text, 0) && MaxLength > 0
            && (Text?.Length ?? 0) - Math.Abs(SelectionEnd - SelectionStart) > MaxLength - text.Length)
            return;
        held.Edit(() => base.OnTextInput(new TextInputEventArgs { Text = text }));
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
        if (ShiftDelete.Is(e))
        {
            held.Edit(() => ShiftDelete.Do(this, e));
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
                if (ascii == 13 || ascii == 10 && dialogAscii == 10)
                {
                    if (MultiLine)
                        held.Edit(() => base.OnKeyDown(new KeyEventArgs { Key = Key.Enter, RoutedEvent = KeyDownEvent }));
                }
                else if (ascii != 27 && TextBoxKeyEvents.ReplacementText(ascii) is { } text)
                    TypeKeyText(text);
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
                if (ascii == 0)
                    return;
                if (ascii == 8 || ascii == 1 || ascii == keyAscii)
                {
                    e.Handled = false;
                    held.Edit(() => base.OnKeyDown(e));
                }
                else if (TextBoxKeyEvents.ReplacementText(ascii) is { } text)
                    TypeKeyText(text);
            });
            return;
        }
        held.Edit(() => base.OnKeyDown(e));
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
            var inset = borderStyle == 0 || margin == 0 ? 0 : Math.Clamp(Math.Floor((availableSize.Height - BorderThickness.Top - BorderThickness.Bottom
                - textPresenter.TextLayout.Height) / 2), 0, 1);
            var padding = new Thickness(margin, inset);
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
    /// <item>One that's aligned to the right or the centre always wraps, and loses its horizontal bar until it's aligned to the left again (#8901).</item>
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
        var horizontal = multiLine && scrollBars is 1 or 3 && alignment == 0;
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
