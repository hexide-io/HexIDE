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
    /// <summary>The control whose GotFocus has been raised, and no LostFocus since.</summary>
    Control? FocusedControl { get; }
    /// <summary>The focus has gone to <paramref name="control"/>, or to none: ActiveControl names it at once, and
    /// <see cref="AvaloniaInterop.UserControlFocus"/> raises the events. False while another form is the active one, as they come once
    /// this one is.</summary>
    bool FocusMoved(Control? control);
    IDisposable? ResizeOnce();

    Window? NativeWindow => null;
    void ShowModalForm(Window? owner) => ShowForm();
    void ClearModalOwner() { }
}
