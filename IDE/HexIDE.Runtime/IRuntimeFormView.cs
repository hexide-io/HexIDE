using System;
using Avalonia.Controls;

namespace HexIDE.Runtime;

// Operations a form's controls and program share between native windows and MDI child frames.
internal interface IRuntimeFormView : IFormView
{
    Control? ActiveControl { get; }
    void ControlFocused(Control control);
    void BlurControl();
    void RestoreControlFocus();
    IDisposable? ResizeOnce();

    Window? NativeWindow => null;
    void ShowModalForm(Window? owner) => ShowForm();
    void ClearModalOwner() { }
}
