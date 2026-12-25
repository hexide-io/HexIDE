using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// <c>Refresh</c> on the intrinsic controls (#8259). Every rule here is measured: docs/vb6-fidelity-oracle/refresh-on-each-control.md,
/// and the-filesystem-controls-at-run-time.md for the three that read the disk again.
/// </summary>
internal static class ControlRefresh
{
    private static readonly HashSet<string> Kinds = new(System.StringComparer.OrdinalIgnoreCase)
    {
        "Label", "TextBox", "CommandButton", "CheckBox", "OptionButton", "Frame", "ListBox", "ComboBox", "HScrollBar", "VScrollBar",
        "Image", "Shape", "Line", "DriveListBox", "DirListBox", "FileListBox",
    };

    // A Paint handler that calls Refresh goes this deep and no deeper. The Refresh in the last one raises nothing, and gives no
    // error (measured).
    private const int DeepestPaint = 31;

    internal static bool Takes(Control control) => Kinds.Contains(VB6BuiltIns.ControlTypeName(control));

    /// <summary>
    /// Draws the control again. The control raises nothing, but for a DriveListBox whose drive has gone. One with no window or
    /// background of its own is part of its container's picture, so the container's Paint runs, to its end, before the next statement.
    /// </summary>
    internal static void Refresh(Control control)
    {
        // These read the disk again whether they show or not.
        if (control is VBFileSystemListBox list)
            list.ReadAgain();
        else if (control is VBDriveListBox drives)
            drives.ReadAgain();
        if (!Shows(control))
            return;
        control.InvalidateVisual();
        if (control is VBImage or VBShape or VBLine or VBLabel { BackStyle: BackStyles.Transparent }
            && Container(control) is { } container && PaintsUnderWay(container) < DeepestPaint)
            RuntimePaint.Raise(container);
    }

    // Hidden by its own Visible, by its container's, or because its form isn't shown: VB6 does nothing, and raises no error.
    private static bool Shows(Control control) => RuntimePaint.Form(control) is { IsShown: true }
        && VBVisibility.Get(control)
        && control.GetLogicalAncestors().OfType<Control>().TakeWhile(c => FormRoot.View(c) is null).All(VBVisibility.Get);

    private static int PaintsUnderWay(Control container) => RuntimePaint.Form(container)?.Context.Events.Depth(
        (FormRoot.View(container) is null ? VBProps.GetName(container) : "Form") + "_Paint") ?? 0;

    // The nearest thing around it that a program can draw on, or a Frame, whose Paint VB6 doesn't raise.
    private static Control? Container(Control control) => control.GetLogicalAncestors().OfType<Control>()
        .FirstOrDefault(c => FormRoot.View(c) is not null || c is VBPictureBox or VBFrame or VBSSTab or VBUserControl);
}
