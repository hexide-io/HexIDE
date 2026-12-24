using System;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Running;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// A menu's members as a program reads and writes them (#1126). Measured on vb6.exe, native and p-code agreeing (the
/// oracle's "Menus at run time, and the menu bar"):
/// <list type="bullet">
/// <item>Caption reads as a String with its ampersand, and Checked, Enabled and Visible as Booleans. Checked takes any
/// number, as True when it is not 0.</item>
/// <item>Checked set to True on a menu with sub-items, on a separator, or on a menu on the bar itself is 387, "'Checked' property
/// can't be set on this control". So is a separator's Enabled set to False, and it reads True. The value each already has is
/// taken without an error.</item>
/// <item>A Caption of "-" on an item is 395, "Cannot use separator bar as menu name for this control". A separator takes
/// a new caption and becomes an item, which HexIDE refuses as not implemented.</item>
/// <item>Hiding the last visible menu under a menu is 387, "'Visible' property can't be set on this control", whether
/// that last one is an item or a separator. A top-level menu can be hidden.</item>
/// <item>Left is not a member: vb6.exe refuses <c>mnuNew.Left</c> when it compiles. HexIDE refuses a member a menu
/// doesn't have when the statement runs. Tag is a member, as on any control, and WindowList reads False.</item>
/// </list>
/// </summary>
internal static class MenuMembers
{
    private static VBRunTimeException CantSet(string property) =>
        new(new VBStandardError(387, $"'{property}' property can't be set on this control"));

    private static readonly VBStandardError SeparatorAsName = new(395, "Cannot use separator bar as menu name for this control");

    // An MDI menu can be on the shared bar or off the visual tree, while its members still belong to its own form.
    internal static VBWindowContext? MdiOwner(Control menu) =>
        FormControls.TryOf(menu, out var controls)
        && FormRoot.View(controls.Form?.FormWindow)?.Context is { } owner
        && (owner.IsMdiForm || owner.Window is MdiChildFrame) ? owner : null;

    public static bool IsMenu(Control control) => control is VBMenu or VBMenuSeparator;

    /// <summary>
    /// A menu's own member, read: true with its value, false for a member a menu does not have, null for one the shared
    /// bindings read (Enabled, Visible and Tag).
    /// </summary>
    public static bool? TryGet(Control menu, PropertyClass property, out Vb6Value value)
    {
        value = default;
        if (ReferenceEquals(property, VBProperties.CaptionProperty))
            value = new Vb6Value(menu is VBMenu item ? item.Header as string ?? "" : "-").AsFixedType();
        else if (ReferenceEquals(property, VBProperties.CheckedProperty))
            value = new Vb6Value(menu is VBMenu { Checked: true });
        else if (ReferenceEquals(property, VBProperties.EnabledProperty) && menu is VBMenuSeparator)
            value = new Vb6Value(true);
        else if (ReferenceEquals(property, VBProperties.WindowListProperty))
        {
            CheckWindowListOwner(menu);
            value = new Vb6Value(false);
        }
        else if (IsShared(property))
            return null;
        else
            return false;
        return true;
    }

    /// <summary>A menu's own member, written: as <see cref="TryGet"/>, raising VB6's error for a value it refuses.</summary>
    public static bool? TrySet(Control menu, PropertyClass property, Vb6Value value)
    {
        if (ReferenceEquals(property, VBProperties.CaptionProperty))
        {
            var caption = (string)AvaloniaInteroperability.ConvertForAssignment(property, value)!;
            if (menu is VBMenu item)
            {
                if (caption == "-")
                    throw new VBRunTimeException(SeparatorAsName);
                if (item.Parent is VBMenuBar captionBar)
                    ChangeRows(captionBar, item, caption: caption);
                item.Header = caption;
                if (item.Parent is VBMenuBar updatedBar) updatedBar.PrepareItem(item);
            }
            else if (caption != "-")
                throw new System.NotImplementedException("Giving a menu separator a caption, which makes it an item, is not implemented (#1126)");
            return true;
        }
        if (ReferenceEquals(property, VBProperties.CheckedProperty))
        {
            var isChecked = (bool)AvaloniaInteroperability.ConvertForAssignment(property, value)!;
            if (isChecked && (menu is not VBMenu { ItemCount: 0 } || menu.Parent is Menu))
                throw CantSet("Checked");
            if (menu is VBMenu item)
                item.Checked = isChecked;
            return true;
        }
        if (ReferenceEquals(property, VBProperties.EnabledProperty) && menu is VBMenuSeparator)
            return (bool)AvaloniaInteroperability.ConvertForAssignment(property, value)! ? true : throw CantSet("Enabled");
        if (ReferenceEquals(property, VBProperties.VisibleProperty))
        {
            var visible = (bool)AvaloniaInteroperability.ConvertForAssignment(property, value)!;
            if (!visible && menu.Parent is MenuItem owner && !AnyOtherVisible(owner, menu))
                throw CantSet("Visible");
            if (menu.Parent is Menu bar)
            {
                if (bar is VBMenuBar wrapped) ChangeRows(wrapped, menu, visible);
                else ChangeBar(bar, visible || AnyOtherVisible(bar, menu) ? 1 : 0);
            }
        }
        if (ReferenceEquals(property, VBProperties.WindowListProperty))
        {
            CheckWindowListOwner(menu);
            throw new System.NotImplementedException("Setting a menu's WindowList at run time is not implemented (#1126)");
        }
        if (IsShared(property))
            return null;
        return false;
    }

    private static bool AnyOtherVisible(ItemsControl parent, Control menu) =>
        parent.Items.OfType<Control>().Any(other => !ReferenceEquals(other, menu) && other.IsVisible);

    private static void CheckWindowListOwner(Control menu)
    {
        var owner = MdiOwner(menu) ?? RuntimePaint.Form(menu)?.Context;
        if (owner?.Window is MdiChildFrame)
            throw MDIFormRunRefusal.For("Menu.WindowList (MDI child)");
        if (owner?.IsMdiForm == true)
            throw MDIFormRunRefusal.For("Menu.WindowList (MDI form)");
    }

    private sealed class BarChange
    {
        public int? Pending;
    }

    private static readonly ConditionalWeakTable<Menu, BarChange> barChanges = new();

    // The statement changes the item; the posted message changes the client area (#1140, measured at DoEvents).
    internal static void ChangeBar(Menu bar, int rows)
    {
        if (FormNativeMenu.IsNative(bar)) return;
        CheckRightBoxMenuChange(bar, rows);
        var root = bar.FindLogicalAncestorOfType<IModuleExecutionRoot>();
        var window = bar.FindLogicalAncestorOfType<Window>();
        var change = barChanges.GetOrCreateValue(bar);
        if (change.Pending is not null)
        {
            change.Pending = rows;
            return;
        }
        if (AppliedRows(bar) == rows)
            return;
        var context = root switch
        {
            IRuntimeFormView form => form.Context,
            HostedFormRoot hosted => hosted.Context,
            _ => null
        };
        Task Apply()
        {
            var target = bar is VBMenuBar wrapped ? wrapped.RowCount() : change.Pending ?? rows;
            change.Pending = null;
            if (context?.MdiLayout is not null && context.Program?.ClosingForms == true)
                return Task.CompletedTask;
            var before = AppliedRows(bar);
            if (before == target)
                return Task.CompletedTask;
            CheckRightBoxMenuChange(bar, target);
            var oldHeight = MenuBarLayout.Height(before);
            bar.IsVisible = target > 0;
            if (bar is VBMenuBar updatedBar) updatedBar.Refresh();
            if (window is not null && context?.MdiLayout is null)
            {
                if ((before == 0) != (target == 0))
                    FormFrame.ChangeMenu(window, target > 0);
                var firstRow = before == 0 ? VBLoader.MenuBarHeight : target == 0 ? -VBLoader.MenuBarHeight : 0;
                FormFrame.ChangeMenuHeight(window, MenuBarLayout.Height(target) - oldHeight - firstRow);
            }
            // DockPanel lays the canvas out in the area left below the bar; do not resize the window.
            window?.UpdateLayout();
            if (context?.MdiLayout is { } mdi)
            {
                var alignedResized = mdi.ResizeClient();
                context.ExecuteFormEvent("Resize");
                MdiFormLayout.RaiseResize(alignedResized);
            }
            else
                root?.ExecuteSub("Form_Resize");
            return Task.CompletedTask;
        }
        if (root?.Events is { } events)
        {
            using var posting = events.Posting();
            change.Pending = rows;
            events.Raise("MenuBar", Apply);
        }
        else
            Apply().GetAwaiter().GetResult();
    }

    // A shown bar takes at least one row: a Width change before the message re-wraps a bar whose menus are all hidden to
    // no rows, and it still holds its 20 pixels until the message removes it.
    private static int AppliedRows(Menu bar) =>
        bar.IsVisible ? bar is VBMenuBar wrapped ? Math.Max(1, wrapped.AppliedRows) : 1 : 0;

    internal static void CheckRightBoxMenuChange(Menu bar, int rows)
    {
        if (AppliedRows(bar) != rows && RuntimePaint.Form(bar)?.Context is { MdiLayout: { } layout, Window: Window window } context
            && context.Program?.ClosingForms != true)
            layout.RefuseRightBoxChange(window, "menu bar height");
    }

    internal static void ChangeRows(VBMenuBar bar, Control? changed = null, bool? visible = null,
        string? caption = null, Control? added = null, int position = -1) =>
        ChangeBar(bar, bar.RowCount(changed, visible, caption, added, position));

    internal static bool IsMdiChild(ProjectElements.FormDefinition definition) =>
        IsMdiChild(VBLoader.FormComponentOf(definition));

    internal static bool IsMdiChild(ComponentInstance root)
    {
        // Of a repeated property, VB6 takes the last line it can read (#4096).
        var isChild = false;
        foreach (var property in root.UnknownRawProperties)
            if (property.Name.Equals("MDIChild", StringComparison.OrdinalIgnoreCase))
                foreach (var line in property.Lines)
                    isChild = ReadMdiChild(line) ?? isChild;
        return isChild;
    }

    internal static bool IsMdiChildLine(string line) => ReadMdiChild(line) ?? false;

    private static bool? ReadMdiChild(string line)
    {
        var value = line[(line.IndexOf('=') + 1)..].Split('\'')[0].Trim();
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var child) ? child != 0 : null;
    }

    private static bool IsShared(PropertyClass property) =>
        ReferenceEquals(property, VBProperties.EnabledProperty) || ReferenceEquals(property, VBProperties.VisibleProperty)
                                                                || ReferenceEquals(property, VBProperties.TagProperty);
}
