using System;
using Avalonia.Controls;

namespace HexIDE.Runtime;

// Operations a form's controls and program share between native windows and MDI child frames.
internal interface IRuntimeFormView : IFormView
{
    Control? ActiveControl { get; }
    void ControlFocused(Control control);
    /// <summary>The control with the focus is losing it, to <paramref name="next"/> where that is another of the form's: the form's
    /// ActiveControl is that one already in the LostFocus (measured, #7948).</summary>
    void BlurControl(Control? next = null);
    void RestoreControlFocus();
    IDisposable? ResizeOnce();

    Window? NativeWindow => null;
    void ShowModalForm(Window? owner) => ShowForm();
    void ClearModalOwner() { }
}
