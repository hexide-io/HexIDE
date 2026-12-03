using System.Collections.Generic;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Components;

public static class VBProperties
{
    // Case-insensitive: `text1.text` is Text1.Text in VB6 (#811). No two property names differ only in case, so
    // this merges nothing that was apart.
    public static Dictionary<string, List<PropertyClass>> PropertiesByName { get; } = new(StringComparer.OrdinalIgnoreCase);

    // Design-time adapter over the preserved .frm line; never a run-time class property.
    public static readonly PropertyClass<string> DesignIndexProperty = new("Index",
        "The control array element's index, or empty for a plain control.", PropertyCategory.Misc, "");

    public static readonly PropertyClass<string> NameProperty = new PropertyClass<string>("(Name)", "The identifier used to refer to this object in code.", PropertyCategory.Misc);

    public static readonly PropertyClass<double> LeftProperty = new PropertyClass<double>("Left", "The distance from the inside-left of the container to the control's left edge.", PropertyCategory.Position, 0);

    public static readonly PropertyClass<double> TopProperty = new PropertyClass<double>("Top", "The distance from the inside-top of the container to the control's top edge.", PropertyCategory.Position, 0);

    public static readonly PropertyClass<double> WidthProperty = new PropertyClass<double>("Width", "The width of the object.", PropertyCategory.Position, 0);

    public static readonly PropertyClass<double> HeightProperty = new PropertyClass<double>("Height", "The height of the object.", PropertyCategory.Position, 0);

    public static readonly PropertyClass<string> CaptionProperty = new PropertyClass<string>("Caption", "The text shown in the object's title bar, or beside its icon.", PropertyCategory.Appearance, "");

    public static readonly PropertyClass<object?> TagProperty = new PropertyClass<object?>("Tag", "A free-form value for attaching your own data to the object.", PropertyCategory.Misc);

    public static readonly PropertyClass<bool> VisibleProperty = new PropertyClass<bool>("Visible", "Whether the object is shown or hidden at run time.", PropertyCategory.Behavior, true);

    public static readonly PropertyClass<bool> EnabledProperty = new PropertyClass<bool>("Enabled", "Whether the object can respond to user input.", PropertyCategory.Behavior, true);

    public static readonly PropertyClass<bool> CausesValidationProperty = new PropertyClass<bool>("CausesValidation", "Whether moving focus off this control validates the control that lost focus.", PropertyCategory.Behavior, true);

    public static readonly PropertyClass<VBCursorType> MousePointerProperty = new PropertyClass<VBCursorType>("MousePointer", "The pointer shape shown while the mouse is over the object.", PropertyCategory.Misc, VBCursorType.Default);

    public static readonly PropertyClass<bool> RightToLeftProperty = new PropertyClass<bool>("RightToLeft", "Whether text and layout are mirrored for right-to-left languages.", PropertyCategory.Behavior);

    public static readonly PropertyClass<string?> ToolTipTextProperty = new PropertyClass<string?>("ToolTipText", "The tooltip shown when the pointer rests on the control.", PropertyCategory.Misc);

    public static readonly PropertyClass<int> HelpContextIDProperty = new PropertyClass<int>("HelpContextID",
        "The context number of the object's help topic.", PropertyCategory.Misc);

    public static readonly PropertyClass<int> WhatsThisHelpIdProperty = new PropertyClass<int>("WhatsThisHelpID", "A context number that links the object to a help topic.", PropertyCategory.Misc);

    public static readonly PropertyClass<VBFont> FontProperty = new PropertyClass<VBFont>("Font", "The font used for the object's text.", PropertyCategory.Appearance, VBFont.Default);

    public static readonly PropertyClass<VBTextAlignment> AlignmentProperty = new PropertyClass<VBTextAlignment>("Alignment", "How the control's text is aligned (or a CheckBox or OptionButton's caption).", PropertyCategory.Misc);

    public static readonly PropertyClass<VBAppearance> AppearanceProperty = new PropertyClass<VBAppearance>("Appearance", "Whether the object is drawn flat or with a 3-D effect.", PropertyCategory.Appearance, VBAppearance._3D);

    public static readonly PropertyClass<bool> AutoSizeProperty = new PropertyClass<bool>("AutoSize", "Whether the control resizes itself to fit its contents.", PropertyCategory.Position, false);

    internal static readonly PropertyClass<VBFormBorderStyle> FormBorderStyleProperty = new("BorderStyle", "The style of border drawn around the object.", PropertyCategory.Appearance, VBFormBorderStyle.Sizable);
    public static readonly PropertyClass<VBBorder> BorderStyleProperty = new PropertyClass<VBBorder>("BorderStyle", "The style of border drawn around the object.", PropertyCategory.Appearance, VBBorder.None);

    public static readonly PropertyClass<VBColor> ForeColorProperty = new PropertyClass<VBColor>("ForeColor", "The color used for the object's text and graphics.", PropertyCategory.Appearance, VBColor.FromSystemColor(VbSystemColor.Btntext));

    public static readonly PropertyClass<bool> UseMnemonicProperty = new PropertyClass<bool>("UseMnemonic", "Whether an ampersand (&) in the caption marks the next character as an access key.", PropertyCategory.Misc, true);

    public static readonly PropertyClass<bool> WordWrapProperty = new PropertyClass<bool>("WordWrap", "Whether the control grows to fit multi-line caption text.", PropertyCategory.Misc);

    public static readonly PropertyClass<VBAlign> AlignProperty = new PropertyClass<VBAlign>("Align",
        "Which edge of the form the control is docked to.", PropertyCategory.Position);

    public static readonly PropertyClass<bool> AutoRedrawProperty = new PropertyClass<bool>("AutoRedraw",
        "Whether drawing is saved to an off-screen bitmap and repainted automatically.", PropertyCategory.Behavior);

    public static readonly PropertyClass<byte[]?> PictureProperty = new PropertyClass<byte[]?>("Picture",
        "An image displayed on the control.", PropertyCategory.Appearance);

    public static readonly PropertyClass<byte[]?> IconProperty = new PropertyClass<byte[]?>("Icon",
        "The icon shown when the form is minimized.", PropertyCategory.Appearance);

    public static readonly PropertyClass<byte[]?> MouseIconProperty = new PropertyClass<byte[]?>("MouseIcon",
        "A custom image used for the mouse pointer.", PropertyCategory.Behavior);

    public static readonly PropertyClass<byte[]?> DragIconProperty = new PropertyClass<byte[]?>("DragIcon",
        "The image shown while the control is being dragged.", PropertyCategory.Behavior);

    /// <summary>
    /// False sizes the control to its picture; true scales the picture to the control. VB6's default is
    /// False, which is why an un-stretched Image is exactly as big as what it shows.
    /// </summary>
    public static readonly PropertyClass<bool> StretchProperty = new PropertyClass<bool>("Stretch",
        "Whether the picture is scaled to fit the control, rather than the control sized to the picture.",
        PropertyCategory.Appearance);

    public static readonly PropertyClass<byte[]?> OleObjectBlobProperty = new PropertyClass<byte[]?>("OleObjectBlob",
        "Binary data for an embedded OLE object.", PropertyCategory.Misc);

    /// <summary>
    /// A ListBox or ComboBox's per-item Long values, held as the companion record cites them.
    ///
    /// Kept verbatim for saving. The runtime decodes the counted, length-prefixed decimal strings
    /// measured in #5106 / #5114 (oracle PR #5115).
    /// </summary>
    public static readonly PropertyClass<byte[]?> ItemDataProperty = new PropertyClass<byte[]?>("ItemData",
        "Per-item numeric values stored alongside a list control's items.", PropertyCategory.Misc);

    public static readonly PropertyClass<int> IntervalProperty = new PropertyClass<int>("Interval", "The delay, in milliseconds, between a Timer control's events.", PropertyCategory.Misc, defaultValue: 0);

    public static readonly PropertyClass<string> TextProperty = new PropertyClass<string>("Text", "The text held by the control.", PropertyCategory.Misc, "");


    public static readonly PropertyClass<VBColor> BackColorProperty = new PropertyClass<VBColor>("BackColor", "The background color used for the object's text and graphics.", PropertyCategory.Appearance, VBColor.FromSystemColor(VbSystemColor.Btnface));

    public static readonly PropertyClass<BackStyles> BackStyleProperty = new PropertyClass<BackStyles>("BackStyle", "Whether a Label or Shape background is opaque or transparent.", PropertyCategory.Appearance);

    public static readonly PropertyClass<VBColor> BorderColorProperty = new PropertyClass<VBColor>("BorderColor", "The color of the object's border.", PropertyCategory.Appearance, VBColor.Black);

    public static readonly PropertyClass<BorderStyles> ShapeBorderStyleProperty = new PropertyClass<BorderStyles>("BorderStyle", "The style of border drawn around the object.", PropertyCategory.Appearance, BorderStyles.Solid);

    public static readonly PropertyClass<VBColor> FillColorProperty = new PropertyClass<VBColor>("FillColor", "The color used to fill shapes such as circles and boxes.", PropertyCategory.Appearance, VBColor.Black);

    public static readonly PropertyClass<FillStyles> FillStyleProperty = new PropertyClass<FillStyles>("FillStyle", "The pattern used to fill a shape.", PropertyCategory.Appearance, FillStyles.Transparent);

    public static readonly PropertyClass<double> BorderWidthProperty = new PropertyClass<double>("BorderWidth", "The thickness of the control's border.", PropertyCategory.Appearance, 1);

    public static readonly PropertyClass<ShapeTypes> ShapeProperty = new PropertyClass<ShapeTypes>("Shape", "The geometric form drawn by a Shape control.", PropertyCategory.Appearance, ShapeTypes.Rectangle);

    // A Line's two endpoints (#163). The .frm holds them in the container's ScaleMode, unlike Left and Top, which it holds
    // in twips whatever the ScaleMode (measured), so the model keeps them as the file wrote them and converts at run time.
    public static readonly PropertyClass<double> X1Property = new PropertyClass<double>("X1", "The horizontal position of the line's first endpoint, in its container's scale.", PropertyCategory.Position, 0);

    public static readonly PropertyClass<double> Y1Property = new PropertyClass<double>("Y1", "The vertical position of the line's first endpoint, in its container's scale.", PropertyCategory.Position, 0);

    public static readonly PropertyClass<double> X2Property = new PropertyClass<double>("X2", "The horizontal position of the line's second endpoint, in its container's scale.", PropertyCategory.Position, 0);

    public static readonly PropertyClass<double> Y2Property = new PropertyClass<double>("Y2", "The vertical position of the line's second endpoint, in its container's scale.", PropertyCategory.Position, 0);

    // 1 to 16, each a raster operation; 13 is Copy Pen, which draws the colour as it is (measured: the default, and 0 and
    // 17 are 380). An Integer to a program.
    public static readonly PropertyClass<int> DrawModeProperty = new PropertyClass<int>("DrawMode", "How the line's color combines with what is already drawn beneath it.", PropertyCategory.Appearance, 13);

    /// <summary>
    /// A ListBox or ComboBox's items, held as the companion record cites them.
    ///
    /// This was <c>List&lt;string&gt;</c> until 2026-08-21, which read well and was never once populated
    /// from a file: the deserializer has no branch for that type, so a <c>List = "Form1.frx":000E</c>
    /// reference was dropped on a type mismatch and both controls rendered empty regardless. In a .frm the
    /// items are ALWAYS a companion reference — VB6 never writes them inline — so the blob is what the
    /// property actually is, and modelling it as strings was an aspiration rather than a description.
    ///
    /// Held verbatim for saving; the runtime decodes its counted, length-prefixed ANSI strings
    /// (#5106 / #5114, oracle PR #5115). See <see cref="ItemDataProperty"/> for the parallel data record.
    /// </summary>
    public static readonly PropertyClass<byte[]?> ListProperty = new PropertyClass<byte[]?>("List", "The set of items shown in the control's list.", PropertyCategory.List);

    public static readonly PropertyClass<int> ListIndexProperty = new PropertyClass<int>("ListIndex", "The index of the selected item, or -1 when nothing is selected.", PropertyCategory.List, -1);

    public static readonly PropertyClass<int> LargeChangeProperty = new PropertyClass<int>("LargeChange", "How much Value changes when the user clicks the scroll bar track.", PropertyCategory.Behavior, 1);

    public static readonly PropertyClass<int> SmallChangeProperty = new PropertyClass<int>("SmallChange", "How much Value changes when the user clicks a scroll arrow.", PropertyCategory.Behavior, 1);

    public static readonly PropertyClass<int> MinProperty = new PropertyClass<int>("Min", "The lowest value the scroll bar can represent.", PropertyCategory.Behavior, 0);

    public static readonly PropertyClass<int> MaxProperty = new PropertyClass<int>("Max", "The highest value the scroll bar can represent.", PropertyCategory.Behavior, 32767);

    public static readonly PropertyClass<int> ValueProperty = new PropertyClass<int>("Value", "The current value of the object.", 0);

    /// <summary>
    /// A ProgressBar's range, which MSComctlLib declares as Single (#1082). Apart from the scroll bars' Integer Min and Max: the
    /// same names, another type, another default.
    /// </summary>
    public static readonly PropertyClass<float> SingleMinProperty = new PropertyClass<float>("Min", "The lowest value the control can represent.", PropertyCategory.Behavior, 0);

    public static readonly PropertyClass<float> SingleMaxProperty = new PropertyClass<float>("Max", "The highest value the control can represent.", PropertyCategory.Behavior, 100);

    public static readonly PropertyClass<VBOrientation> OrientationProperty = new PropertyClass<VBOrientation>("Orientation", "Whether the bar runs across the control or up it.", PropertyCategory.Appearance, VBOrientation.Horizontal);

    public static readonly PropertyClass<VBScrolling> ScrollingProperty = new PropertyClass<VBScrolling>("Scrolling", "Whether the bar fills in separate blocks or as one continuous bar.", PropertyCategory.Appearance, VBScrolling.Standard);

    public static readonly PropertyClass<VBOLEDropMode> OLEDropModeProperty = new PropertyClass<VBOLEDropMode>("OLEDropMode", "Whether the control accepts an OLE drag-and-drop.", PropertyCategory.Behavior, VBOLEDropMode.None);

    public static readonly PropertyClass<bool> CheckedProperty = new PropertyClass<bool>("Checked", "Whether a check mark appears beside the menu item.", PropertyCategory.Appearance);

    public static readonly PropertyClass<bool> WindowListProperty = new PropertyClass<bool>("WindowList", "Whether this menu lists the open MDI child windows.", PropertyCategory.Misc);

    public static readonly PropertyClass<VBCheckValue> CheckValueProperty = new PropertyClass<VBCheckValue>("Value", "The current value of the object.", PropertyCategory.Misc);

    /// <summary>
    /// An option button's <c>Value</c>, which is a plain <b>Boolean</b> — NOT the tri-state
    /// <see cref="CheckValueProperty"/> a check box uses.
    ///
    /// The two controls look like siblings and are taught as a pair, so sharing one property class looked
    /// like tidiness. <c>vb6.exe</c> says otherwise: <c>TypeName(Option1.Value)</c> is <c>Boolean</c> and
    /// <c>TypeName(Check1.Value)</c> is <c>Integer</c>, and the divergence is not cosmetic —
    /// <c>Option1.Value = 2</c> is <c>True</c> (VB6's ordinary "any non-zero" Boolean coercion) where
    /// <c>Check1.Value = 2</c> is <i>Grayed</i>, and <c>Check1.Value = True</c> is refused outright with
    /// error 380 because -1 is outside 0..2. A check box has three states; an option button has two, and
    /// which of a group holds the True is the whole of what it means.
    ///
    /// This is also what the designer file says: VB6 writes <c>Value  =  -1  'True</c> for a selected
    /// option button, the boolean spelling, never <c>1  'Checked</c>.
    /// </summary>
    public static readonly PropertyClass<bool> OptionValueProperty = new PropertyClass<bool>("Value", "Whether this option button is the selected one in its group.", PropertyCategory.Misc, false);

    public static readonly PropertyClass<bool> CommandValueProperty = new PropertyClass<bool>("Value", "Clicks the command button when set to True.", PropertyCategory.Misc, false);

    public static readonly PropertyClass<bool> LockedProperty = new PropertyClass<bool>("Locked", "Whether the control's contents can be edited.", PropertyCategory.Behavior, false);

    /// <summary>A ListBox's MultiSelect: set at design time, and read-only to a program (measured, #1413).</summary>
    public static readonly PropertyClass<VBMultiSelect> MultiSelectProperty = new PropertyClass<VBMultiSelect>("MultiSelect", "Whether more than one item can be selected, and how.", PropertyCategory.Behavior, VBMultiSelect.None);

    // The FileListBox's filters and pattern as shown in VB6 SP6's Properties window (#164).
    internal static readonly PropertyClass<bool> ArchiveProperty = new("Archive", "Whether files with the Archive attribute are listed.", PropertyCategory.Behavior, true);
    internal static readonly PropertyClass<bool> HiddenProperty = new("Hidden", "Whether hidden files are listed.", PropertyCategory.Behavior, false);
    internal static readonly PropertyClass<bool> NormalProperty = new("Normal", "Whether files with the Normal attribute are listed.", PropertyCategory.Behavior, true);
    internal static readonly PropertyClass<string> PatternProperty = new("Pattern", "The file name patterns used to filter the list.", PropertyCategory.Behavior, "*.*");
    internal static readonly PropertyClass<bool> ReadOnlyProperty = new("ReadOnly", "Whether read-only files are listed.", PropertyCategory.Behavior, true);
    internal static readonly PropertyClass<bool> SystemProperty = new("System", "Whether system files are listed.", PropertyCategory.Behavior, false);

    /// <summary>A ComboBox's Style: set at design time, and read-only to a program (measured, #1428).</summary>
    public static readonly PropertyClass<VBComboStyle> ComboStyleProperty = new PropertyClass<VBComboStyle>("Style", "How the control is drawn and how it behaves.", PropertyCategory.Behavior, VBComboStyle.DropdownCombo);

    /// <summary>
    /// A form's <c>StartUpPosition</c>. Its default is 0, Manual, because that is what VB6 reads a missing line as,
    /// and the default is also what a missing line is read as here.
    /// </summary>
    /// <remarks>
    /// It was 3, Windows Default, which is the value VB6 gives a new form. One default was doing two jobs VB6 keeps
    /// apart, and the second was wrong: measured on the oracle (#932), a form with no line reads back 0 and opens at
    /// its ClientLeft/ClientTop, or at the origin without them. So HexIDE never wrote the line for a new form, and
    /// centred VB6's own About Dialog, which has none. A new form now says 3 itself (<see cref="HexIDE.Runtime.ProjectElements.FormDefinition.NewForm"/>).
    /// </remarks>
    public static readonly PropertyClass<VBStartupPosition> StartUpPositionProperty = new PropertyClass<VBStartupPosition>("StartUpPosition", "Where the form is placed on screen when it first opens.", PropertyCategory.Position, VBStartupPosition.StartUpManual);

    public static readonly PropertyClass<bool> ShowInTaskbarProperty = new PropertyClass<bool>("ShowInTaskbar", "Whether the form appears in the taskbar.", PropertyCategory.Misc, true);

    public static readonly PropertyClass<int> TabIndexProperty = new PropertyClass<int>("TabIndex", "The control's position in the form's tab order.", PropertyCategory.Behavior);

    public static readonly PropertyClass<bool> TabStopProperty = new PropertyClass<bool>("TabStop", "Whether the user can reach the control with the Tab key.", PropertyCategory.Behavior, true);

    public static readonly PropertyClass<bool> DefaultProperty = new PropertyClass<bool>("Default", "Whether Enter clicks this button.", PropertyCategory.Behavior, false);

    public static readonly PropertyClass<bool> CancelProperty = new PropertyClass<bool>("Cancel", "Whether Esc clicks this button.", PropertyCategory.Behavior, false);

    public static readonly PropertyClass<bool> KeyPreviewProperty = new PropertyClass<bool>("KeyPreview", "Whether the form receives keyboard events before its controls do.", PropertyCategory.Behavior, false);

    public static readonly PropertyClass<bool> MaxButtonProperty = new PropertyClass<bool>("MaxButton", "Whether the form's title bar shows a Maximize button.", PropertyCategory.Appearance, true);

    public static readonly PropertyClass<bool> MinButtonProperty = new PropertyClass<bool>("MinButton", "Whether the form's title bar shows a Minimize button.", PropertyCategory.Appearance, true);
}
