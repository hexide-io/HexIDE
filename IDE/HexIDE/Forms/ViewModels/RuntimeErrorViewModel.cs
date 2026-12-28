using System;
using HexIDE.IDE;
using CommunityToolkit.Mvvm.ComponentModel;

namespace HexIDE.Forms.ViewModels;

public class RuntimeErrorViewModel : ObservableObject, IDialog
{
    public string Title { get; }
    public bool CanResize => false;
    public bool RefusesPersonClose => true;
    public event Action<bool>? CloseRequested;
    public string ErrorText { get; }

    /// <summary>Whether Continue closed the dialog.</summary>
    public bool Continues { get; private set; }

    /// <summary>Whether the program goes on as the dialog closes, so the IDE doesn't come to the front over it.</summary>
    public bool ProgramGoesOn { get; private set; }

    private readonly bool canDebug;
    private readonly bool canContinue;

    /// <param name="canDebug">Whether Debug can break at the statement that raised the error: true while the program is
    /// halted there, with the procedure still live (#1011).</param>
    /// <param name="canContinue">Whether Continue can let the program go on, as a debugger from outside can (#8922). HexIDE's own engine
    /// never offers it, as VB6 doesn't.</param>
    /// <param name="title">Whose error it is, for one that HexIDE only passes on; null for HexIDE's own name.</param>
    public RuntimeErrorViewModel(string errorText, bool canDebug = false, bool canContinue = false, string? title = null)
    {
        ErrorText = errorText;
        this.canDebug = canDebug;
        this.canContinue = canContinue;
        Title = title ?? HexIDE.IDE.Distribution.DisplayName;
    }

    public void Continue()
    {
        Continues = true;
        Pass();
    }

    /// <summary>Closes the dialog without an answer, as the program has gone on or ended by itself (#8922).</summary>
    public void Pass()
    {
        ProgramGoesOn = true;
        CloseRequested?.Invoke(false);
    }

    /// <summary>Closes the dialog answering true, which is how whoever showed it knows to end the run (#600).</summary>
    public void End()
    {
        CloseRequested?.Invoke(true);
    }

    public void Debug()
    {
        CloseRequested?.Invoke(false);
    }

    public void Help()
    {
        CloseRequested?.Invoke(false);
    }

    // Avalonia pairs a method bound as a command with Can{Name} only when it takes one object parameter.
    // These took none, so none was ever consulted and all four buttons were enabled (#594).
    public bool CanContinue(object? parameter) => canContinue;
    public bool CanEnd(object? parameter) => true;
    public bool CanDebug(object? parameter) => canDebug;
    public bool CanHelp(object? parameter) => false;
}