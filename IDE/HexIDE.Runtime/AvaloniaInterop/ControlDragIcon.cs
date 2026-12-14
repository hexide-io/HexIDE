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

        // LoadPicture normalises a supported cursor to icon bytes. A bitmap or JPEG raises 380 before replacing
        // the old object (oracle PR #6578).
        if (picture.FileBytes.Length == 0)
            picture.EmptyHandleMeasured = true;
        else
        {
            var kind = FrxImageHelper.DetectKind(picture.FileBytes);
            // Oracle PR #7009 measured the same refusal for a single-frame GIF without transparent pixels.
            if (picture.IsMetafile || kind is FrxImageHelper.FrxBlobKind.Bitmap or FrxImageHelper.FrxBlobKind.Jpeg
                || kind == FrxImageHelper.FrxBlobKind.Gif && picture.ControlPictureIdentityMeasured)
                throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
            if (kind != FrxImageHelper.FrxBlobKind.Icon)
                return false;
        }

        picture.RequireDrawable();
        icons.GetOrCreateValue(control).Picture = picture;
        return true;
    }
}
