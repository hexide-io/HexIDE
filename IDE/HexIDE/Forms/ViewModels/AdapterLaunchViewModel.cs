using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Forms.ViewModels;

/// <summary>
/// Asks whether a launch file may start the program it names (<see cref="DebugLaunchGate"/>, #1209): the program, each of its
/// arguments, the folder it runs in and the environment it is given, all in full. When code from outside this computer is
/// asked about as well, it is listed here too, so the person answers one question.
/// </summary>
internal sealed partial class AdapterLaunchViewModel : ObservableObject, IDialog, ISecurityPrompt
{
    /// <param name="command">What would start.</param>
    /// <param name="changed">Whether another command was agreed to for this launch file.</param>
    /// <param name="code">The code from outside this computer that a Yes also allows, or null for none.</param>
    public AdapterLaunchViewModel(AdapterCommand command, bool changed, CodeTrustQuestion? code, ILocalizationService localization)
    {
        Title = localization.GetString("Str.AdapterLaunch.Title");
        Prompt = localization.GetString(changed ? "Str.AdapterLaunch.Changed" : "Str.AdapterLaunch.New");
        LaunchFile = CodeTrust.Whole(command.LaunchFile);
        Executable = CodeTrust.Whole(command.Executable);
        ExecutableNote = NoteOn(command.ExecutableLead);
        Arguments = [.. command.Arguments.Select(argument => new PrivateText($"\"{CodeTrust.Whole(argument)}\""))];
        ArgumentsHeading = string.Format(localization.GetString("Str.AdapterLaunch.Arguments"), Arguments.Count);
        WorkingDirectory = CodeTrust.Whole(command.WorkingDirectory);
        WorkingDirectoryNote = NoteOn(command.WorkingDirectoryLead);
        var removed = localization.GetString("Str.AdapterLaunch.Removed");
        Environment = [.. command.Environment.Select(variable =>
            new AdapterLaunchVariable(CodeTrust.Whole(variable.Key), new PrivateText(variable.Value is { } value ? $"\"{CodeTrust.Whole(value)}\"" : removed)))];
        EnvironmentHeading = string.Format(localization.GetString("Str.AdapterLaunch.Environment"), Environment.Count);
        Code = code?.Files;
        RemovesMark = code is { RemovesMark: true } ? localization.GetString("Str.CodeTrust.RemovesMark") : null;

        string? NoteOn(PathLead lead) => lead switch
        {
            PathLead.Elsewhere => localization.GetString("Str.AdapterLaunch.Elsewhere"),
            PathLead.Unknown => localization.GetString("Str.AdapterLaunch.Unknown"),
            _ => null,
        };
    }

    public string Title { get; }
    public string Prompt { get; }
    public string LaunchFile { get; }
    public string Executable { get; }

    /// <summary>That the program is on another computer, or that HexIDE can't tell; null when it is on this one.</summary>
    public string? ExecutableNote { get; }

    /// <summary>Each argument in quotes, so an empty one, or one with spaces at its end, can be seen.</summary>
    public IReadOnlyList<PrivateText> Arguments { get; }

    /// <summary>What the list is, with how many are in it: it scrolls, and the count says there is more below.</summary>
    public string ArgumentsHeading { get; }

    public bool HasArguments => Arguments.Count > 0;
    public string WorkingDirectory { get; }

    /// <inheritdoc cref="ExecutableNote"/>
    public string? WorkingDirectoryNote { get; }

    public IReadOnlyList<AdapterLaunchVariable> Environment { get; }

    /// <inheritdoc cref="ArgumentsHeading"/>
    public string EnvironmentHeading { get; }

    public bool HasEnvironment => Environment.Count > 0;

    /// <summary>The files from outside this computer that a Yes also allows, one to a line, as the question before F5 lists them.</summary>
    public string? Code { get; }

    /// <summary>That a Yes also unblocks those files, or null when it unblocks none.</summary>
    public string? RemovesMark { get; }

    public bool CanResize => true;
    public bool Agreed { get; private set; }
    public event Action<bool>? CloseRequested;

    [RelayCommand] private void Yes()
    {
        Agreed = true;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand] private void No()
    {
        Agreed = false;
        CloseRequested?.Invoke(false);
    }
}

/// <summary>One environment variable the adapter is started with. Its value can be a secret.</summary>
internal sealed record AdapterLaunchVariable(string Name, PrivateText Value);

/// <summary>
/// Text a person is shown and an automation reply or a log mustn't hold. It reads as nothing but that, wherever it is
/// printed, so a dump of the object holding it can't give it away. The automation tools list no member of one, and the control
/// showing it is marked <see cref="HexIDE.Automation.AutomationGuard.IsPrivateProperty"/>.
/// </summary>
internal sealed class PrivateText(string shown)
{
    public string Shown { get; } = shown;

    public override string ToString() => "(not given to tools)";
}
