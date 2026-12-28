using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Running;

namespace HexIDE.Runtime;

internal sealed class MdiWorkspace : Canvas
{
    // The 60-twip difference between the MDI form's client rectangle and workspace (#6569).
    internal const double InsetTwips = 60;
    private const double Inset = InsetTwips / VBScaleModeExtensions.PixelToTwips;
    private const int CascadeStep = 26;
    // #7090 inferred 17-DIP scroll bars from the 255-twip loss per axis.
    private const double ScrollBarSize = 17;
    private readonly List<MdiChildFrame> activationOrder = [];
    private readonly List<MdiChildFrame> windowListOrder = [];
    // When the last shown child hides, its Deactivate waits for another child to take over (#7256).
    private MdiChildFrame? pendingDeactivate;
    private readonly MdiWindowListMenu? windowListMenu;
    private readonly VBMenuBar menuBar;
    private readonly Menu ownMenus = new();
    private Menu displayedMenus;
    private readonly bool scrollBarsEnabled;
    private bool horizontalBar;
    private bool verticalBar;
    private bool barUpdatePending;
    private Vector scrollOrigin;
    private int created;
    private int zOrder;

    internal MdiWorkspace(VBFormRuntime parent, bool scrollBarsEnabled, MdiWindowListMenu? windowListMenu, VBMenuBar menuBar)
    {
        ParentForm = parent;
        this.scrollBarsEnabled = scrollBarsEnabled;
        this.windowListMenu = windowListMenu;
        this.menuBar = menuBar;
        displayedMenus = ownMenus;
        UseLayoutRounding = false;
        ClipToBounds = true;
        Background = Avalonia.Media.Brushes.Transparent;
        Viewport = new ScrollViewer
        {
            Content = this,
            AllowAutoHide = false,
            BringIntoViewOnFocusChange = false,
            UseLayoutRounding = false,
            ClipToBounds = true,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            ZIndex = int.MinValue,
        };
        Viewport.Styles.Add(new Style(x => x.OfType<ScrollViewer>().Template().OfType<ScrollBar>()
            .PropertyEquals(ScrollBar.OrientationProperty, Orientation.Vertical))
        {
            Setters = { new Setter(WidthProperty, ScrollBarSize) },
        });
        Viewport.Styles.Add(new Style(x => x.OfType<ScrollViewer>().Template().OfType<ScrollBar>()
            .PropertyEquals(ScrollBar.OrientationProperty, Orientation.Horizontal))
        {
            Setters = { new Setter(HeightProperty, ScrollBarSize) },
        });
    }

    internal ScrollViewer Viewport { get; }
    internal VBFormRuntime ParentForm { get; }
    internal Size ClientSize { get; private set; }

    internal MdiChildFrame? FocusedChild
    {
        get
        {
            for (var element = VBMenuBar.Underlying(ParentForm.FocusManager?.GetFocusedElement()) as ILogical;
                element is not null; element = element.LogicalParent)
            {
                if (element is MdiChildFrame child)
                    return ReferenceEquals(child, ActiveChild) ? child : null;
            }
            return null;
        }
    }

    internal void SetArea(Rect area, bool preserveScrollBars)
    {
        SetLeft(Viewport, area.X + Inset / 2);
        SetTop(Viewport, area.Y + Inset / 2);
        Viewport.Width = Math.Max(0, area.Width - Inset);
        Viewport.Height = Math.Max(0, area.Height - Inset);
        UpdateScrollBars(preserveScrollBars);
    }

    internal void UpdateScrollBars(bool preserveScrollBars = false)
    {
        if (scrollBarsEnabled)
            UpdateScrollableArea(preserveScrollBars);
        else
        {
            // #7238: Keeping negative child positions and clipping at the workspace edge are reasoned.
            ClientSize = new Size(Viewport.Width, Viewport.Height);
            Width = ClientSize.Width;
            Height = ClientSize.Height;
        }

        foreach (var child in Children.OfType<MdiChildFrame>())
            if (child.State == WindowState.Minimized)
                child.RepositionMinimized();
    }

    private void UpdateScrollableArea(bool preserveScrollBars)
    {
        double left = 0, top = 0, right = 0, bottom = 0;
        foreach (var child in Children.OfType<MdiChildFrame>())
        {
            if (!child.IsShown || child.State == WindowState.Minimized)
                continue;
            // In whole pixels, as the windows are: 7 twips past the edge bring no scroll bar and 8 do (measured, #7839).
            var x = Math.Round(GetLeft(child));
            var y = Math.Round(GetTop(child));
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x + Math.Round(child.Width));
            bottom = Math.Max(bottom, y + Math.Round(child.Height));
        }

        var (across, down) = (Math.Round(Viewport.Width), Math.Round(Viewport.Height));
        var horizontal = left < 0 || right > across;
        var vertical = top < 0 || bottom > down - (horizontal ? ScrollBarSize : 0);
        horizontal |= right > across - (vertical ? ScrollBarSize : 0);
        vertical |= bottom > down - (horizontal ? ScrollBarSize : 0);

        // In #7090 step 6 Resize sees the old horizontal bar, and DoEvents sees the space it gave back.
        if (preserveScrollBars && (horizontalBar && !horizontal || verticalBar && !vertical))
        {
            horizontal |= horizontalBar;
            vertical |= verticalBar;
            if (!barUpdatePending)
            {
                barUpdatePending = true;
                Dispatcher.UIThread.Post(() =>
                {
                    barUpdatePending = false;
                    UpdateScrollBars();
                }, DispatcherPriority.Background);
            }
        }

        horizontalBar = horizontal;
        verticalBar = vertical;
        Viewport.HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
        Viewport.VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Visible : ScrollBarVisibility.Disabled;
        ClientSize = new Size(Math.Max(0, Viewport.Width - (vertical ? ScrollBarSize : 0)),
            Math.Max(0, Viewport.Height - (horizontal ? ScrollBarSize : 0)));
        Width = Math.Max(ClientSize.Width, right) - left;
        Height = Math.Max(ClientSize.Height, bottom) - top;
        var origin = new Vector(-left, -top);
        if (scrollOrigin != origin)
        {
            scrollOrigin = origin;
            InvalidateArrange();
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // Include negative positions in the scroll extent while leaving the child's VB Left and Top alone.
        foreach (var child in Children)
        {
            var origin = new Point(GetLeft(child), GetTop(child)) + scrollOrigin;
            child.Arrange(new Rect(origin, child.DesiredSize));
        }
        return finalSize;
    }

    internal MdiChildFrame? ActiveChild { get; private set; }
    internal bool Unloading { get; set; }

    internal void Add(MdiChildFrame child)
    {
        var size = ClientSize;
        // Oracle PR #7076 fitted this size and the first three positions. Wrapping is reasoned.
        var k = (int)(size.Height / (3 * CascadeStep));
        var offset = created++ % (k + 1) * CascadeStep;
        child.Place(this, new Rect(offset, offset,
            Math.Max(0, size.Width - k * CascadeStep), Math.Max(0, size.Height - k * CascadeStep)));
        Children.Add(child);
    }

    internal void Activate(MdiChildFrame next)
    {
        if (Unloading || ReferenceEquals(ActiveChild, next))
            return;
        activationOrder.Remove(next);
        activationOrder.Add(next);
        next.ZIndex = ++zOrder;
        SwitchTo(next);
    }

    internal void ChildShown(MdiChildFrame child)
    {
        windowListOrder.Add(child);
        UpdateWindowList();
    }

    internal void ChildCaptionChanged(MdiChildFrame child)
    {
        if (windowListOrder.Contains(child))
            UpdateWindowList();
    }

    private void UpdateWindowList() => windowListMenu?.Update(windowListOrder, ActiveChild);

    internal void Minimized(MdiChildFrame child)
    {
        child.ZIndex = 0;
        if (ReferenceEquals(ActiveChild, child))
            SwitchTo(NextChild(child));
    }

    internal void CheckChildHide(MdiChildFrame child)
    {
        if (!child.IsShown || child.State == WindowState.Minimized)
            return;
        var others = Children.OfType<MdiChildFrame>().Where(frame => frame != child && frame.IsShown);
        if (others.Any() && others.All(frame => frame.State == WindowState.Minimized))
            throw MDIFormRunRefusal.For("Hiding the last visible MDI child while another is minimized", 7744);
    }

    // Whether the waiting Deactivate runs at an unload isn't measured. With no handler for it, a program can't tell.
    internal void CheckChildUnload()
    {
        if (pendingDeactivate?.Context.Handles("Form_Deactivate") == true)
            throw MDIFormRunRefusal.For("Unloading an MDI child while Deactivate is pending", 7744);
    }

    internal void RemoveFromActivation(MdiChildFrame child, bool unloading)
    {
        activationOrder.Remove(child);
        var removed = windowListOrder.Remove(child);
        if (ReferenceEquals(ActiveChild, child))
        {
            var next = Unloading ? null : NextChild(child);
            if (!unloading && !Unloading && next is null)
                pendingDeactivate = child;
            SwitchTo(next, unloading);
        }
        else if (removed)
            UpdateWindowList();
    }

    internal void Detach(MdiChildFrame child)
    {
        if (ReferenceEquals(pendingDeactivate, child))
            pendingDeactivate = null;
        activationOrder.Remove(child);
        var removed = windowListOrder.Remove(child);
        if (ReferenceEquals(ActiveChild, child))
        {
            ActiveChild = null;
            UpdateMenuBar();
            removed = true;
        }
        if (removed)
            UpdateWindowList();
        Children.Remove(child);
        UpdateScrollBars();
    }

    private MdiChildFrame? NextChild(MdiChildFrame leaving) => activationOrder.LastOrDefault(child =>
        !ReferenceEquals(child, leaving) && child.IsShown && child.State != WindowState.Minimized);

    private void SwitchTo(MdiChildFrame? next, bool unloading = false)
    {
        var previous = ActiveChild;
        ActiveChild = next;
        previous?.SetActive(false);
        next?.SetActive(true);
        // #7254 measures the persistent swap, but doing it on activation is reasoned from the Windows MDI client.
        var index = next is null ? -1 : windowListOrder.IndexOf(next);
        const int ninth = MdiWindowListMenu.ChildLimit - 1;
        if (index > ninth)
            (windowListOrder[ninth], windowListOrder[index]) = (windowListOrder[index], windowListOrder[ninth]);
        UpdateWindowList();
        UpdateMenuBar();
        if (Unloading)
            return;
        using var posting = (next ?? previous)?.Context.Events.Posting();
        if (next is not null)
            UserControlFocus.Entering(next);
        Action? leaving = null;
        if (previous is not null && !unloading)
        {
            leaving = previous.BlurForAnotherChild();
            previous.Context.BlurForm();
            if (!ReferenceEquals(previous, pendingDeactivate))
                previous.Context.ExecuteFormEvent("Deactivate");
        }
        if (next is not null)
        {
            var deferred = pendingDeactivate;
            pendingDeactivate = null;
            if (ReferenceEquals(deferred, next))
            {
                ParentForm.BlurControl();
                next.RestoreControlFocus();
                next.Context.FocusFormWithoutControl(raiseEvent: false);
                leaving?.Invoke();
                return;
            }
            deferred?.Context.ExecuteFormEvent("Deactivate");
            ParentForm.BlurControl();
            next.Context.EnterFirstControl();
            next.Context.ExecuteFormEvent("Activate");
            next.Context.FocusFirstControl();
            next.RestoreControlFocus();
            next.Context.FocusFormWithoutControl();
        }
        leaving?.Invoke();
    }

    private void UpdateMenuBar()
    {
        var next = ActiveChild?.Menus ?? ownMenus;
        if (ReferenceEquals(displayedMenus, next))
            return;

        if (ParentForm.Context.MdiLayout?.HasRightPictureBox == true)
            MenuMembers.CheckRightBoxMenuChange(menuBar, menuBar.RowCount(source: next));
        menuBar.Close();
        MoveItems(menuBar, displayedMenus);
        MoveItems(next, menuBar);
        displayedMenus = next;

        // Swapping one visible row for another needs layout of the new items, with no change in client size.
        foreach (var item in menuBar.Items.OfType<Control>())
            menuBar.PrepareItem(item);
        MenuMembers.ChangeRows(menuBar);
    }

    private static void MoveItems(Menu from, Menu to)
    {
        var items = from.Items.ToArray();
        from.Items.Clear();
        foreach (var item in items)
            to.Items.Add(item);
    }
}
