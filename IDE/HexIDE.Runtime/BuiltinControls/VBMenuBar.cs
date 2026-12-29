using System;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.AvaloniaInterop;

namespace HexIDE.Runtime.BuiltinControls;

internal sealed class VBMenuBar : Menu
{
    protected override Type StyleKeyOverride => typeof(Menu);
    private double clientWidth;
    private IInputElement? focusBeforeMenu;
    private bool closing;
    private IInputElement? item;
    private Interactive? root;
    /// <summary>The bar whose menu has the keyboard. A program has one at a time.</summary>
    internal static VBMenuBar? InUse { get; private set; }
    internal int AppliedRows { get; private set; }

    internal VBMenuBar()
    {
        if (OperatingSystem.IsWindows() && ToolbarCaptionMetrics.MenuFont() is { } font)
        {
            FontFamily = font.Typeface.FontFamily;
            FontStyle = font.Typeface.Style;
            FontWeight = font.Typeface.Weight;
            FontSize = font.Size;
        }
        // Keep measurement and drawing in the same font even before a theme has attached at Form_Load.
        SetValue(FontFamilyProperty, FontFamily);
        SetValue(FontSizeProperty, FontSize);
        SetValue(FontStyleProperty, FontStyle);
        SetValue(FontWeightProperty, FontWeight);
        UseLayoutRounding = false;
        Padding = new Thickness(0);
        // Tab goes round the form's controls and never into its menu bar (measured, #7948).
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
        ItemsPanel = new FuncTemplate<Panel?>(() => new RowsPanel(this));
        // A pointer press can focus a menu item before the interaction handler opens the bar.
        AddHandler(GotFocusEvent, (_, e) =>
        {
            if (!OwnsFocus(e.NewFocusedElement))
                return;
            item = e.NewFocusedElement;
            if (OwnsFocus(e.OldFocusedElement))
                return;
            focusBeforeMenu = e.OldFocusedElement;
            InUse = this;
            // VB6's menus never take the focus, so the box it's in goes on showing its selection (measured,
            // docs/vb6-fidelity-oracle/a-text-boxs-selection-and-the-focus.md).
            DrawSelection(focusBeforeMenu, true);
        }, handledEventsToo: true);
        AddHandler(KeyDownEvent, ChooseByLetter);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        root = e.RootVisual as Interactive;
        root?.AddHandler(GotFocusEvent, KeepKeyboard, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        root?.RemoveHandler(GotFocusEvent, KeepKeyboard);
        root = null;
        Forget();
    }

    // The top menu's Click runs as it opens, and may call SetFocus. In VB6 the other control then has the focus, with its events, and the
    // open menu still has every key (measured, the same page). Here the menu needs the focus for its keys, so it takes it back once the
    // control has had it.
    private void KeepKeyboard(object? sender, FocusChangedEventArgs e)
    {
        if (!IsOpen || closing || e.NewFocusedElement is not { } moved || OwnsFocus(moved))
            return;
        DrawSelection(focusBeforeMenu, false);
        focusBeforeMenu = moved;
        DrawSelection(moved, true);
        Dispatcher.UIThread.Post(() =>
        {
            if (IsOpen && !closing && moved.IsFocused)
                item?.Focus();
        }, DispatcherPriority.Send);
    }

    private void Forget()
    {
        (focusBeforeMenu, item) = (null, null);
        if (ReferenceEquals(InUse, this))
            InUse = null;
    }

    // VB6's open menu takes every letter: the item that has it is chosen, and one that no item has goes nowhere (measured, the same
    // page). Avalonia looks over the whole window instead, and clicked a button on the form (#8037).
    private void ChooseByLetter(object? sender, KeyEventArgs e)
    {
        if (!IsOpen || e.Handled || (e.KeyModifiers & (KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Meta)) != 0
            || e.KeySymbol is not { Length: 1 } letter || !char.IsLetterOrDigit(letter[0]))
            return;
        e.Handled = true;
        ItemsControl level = this;
        while (level.Items.OfType<MenuItem>().FirstOrDefault(menu => menu.IsSubMenuOpen) is { } open)
            level = open;
        // An MDI form's list of its children is made of plain items, among the program's own.
        var matches = level.Items.OfType<MenuItem>().Where(menu => menu is { IsVisible: true, IsEnabled: true, Header: string caption }
            && VBCaption.Parse(caption, VBCaption.KeyChoice.First) is { AccessKey: { } at } parsed
            && char.ToUpperInvariant(parsed.Shown[at]) == char.ToUpperInvariant(letter[0])).ToList();
        if (matches is [{ HasSubMenu: true } submenu])
        {
            submenu.Open();
            // Not a separator, which an item becomes that's given a caption.
            submenu.Items.OfType<MenuItem>().FirstOrDefault(menu => menu is { IsVisible: true, IsEnabled: true, Focusable: true })?.Focus(NavigationMethod.Tab);
        }
        else if (matches is [{ } item])
        {
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Close();
        }
        else if (matches.Count > 1)
            // Two items with one letter: it goes to the next of them, as Windows' menus do (not measured on VB6).
            matches[(matches.FindIndex(menu => menu.IsFocused) + 1) % matches.Count].Focus(NavigationMethod.Tab);
    }

    private bool OwnsFocus(IInputElement? element) =>
        ReferenceEquals(element, this) || element is ILogical logical && this.IsLogicalAncestorOf(logical);

    private static void DrawSelection(IInputElement? element, bool drawn)
    {
        if (element is TextBox box && box.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault() is { } presenter)
            presenter.ShowSelectionHighlight = drawn || box.IsFocused || box.IsInactiveSelectionHighlightEnabled;
    }

    /// <summary>
    /// Whether <paramref name="control"/> gets the focus from <paramref name="from"/> only because a menu gives it back, or passes it on
    /// from one of its popups to the next. In VB6 the focus never left it.
    /// </summary>
    internal static bool GivesBack(Control control, IInputElement? from) =>
        InUse is { focusBeforeMenu: Visual before } bar && (ReferenceEquals(before, control) || control.IsVisualAncestorOf(before))
        && (bar.IsOpen || bar.closing || bar.OwnsFocus(from));

    /// <summary>The element that has the focus as VB6 sees it: under a menu, the one that had it before.</summary>
    internal static IInputElement? Underlying(IInputElement? focused) =>
        (focused as ILogical)?.FindLogicalAncestorOfType<VBMenuBar>(includeSelf: true) is { } bar ? bar.focusBeforeMenu : focused;

    // #7387, oracle PR #7396 (1218c, kmt and kmn): in VB6, after Escape, keys go back to the text box or to
    // the form with no focused control. Mouse dismissal and choosing an item use the same close path by inference.
    // Avalonia 12.1.6 AccessKeyHandler.cs:197 saves focus on Alt, :209-211 restores it on a second Alt,
    // and :291-294 only hides the access keys. Restore here without intercepting Avalonia's Alt handling.
    public override void Close()
    {
        if (!IsOpen)
            return;

        // For all of it: Avalonia gives the focus back itself while the popup of a chosen item closes.
        closing = true;
        try
        {
            CloseAndRestore();
        }
        finally
        {
            closing = false;
            Forget();
        }
    }

    private void CloseAndRestore()
    {
        var focusManager = TopLevel.GetTopLevel(this)?.FocusManager;
        var restore = focusBeforeMenu;
        var hadFocus = OwnsFocus(focusManager?.GetFocusedElement());
        base.Close();

        if (hadFocus && !IsOpen && focusManager is not null
            && (focusManager.GetFocusedElement() is not { } focused || OwnsFocus(focused)))
        {
            if (restore is null)
                focusManager.Focus(null, NavigationMethod.Unspecified, KeyModifiers.None);
            else
                restore.Focus();
        }
        DrawSelection(restore, false);
    }

    // A menu opened by mouse takes two Escapes, as one opened from the keyboard does (#8065, measured): the first closes its popup and leaves
    // the bar with the keys. Avalonia closes both at once, so a second Escape pressed the form's Cancel button.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is MenuItem { IsSubMenuOpen: true } item
            && Items.Contains(item))
        {
            item.Close();
            e.Handled = true;
        }
    }

    internal double ItemWidth(Control item, string? caption = null)
    {
        var text = VBCaption.Parse(caption ?? (item as MenuItem)?.Header as string ?? "").Shown;
        var typeface = new Typeface(FontFamily, FontStyle, FontWeight);
        var width = MenuBarLayout.MeasureCaption is { } measure ? measure(text)
            : OperatingSystem.IsWindows() ? ToolbarCaptionMetrics.Measure(text, typeface, FontSize)
            : new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, FontSize, Brushes.Black).WidthIncludingTrailingWhitespace;
        return width + 14;
    }

    internal int RowCount(Control? changed = null, bool? visible = null, string? caption = null,
        Control? added = null, int position = -1, Menu? source = null, double? width = null)
    {
        var items = (source ?? this).Items.OfType<Control>().ToList();
        if (added is not null) items.Insert(position < 0 ? items.Count : position, added);
        var widths = items.Where(item => ReferenceEquals(item, changed) ? visible ?? item.IsVisible : item.IsVisible)
            .Select(item => ItemWidth(item, ReferenceEquals(item, changed) ? caption : null));
        return MenuBarLayout.Rows(widths, width ?? clientWidth).Length;
    }

    internal void PrepareItem(Control item)
    {
        item.Width = ItemWidth(item);
        item.Height = 19;
        item.MinHeight = 0;
        item.UseLayoutRounding = false;
        if (item is MenuItem menu)
        {
            // The caption starts 7 px in, as VB6's does. The 7 px on its right stay inside the item for the text itself:
            // Skia draws a caption a pixel or two wider than GDI measures it, and at 150% a right padding clipped the
            // last letter of every caption (seen live on #4978's review).
            menu.Padding = new Thickness(7, 0, 0, 0);
            menu.FontFamily = FontFamily;
            menu.FontSize = FontSize;
            menu.FontStyle = FontStyle;
            menu.FontWeight = FontWeight;
        }
    }

    internal void Refresh() => Rewrap(clientWidth);

    internal void Rewrap(double width)
    {
        clientWidth = width;
        foreach (var item in Items.OfType<Control>()) PrepareItem(item);
        AppliedRows = RowCount();
        Height = Math.Max(20, MenuBarLayout.Height(AppliedRows));
        InvalidateMeasure();
    }

    internal static void Initialize(Control host, Menu menu, bool insideClient = false)
    {
        if (menu is not VBMenuBar bar) return;
        // #7154: the MDI bar shares the ordinary form's measured colour by inference.
        bar[!BackgroundProperty] = new DynamicResourceExtension("VBSystemColor.MenuBarThemed");
        bar.Rewrap(host.Width);
        var extra = bar.IsVisible ? bar.Height - VBLoader.MenuBarHeight : 0;
        if (!insideClient)
        {
            if (host is Window window) FormFrame.ChangeMenuHeight(window, extra);
            host.Height += extra;
            // The window's size is HexIDE's, and stays so through Windows' rounding of it (#4995).
            if (host is Window sized) FormFrame.RememberWindowSize(sized, true, host.Height);
        }
        host.PropertyChanged += (_, change) =>
        {
            if (change.Property != WidthProperty) return;
            // #7495: the MDI layout wraps the bar once, at Show. A width the user drags to is put back.
            if (host is VBFormRuntime { Context.MdiLayout.HasRightPictureBox: true }) return;
            var before = bar.Height;
            bar.Rewrap(host.Width);
            if (!insideClient && host is Window form && bar.IsVisible)
                FormFrame.ChangeMenuHeight(form, bar.Height - before);
        };
    }

    private sealed class RowsPanel(VBMenuBar bar) : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (var child in Children) child.Measure(new Size(child.Width, 19));
            return new Size(bar.clientWidth, bar.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double x = 0, y = 0;
            var count = 0;
            foreach (var child in Children.Where(child => child.IsVisible))
            {
                if (count > 0 && x + child.Width > bar.clientWidth - 7)
                {
                    x = 0;
                    y += 19;
                    count = 0;
                }
                child.Arrange(new Rect(x, y, child.Width, 19));
                x += child.Width;
                count++;
            }
            return finalSize;
        }
    }
}
