using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

internal sealed class FileListBoxComponentClass : ComponentBaseClass
{
    private static readonly EventClass PathChangeEvent = new("PathChange");
    private static readonly EventClass PatternChangeEvent = new("PatternChange");
    private static readonly EventClass ValidateEvent = new("Validate", new EventClassArgument("Cancel", "Boolean"));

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

    protected override Control InstantiateInternal(ComponentInstance instance) =>
        new EmptyFileListBox(instance.GetPropertyOrDefault(AppearanceProperty))
        {
            Template = null,
            [AttachedProperties.BackColorProperty] = instance.GetPropertyOrDefault(BackColorProperty),
            [AttachedProperties.ForeColorProperty] = instance.GetPropertyOrDefault(ForeColorProperty),
            [AttachedProperties.FontProperty] = instance.GetPropertyOrDefault(FontProperty),
            Cursor = instance.GetPropertyOrDefault(MousePointerProperty).ToCursor(),
        };

    public override Control InstantiateForDesigner(ComponentInstance instance)
    {
        var list = Instantiate(instance);
        // A disabled FileListBox still uses its ForeColor in the VB6 designer (#164).
        list.IsEnabled = true;
        return list;
    }

    // File enumeration belongs to a later slice of #164. Draw the empty list using the program's border colours.
    private sealed class EmptyFileListBox(VBAppearance appearance) : VBListBox
    {
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            context.DrawRectangle(Background, null, new Rect(Bounds.Size));
            VBClientEdge.Draw(context, Bounds.Size, sunken: appearance == VBAppearance._3D,
                singleBorder: appearance == VBAppearance.Flat);
        }
    }

    static FileListBoxComponentClass()
    {
        BackColorProperty.OverrideDefault<FileListBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Window));
        ForeColorProperty.OverrideDefault<FileListBoxComponentClass>(VBColor.FromSystemColor(VbSystemColor.Windowtext));
    }

    public static FileListBoxComponentClass Instance { get; } = new();
}
