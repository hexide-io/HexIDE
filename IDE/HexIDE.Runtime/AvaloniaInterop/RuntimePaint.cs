using System.Linq;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.AvaloniaInterop;

// #991: console Paint timings in the drawing-methods oracle. Only Refresh discards window drawing;
// native exposure by another application deliberately neither discards it nor raises Paint.
internal static class RuntimePaint
{
    internal static readonly EventClass PaintEvent = new("Paint");
    internal static readonly EventClass ResizeEvent = new("Resize");
    internal const string OwnPaint = "UserControl_Paint";

    internal static IFormView? Form(Control control) => FormRoot.View(control)
        ?? control.GetLogicalAncestors().OfType<IFormView>().FirstOrDefault();

    internal static void Raise(Control control)
    {
        (control as VBUserControl)?.TakePainted();
        if (RuntimeDrawing.Of(control) is not { AutoRedraw: false })
            return;
        if (control is VBUserControl own)
        {
            own.ExecuteSub(OwnPaint);
            return;
        }
        if (FormRoot.View(control) is { } view)
        {
            if (!view.Context.IsMdiForm)
                view.Context.ExecuteSub("Form_Paint");
        }
        else
            control.ExecuteSub(PaintEvent);
    }

    internal static void Post(Control control) => Dispatcher.UIThread.Post(() =>
    {
        if (Form(control) is { IsShown: true } && VBVisibility.Get(control))
            Raise(control);
    }, DispatcherPriority.Background);

    internal static void PostForm(VBWindowContext context, bool includePictures) => Dispatcher.UIThread.Post(() =>
    {
        if (context.Window is not { } window || FormRoot.View(window) is not { IsShown: true })
            return;
        Raise(window);
        if (includePictures)
            foreach (var surface in window.GetLogicalDescendants().OfType<Control>().Where(c => c is VBPictureBox or VBUserControl).ToList())
                if (VBVisibility.Get(surface))
                    Raise(surface);
    }, DispatcherPriority.Background);
}
