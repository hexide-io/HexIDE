using System.Runtime.CompilerServices;
using Avalonia.Controls;
using HexIDE.Imaging;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

internal static class ControlDragIcon
{
    private sealed class State
    {
        internal bool Saved;
        internal PanelPicture? Picture;
    }

    private static readonly ConditionalWeakTable<Control, State> icons = new();
    private static readonly ConditionalWeakTable<Control, State> mouseIcons = new();

    internal static void MarkSaved(Control control) => icons.GetOrCreateValue(control).Saved = true;

    internal static PanelPicture Read(Control control)
    {
        var state = icons.GetOrCreateValue(control);
        if (state.Picture is { } picture)
            return picture;
        if (state.Saved)
            throw new NotImplementedException("Reading a saved DragIcon before Set is not implemented (#6531)");
        // An untouched PictureBox or Image returns one empty picture, including Handle zero (oracle PR #6578).
        return state.Picture = new PanelPicture([]) { EmptyHandleMeasured = true };
    }

    internal static bool TrySet(Control control, Vb6Value value)
    {
        VBProps.RefuseIfRemoved(control);
        if (value.HeldAsVariant || value.Value is not PanelPicture picture)
            throw new NotImplementedException("This DragIcon assignment is not implemented (#6531)");
        return TrySetPicture(control, icons, picture, emptyHandleMeasured: true);
    }

    internal static PanelPicture? Assigned(Control control, bool mouse) =>
        (mouse ? mouseIcons : icons).TryGetValue(control, out var state) ? state.Picture : null;

    internal static bool SetFromCallByName(Control control, bool mouse, Vb6Value value)
    {
        var picture = value == Vb6Value.Nothing ? new PanelPicture([]) : value.Value as PanelPicture;
        if (picture is null || !TrySetPicture(control, mouse ? mouseIcons : icons, picture,
                emptyHandleMeasured: control is VBPictureBox or VBImage))
            throw new NotImplementedException("This CallByName icon assignment is not implemented (#7723)");
        return true;
    }

    private static bool TrySetPicture(Control control, ConditionalWeakTable<Control, State> state, PanelPicture picture,
        bool emptyHandleMeasured)
    {
        // LoadPicture normalises a supported cursor to icon bytes. A bitmap or JPEG raises 380 before replacing
        // the old object (oracle PR #6578).
        if (picture.FileBytes.Length != 0)
        {
            var kind = FrxImageHelper.DetectKind(picture.FileBytes);
            // Oracle PR #7009 measured the same refusal for a single-frame GIF without transparent pixels.
            if (picture.IsMetafile || kind is FrxImageHelper.FrxBlobKind.Bitmap or FrxImageHelper.FrxBlobKind.Jpeg
                || kind == FrxImageHelper.FrxBlobKind.Gif && picture.ControlPictureIdentityMeasured)
                throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
            if (kind != FrxImageHelper.FrxBlobKind.Icon)
                return false;
        }
        else if (emptyHandleMeasured)
            picture.EmptyHandleMeasured = true;

        picture.RequireDrawable();
        state.GetOrCreateValue(control).Picture = picture;
        return true;
    }
}
