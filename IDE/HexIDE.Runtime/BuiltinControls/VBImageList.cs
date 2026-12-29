using Avalonia.Controls;
using HexIDE.Imaging;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;
using static HexIDE.Runtime.Components.InBox.ImageListComponentClass;

namespace HexIDE.Runtime.BuiltinControls;

// Measured: #1083 issuecomment-6427015606 and #4849 (Draw into per-run managed surfaces).
public sealed class VBImageList : Control, ICSharpAsyncProxy, ICSharpPropertyBag, IHoldsTags
{
    internal ImageListImages Images { get; }
    IEnumerable<InBoxTag> IHoldsTags.Tags => Images.Tags;
    internal DrawingHandles DrawingHandles { get; set; } = new();
    internal readonly List<WeakReference<VBToolbar>> BoundToolbars = [];
    internal readonly List<WeakReference<VBListView>> BoundListViews = [];
    internal void RefuseBoundShrink()
    {
        BoundListViews.RemoveAll(reference => !reference.TryGetTarget(out _));
        if (BoundListViews.Any(reference => reference.TryGetTarget(out var list) && list.UsesImages(this))) throw Error(35617);
        BoundToolbars.RemoveAll(reference => !reference.TryGetTarget(out _));
        if (BoundToolbars.Any(reference => reference.TryGetTarget(out var bar) && bar.ImageList == this)) throw Error(35617);
    }
    internal int ImageWidth;
    internal int ImageHeight;
    internal int maskColor;
    internal int backColor;
    internal bool useMaskColor;

    public VBImageList(ComponentInstance instance)
    {
        ImageWidth = instance.GetPropertyOrDefault(ImageWidthProperty);
        ImageHeight = instance.GetPropertyOrDefault(ImageHeightProperty);
        maskColor = instance.GetPropertyOrDefault(MaskColorProperty);
        backColor = instance.GetPropertyOrDefault(ImageBackColorProperty);
        useMaskColor = instance.GetPropertyOrDefault(UseMaskColorProperty);
        Images = new ImageListImages(this);
        if (instance.GetPropertyOrDefault(PicturesProperty) is null && instance.UnknownRawProperties.Any(p => p.Name == "Images"))
            throw new NotImplementedException("This ImageList Images group is unmeasured and not implemented (#7700)");
        foreach (var picture in instance.GetPropertyOrDefault(PicturesProperty) ?? [])
            Images.Load(picture);
        IsVisible = false;
    }

    internal static VBRunTimeException Error(int number) => new(new VBStandardError(number, number switch
    {
        35600 => "Index out of bounds", 35601 => "Element not found", 35602 => "Key is not unique in collection",
        35603 => "Invalid key", 35607 => "Required argument is missing",
        35617 => "ImageList cannot be modified while another control is bound to it",
        35611 => "Property is read-only if image list contains images", 35700 => "Circular object referencing is not allowed",
        383 => "Property is read-only", _ => throw new ArgumentOutOfRangeException(nameof(number)),
    }));

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        // #7309 includes the non-drawing ImageList in the Toolbar's containment rule.
        if (name.Equals("Container", StringComparison.OrdinalIgnoreCase)
            && Parent is Canvas host && VBEnabled.ContainerOrParent(host) is VBToolbar)
            return ContainerMembers.TryGet(this, name, out value);

        value = name.ToLowerInvariant() switch
        {
            "imagewidth" => new Vb6Value(ImageWidth), "imageheight" => new Vb6Value(ImageHeight),
            "maskcolor" => new Vb6Value((long)maskColor), "backcolor" => new Vb6Value((long)backColor),
            "usemaskcolor" => new Vb6Value(useMaskColor), "listimages" => new Vb6Value(Images),
            "left" or "top" => throw new VBRunTimeException(VBStandardError.PropertyGetCantBeExecutedAtRunTime),
            "index" => VBProps.GetIndex(this) is { } index ? new Vb6Value(index) : throw new VBRunTimeException(VBStandardError.ObjectNotAnArray),
            "himagelist" or "overlay" => throw new NotImplementedException("ImageList native handles and drawing are not implemented (#1081)"),
            "aboutbox" => throw InBoxComponentClass.AboutBoxRefusal("ImageList"),
            _ => default,
        };
        return name.ToLowerInvariant() is "imagewidth" or "imageheight" or "maskcolor" or "backcolor" or "usemaskcolor" or "listimages" or "index";
    }

    public bool TrySetProperty(string name, Vb6Value value)
    {
        switch (name.ToLowerInvariant())
        {
            case "imagewidth": ImageWidth = Dimension(value, ImageWidth); return true;
            case "imageheight": ImageHeight = Dimension(value, ImageHeight); return true;
            case "listimages": throw Error(383);
            case "himagelist": throw new NotImplementedException("ImageList.hImageList is not implemented (#1081)");
            case "left" or "top" or "index":
                throw new NotImplementedException("Setting this ImageList extender member is unmeasured (#7700)");
            case "maskcolor":
                maskColor = Long(value); InvalidateImages(); return true;
            case "backcolor":
                if (value.Type == Vb6Value.ValueType.String && value.Value is "&HFF&")
                    throw new VBRunTimeException(VBStandardError.TypeMismatch);
                backColor = (int)AvaloniaInteroperability.OleColor(value); return true;
            case "usemaskcolor":
                useMaskColor = InBoxValues.Boolean(value);
                InvalidateImages(); return true;
            case "name" or "tag" or "parent" or "object": return false;
            default: throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
    }

    private void InvalidateImages()
    {
        foreach (var reference in BoundListViews)
            if (reference.TryGetTarget(out var list)) list.InvalidateVisual();
        foreach (var reference in BoundToolbars)
            if (reference.TryGetTarget(out var bar)) bar.InvalidateImages();
    }

    private int Dimension(Vb6Value value, int current)
    {
        var size = (int)InBoxValues.Integer(value);
        if (size < 0) throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        if (Images.Count > 0 && size != current) throw Error(35611);
        return size;
    }

    private static int Long(Vb6Value value) =>
        Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Long, null).Value);

    public void Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("ImageList calls must be awaited");
    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        if (TryGetProperty(method, out var value))
            return Task.FromResult<Vb6Value?>(args.Count == 0 ? value : method.Equals("ListImages", StringComparison.OrdinalIgnoreCase)
                ? Images.Item(args[0]) : throw new NotImplementedException("Indexed ImageList property is not implemented"));
        throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }
}

internal sealed class ImageListImages(VBImageList owner) : ICSharpAsyncProxy, ICSharpPropertyBag, INamedParameterSource
{
    private readonly List<ImageListImage> items = [];
    internal VBImageList Owner => owner;
    internal IEnumerable<InBoxTag> Tags => items.Select(i => i.OwnTag);
    internal int Count => items.Count;
    internal IEnumerable<Vb6Value> Values => items.Select(i => new Vb6Value(i));
    internal void Load(ImageListPicture picture) => items.Add(new ImageListImage(this, owner, new ImageListPictureObject(picture.Record), picture.Key, InBoxTag.Loaded(picture.Tag)));
    /// <summary>For a control array's new element (measured).</summary>
    internal void CopyTo(ImageListImages copy)
    {
        copy.items.Clear();
        foreach (var image in items)
            copy.items.Add(new ImageListImage(copy, copy.Owner, image.Image, image.Key, InBoxTag.Loaded(ArrayElementState.SavedTag(image.OwnTag.Value))));
    }
    internal int Index(ImageListImage image) => items.IndexOf(image) + 1;
    internal Vb6Value Item(Vb6Value index) => new(items[Position(index)]);

    private int Position(Vb6Value index) =>
        InBoxValues.Position(index, items.Count, key => items.FindIndex(i => i.Key.Equals(key, StringComparison.Ordinal)));

    internal void SetKey(ImageListImage image, Vb6Value value)
    {
        var key = InBoxValues.Text(value);
        CheckKey(key, image);
        image.Key = key;
    }

    private void CheckKey(string key, ImageListImage? except = null) =>
        InBoxValues.CheckKey(key, items.Where(i => i != except).Select(i => i.Key));

    public void Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("ListImages calls must be awaited");
    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        Vb6Value Arg(int i) => i < args.Count ? args[i] : Vb6Value.Missing;
        Vb6Value? result = null;
        switch (method.ToLowerInvariant())
        {
            case "count": result = new Vb6Value(items.Count); break;
            case "item": result = Item(Arg(0)); break;
            case "clear":
                owner.RefuseBoundShrink();
                foreach (var held in Tags) held.Leave();
                items.Clear(); owner.ImageWidth = owner.ImageHeight = 0; break;
            case "remove":
                var position = Position(Arg(0));
                owner.RefuseBoundShrink();
                items[position].OwnTag.Leave();
                items.RemoveAt(position);
                break;
            case "add":
            {
                var key = InBoxValues.ArgumentKey(Arg(1));
                CheckKey(key);
                var at = InBoxValues.NewPosition(Arg(0), items.Count);
                var picture = Arg(2);
                if (picture.IsMissing) throw VBImageList.Error(35607);
                var image = ImageListPictureObject.From(picture);
                // The first picture gives the list its width and its height, each unless the program has set it (measured, #8962).
                if (items.Count == 0 && owner.ImageWidth == 0) owner.ImageWidth = image.PixelWidth;
                if (items.Count == 0 && owner.ImageHeight == 0) owner.ImageHeight = image.PixelHeight;
                var added = new ImageListImage(this, owner, image, key, new InBoxTag());
                items.Insert(at, added);
                result = new Vb6Value(added);
                break;
            }
            default: throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        return Task.FromResult(result);
    }

    public bool TryGetProperty(string name, out Vb6Value value) { value = new Vb6Value(items.Count); return name.Equals("Count", StringComparison.OrdinalIgnoreCase); }
    public bool TrySetProperty(string name, Vb6Value value) => name.Equals("Count", StringComparison.OrdinalIgnoreCase) ? throw VBImageList.Error(383) : false;
    public bool TryGetParameters(string member, out IReadOnlyList<string> names, out int required)
    {
        names = member.ToLowerInvariant() switch { "add" => ["Index", "Key", "Picture"], "item" or "remove" => ["Index"], _ => [] };
        required = member.Equals("add", StringComparison.OrdinalIgnoreCase) ? 0 : names.Count;
        return true;
    }
}

internal sealed class ImageListImage(ImageListImages images, VBImageList owner, ImageListPictureObject picture, string key, InBoxTag tag)
    : ICSharpAsyncProxy, ICSharpPropertyBag, INamedParameterSource, ITagged
{
    internal string Key = key;
    internal InBoxTag OwnTag { get; } = tag;
    /// <summary>The picture as the controls draw it. A program reads <see cref="ImageListPictureObject.Picture"/>.</summary>
    internal ImageListPictureObject Image => picture;
    InBoxTag ITagged.Tag => OwnTag;
    object? ITagged.TagOwner => owner;
    public bool TryGetProperty(string name, out Vb6Value value)
    {
        value = name.ToLowerInvariant() switch
        {
            "index" => new Vb6Value(images.Index(this)), "key" => new Vb6Value(Key), "tag" => OwnTag.Value, "picture" => new Vb6Value(picture.Picture),
            "extracticon" => throw new NotImplementedException("ListImage.ExtractIcon is not implemented (#1081)"),
            _ => throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod),
        };
        return true;
    }
    public bool TrySetProperty(string name, Vb6Value value)
    {
        switch (name.ToLowerInvariant())
        {
            case "index" or "picture": throw VBImageList.Error(383);
            case "key": images.SetKey(this, value); return true;
            default: return false;
        }
    }

    public void Call(string method, List<Vb6Value> args) => throw new InvalidOperationException("ListImage calls must be awaited");
    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args)
    {
        if (!method.Equals("Draw", StringComparison.OrdinalIgnoreCase))
        {
            TryGetProperty(method, out var value);
            return Task.FromResult<Vb6Value?>(value);
        }
        if (args.Count is < 1 or > 4 || args[0].IsMissing)
            throw new NotImplementedException("ListImage.Draw with this argument count is not implemented (#4915)");
        int Number(int index)
        {
            if (index >= args.Count || args[index].IsMissing) return 0;
            if (args[index].Type != Vb6Value.ValueType.Integer && args[index].Type != Vb6Value.ValueType.Long)
                throw new NotImplementedException("This ListImage.Draw argument conversion is unmeasured and not implemented (#4915)");
            return Convert.ToInt32(args[index].Value);
        }
        var handle = Number(0);
        var x = Number(1);
        var y = Number(2);
        var style = Number(3);
        if (style is < 0 or > 3)
            throw new NotImplementedException("ListImage.Draw with this Style is unmeasured and not implemented (#4915)");
        owner.DrawingHandles.Find(handle)?.DrawImage(picture, owner, x, y, style, owner.backColor);
        return Task.FromResult<Vb6Value?>(null);
    }

    public bool TryGetParameters(string member, out IReadOnlyList<string> names, out int required)
    {
        names = member.Equals("Draw", StringComparison.OrdinalIgnoreCase) ? ["hDC", "x", "y", "Style"] : [];
        required = names.Count == 0 ? 0 : 1;
        return true;
    }
}

/// <summary>A picture in an ImageList: its file, and the size it gives the list.</summary>
internal sealed class ImageListPictureObject
{
    internal int PixelWidth { get; }
    internal int PixelHeight { get; }
    internal readonly byte[] Payload;
    private PanelPicture? shown;

    /// <summary>What an entry's Picture gives a program: a picture like any other, and the same one each time (measured, #8962).</summary>
    internal PanelPicture Picture => shown ??= PanelPicture.OfSize(Payload, PixelWidth, PixelHeight);

    internal ImageListPictureObject(byte[] record) : this(ReadRecord(record)) { }

    /// <summary>The picture ListImages.Add is given, or VB6's error for what is none (measured, #8962 and #7700).</summary>
    internal static ImageListPictureObject From(Vb6Value value)
    {
        if (value.Value is PanelPicture picture)
        {
            if (picture.FileBytes.Length == 0 || picture.IsMetafile) throw new VBRunTimeException(VBStandardError.InvalidPicture);
            picture.RequireDrawable();
            return FromIcon(picture) ?? FromBitmap(picture)
                ?? throw new NotImplementedException("This kind of picture in an ImageList is unmeasured (#7700)");
        }
        // A form, a list and one of its entries are objects, but no picture. A number or a text is of the wrong type.
        throw new VBRunTimeException(InBoxValues.IsObject(value) ? VBStandardError.InvalidPicture : VBStandardError.TypeMismatch);
    }

    // The entry has a picture of its own. A PictureBox's Image goes on changing after this, and the entry doesn't (measured, #8962).
    private static ImageListPictureObject? FromBitmap(PanelPicture picture) =>
        FrxImageHelper.DetectKind(picture.FileBytes) is FrxImageHelper.FrxBlobKind.Bitmap or FrxImageHelper.FrxBlobKind.Gif or FrxImageHelper.FrxBlobKind.Jpeg
            ? new ImageListPictureObject(picture.FileBytes.AsSpan()) : null;

    // #7588, oracle PR #7682: ListImages.Add accepts a form's Icon. Of several images it takes the first 32 by 32, or the
    // first when there's none (measured 2026-12-22, a-forms-window-icon-no-icon-line.md). A resource's icon is unmeasured.
    internal static ImageListPictureObject? FromIcon(PanelPicture picture)
    {
        var file = picture.FileBytes;
        return !picture.FromResource && file.Length >= 8 && FrxImageHelper.DetectKind(file) == FrxImageHelper.FrxBlobKind.Icon
            && PanelPicture.SelectedIcon(file) is { } icon
            ? new ImageListPictureObject(icon.AsSpan()) : null;
    }

    private static ReadOnlySpan<byte> ReadRecord(byte[] record)
    {
        if (record.Length < 28 || BitConverter.ToInt32(record, 0) != record.Length - 4
            || new Guid(record.AsSpan(4, 16)) != new Guid("0BE35204-8F91-11CE-9DE3-00AA004BB851")
            || BitConverter.ToInt32(record, 20) != 0x746c || BitConverter.ToInt32(record, 24) != record.Length - 28)
            throw new NotImplementedException("Unmeasured ImageList picture record (#7700)");
        return record.AsSpan(28);
    }

    private ImageListPictureObject(ReadOnlySpan<byte> file)
    {
        Payload = file.ToArray();
        if (file.Length >= 26 && file[0] == 'B' && file[1] == 'M')
        {
            PixelWidth = BitConverter.ToInt32(file[18..]); PixelHeight = Math.Abs(BitConverter.ToInt32(file[22..]));
        }
        else if (file.Length >= 8 && BitConverter.ToInt32(file) == 0x10000)
        {
            PixelWidth = file[6] == 0 ? 256 : file[6]; PixelHeight = file[7] == 0 ? 256 : file[7];
        }
        else if (FrxImageHelper.DetectKind(Payload) is FrxImageHelper.FrxBlobKind.Gif or FrxImageHelper.FrxBlobKind.Jpeg
                 && FrxImageHelper.DecodedSize(Payload) is { } size)
        {
            PixelWidth = size.Width; PixelHeight = size.Height;
        }
        else throw new NotImplementedException("Only BMP, GIF, JPEG and ICO pictures in an ImageList are implemented (#7700)");
    }
}
