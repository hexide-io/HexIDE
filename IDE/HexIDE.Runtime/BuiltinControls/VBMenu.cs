using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml.MarkupExtensions;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

/// <summary>
/// A VB6 menu item on a running form (#1126): what <c>mnuFile</c> names in code, and what <c>TypeName</c> calls a Menu.
/// It is drawn as Avalonia's own MenuItem. The one behaviour it changes is that choosing an item never ticks or unticks it:
/// in VB6 a program sets Checked itself, usually in the item's Click, and a menu that toggled on its own would undo that.
/// </summary>
public class VBMenu : MenuItem
{
    private bool _checked;

    protected override Type StyleKeyOverride => typeof(MenuItem);

    // Named as the caption reads, not with the & that marks its access key (#1128).
    static VBMenu() => VBCaption.NameByCaption<VBMenu>(HeaderProperty);

    /// <summary>
    /// Whether it's drawn as a rule: VB6 spells a separator as a menu whose caption is a hyphen. A program can give one a caption, which
    /// makes it an item (measured, #1126), so both are one class and it stays the same object.
    /// </summary>
    public bool IsSeparator => Header is "-";

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != HeaderProperty || change.OldValue is "-" == IsSeparator)
            return;
        if (IsSeparator)
        {
            Template = Rule;
            // A click on it chooses nothing and leaves the menu open.
            IsHitTestVisible = false;
            AutomationProperties.SetControlTypeOverride(this, AutomationControlType.Separator);
        }
        else
        {
            ClearValue(TemplateProperty);
            ClearValue(IsHitTestVisibleProperty);
            ClearValue(AutomationProperties.ControlTypeOverrideProperty);
        }
    }

    /// <summary>
    /// The line VB6 draws for a separator. Templated and brushed here rather than left to whichever resource dictionaries happen to be
    /// merged: the base theme's is one pixel of WhiteSmoke, which can't be seen on a menu.
    /// </summary>
    private static readonly FuncControlTemplate<VBMenu> Rule = new((_, _) => new Border
    {
        Height = 1,
        Margin = new Thickness(2, 3),
        // The 3-D shadow colour, which is what Win32 etches a menu separator in, from the program's own system colours (#806).
        [!Border.BackgroundProperty] = new DynamicResourceExtension(VbSystemColor.Btnshadow.GetKey()),
        // At full strength it's a hard rule. Win32 softens it with a highlight line beneath, which does nothing on a white menu, so the menu
        // shows through instead. That's right on a dark menu as well.
        Opacity = 0.45,
    });

    /// <summary>
    /// The item's tick as the program, or the form file, last set it. Set this rather than <c>IsChecked</c>: a click puts
    /// <c>IsChecked</c> back to it.
    /// </summary>
    public bool Checked
    {
        get => _checked;
        set
        {
            _checked = value;
            IsChecked = value;
        }
    }

    protected override void OnClick(RoutedEventArgs e)
    {
        // Avalonia's menu flips a CheckBox item's IsChecked before it raises Click, so by now the tick has already moved
        // (#947). Put back what the program set before its Click runs, so that a Click setting Checked has the last word.
        if (IsChecked != _checked)
            SetCurrentValue(IsCheckedProperty, _checked);
        base.OnClick(e);
    }
}
