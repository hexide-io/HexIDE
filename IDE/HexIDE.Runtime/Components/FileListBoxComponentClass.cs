using static HexIDE.Runtime.Components.FileListBoxProperties;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

internal sealed class FileListBoxComponentClass : FileSystemListBoxComponentClass
{
    private static readonly EventClass PathChangeEvent = new("PathChange");
    private static readonly EventClass PatternChangeEvent = new("PatternChange");
    internal static readonly EventClass ValidateEvent = new("Validate", new EventClassArgument("Cancel", "Boolean"));

    // Properties and size measured in VB6 SP6 (#164). The events' declarations and stubs are in the oracle's
    // "The VB library's FileListBox class" (the-object-browsers-library-list.md).
    public FileListBoxComponentClass() : base(
        [EnabledProperty, FontProperty, ForeColorProperty, BackColorProperty, MultiSelectProperty, DragIconProperty,
            MousePointerProperty, AppearanceProperty, TabStopProperty, TabIndexProperty, ToolTipTextProperty,
            ArchiveProperty, HiddenProperty, NormalProperty, PatternProperty, ReadOnlyProperty, SystemProperty],
        [ClickEvent, DblClickEvent, DesignerRootEvents.DragDropEvent, DesignerRootEvents.DragOverEvent,
            GotFocusEvent, KeyDownEvent, KeyPressEvent, KeyUpEvent, LostFocusEvent, MouseDownEvent, MouseMoveEvent, MouseUpEvent,
            DesignerRootEvents.OLECompleteDragEvent, DesignerRootEvents.OLEDragDropEvent, DesignerRootEvents.OLEDragOverEvent,
            DesignerRootEvents.OLEGiveFeedbackEvent, DesignerRootEvents.OLESetDataEvent, DesignerRootEvents.OLEStartDragEvent,
            PathChangeEvent, PatternChangeEvent, ListBoxComponentClass.ScrollEvent, ValidateEvent])
    {
    }

    public override string Name => "File";
    public override string VBTypeName => "VB.FileListBox";
    public override (int Width, int Height) AddedSize => (1215, 480);
    public override string DesignerDoubleClickEvent => "Click";
    public override int? RunTimeIssue => 164;

    static FileListBoxComponentClass()
    {
        BackColorProperty.OverrideDefault<FileListBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Window));
        ForeColorProperty.OverrideDefault<FileListBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Windowtext));
    }

    public static FileListBoxComponentClass Instance { get; } = new();
}
