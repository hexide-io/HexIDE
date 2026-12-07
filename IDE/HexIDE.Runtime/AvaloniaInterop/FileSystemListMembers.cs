using Avalonia.Controls;

namespace HexIDE.Runtime.AvaloniaInterop;

// Filesystem lists share the list index conversion, but their items come only from the filesystem (#164).
internal static class FileSystemListMembers
{
    internal static bool IsFileSystemList(Control control) => control is VBDriveListBox or VBFileSystemListBox;

    internal static Vb6Value ReadItem(Control control, IReadOnlyList<Vb6Value> indexes)
    {
        var index = ListMembers.Index(indexes, "List");
        if (control is VBFileSystemListBox list)
        {
            _ = list.DirectoryPath;
            return new Vb6Value(list.ReadListItem(index));
        }
        return new Vb6Value(ListMembers.ItemText((VBDriveListBox)control, index));
    }

    internal static bool TryGet(Control control, string member, out Vb6Value value)
    {
        var name = member.ToUpperInvariant();
        value = default;
        if (control is VBDriveListBox drive)
        {
            switch (name)
            {
                case "DRIVE": value = new Vb6Value(drive.Drive); return true;
                case "LISTINDEX": value = new Vb6Value(drive.SelectedIndex); return true;
                case "LISTCOUNT": value = new Vb6Value(drive.ItemCount); return true;
                default: return false;
            }
        }

        var list = (VBFileSystemListBox)control;
        switch (name)
        {
            case "PATH": value = new Vb6Value(list.DirectoryPath); return true;
            case "LISTINDEX":
                _ = list.DirectoryPath;
                value = new Vb6Value(list.FileSystemListIndex);
                return true;
            case "LISTCOUNT":
                _ = list.DirectoryPath;
                value = new Vb6Value(list.FileSystemListCount);
                return true;
        }
        if (list is not VBFileListBox file)
            return false;
        switch (name)
        {
            case "FILENAME":
                _ = list.DirectoryPath;
                value = new Vb6Value(file.FileName);
                return true;
            case "PATTERN": value = new Vb6Value(file.Pattern); return true;
            case "HIDDEN": value = new Vb6Value(file.Hidden); return true;
            case "SYSTEM": value = new Vb6Value(file.SystemFiles); return true;
            case "READONLY": value = new Vb6Value(file.ReadOnlyFiles); return true;
            case "ARCHIVE" or "NORMAL": value = new Vb6Value(true); return true;
            case "SELECTED": throw VBFileListBox.Unimplemented("Selected");
            default: return false;
        }
    }

    internal static bool TrySet(Control control, string member, Vb6Value value)
    {
        var name = member.ToUpperInvariant();
        if (name == "LIST")
            throw new NotImplementedException("Writing a filesystem list's List property is not implemented (#164).");
        if (control is VBDriveListBox drive)
        {
            switch (name)
            {
                case "DRIVE": drive.Drive = ListMembers.Text(value); return true;
                case "LISTINDEX":
                    var index = ListMembers.Integer(value);
                    if (index < -1 || index >= drive.ItemCount)
                        throw new VBRunTimeException(VBStandardError.InvalidPropertyArrayIndex);
                    drive.SelectedIndex = index;
                    return true;
                default: return false;
            }
        }

        var list = (VBFileSystemListBox)control;
        switch (name)
        {
            case "PATH": list.SetDirectory(ListMembers.Text(value)); return true;
            case "LISTINDEX": list.SelectIndex(ListMembers.Integer(value)); return true;
        }
        if (list is not VBFileListBox file)
            return false;
        switch (name)
        {
            case "FILENAME": file.SetFileName(ListMembers.Text(value)); return true;
            case "PATTERN": file.SetPattern(ListMembers.Text(value)); return true;
            case "HIDDEN": file.SetAttributes(Boolean(value), file.SystemFiles); return true;
            case "SYSTEM": file.SetAttributes(file.Hidden, Boolean(value)); return true;
            case "READONLY": file.ReadOnlyFiles = Boolean(value); return true;
            case "ARCHIVE" or "NORMAL":
                if (!Boolean(value))
                    throw VBFileListBox.Unimplemented(member + " = False");
                return true;
            case "SELECTED": throw VBFileListBox.Unimplemented("Selected");
            default: return false;
        }
    }

    private static bool Boolean(Vb6Value value) =>
        (bool)VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Boolean, null).Value!;
}
