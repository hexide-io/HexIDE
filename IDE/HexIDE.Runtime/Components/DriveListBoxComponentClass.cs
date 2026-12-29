using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

internal sealed class DriveListBoxComponentClass : FileSystemListBoxComponentClass
{
    // Design-time properties, size and event declarations measured in VB6 SP6 (#164, oracle PR #6278).
    public DriveListBoxComponentClass() : base(
        [EnabledProperty, FontProperty, ForeColorProperty, BackColorProperty, DragIconProperty,
            MousePointerProperty, AppearanceProperty, TabStopProperty, TabIndexProperty, ToolTipTextProperty],
        [TextBoxComponentClass.ChangeEvent, DesignerRootEvents.DragDropEvent, DesignerRootEvents.DragOverEvent,
            GotFocusEvent, KeyDownEvent, KeyPressEvent, KeyUpEvent, LostFocusEvent,
            DesignerRootEvents.OLECompleteDragEvent, DesignerRootEvents.OLEDragDropEvent, DesignerRootEvents.OLEDragOverEvent,
            DesignerRootEvents.OLEGiveFeedbackEvent, DesignerRootEvents.OLESetDataEvent, DesignerRootEvents.OLEStartDragEvent,
            ListBoxComponentClass.ScrollEvent, FileListBoxComponentClass.ValidateEvent])
    {
    }

    public override string Name => "Drive";
    public override string VBTypeName => "VB.DriveListBox";
    public override (int Width, int Height) AddedSize => (1215, 315);
    public override string DesignerDoubleClickEvent => "Change";

    public override IReadOnlyList<PropertyChange> ApplyDesignerConsequences(ComponentInstance instance, PropertyClass property) =>
        ReferenceEquals(property, FontProperty) ? ComboBoxComponentClass.HeightForFont(this, instance) : [];

    static DriveListBoxComponentClass()
    {
        BackColorProperty.OverrideDefault<DriveListBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Window));
        ForeColorProperty.OverrideDefault<DriveListBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Windowtext));
    }

    public static DriveListBoxComponentClass Instance { get; } = new();
}
