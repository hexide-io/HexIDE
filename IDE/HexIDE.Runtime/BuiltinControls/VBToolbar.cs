using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;
using VTP = HexIDE.Runtime.Interpreter.Vb6Value.ValueTypePrimitive;

namespace HexIDE.Runtime.BuiltinControls;

// Measured in #1088 and #2373; captions use the host font and visuals use the host theme.
public sealed class VBToolbar : UserControl, ICSharpPropertyBag, IVBContainerControl, IHoldsTags
{
    IEnumerable<InBoxTag> IHoldsTags.Tags => Buttons.Tags;

    protected override Type StyleKeyOverride => typeof(UserControl);

    // The buttons sit along the bar's top. A bar at Align 3 or 4 is taller than its row (#7378), and a stretched strip of
    // fixed height would be centred in it; at Align 1 and 2 the bar is the row's height, so this changes nothing there.
    private readonly Canvas strip = new() { VerticalAlignment = VerticalAlignment.Top };
    internal Canvas? ChildHost { get; private set; }
    Canvas? IVBContainerControl.ChildHost => ChildHost;

    internal void HostControls(Canvas host)
    {
        ChildHost = host;
        VBEnabled.SetOwner(host, this);
        Content = null;
        Content = new Grid { Children = { strip, host } };
    }

    private Control? focusBeforeHide;

    // th1 (#7309): the hidden bar relinquishes focus, and showing it again lets the held control regain it.
    // th1 had no control outside the bar. Where the focus goes when one can take it isn't measured: here it goes to the
    // first tab stop, inferred from the control a shown form focuses (the-control-a-shown-form-focuses.md).
    internal void SetVisible(bool visible)
    {
        if (IsVisible == visible)
            return;
        var form = ChildHost is null ? null : RuntimePaint.Form(this) as VBFormRuntime;
        var program = form?.Context.Program;
        if (!visible)
            focusBeforeHide = form is { IsShown: true } && program?.ActiveControl is { } active
                && this.IsLogicalAncestorOf(active) ? active : null;
        IsVisible = visible;
        if (form is null || focusBeforeHide is not { } previous)
            return;
        if (!visible)
            form.MoveFocusFromHiddenToolbar(previous);
        else
        {
            focusBeforeHide = null;
            if (program is { ActiveControl: null } && ReferenceEquals(program.ActiveForm, form.Context.FormInstance))
                previous.Focus();
        }
    }

    public VBToolbar()
    {
        Content = strip;
        Background = VBColor.FromSystemColor(VbSystemColor.Btnface).ToBrush();
        AddHandler(PointerPressedEvent, Press, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, Release, RoutingStrategies.Tunnel);
        Styles.Add(new Style(x => x.Is<Button>().Class("flat").Not(y => y.Class(":pointerover")).Not(y => y.Class(":checked")).Not(y => y.Class(":pressed")))
        {
            Setters = { new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent) }
        });
        Styles.Add(new Style(x => x.Is<Button>().Class("flat").Class("normalImages").Class(":pointerover")
            .Not(y => y.Class(":checked")).Not(y => y.Class(":pressed")))
        {
            Setters = { new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(0)),
                new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent) }
        });
    }

    private readonly Dictionary<Control, ToolbarItem> targets = [];
    private bool suppressRelease;

    private (ToolbarItem? Item, bool Arrow) Target(PointerEventArgs e)
    {
        for (var visual = e.Source as Visual; visual is not null && visual != this; visual = visual.GetVisualParent())
            if (visual is Control control && targets.TryGetValue(control, out var target))
            {
                target.TryGetProperty("Style", out var kind);
                // VB6's dropdown arrow strip is 13 px wide and spans the button's height (#2328).
                var arrow = Convert.ToInt64(kind.Value) == 5 &&
                    e.GetPosition(control).X >= control.Bounds.Width - 13;
                return (target, arrow);
            }
        return (null, false);
    }

    private void ItemEvent(EventClass kind, ToolbarItem item, Func<bool>? when = null)
    {
        var handlers = ControlEvents.Handlers(this, this.FindLogicalAncestorOfType<IModuleExecutionRoot>(), kind.Name)
            .Where(h => h.Root.Handles(h.Name)).ToList();
        bool? ready = null;
        bool Once() => ready ??= when?.Invoke() ?? true;
        if (handlers.Count == 0) { Once(); return; }
        foreach (var handler in handlers)
            handler.Root.ExecuteSubIf(handler.Name, handler.Own && VBProps.GetIndex(this) is { } index
                ? [new Vb6Value(index), new Vb6Value(item)] : [new Vb6Value(item)], Once);
    }

    private void Activate(ToolbarItem? item)
    {
        if (item is null) return;
        // Apply the value at the event's turn, after the preceding Click handler.
        ItemEvent(ToolbarComponentClass.ButtonClickEvent, item, () =>
        {
            item.TryGetProperty("Enabled", out var enabled);
            item.TryGetProperty("Style", out var kind);
            item.TryGetProperty("Value", out var value);
            var style = Convert.ToInt64(kind.Value);
            if (!(bool)enabled.Value! || style is 3 or 4 || style == 2 && Convert.ToInt64(value.Value) == 1) return false;
            if (style is 1 or 2) item.TrySetProperty("Value", new Vb6Value(style == 2 || Convert.ToInt64(value.Value) == 0 ? 1L : 0L));
            return true;
        });
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        if (ChildHost is not null && !AttachedEvents.OwnsThePointerEvent(this, e.Source)) return;
        var (item, arrow) = Target(e);
        var left = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed;
        suppressRelease = left && (arrow || e.ClickCount % 2 == 0);
        e.Handled = suppressRelease;
        if (left && e.ClickCount % 2 == 0) { Activate(item); return; }
        AttachedEvents.RaiseMouse(this, e, ComponentBaseClass.MouseDownEvent);
        if (!left || !arrow || item is null) return;
        ItemEvent(ToolbarComponentClass.ButtonDropDownEvent, item);
        item.TryGetProperty("ButtonMenus", out var menus);
        var flyout = new MenuFlyout();
        foreach (var menu in ((ToolbarItems)menus.Value!).Items)
        {
            if (!menu.IsVisible) continue;
            menu.TryGetProperty("Text", out var text);
            menu.TryGetProperty("Enabled", out var enabled);
            var entry = new MenuItem { Header = text.Value, IsEnabled = (bool)enabled.Value! };
            entry.Click += (_, _) => ItemEvent(ToolbarComponentClass.ButtonMenuClickEvent, menu);
            flyout.Items.Add(entry);
        }
        var anchor = targets.First(t => t.Value == item).Key;
        FlyoutBase.SetAttachedFlyout(anchor, flyout);
        flyout.ShowAt(anchor);
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (ChildHost is not null && !AttachedEvents.OwnsThePointerEvent(this, e.Source)) return;
        e.Handled = suppressRelease;
        if (suppressRelease) { suppressRelease = false; return; }
        AttachedEvents.RaiseMouse(this, e, ComponentBaseClass.MouseUpEvent);
        this.ExecuteSub(ComponentBaseClass.ClickEvent);
        if (e.InitialPressMouseButton == MouseButton.Left) Activate(Target(e).Item);
        RefreshButtons();
    }

    internal void InvalidateImages()
    {
        foreach (var image in strip.GetVisualDescendants().OfType<ToolbarImage>()) image.InvalidateVisual();
    }

    internal void RefreshButtons()
    {
        UpdateButtonSize();
        WrapsButtons = Buttons.Items.Count != 0 && lastHeight > ButtonHeight + HeightPadding;
        strip.Children.Clear();
        targets.Clear();
        foreach (var item in Buttons.Items)
        {
            if (!item.IsVisible) continue;
            item.TryGetProperty("Style", out var kind);
            item.TryGetProperty("Caption", out var caption);
            item.TryGetProperty("Value", out var value);
            item.TryGetProperty("Enabled", out var enabled);
            item.TryGetProperty("ToolTipText", out var tip);
            var displayCaption = DisplayCaption((string)caption.WithoutOddBytes("VBToolbar text use").Value!);
            object captionContent = displayCaption.Contains('&')
                ? new AccessText { Text = displayCaption.Replace("_", "__").Replace("&", "_"), ShowAccessKey = true }
                : displayCaption;
            ToolbarImage? disabledImage = null;
            Control visual;
            switch (Convert.ToInt64(kind.Value))
            {
                case 3:
                    visual = new Border { Child = new Border { Width = 1, Background = Brushes.Gray, HorizontalAlignment = HorizontalAlignment.Center } };
                    break;
                case 4:
                    visual = new Border { Width = Math.Max(0, item.LayoutWidth / 15) };
                    break;
                case 1: case 2:
                    visual = new ToggleButton { Content = captionContent, IsChecked = Convert.ToInt64(value.Value) == 1 };
                    break;
                case 5:
                    var face = new StackPanel { Orientation = Orientation.Horizontal };
                    face.Children.Add(captionContent as Control ?? new TextBlock { Text = displayCaption });
                    var arrow = new TextBlock { Text = "▾" };
                    face.Children.Add(arrow);
                    visual = Convert.ToInt64(value.Value) == 1
                        ? new ToggleButton { Content = face, IsChecked = true }
                        : new Button { Content = face };
                    break;
                default:
                    visual = Convert.ToInt64(value.Value) == 1
                        ? new ToggleButton { Content = captionContent, IsChecked = true }
                        : new Button { Content = captionContent };
                    break;
            }
            if (ImageList is not null && visual is Button imageButton)
            {
                var captionVisual = imageButton.Content as Control ?? new TextBlock { Text = displayCaption };
                // Released before the face takes it: replacing the content afterwards would leave the caption in the
                // face with no logical parent, which Avalonia refuses once the bar is in a shown form.
                imageButton.Content = null;
                var face = new Canvas();
                face.SetValue(TextElement.FontFamilyProperty, FontFamily);
                face.SetValue(TextElement.FontSizeProperty, FontSize);
                if (Flat && HotImageList is null) imageButton.Classes.Add("normalImages");
                var image = new ToolbarImage(this, item, imageButton);
                face.Children.Add(image);
                face.Children.Add(captionVisual);
                image.Width = imageButton.Width = Math.Max(0, item.LayoutWidth / 15);
                image.Height = ButtonHeight / 15;
                face.Width = image.Width;
                face.Height = image.Height;
                captionVisual.Measure(Size.Infinity);
                Canvas.SetLeft(captionVisual, TextBelow ? (face.Width - captionVisual.DesiredSize.Width) / 2 : face.Width - captionVisual.DesiredSize.Width - 4);
                Canvas.SetTop(captionVisual, TextBelow ? ImageList.ImageHeight + 7 : (face.Height - captionVisual.DesiredSize.Height) / 2);
                if (!(bool)enabled.Value! && image.SelectedPicture() is not null)
                {
                    // Keep the caption under the disabled theme; its image must not inherit Button opacity.
                    face.Children.Remove(image);
                    image.IsHitTestVisible = false;
                    disabledImage = image;
                }
                imageButton.Content = face;
                imageButton.PointerEntered += (_, _) => image.InvalidateVisual();
                imageButton.PointerExited += (_, _) => image.InvalidateVisual();
                imageButton.PropertyChanged += (_, change) =>
                {
                    if (change.Property == Button.IsPressedProperty || change.Property == ToggleButton.IsCheckedProperty)
                        image.InvalidateVisual();
                };
            }
            visual.Width = Math.Max(0, item.LayoutWidth / 15);
            visual.Height = ButtonHeight / 15;
            Canvas.SetLeft(visual, Buttons.Left(item) / 15);
            Canvas.SetTop(visual, Buttons.Top(item) / 15);
            if (visual is Button button)
            {
                // A Toolbar never takes the focus, so ActiveControl in ButtonClick is still the control being worked in (measured).
                button.Focusable = false;
                button.Padding = new Thickness(0);
                button.MinWidth = 0;
                button.MinHeight = 0;
            }
            visual.IsEnabled = (bool)enabled.Value!;
            if (style == 1) visual.Classes.Add("flat");
            if (showTips && (string)tip.WithoutOddBytes("VBToolbar text use").Value! != "") ToolTip.SetTip(visual, tip.WithoutOddBytes("VBToolbar text use").Value);
            targets[visual] = item;
            strip.Children.Add(visual);
            if (disabledImage is not null)
            {
                Canvas.SetLeft(disabledImage, Buttons.Left(item) / 15);
                Canvas.SetTop(disabledImage, Buttons.Top(item) / 15);
                strip.Children.Add(disabledImage);
            }
        }
        if (HasHadButtons || emptyHeight.HasValue)
        {
            strip.Height = LayoutHeight / 15;
            if (!KeepsLoadedGeometry)
                Height = strip.Height;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WidthProperty || change.Property == FontFamilyProperty || change.Property == FontSizeProperty)
            RefreshButtons();
    }

    private long appearance = 1, borderStyle, style, textAlignment, mousePointer, oleDropMode;
    private bool allowCustomize = true, showTips = true, wrappable = true;
    private bool resizedAfterShow;
    private string helpFile = "";
    internal VBImageList? ImageList;
    internal VBImageList? HotImageList, DisabledImageList;
    internal string? SavedImageListName;
    internal bool UnresolvedSavedImageList;
    internal bool SavedAlternateImageList;
    private ToolbarItems? buttons;
    private ToolbarItem.SavedState[]? savedArrayButtons;
    private bool changedByProgram;

    internal void RememberArrayTemplate()
    {
        changedByProgram = false;
        savedArrayButtons = Buttons.SaveState().ToArray();
    }

    // #7400: only a bar as its .frm saved it, with no images and its buttons in one row, has a measured Load.
    internal bool CanCloneArrayTemplate => ChildHost is null && SavedImageListName is null && !SavedAlternateImageList
        && ImageList is null && HotImageList is null && DisabledImageList is null && !UnresolvedSavedImageList
        && !WrapsButtons && !changedByProgram && Math.Abs(Height * 15 - LayoutHeight) < 0.5
        && savedArrayButtons is not null && savedArrayButtons.All(item => item.Image == new Vb6Value(0))
        && savedArrayButtons.SequenceEqual(Buttons.SaveState());

    internal void DetachImageLists()
    {
        foreach (var list in new[] { ImageList, HotImageList, DisabledImageList })
            list?.BoundToolbars.RemoveAll(reference => !reference.TryGetTarget(out var bar) || ReferenceEquals(bar, this));
        ImageList = HotImageList = DisabledImageList = null;
    }

    internal Vb6Value ValidateImage(Vb6Value image)
    {
        // #4147: Strings are exact keys; numeric selectors use CInt rounding and storage.
        if (image.IsNull || image.WithoutOddBytes("VBToolbar text use").Type == Vb6Value.ValueType.String && ((string)image.Value!).Length == 0)
            throw ToolbarItems.Error(35603);
        if (image.Type == Vb6Value.ValueType.String)
        {
            if (ImageList is null) throw ToolbarItems.Error(35613);
            foreach (var entry in ImageList.Images.Values)
                if (((ImageListImage)entry.Value!).Key == (string)image.WithoutOddBytes("VBToolbar text use").Value!) return image;
            throw ToolbarItems.Error(35601);
        }
        if (image.Type != Vb6Value.ValueType.Integer && image.Type != Vb6Value.ValueType.Long &&
            image.Type != Vb6Value.ValueType.Byte && image.Type != Vb6Value.ValueType.Single &&
            image.Type != Vb6Value.ValueType.Double && image.Type != Vb6Value.ValueType.Currency &&
            image.Type != Vb6Value.ValueType.Decimal && image.Type != Vb6Value.ValueType.Date &&
            image.Type != Vb6Value.ValueType.Boolean &&
            image.Type != Vb6Value.ValueType.EmptyVariant)
            throw ToolbarItems.Unmeasured();
        var index = image.Type == Vb6Value.ValueType.Integer || image.Type == Vb6Value.ValueType.Long
            ? ToolbarItems.Number(image)
            : Convert.ToInt64(VbNumeric.CoerceOnStore(image, Vb6Value.ValueType.Integer, null).Value);
        if (index == 0) return new Vb6Value(0);
        if (index < 0) throw ToolbarItems.Error(35600);
        if (ImageList is null) throw ToolbarItems.Error(35613);
        if (index > ImageList.Images.Count) throw ToolbarItems.Error(35600);
        return new Vb6Value((int)index);
    }

    private static NotImplementedException UnmeasuredListBinding() =>
        new("Toolbar list binding value types or geometry are not implemented (#4407)");

    internal static bool IsImageListMember(string name) =>
        name.ToLowerInvariant() is "imagelist" or "hotimagelist" or "disabledimagelist";

    internal static void CheckListLet(Vb6Value receiver, string member, Vb6Value value)
    {
        // #4407, oracle PR #7065: a Variant holding a scalar takes the error for its receiver's binding.
        if (!value.HeldAsVariant || !IsImageListMember(member) || value.Type.IsArray || !value.Type.Type.Match(
                _ => false, type => type is VTP.Byte or VTP.Integer or VTP.Long or VTP.Single or VTP.Double
                    or VTP.Currency or VTP.Decimal or VTP.Boolean or VTP.EmptyVariant or VTP.Null or VTP.String))
            return;
        if (receiver is { HeldAsVariant: true, DeclaredAs: null } || string.Equals(receiver.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (receiver is { ReadFromControlSlot: true, DeclaredAs: null })
            throw new VBRunTimeException(VBStandardError.ObjectRequired);
    }

    private void BindImages(Vb6Value value)
    {
        if (value.Type == Vb6Value.ValueType.String) throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (value.Value is not null && value.Value is not VBImageList)
        {
            if (value.Type == Vb6Value.ValueType.Object || value.Type == Vb6Value.ValueType.Control ||
                value.Type == Vb6Value.ValueType.CSharpProxyObject) throw ToolbarItems.Error(35610);
            throw UnmeasuredListBinding();
        }
        if (value.Value is null && value.Type != Vb6Value.ValueType.Object) throw UnmeasuredListBinding();
        var images = value.Value as VBImageList;
        if (images is not null && images.Images.Count == 0) throw ToolbarItems.Error(35613);
        ValidateImageGeometry(images, TextBelow);
        var resetImages = ImageList is not null && !ReferenceEquals(ImageList, images) || images is null;
        ImageList = images;
        UnresolvedSavedImageList = false;
        if (resetImages)
            foreach (var item in Buttons.Items) item.Image = new Vb6Value(0);
        if (images is not null) images.BoundToolbars.Add(new WeakReference<VBToolbar>(this));
    }
    public ToolbarItems Buttons => buttons ??= new(this);
    internal bool HasHadButtons;
    internal int LoadedAlign = 1;
    internal bool KeepsLoadedGeometry;
    internal bool KeepsLoadedSideGeometry => KeepsLoadedGeometry && LoadedAlign is 3 or 4;
    private bool directlyOnOrdinaryForm;
    private bool measuredSidePlacement;
    private bool usesMeasuredSideLayout;
    private bool isPairedTopBar;
    internal bool CanHideLoadedBar => measuredSidePlacement && MatchesMeasuredSideLayout();
    internal int? SavedButtonHeight;

    internal bool Flat => style == 1;
    internal bool TextBelow => textAlignment == 0;
    private float buttonWidth = 345.2604f, buttonHeight = 569.7643f;
    internal float ButtonWidth => buttonWidth;
    internal float ButtonHeight => buttonHeight;
    internal bool Wrappable => wrappable;
    internal bool WrapsButtons { get; private set; }
    internal float DropdownWidth => 225;
    internal float ButtonTop => style == 1 ? 0 : 30;
    internal bool ReadsSpecialGeometry => !Flat && TextBelow && (KeepsLoadedGeometry ||
        LoadedAlign == 1 && ChildHost is null && RuntimePaint.Form(this) is VBFormRuntime { Context.IsMdiForm: false });
    internal bool ReadsWrappedRows => resizedAfterShow && Wrappable && ButtonHeight == 570 &&
        double.IsFinite(Width) && ReadsSpecialGeometry;
    internal float LayoutHeight => Buttons.Items.Count == 0 ? emptyHeight ?? lastHeight
        : Buttons.DrawingRowHeight + HeightPadding;
    private float HeightPadding => (style == 1 ? 0 : 60) + (LoadedAlign is 1 or 2 ? 30 : 0);
    private float lastHeight = 660;
    private float? emptyHeight;
    private float? loadedFlatEmptyButtonHeight;
    private bool unmeasuredEmptyHeight;

    internal void CheckLoadedGeometry(bool directlyOnOrdinaryForm, out bool realignOnResize)
    {
        this.directlyOnOrdinaryForm = directlyOnOrdinaryForm;
        var hasCaptions = Buttons.Items.Any(item => item.Caption.Length != 0);
        var fitsPreviousLayout = Buttons.Items.Count > 0
            && !(KeepsLoadedSideGeometry && (Flat || !Wrappable || hasCaptions))
            && Buttons.FitsOneRow()
            && !(LoadedAlign == 0 && Math.Round(Height * 15, 6) < LayoutHeight);
        if (!fitsPreviousLayout && (!IsVisible || !MatchesMeasuredSideLayout()))
            throw ToolbarItems.Unmeasured(7432);
        realignOnResize = !fitsPreviousLayout;
    }

    private bool MatchesMeasuredSideLayout(bool sharesTop = false)
    {
        var hasCaptions = Buttons.Items.Any(item => item.Caption.Length != 0);
        // #7432's side bars had plain, visible buttons and no held controls or images.
        return KeepsLoadedSideGeometry && directlyOnOrdinaryForm && ChildHost is null
            && TextBelow && SavedImageListName is null && ImageList is null && HotImageList is null && DisabledImageList is null
            && Buttons.Items.Count > 0 && Buttons.Items.All(item => item.IsPushButton && item.IsVisible)
            && (!sharesTop || !hasCaptions && Buttons.FitsOneRow())
            && (Flat ? Wrappable && !hasCaptions
                : !hasCaptions || Wrappable && Buttons.Items.All(item => item.Caption.Length != 0));
    }

    internal void CheckSideToolbarPlacement(double clientWidth, bool realignOnResize, VBToolbar? topBar)
    {
        usesMeasuredSideLayout = realignOnResize || topBar is not null;
        if (topBar is not null)
        {
            // #7432: the pair was saved with the left bar at 0, 420 and the right one at 5000, 0, both on a client 6000 wide.
            var savedAt = (Math.Round(Canvas.GetLeft(this) * 15), Math.Round(Canvas.GetTop(this) * 15));
            if (!IsVisible || !MatchesMeasuredSideLayout(sharesTop: true) || topBar.HasUnmeasuredEmptyHeight
                || savedAt != (LoadedAlign == 3 ? (0, 420) : (5000, 0)))
                throw ToolbarItems.Unmeasured(7432);
            topBar.isPairedTopBar = true;
            measuredSidePlacement = true;
            return;
        }

        var left = Math.Round(Canvas.GetLeft(this) * 15);
        var width = Math.Round(Width * 15);
        // #7432: nar on the right was saved at Left 5000 and Width 700 on a client 6000 wide.
        measuredSidePlacement = Canvas.GetTop(this) == 0 && (LoadedAlign == 3 ? left == 0
            : left + width == clientWidth * 15 || left == 5000 && width == 700 && clientWidth == 400);
        if (realignOnResize && !measuredSidePlacement)
            throw ToolbarItems.Unmeasured(7432);
    }

    internal void RefuseUnmeasuredLayoutChange()
    {
        if (usesMeasuredSideLayout || isPairedTopBar)
            throw ToolbarItems.Unmeasured(7432);
        // A bar main already ran still takes the change, but it's no longer where VB6 was measured hiding it.
        measuredSidePlacement = false;
    }

    internal void SetFormWidth(double width, bool shown)
    {
        if (shown && Width != width) resizedAfterShow = true;
        Width = width;
    }

    private double SavedButtonPixels => Math.Round(SavedButtonHeight is { } himetric ? himetric * 96d / 2540 : ButtonHeight / 15d);
    private float EmptyHeightForStyle => (float)((SavedButtonPixels + (Flat ? 2 : 6)) * 15);

    // #7233, oracle PR #7267: the load heights for saved Style 1, in twips.
    private static float? SavedFlatEmptyHeight(int? buttonHeight) => buttonHeight switch
    {
        582 => 570,
        1005 => 600,
        _ => null,
    };

    // Oracle PR #7197: an empty MDI bar takes its saved height or its rounded button height plus six pixels.
    // A bar that has had buttons keeps their height when they're cleared (Clear retains the last dimensions, below).
    internal void SetLoadedEmptyHeight(bool aloneOnItsEdge)
    {
        if (HasHadButtons || Buttons.Items.Count > 0)
            return;
        if (Flat)
        {
            // #7268, oracle PR #7682 (sa4 to sa6): one bar on the ordinary form's top edge, holding nothing.
            (float? Height, float? ButtonHeight) measured = SavedButtonHeight switch
            {
                688 when aloneOnItsEdge && LoadedAlign == 1 => (420, 390.0478f),
                847 when aloneOnItsEdge && LoadedAlign == 1 => (510, 480.1895f),
                1270 when aloneOnItsEdge && LoadedAlign == 1 => (750, 720.0006f),
                _ => (SavedFlatEmptyHeight(SavedButtonHeight), null),
            };
            loadedFlatEmptyButtonHeight = measured.ButtonHeight;
            unmeasuredEmptyHeight = measured.Height is null;
            // #7268: an unmeasured ordinary bar draws at its button height plus two pixels.
            // Retain the inferred 38-pixel minimum below 26 pixels, the smallest button height measured by sa4 to sa6.
            emptyHeight = measured.Height ?? (SavedButtonPixels >= 26 ? EmptyHeightForStyle : 570);
        }
        else
        {
            // #7233: applying the same rule when the two heights differ on an ordinary form is inferred from MDI.
            emptyHeight = (float)Math.Max(double.IsFinite(Height) ? Height * 15 : 0, EmptyHeightForStyle);
        }
        RefreshButtons();
    }

    internal static string DisplayCaption(string caption) => caption.Replace("\t", "").Replace("\r", "").Replace("\n", "");

    // #2373, issuecomment-6445245253: one-line system-font extent, counting '&'.
    internal static double CaptionWidth(string caption, (double Text, double Tab) extent, bool textBelow) =>
        Math.Max(textBelow ? 23 : 43, Math.Ceiling(extent.Text) +
            caption.Count(c => c == '\t') * extent.Tab + caption.Count(c => c == '\n') * 8 +
            caption.Count(c => c == '\r') + (textBelow ? 7 : 27));

    private (double Text, double Tab) CaptionExtent(string caption)
    {
        var typeface = new Typeface(FontFamily, FontStyle, FontWeight, FontStretch);
        var hasTab = caption.Contains('\t');
        if (OperatingSystem.IsWindows())
        {
            // VB6's Toolbar measures in the host's message font, not the control's (#4802).
            var (face, size) = ToolbarCaptionMetrics.MessageFont() ?? (typeface, FontSize);
            return ToolbarCaptionMetrics.Measure(DisplayCaption(caption), face, size, hasTab);
        }
        return (PortableCaptionExtent(caption, typeface, FontSize), hasTab ? PortableTabWidth(typeface, FontSize) : 0);
    }

    private static double PortableTabWidth(Typeface typeface, double size)
    {
        var glyphs = typeface.GlyphTypeface;
        var glyph = glyphs.CharacterToGlyphMap.GetGlyph('\t');
        return glyph != 0 && glyphs.TryGetHorizontalGlyphAdvance(glyph, out var advance)
            ? Math.Round(advance * (size / glyphs.Metrics.DesignEmHeight))
            : 8;
    }

    internal static double PortableCaptionExtent(string caption, Typeface typeface, double size)
    {
        var glyphs = typeface.GlyphTypeface;
        var scale = size / glyphs.Metrics.DesignEmHeight;
        double extent = 0;
        // #2334: whole-pixel advances per glyph, without kerning or shaping; '&' counts.
        foreach (var rune in DisplayCaption(caption).EnumerateRunes())
        {
            glyphs.TryGetHorizontalGlyphAdvance(glyphs.CharacterToGlyphMap.GetGlyph(rune.Value), out var advance);
            extent += Math.Round(advance * scale);
        }
        return extent;
    }

    // #2334 measured square 16/32 px images below, and 16 px images to the right.
    private void ValidateImageGeometry(VBImageList? images, bool below)
    {
        if (images is null || Buttons.Items.Count == 0) return;
        var captioned = Buttons.Items.Any(i => i.IsVisible && i.HasCaptionSpace && i.Caption.Length != 0);
        if (images.ImageWidth != images.ImageHeight || images.ImageWidth is not (16 or 32) ||
            images.ImageWidth == 32 && (!below || !captioned))
            throw ToolbarItems.Unmeasured();
    }

    private void UpdateButtonSize()
    {
        var items = Buttons.Items.Where(i => i.IsVisible && i.HasCaptionSpace).ToArray();
        if (Buttons.Items.Count == 0) return; // Clear retains the last dimensions.
        double widest = 0;
        foreach (var item in items)
        {
            widest = Math.Max(widest, CaptionWidth(item.Caption, CaptionExtent(item.Caption), TextBelow));
        }
        var imageWidth = ImageList?.ImageWidth ?? 16;
        var imageHeight = ImageList?.ImageHeight ?? 16;
        ValidateImageGeometry(ImageList, TextBelow);
        buttonWidth = (float)(Math.Max(widest == 0 ? (TextBelow ? 23 : 43) : widest, imageWidth + 7) * 15);
        buttonHeight = (imageHeight + (TextBelow && items.Any(i => i.Caption.Length != 0) ? 22 : 6)) * 15;
        lastHeight = Buttons.DrawingRowHeight + HeightPadding;
        emptyHeight = null;
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        value = name.ToLowerInvariant() switch
        {
            "buttons" => new(Buttons),
            "imagelist" => UnresolvedSavedImageList ? throw new VBRunTimeException(VBStandardError.ClassDoesntSupportAutomation) : ImageList is null ? Vb6Value.Nothing : new((Control)ImageList),
            "hotimagelist" => HotImageList is null ? Vb6Value.Nothing : new((Control)HotImageList),
            "disabledimagelist" => DisabledImageList is null ? Vb6Value.Nothing : new((Control)DisabledImageList),
            "appearance" => new(appearance),
            "borderstyle" => new(borderStyle),
            "style" => new(style),
            "textalignment" => new(textAlignment),
            "allowcustomize" => new(allowCustomize),
            "showtips" => new(showTips),
            "wrappable" => new(wrappable),
            "enabled" => new(VBEnabled.Get(this)),
            // pb3: once sized by buttons, the bar's reads match its buttons' HIMETRIC sizes.
            "buttonwidth" => new(HasHadButtons ? ToolbarItems.ReadHimetricTwips(ButtonWidth) : ButtonWidth),
            "buttonheight" => new(ReadButtonHeight()),
            "height" when KeepsLoadedGeometry => ControlPositions.Read(this, VBProperties.HeightProperty, Height),
            "height" => new(ReadHeight()),
            "align" => new(LoadedAlign),
            "helpcontextid" => new((long)AttachedProperties.GetHelpContextID(this)),
            "helpfile" => new(helpFile),
            "mousepointer" => new(mousePointer),
            "oledropmode" => new(oleDropMode),
            _ => default,
        };
        if (value != default)
            return true;
        RefusePending(name);
        if (name.Equals("Font", StringComparison.OrdinalIgnoreCase) || name.Equals("TabStop", StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        return false;
    }

    /// <summary>The ShowTips a form file gives. A program can't set it.</summary>
    internal void LoadShowTips(bool value)
    {
        showTips = value;
        RefreshButtons();
    }

    public bool TrySetProperty(string name, Vb6Value value)
    {
        var changed = SetProperty(name, value);
        if (changed)
        {
            // VB6 takes these three and changes nothing (measured), so the bar is still as its .frm saved it (#7400).
            if (name.ToLowerInvariant() is not ("buttonwidth" or "buttonheight" or "height"))
                changedByProgram = true;
            RefreshButtons();
            // #7233: the MDI workspace follows the new bar height without a Resize event.
            if (emptyHeight.HasValue && name.Equals("Style", StringComparison.OrdinalIgnoreCase))
                MdiFormLayout.OfBar(this)?.ResizeClient();
        }
        return changed;
    }

    private bool SetProperty(string name, Vb6Value value)
    {
        if (usesMeasuredSideLayout && IsImageListMember(name) && value.Value is VBImageList)
            RefuseUnmeasuredLayoutChange();
        switch (name.ToLowerInvariant())
        {
            case "buttons": throw ToolbarItems.Error(383);
            case "imagelist": BindImages(value); return true;
            case "hotimagelist": case "disabledimagelist":
                if (value.Type == Vb6Value.ValueType.String) throw new VBRunTimeException(VBStandardError.TypeMismatch);
                // #4407 Fidelity Principle: a refused object assignment preserves the previous list.
                if (value.Value is not null && value.Value is not VBImageList &&
                    (value.Type == Vb6Value.ValueType.Object || value.Type == Vb6Value.ValueType.Control ||
                     value.Type == Vb6Value.ValueType.CSharpProxyObject)) throw ToolbarItems.Error(35610);
                if (value.Value is not VBImageList && !(value.Value is null && value.Type == Vb6Value.ValueType.Object))
                    throw UnmeasuredListBinding();
                var alternate = value.Value as VBImageList;
                if (alternate is not null)
                {
                    // #4407, oracle PR #7065: with a normal list, emptiness and unequal dimensions both raise 380.
                    if (ImageList is null)
                    {
                        if (alternate.Images.Count == 0) throw ToolbarItems.Error(35613);
                        if (alternate.ImageWidth != 16 || alternate.ImageHeight != 16) throw UnmeasuredListBinding();
                    }
                    else if (alternate.Images.Count == 0 || alternate.ImageWidth != ImageList.ImageWidth ||
                             alternate.ImageHeight != ImageList.ImageHeight)
                        throw new VBRunTimeException(new VBStandardError(380, "ImageList Image sizes must be the same"));
                }
                if (name.Equals("hotimagelist", StringComparison.OrdinalIgnoreCase)) HotImageList = alternate;
                else DisabledImageList = alternate;
                alternate?.BoundToolbars.Add(new WeakReference<VBToolbar>(this));
                return true;
            case "style":
                // Style moves the buttons and their row height; a loaded bar at 0, 3 or 4 holds its height (#7432).
                if (KeepsLoadedGeometry || isPairedTopBar) throw ToolbarItems.Unmeasured(7432);
                style = Choice(value, 1);
                // #7233: applying the measured resize when the assignment repeats the current Style is inferred.
                // A negative saved button size has no measured Style transition.
                if (emptyHeight.HasValue && SavedButtonHeight is not < 0) emptyHeight = EmptyHeightForStyle;
                // #7268: sa4 to sa6 never assigned Style.
                if (loadedFlatEmptyButtonHeight is not null)
                {
                    loadedFlatEmptyButtonHeight = null;
                    unmeasuredEmptyHeight = true;
                }
                return true;
            case "textalignment":
                var alignment = Choice(value, 1);
                if (usesMeasuredSideLayout && alignment != textAlignment) RefuseUnmeasuredLayoutChange();
                ValidateImageGeometry(ImageList, alignment == 0);
                textAlignment = alignment;
                return true;
            case "appearance": appearance = Choice(value, 1); return true;
            case "borderstyle": borderStyle = Choice(value, 1); return true;
            case "helpcontextid": AttachedProperties.SetHelpContextID(this, (int)Long(value)); return true;
            case "helpfile":
                helpFile = InBoxValues.Shown(InBoxValues.Text(value));
                return true;
            case "mousepointer": mousePointer = OnlyZero(value, number => number is <= 15 or 99); return true;
            case "oledropmode": oleDropMode = OnlyZero(value, number => number <= 1); return true;
            case "allowcustomize": allowCustomize = Boolean(value); return true;
            // Only read while the program runs. A value that's no Boolean is refused for that first (measured, #8913).
            case "showtips":
                _ = Boolean(value);
                throw ToolbarItems.Error(383);
            case "wrappable":
                var wrap = Boolean(value);
                if (KeepsLoadedSideGeometry && (!wrap || !wrappable)) throw ToolbarItems.Unmeasured(7432);
                wrappable = wrap; return true;
            case "enabled": IsEnabled = Boolean(value); return true;
            // VB6 accepts these assignments without changing the size, even negative ButtonWidth (measured).
            case "buttonwidth": case "buttonheight": case "height":
                _ = InBoxValues.Double(value);
                return true;
            case "align": throw new NotImplementedException("Setting the Toolbar's Align is not implemented (#1088)");
        }
        RefusePending(name);
        if (name.Equals("Font", StringComparison.OrdinalIgnoreCase) || name.Equals("TabStop", StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        return false;
    }

    private static long Long(Vb6Value value) => InBoxValues.Long(value);

    private static bool Boolean(Vb6Value value) => InBoxValues.Boolean(value);

    private bool HasUnmeasuredEmptyHeight =>
        (unmeasuredEmptyHeight || loadedFlatEmptyButtonHeight is not null && !ControlPositions.SizesAreTwips(this))
        && !HasHadButtons;

    private float ReadHeight()
    {
        if (HasUnmeasuredEmptyHeight)
            throw UnmeasuredEmptySize("Height");
        return Buttons.Items.Count != 0 && ReadsWrappedRows ? Buttons.RowHeight + HeightPadding : LayoutHeight;
    }

    // #7233, oracle PR #7267: the two measured empty-bar Singles are distinct from the HIMETRIC conversion.
    private float ReadButtonHeight() => HasHadButtons ? ToolbarItems.ReadHimetricTwips(ButtonHeight)
        : emptyHeight is null ? ButtonHeight : SavedButtonHeight switch
    {
        null => ButtonHeight,
        582 => 329.9533f,
        1005 => 569.7643f,
        _ => ControlPositions.SizesAreTwips(this) && loadedFlatEmptyButtonHeight is { } measured
            ? measured : throw UnmeasuredEmptySize("ButtonHeight"),
    };

    private static NotImplementedException UnmeasuredEmptySize(string member) =>
        new($"The empty Toolbar's {member} for this saved ButtonHeight is not implemented (#7824).");

    private static NotImplementedException UnmeasuredConversion() =>
        new("Toolbar property conversions or enum values beyond the measurements are not implemented (#1088)");

    // VB6 takes these and shows them. Here only 0 is done.
    private static long OnlyZero(Vb6Value value, Func<long, bool> takes) =>
        Long(value) is not (var number and >= 0) || !takes(number) ? throw new VBRunTimeException(VBStandardError.InvalidPropertyValue)
            : number == 0 ? 0 : throw UnmeasuredConversion();

    private static long Choice(Vb6Value value, int maximum)
    {
        var number = Long(value);
        return number >= 0 && number <= maximum ? number : throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }

    internal static void RefusePending(string name)
    {
        if (ToolbarComponentClass.Instance.Member(name) is { Implemented: false })
            throw new NotImplementedException($"The Toolbar's {name} is not implemented (#1088)");
    }
}
