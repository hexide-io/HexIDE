using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

internal abstract class FileSystemListBoxComponentClass(
    IReadOnlyList<PropertyClass> properties, IReadOnlyList<EventClass> events) : ComponentBaseClass(properties, events)
{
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
}
