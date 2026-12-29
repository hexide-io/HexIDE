using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

internal abstract class FileSystemListBoxComponentClass(
    IReadOnlyList<PropertyClass> properties, IReadOnlyList<EventClass> events) : ComponentBaseClass(properties, events)
{
    // The designer shows each empty: reading the disk belongs to the running program (#164).
    protected override Control InstantiateInternal(ComponentInstance instance)
    {
        TemplatedControl list = this is DriveListBoxComponentClass ? new VBComboBox(VBComboStyle.DropdownList)
            : new EmptyList(this is FileListBoxComponentClass) { LoadedAppearance = instance.GetPropertyOrDefault(AppearanceProperty) };
        AttachedProperties.SetBackColor(list, instance.GetPropertyOrDefault(BackColorProperty));
        AttachedProperties.SetForeColor(list, instance.GetPropertyOrDefault(ForeColorProperty));
        AttachedProperties.SetFont(list, instance.GetPropertyOrDefault(FontProperty));
        list.Cursor = instance.GetPropertyOrDefault(MousePointerProperty).ToCursor();
        return list;
    }

    public override Control InstantiateForDesigner(ComponentInstance instance)
    {
        var list = Instantiate(instance);
        // A disabled FileListBox still uses its ForeColor in the VB6 designer (#164).
        list.IsEnabled = true;
        return list;
    }

    internal Control InstantiateForRuntime(ComponentInstance instance, VbFiles files)
    {
        TemplatedControl list = this switch
        {
            DriveListBoxComponentClass => new VBDriveListBox(files),
            DirListBoxComponentClass => new VBDirListBox(files),
            _ => new VBFileListBox(files, instance),
        };
        if (list is VBListBox rows)
            rows.LoadedAppearance = instance.GetPropertyOrDefault(AppearanceProperty);
        AttachedProperties.SetBackColor(list, instance.GetPropertyOrDefault(BackColorProperty));
        AttachedProperties.SetForeColor(list, instance.GetPropertyOrDefault(ForeColorProperty));
        AttachedProperties.SetFont(list, instance.GetPropertyOrDefault(FontProperty));
        return ApplyInstanceProperties(instance, list, forRun: true);
    }

    private sealed class EmptyList(bool hasOuterLine) : VBListBox
    {
        private protected override bool HasOuterLine => hasOuterLine;
    }
}
