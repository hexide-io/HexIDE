using System;
using Avalonia;
using System.Linq;
using Avalonia.Data;
using Avalonia.Media;
using HexIDE.Converters;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using CommunityToolkit.Mvvm.ComponentModel;

namespace HexIDE.VisualDesigner;

public partial class ComponentInstanceViewModel : ObservableObject
{
    private readonly FormEditViewModel parentViewModel;
    private ComponentInstance instance;

    public ComponentInstance Instance => instance;
    public FormEditViewModel Owner => parentViewModel;

    public ComponentInstanceViewModel(FormEditViewModel parentViewModel, ComponentInstance instance)
    {
        this.parentViewModel = parentViewModel;
        this.instance = instance;
        this.instance.OnComponentPropertyChanged += InstanceOnOnComponentPropertyChanged;
        this.Instance.OnComponentPropertyChanging += InstancePropertyChanging;
    }

    private string? previewFailure;
    public string? PreviewFailure
    {
        get => previewFailure;
        internal set
        {
            if (SetProperty(ref previewFailure, value))
            {
                OnPropertyChanged(nameof(HasDesignerPreview));
                parentViewModel.RefreshPreviewSelection();
            }
        }
    }

    public bool HasDesignerPreview => PreviewFailure is null;

    private void InstancePropertyChanging(ComponentInstance _, PropertyClass propertyClass, object? oldvalue, object? newValue)
    {
        if (propertyClass == VBProperties.NameProperty)
            parentViewModel.BeginRename(instance);
        if (propertyClass == VBProperties.DesignIndexProperty
            && ControlArrayIndex.RefusalFor(instance, newValue as string ?? "",
                parentViewModel.AllComponents.Select(c => c.Instance)) is { } indexRefusal)
            throw new DataValidationException(indexRefusal.Localized(parentViewModel.Localization));
        if (propertyClass == VBProperties.NameProperty
            && ComponentNaming.RefusalFor(instance, oldvalue as string, newValue as string,
                parentViewModel.AllComponents.Select(c => c.Instance), parentViewModel.FormDefinition,
                ReferenceEquals(this, parentViewModel.Form), parentViewModel.Localization) is { } refusal)
            throw new DataValidationException(refusal);
        if (propertyClass == VBProperties.NameProperty && newValue is string name
            && !Equals(oldvalue, newValue)
            && ComponentNaming.JoiningIndex(instance, name, parentViewModel.AllComponents.Select(c => c.Instance)) is { } index)
            parentViewModel.AssignJoiningIndex(instance, index);

    }

    private void InstanceOnOnComponentPropertyChanged(ComponentInstance _, PropertyClass propertyClass)
    {
        if (ReferenceEquals(this, parentViewModel.Form)
            && propertyClass != VBProperties.LeftProperty && propertyClass != VBProperties.TopProperty
            && propertyClass != VBProperties.WidthProperty && propertyClass != VBProperties.HeightProperty)
            parentViewModel.RefreshCaptionIcon();

        if (propertyClass == VBProperties.LeftProperty)
        {
            OnPropertyChanged(nameof(Left));
            OnPropertyChanged(nameof(RelativeLeft));
            NotifyDescendantGeometry();
        }
        else if (propertyClass == VBProperties.TopProperty)
        {
            OnPropertyChanged(nameof(Top));
            OnPropertyChanged(nameof(RelativeTop));
            NotifyDescendantGeometry();
        }
        else if (propertyClass == VBProperties.WidthProperty)
        {
            OnPropertyChanged(nameof(Width));
            NotifyDescendantGeometry();
        }
        else if (propertyClass == VBProperties.HeightProperty)
        {
            OnPropertyChanged(nameof(Height));
            NotifyDescendantGeometry();
        }
        else if (IsLine && (propertyClass == VBProperties.X1Property || propertyClass == VBProperties.Y1Property
                            || propertyClass == VBProperties.X2Property || propertyClass == VBProperties.Y2Property
                            || propertyClass == VBProperties.BorderWidthProperty))
        {
            OnPropertyChanged(nameof(Left));
            OnPropertyChanged(nameof(Top));
            OnPropertyChanged(nameof(RelativeLeft));
            OnPropertyChanged(nameof(RelativeTop));
            OnPropertyChanged(nameof(Width));
            OnPropertyChanged(nameof(Height));
        }
        else if (propertyClass == VBProperties.NameProperty)
        {
            if (ReferenceEquals(this, parentViewModel.Form) && parentViewModel.FormDefinition?.OwningModule is { } module)
                module.Name = Name;
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(AddressedName));
            parentViewModel.RefreshPreviewSelection();
        }
        else if (propertyClass == VBProperties.DesignIndexProperty)
        {
            OnPropertyChanged(nameof(AddressedName));
            parentViewModel.RefreshPreviewSelection();
        }
        else if (propertyClass == VBProperties.TabIndexProperty)
            OnPropertyChanged(nameof(TabIndex));
        else if (propertyClass == VBProperties.TabStopProperty)
            OnPropertyChanged(nameof(IsTabStopOff));
        else if (propertyClass == VBProperties.VisibleProperty)
            NotifyVisibility();
        else if (propertyClass == VBProperties.CaptionProperty)
        {
            OnPropertyChanged(nameof(Caption));
            OnPropertyChanged(nameof(ShownCaption));
        }
        else if (propertyClass == VBProperties.BackColorProperty)
            OnPropertyChanged(nameof(BackColor));
        else if (propertyClass == VBProperties.ForeColorProperty)
            OnPropertyChanged(nameof(ForeColor));
    }

    /// <summary>
    /// Raises Left, Top and ContainerBounds on everything inside this component, recursively.
    ///
    /// Not an optimisation — the half of the mechanism that makes a flat canvas with computed positions
    /// render at all. The model raises a change only for the instance whose own property changed, so without
    /// this, moving a Frame silently changes every descendant's absolute position: the TwoWay
    /// <c>(Canvas.Left)</c> setter never fires, the children stay drawn where they were, and the marquee and
    /// the align commands read the new value. Selection rectangles stop matching what is painted, and the
    /// children only jump into place on the next reload.
    /// </summary>
    private void NotifyDescendantGeometry()
    {
        foreach (var child in instance.ContainedControls)
        {
            if (parentViewModel.TryGetViewModel(child, out var childVm))
            {
                childVm.OnPropertyChanged(nameof(Left));
                childVm.OnPropertyChanged(nameof(Top));
                childVm.OnPropertyChanged(nameof(ContainerBounds));
                childVm.NotifyDescendantGeometry();
            }
        }
    }

    private void NotifyVisibility()
    {
        OnPropertyChanged(nameof(IsRuntimeVisible));
        foreach (var child in instance.ContainedControls)
        {
            if (parentViewModel.TryGetViewModel(child, out var childVm))
                childVm.NotifyVisibility();
        }
    }

    private ComponentInstanceViewModel? containerViewModel;
    private bool containerResolved;

    /// <summary>
    /// The view-model of the component this one sits inside, or null when that is the form itself (whose
    /// client area IS the canvas) or when nothing has recorded a container — which is every control on a
    /// form the designer built.
    /// </summary>
    private ComponentInstanceViewModel? ContainerViewModel
    {
        get
        {
            if (containerResolved)
                return containerViewModel;
            containerResolved = true;
            if (instance.Container is { } container && container.BaseClass.PinnedRole() != ComponentRole.Form &&
                parentViewModel.TryGetViewModel(container, out var vm))
                containerViewModel = vm;
            return containerViewModel;
        }
    }

    /// <summary>Forgets the cached container link. For whatever eventually re-parents a control.</summary>
    internal void InvalidateContainer()
    {
        containerResolved = false;
        containerViewModel = null;
        OnPropertyChanged(nameof(Left));
        OnPropertyChanged(nameof(Top));
        OnPropertyChanged(nameof(ContainerBounds));
    }

    /// <summary>
    /// This component's container's client rectangle, in canvas space — its accumulated origin plus its
    /// usable size.
    ///
    /// The one place the accumulated origin is computed. Everything that needs the container's space rather
    /// than the canvas's — the snap, the resize clamp — reads it from here rather than recomputing it, so
    /// there is nothing to drift out of step with <see cref="Left"/>.
    /// </summary>
    public Rect ContainerBounds
    {
        get
        {
            if (ContainerViewModel is not { } container)
                return new Rect(0, 0, parentViewModel.Form.Width, parentViewModel.Form.Height);

            var inset = container.ClientInset;
            // Read both coordinates in one walk. Asking for Left and Top separately doubles the work at each level.
            var parentBounds = container.ContainerBounds;
            return new Rect(
                parentBounds.X + container.RelativeLeft + inset.Left,
                parentBounds.Y + container.RelativeTop + inset.Top,
                Math.Max(0, container.Width - inset.Left - inset.Right),
                Math.Max(0, container.Height - inset.Top - inset.Bottom));
        }
    }

    /// <summary>The name of what contains this component: a Frame or PictureBox, or else the form.</summary>
    public string ContainerName => ContainerViewModel?.Name ?? parentViewModel.Form.Name;

    /// <summary>
    /// Whether this component lies wholly inside its container's client area. A control outside it is
    /// legal in VB6 and invisible at run time, and is what passing twips where pixels are meant produces. (#675)
    /// </summary>
    public bool LiesWithinContainer => ContainerBounds.Contains(new Rect(Left, Top, Width, Height));

    /// <summary>
    /// Where this component measures its contents from, in canvas space. For what is drawn inside it without being one
    /// of the designer's components: the placeholder of a control HexIDE does not model (#157).
    /// </summary>
    internal Point ClientOrigin => new(Left + ClientInset.Left, Top + ClientInset.Top);

    /// <summary>How far inside its own bounds this component measures its contents from.</summary>
    private Thickness ClientInset
    {
        get
        {
            var inset = instance.BaseClass is IDesignerComponent baseClass ? baseClass.ClientInset(instance) : default;
            return new Thickness(inset.Left, inset.Top, inset.Right, inset.Bottom);
        }
    }

    /// <summary>
    /// The canvas position, which is NOT what the model stores. The model stores the VB6 value — relative to
    /// whatever contains the control — and the designer draws on one flat canvas, so the boundary between
    /// the two conversions is here and only here.
    ///
    /// Making the view-model relative instead, and rebasing its consumers, was the alternative: correct
    /// end to end and about thirty edits, including the marquee, all sixteen align and spacing commands, the
    /// drag write-back and two shipped MCP tool surfaces whose meaning would have changed silently.
    /// </summary>
    public double Left
    {
        get => ContainerBounds.X + RelativeLeft;
        set
        {
            // A layout echo must leave omitted geometry unset (#7085).
            var left = Left;
            if (value.Equals(left))
                return;

            if (IsLine)
                MoveLine(value - left, 0);
            else
                instance.SetProperty(VBProperties.LeftProperty, value - ContainerBounds.X);
        }
    }

    public double Top
    {
        get => ContainerBounds.Y + RelativeTop;
        set
        {
            var top = Top;
            if (value.Equals(top))
                return;

            if (IsLine)
                MoveLine(0, value - top);
            else
                instance.SetProperty(VBProperties.TopProperty, value - ContainerBounds.Y);
        }
    }

    /// <summary>The VB6 value the model holds — container-relative, which is what the status bar shows.</summary>
    public double RelativeLeft => IsLine ? LineBounds.X : instance.GetPropertyOrDefault(VBProperties.LeftProperty);

    public double RelativeTop => IsLine ? LineBounds.Y : instance.GetPropertyOrDefault(VBProperties.TopProperty);

    public double Width
    {
        get => IsLine ? LineBounds.Width : instance.GetPropertyOrDefault(VBProperties.WidthProperty);
        set
        {
            if (value.Equals(Width))
                return;

            // A Line is moved by its rectangle but not resized by it: its endpoints are #163's to drag.
            if (IsLine)
                OnPropertyChanged(nameof(Width));
            else
                instance.SetProperty(VBProperties.WidthProperty, value);
        }
    }

    public double Height
    {
        get => IsLine ? LineBounds.Height : instance.GetPropertyOrDefault(VBProperties.HeightProperty);
        set
        {
            if (value.Equals(Height))
                return;

            if (IsLine)
                OnPropertyChanged(nameof(Height));
            else
                instance.SetProperty(VBProperties.HeightProperty, value);
        }
    }

    /// <summary>
    /// A Line has no Left, Top, Width or Height (#163). The designer selects and moves it by the rectangle its endpoints
    /// and pen cover, in pixels, from the endpoints in its container's scale.
    /// </summary>
    public bool IsLine => instance.BaseClass.PinnedRole() == ComponentRole.Line;


    /// <summary>
    /// How many of its container's carried controls, the ones HexIDE keeps as text, are stacked under this one (#1498).
    /// They are not on the canvas list, so its place there cannot say; a save turns this back into where their blocks go.
    /// </summary>
    internal int CarriedBelow
    {
        get => carriedBelow;
        set
        {
            if (carriedBelow == value)
                return;
            carriedBelow = value;
            // The boxes stack against this count, so a Bring to Front that moves nothing on the canvas list still moves
            // them (#1553).
            parentViewModel.RestackCarried();
        }
    }

    private int carriedBelow;

    /// <summary>Where the designer's canvas stacks this control, the highest on top: its place in the draw order (#1553).</summary>
    public int DrawIndex
    {
        get => drawIndex;
        internal set => SetProperty(ref drawIndex, value);
    }

    private int drawIndex;

    /// <summary>
    /// How many twips one of a Line's container's units is, from the positions service the provider registered (#5758), or
    /// twips where HexIDE can't run that scale or the service can't say.
    /// </summary>
    public (double X, double Y) LineTwipsPerUnit
    {
        get
        {
            if (parentViewModel.FormDefinition is not { } form)
                return (1, 1);
            DesignerClassCalls.LineTwipsPerUnit(form, instance, out var units);
            return units;
        }
    }

    private Rect LineBounds
    {
        get
        {
            var (x1, y1, x2, y2, penWidth) = LineGeometryInTwips();
            var bounds = LineControlBounds.BoundsFor(x1, y1, x2, y2, penWidth);
            return new Rect(bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        }
    }

    private (double X1, double Y1, double X2, double Y2, int PenWidth) LineGeometryInTwips()
    {
        var (x, y) = LineTwipsPerUnit;
        return (instance.GetPropertyOrDefault(VBProperties.X1Property) * x,
            instance.GetPropertyOrDefault(VBProperties.Y1Property) * y,
            instance.GetPropertyOrDefault(VBProperties.X2Property) * x,
            instance.GetPropertyOrDefault(VBProperties.Y2Property) * y,
            (int)instance.GetPropertyOrDefault(VBProperties.BorderWidthProperty));
    }

    internal bool HitTestLine(Point point)
    {
        var (x1, y1, x2, y2, penWidth) = LineGeometryInTwips();
        var bounds = LineControlBounds.BoundsFor(x1, y1, x2, y2, penWidth);
        var inContainer = point + new Vector(bounds.Left, bounds.Top);
        static double Pixel(double twips) => Math.Round(twips / VBScaleModeExtensions.PixelToTwips);
        return IsWithinLineHitArea(inContainer, new Point(Pixel(x1), Pixel(y1)), new Point(Pixel(x2), Pixel(y2)), penWidth);
    }

    // Designer pixels beyond half the pen width, fitted to the VB6 SP6 clicks in #163 and oracle PR #6041.
    private const double LineHitMarginPixels = 3;

    internal static bool IsWithinLineHitArea(Point point, Point start, Point end, int penWidth)
    {
        Vector segment = end - start;
        Vector offset = point - start;
        var lengthSquared = segment.SquaredLength;
        var fraction = lengthSquared == 0 ? 0 : Math.Clamp(Vector.Dot(offset, segment) / lengthSquared, 0, 1);
        var distanceSquared = (offset - segment * fraction).SquaredLength;
        var radius = penWidth / 2d + LineHitMarginPixels;
        return distanceSquared <= radius * radius;
    }

    // Both endpoints by the same distance, in pixels, written back in the container's scale. The Line stays where it is
    // when the positions service fails (#5758) or can't run that scale (#5759). Writing a twips delta would be wrong in
    // any other scale.
    private void MoveLine(double dxPixels, double dyPixels)
    {
        (double X, double Y) units = (1, 1);
        if (parentViewModel.FormDefinition is { } form && !DesignerClassCalls.LineTwipsPerUnit(form, instance, out units))
        {
            OnPropertyChanged(nameof(Left));
            OnPropertyChanged(nameof(Top));
            return;
        }
        var dx = dxPixels * VBScaleModeExtensions.PixelToTwips / units.X;
        var dy = dyPixels * VBScaleModeExtensions.PixelToTwips / units.Y;
        if (dx != 0)
        {
            instance.SetProperty(VBProperties.X1Property, instance.GetPropertyOrDefault(VBProperties.X1Property) + dx);
            instance.SetProperty(VBProperties.X2Property, instance.GetPropertyOrDefault(VBProperties.X2Property) + dx);
        }
        if (dy != 0)
        {
            instance.SetProperty(VBProperties.Y1Property, instance.GetPropertyOrDefault(VBProperties.Y1Property) + dy);
            instance.SetProperty(VBProperties.Y2Property, instance.GetPropertyOrDefault(VBProperties.Y2Property) + dy);
        }
    }

    public bool HasTabIndex => instance.BaseClass.Properties.Contains(VBProperties.TabIndexProperty);

    public int TabIndex => instance.GetPropertyOrDefault(VBProperties.TabIndexProperty);

    public bool IsTabStopOff =>
        instance.BaseClass.Properties.Contains(VBProperties.TabStopProperty)
        && !instance.GetPropertyOrDefault(VBProperties.TabStopProperty);

    public string Name => instance.GetPropertyOrDefault(VBProperties.NameProperty) ?? "";

    public bool IsRuntimeVisible => instance.GetPropertyOrDefault(VBProperties.VisibleProperty)
                                    && (ContainerViewModel?.IsRuntimeVisible ?? true);

    public string? Caption => instance.GetPropertyOrDefault(VBProperties.CaptionProperty);

    /// <summary>The caption as it reads, without the <c>&amp;</c> that marks its access key.</summary>
    public string ShownCaption => VBCaptionText.Shown(Caption ?? "");

    /// <summary>The items under a menu, as the designer draws them.</summary>
    public IReadOnlyList<ComponentInstanceViewModel> MenuItems =>
        instance.GetPropertyOrDefault(MenuPropertyNames.SubItemsProperty) is { Count: > 0 } items
            ? [.. items.Select(item => parentViewModel.AllComponents.FirstOrDefault(vm => vm.Instance == item)).OfType<ComponentInstanceViewModel>()]
            : [];

    public IBrush BackColor =>
        VBColorBrushes.ToBrush(instance.GetPropertyOrDefault(VBProperties.BackColorProperty));

    public IBrush ForeColor =>
        VBColorBrushes.ToBrush(instance.GetPropertyOrDefault(VBProperties.ForeColorProperty));

    // The root's class is the designer's kind, not the form component every root shares (#1544).
    public string BaseClassName => instance.BaseClass.PinnedRole() == ComponentRole.Form ? parentViewModel.RootClassName : instance.BaseClass.ClassName;

    /// <summary>
    /// The control's name as the automation tools address it: <c>optSize(1)</c> for a control array's element, its bare
    /// name otherwise (<see cref="PropertyText.AddressedName"/>). A control array's elements share a name, so the name
    /// alone read the same for each of them (#1320).
    /// </summary>
    public string AddressedName => PropertyText.AddressedName(instance);

    /// <summary>
    /// The control's addressed name: what a dropdown of these, the Properties window's object selector, is named by in
    /// automation, which reads an item by its ToString. Its type name told a caller nothing of which control was selected
    /// (#1288), and its bare name nothing of which element of an array (#1320).
    /// </summary>
    public override string ToString() => AddressedName;

}
