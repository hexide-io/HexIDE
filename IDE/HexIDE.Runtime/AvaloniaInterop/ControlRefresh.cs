using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// <c>Refresh</c> on the intrinsic controls that only draw themselves (#8259). Every rule here is measured:
/// docs/vb6-fidelity-oracle/refresh-on-each-control.md.
/// </summary>
/// <remarks>
/// A DriveListBox, a DirListBox and a FileListBox read the disk again as well, which isn't measured, so they go on refusing.
/// </remarks>
internal static class ControlRefresh
{
    private static readonly HashSet<string> Kinds = new(System.StringComparer.OrdinalIgnoreCase)
    {
        "Label", "TextBox", "CommandButton", "CheckBox", "OptionButton", "Frame", "ListBox", "ComboBox", "HScrollBar", "VScrollBar",
        "Image", "Shape", "Line",
    };

    // A Paint handler that calls Refresh goes this deep and no deeper. The Refresh in the last one raises nothing, and gives no
    // error (measured).
    private const int DeepestPaint = 31;

    internal static bool Takes(Control control) => Kinds.Contains(VB6BuiltIns.ControlTypeName(control));

    /// <summary>
    /// Draws the control again. The control raises nothing. One with no window or background of its own is part of its
    /// container's picture, so the container's Paint runs, to its end, before the next statement.
    /// </summary>
    internal static void Refresh(Control control)
    {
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
