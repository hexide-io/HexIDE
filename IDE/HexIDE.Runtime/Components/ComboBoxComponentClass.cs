using System.Linq;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

public class ComboBoxComponentClass : ComponentBaseClass, IComponentMemberTable
{
    public ComboBoxComponentClass() : base([TextProperty,
        EnabledProperty,
        FontProperty,
        ForeColorProperty,
        BackColorProperty,
        ListProperty,
        ItemDataProperty,
        LockedProperty,
        ComboStyleProperty,
        MousePointerProperty,
        RightToLeftProperty,
        AppearanceProperty,
        TabStopProperty,
        TabIndexProperty,
        ToolTipTextProperty], [ChangeEvent, ClickEvent, DblClickEvent, DropDownEvent, GotFocusEvent, LostFocusEvent, KeyDownEvent, KeyPressEvent, KeyUpEvent])
    {
        Members = CreateMembers();
    }

    /// <summary>As the list opens, by the mouse, F4 or Alt+Down (measured, #1429).</summary>
    public static readonly EventClass DropDownEvent = new("DropDown");

    // A combo's Change is the TextBox's event: the same name, no arguments.
    private static readonly EventClass ChangeEvent = TextBoxComponentClass.ChangeEvent;

    // Existing designer and runtime surface; extensions are code-only (#1116).
    public override IReadOnlyList<InBox.InBoxMember> Members { get; }

    private IReadOnlyList<InBox.InBoxMember> CreateMembers() =>
    [
        .. Properties.Select(p => new InBox.InBoxMember(p.Name.Trim('(', ')'), InBox.MemberKind.Property, InBox.MemberOrigin.VB6, true, true)),
        .. Events.Select(e => new InBox.InBoxMember(e.Name, InBox.MemberKind.Event, InBox.MemberOrigin.VB6, false, true)),
        .. new[] { "ListIndex", "ListCount", "NewIndex" }
            .Select(n => new InBox.InBoxMember(n, InBox.MemberKind.Property, InBox.MemberOrigin.VB6, false, true)),
        .. new[] { "FontName", "FontSize", "FontBold", "FontItalic", "FontUnderline", "FontStrikethru", "Index" }
            .Select(n => new InBox.InBoxMember(n, InBox.MemberKind.Property, InBox.MemberOrigin.VB6, false, true)),
        .. new[] { "AddItem", "RemoveItem", "Clear", "Move", "ZOrder", "SetFocus" }
            .Select(n => new InBox.InBoxMember(n, InBox.MemberKind.Method, InBox.MemberOrigin.VB6, false, true)),
        .. new[] { "FindString", "FindStringExact" }
            .Select(n => new InBox.InBoxMember(n, InBox.MemberKind.Method, InBox.MemberOrigin.HexIde, false, true)),
    ];

    public override string? DesignerDoubleClickEvent => "Change";

    public override string Name => "Combo";
    public override string VBTypeName => "VB.ComboBox";
    public override (int Width, int Height) AddedSize => (1215, 315);

    protected override Control InstantiateInternal(ComponentInstance instance) => Create(instance, forRun: false);

    internal override Control InstantiateInternalForRun(ComponentInstance instance) => Create(instance, forRun: true);

    private static VBComboBox Create(ComponentInstance instance, bool forRun)
    {
        var style = instance.GetPropertyOrDefault(ComboStyleProperty);
        var control = new VBComboBox(style)
        {
            // A Dropdown List ignores a saved Text (measured): its Text is its selected item, and none is selected.
            Text = style == VBComboStyle.DropdownList ? "" : instance.GetPropertyOrDefault(TextProperty),
            [AttachedProperties.BackColorProperty] = instance.GetPropertyOrDefault(BackColorProperty),
            [AttachedProperties.ForeColorProperty] = instance.GetPropertyOrDefault(ForeColorProperty),
            [AttachedProperties.FontProperty] = instance.GetPropertyOrDefault(FontProperty),
            Cursor = instance.GetPropertyOrDefault(MousePointerProperty).ToCursor(),
            FlowDirection = instance.GetPropertyOrDefault(RightToLeftProperty) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            LoadedAppearance = instance.GetPropertyOrDefault(AppearanceProperty),
            Sorted = VBLoader.RawDouble(instance, "Sorted") is { } sorted && sorted != 0
        };
        AvaloniaInterop.ListItemState.Load(control, instance, forRun);
        return control;
    }

    /// <summary>
    /// VB6's designer draws a Dropdown List's box with the control's name: the name it has now, after a rename too, and not
    /// a Text saved in the file (measured, #1604). The running control shows nothing there until an item is selected. The
    /// name is drawn as an item is, in the control's ForeColor, not as a hint.
    /// </summary>
    public override Control InstantiateForDesigner(ComponentInstance instance)
    {
        var control = Instantiate(instance);
        if (control is VBComboBox { IsDropdownList: true } combo)
        {
            combo.PlaceholderText = instance.GetPropertyOrDefault(NameProperty);
            combo[!ComboBox.PlaceholderForegroundProperty] = combo[!TemplatedControl.ForegroundProperty];
        }
        return control;
    }

    /// <summary>A Dropdown List: its Text is never written to the .frm, as VB6's designer never writes it (measured).</summary>
    public static bool IsDropdownList(ComponentInstance instance) =>
        instance.GetPropertyOrDefault(ComboStyleProperty) == VBComboStyle.DropdownList;

    /// <summary>
    /// Setting Style to Dropdown List resets the Text to the control's name, so a Text typed earlier is gone when Style goes
    /// back (measured on VB6's designer, #926). A Dropdown List renamed takes its new name back with it: renamed
    /// cboNewCombo1 and set to Style 0, VB6's designer wrote <c>Text = "cboNewCombo1"</c> (measured on SP6, #1604).
    /// A drop-down's Height follows its font.
    /// </summary>
    public override IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property)
    {
        if (ReferenceEquals(property, FontProperty) && instance.GetPropertyOrDefault(ComboStyleProperty) != VBComboStyle.SimpleCombo)
            return HeightForFont(this, instance);
        if (!(ReferenceEquals(property, ComboStyleProperty) || ReferenceEquals(property, NameProperty)) || !IsDropdownList(instance))
            return [];
        var before = instance.GetPropertyOrDefault(TextProperty);
        var name = instance.GetPropertyOrDefault(NameProperty) ?? "";
        if (before == name)
            return [];
        instance.SetProperty(TextProperty, name);
        return [new PropertyChange(TextProperty, before, name)];
    }

    /// <summary>VB6's designer gives a drop-down the height its new font needs: 420 for 12 points (measured on SP6, #8908).</summary>
    internal static IReadOnlyList<PropertyChange> HeightForFont(ComponentBaseClass type, ComponentInstance instance)
    {
        var before = instance.GetPropertyOrDefault(HeightProperty);
        var height = ((VBComboBox)type.Instantiate(instance)).EditHeight;
        if (before == height)
            return [];
        instance.SetProperty(HeightProperty, height);
        return [new PropertyChange(HeightProperty, before, height)];
    }

    static ComboBoxComponentClass()
    {
        BackColorProperty.OverrideDefault<ComboBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Window));
        // The window's text colour, not the button text every other control defaults to (measured: -2147483640).
        ForeColorProperty.OverrideDefault<ComboBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Windowtext));
    }

    public static ComponentBaseClass Instance { get; } = new ComboBoxComponentClass();
}
