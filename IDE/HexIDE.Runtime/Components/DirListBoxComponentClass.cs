using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

internal sealed class DirListBoxComponentClass : FileSystemListBoxComponentClass
{
    // Design-time properties, size and event declarations measured in VB6 SP6 (#164, oracle PR #6278).
    public DirListBoxComponentClass() : base(
        [EnabledProperty, FontProperty, ForeColorProperty, BackColorProperty, DragIconProperty,
            MousePointerProperty, AppearanceProperty, TabStopProperty, TabIndexProperty, ToolTipTextProperty],
        [TextBoxComponentClass.ChangeEvent, ClickEvent, DesignerRootEvents.DragDropEvent, DesignerRootEvents.DragOverEvent,
            GotFocusEvent, KeyDownEvent, KeyPressEvent, KeyUpEvent, LostFocusEvent, MouseDownEvent, MouseMoveEvent, MouseUpEvent,
            DesignerRootEvents.OLECompleteDragEvent, DesignerRootEvents.OLEDragDropEvent, DesignerRootEvents.OLEDragOverEvent,
            DesignerRootEvents.OLEGiveFeedbackEvent, DesignerRootEvents.OLESetDataEvent, DesignerRootEvents.OLEStartDragEvent,
            ListBoxComponentClass.ScrollEvent, FileListBoxComponentClass.ValidateEvent])
    {
    }

    public override string Name => "Dir";
    public override string VBTypeName => "VB.DirListBox";
    public override (int Width, int Height) AddedSize => (1215, 315);
    public override string DesignerDoubleClickEvent => "Change";
    public override int? RunTimeIssue => 164;

    static DirListBoxComponentClass()
    {
        BackColorProperty.OverrideDefault<DirListBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Window));
        ForeColorProperty.OverrideDefault<DirListBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Windowtext));
    }

    public static DirListBoxComponentClass Instance { get; } = new();
}
