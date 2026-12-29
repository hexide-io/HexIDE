using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.IDE;

namespace HexIDE.Tests.Automation;

/// <summary>
/// The automation tools refuse to answer a security prompt or widen a security grant only where one is marked, so a mark
/// someone forgets on the next dialog or setting is a hole. These fail closed: a new dialog, a new safe-by-default
/// question, a new setting a trust decision reads, or a grant's control without its mark fails the build until it is
/// marked or listed here with a reason (#6996).
/// </summary>
public class SecurityInventoryTests
{
    // Dialogs that ask no security question, each with why. A new dialog is in neither this list nor ISecurityPrompt's
    // implementers until someone decides which it is.
    private static readonly Dictionary<string, string> NotSecurityPrompts = new()
    {
        ["AddProcedureViewModel"] = "names a new procedure in the open module",
        ["AddWatchDialogViewModel"] = "adds a watch expression",
        ["AddinNotLoadedNoticeViewModel"] = "says which add-ins weren't loaded, and why; it grants nothing",
        ["AddinRevokedNoticeViewModel"] = "tells the person an add-in was revoked; it grants nothing",
        ["ChooseRunnerViewModel"] = "picks which installed runner starts the project; a downloaded project's code is still asked about by Run",
        ["ComponentsViewModel"] = "edits the project's component list; whether hosting a control's native code needs a consent is #6995's question",
        ["ExportPreviewDialogViewModel"] = "previews an export",
        ["FileConflictViewModel"] = "chooses between two versions of a file the person is editing",
        ["FindReplaceViewModel"] = "finds and replaces text",
        ["LanguageRevertGateViewModel"] = "keeps or reverts a display language change",
        ["MakeProjectGroupViewModel"] = "chooses which projects a group make builds; where each program goes is asked about separately",
        ["NewProjectViewModel"] = "chooses a template for a new project",
        ["OptionsViewModel"] = "the Options dialog; its grants are marked control by control",
        ["PrintScopeViewModel"] = "chooses the source and line numbers for a PDF before the save picker asks for a destination",
        ["PrintSetupViewModel"] = "sets PDF page defaults for the session",
        ["ProcedureAttributesViewModel"] = "edits a procedure's attributes",
        ["ProjectPropertiesViewModel"] = "edits the project's properties",
        ["QuickWatchDialogViewModel"] = "shows an expression's value and offers to watch it",
        ["RecoveryDialogViewModel"] = "restores or discards recovered edits",
        ["ReferencesViewModel"] = "edits the project's references; no code runs on choosing one",
        ["RuntimeErrorViewModel"] = "reports a running program's error",
        ["SaveChangesViewModel"] = "saves or discards unsaved edits",
        ["TrustChainViewModel"] = "shows an add-in's trust chain; it answers nothing",
        ["MenuEditorViewModel"] = "edits a form's menus",
    };

    private static IEnumerable<Type> Dialogs() =>
        new[] { typeof(IDialog).Assembly, typeof(OptionsViewModel).Assembly, typeof(HexIDE.AIChat.Views.ChatMessageViewModel).Assembly }
            .Distinct()
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IDialog).IsAssignableFrom(type));

    [Fact]
    public void Every_dialog_is_a_security_prompt_or_listed_with_the_reason_it_is_not()
    {
        var undecided = Dialogs()
            .Where(type => !typeof(ISecurityPrompt).IsAssignableFrom(type) && !NotSecurityPrompts.ContainsKey(type.Name))
            .Select(type => type.FullName)
            .ToList();

        undecided.Should().BeEmpty("a dialog that asks a security question implements ISecurityPrompt, so automation can't "
                                   + "answer it; one that doesn't is listed in NotSecurityPrompts with why");
    }

    [Fact]
    public void The_list_of_dialogs_that_are_not_prompts_names_only_real_unmarked_dialogs()
    {
        var dialogs = Dialogs().ToDictionary(type => type.Name);

        NotSecurityPrompts.Keys.Where(name => !dialogs.ContainsKey(name)).Should().BeEmpty("a listed dialog was renamed or removed");
        NotSecurityPrompts.Keys.Where(name => dialogs.TryGetValue(name, out var type) && typeof(ISecurityPrompt).IsAssignableFrom(type))
            .Should().BeEmpty("a marked dialog needs no reason for not being one");
    }

    [Theory]
    [InlineData(typeof(HexIDE.Forms.ViewModels.AddinConsentDialogViewModel))]
    [InlineData(typeof(HexIDE.Forms.ViewModels.WorkspaceArtifactConsentViewModel))]
    [InlineData(typeof(HexIDE.AIChat.Views.ChatMessageViewModel))]
    [InlineData(typeof(HexIDE.Forms.ViewModels.LanguageServerLaunchViewModel))]
    [InlineData(typeof(HexIDE.Forms.ViewModels.ProgramPlacesViewModel))]
    [InlineData(typeof(HexIDE.Forms.ViewModels.AdapterLaunchViewModel))]
    public void The_consents_are_marked(Type prompt) =>
        typeof(ISecurityPrompt).IsAssignableFrom(prompt).Should().BeTrue();

    // A question that defaults to No guards something. These are the ones that guard a file, not a grant.
    private static readonly (string File, string Mark, string Why)[] NotSecurityQuestions =
    [
        ("IDE/HexIDE/IDE/Vb6ToolchainService.cs", "Str.FilePicker.ReplaceExisting", "replaces a program the person made"),
        ("IDE/HexIDE/Projects/ProjectService.cs", "Str.FilePicker.ReplaceExisting", "replaces a file the person chose"),
        ("IDE/HexIDE/Projects/ProjectService.SharedFiles.cs", "SharedQuestion", "a file another project shares changed"),
        ("IDE/HexIDE/Projects/ProjectService.cs", "Str.Tool.ProtocolInspector.ReplaceFiles", "replaces files Make or Save As writes"),
        ("IDE/HexIDE/Tools/ProtocolInspector/ProtocolInspectorToolViewModel.cs", "Str.Tool.ProtocolInspector.ReplaceFiles",
            "replaces an exported conversation"),
        ("IDE/HexIDE/VisualDesigner/ViewModels/PropertiesToolViewModel.cs", "Str.Tool.Properties.ReplacePicture", "replaces an exported picture"),
        ("IDE/HexIDE/Projects/ArchiveProjectService.cs", "Str.Archive.DeletePrompt", "deletes a file inside a container"),
        ("IDE/HexIDE/Recovery/RecoveryOffers.cs", "Str.Dialog.Recovery.DiscardConfirm", "discards unsaved work"),
        ("IDE/HexIDE/Tools/TranslationEditor/TranslationEditorViewModel.cs", "Str.TranslationEditor.ResetAllConfirm",
            "removes the person's own translations"),
    ];

    [Fact]
    public void Every_question_that_defaults_to_No_is_a_security_prompt_or_listed()
    {
        var root = RepoTree.Root();
        var unmarked = new List<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "IDE"), "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("Tests/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal)
                || relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("HexIDE.Runtime/", StringComparison.Ordinal))
                continue;   // the runtime's MsgBox defaults are a running program's, not the IDE's questions
            var text = File.ReadAllText(file);
            foreach (Match statement in Regex.Matches(text, @"[^;{}]*MessageBoxLayout\.SecondButtonDefault[^;]*;"))
            {
                if (statement.Value.Contains("MessageBoxLayout.SecurityPrompt", StringComparison.Ordinal)
                    || relative.EndsWith("WindowManager.cs", StringComparison.Ordinal))
                    continue;
                if (!NotSecurityQuestions.Any(entry => entry.File == relative && statement.Value.Contains(entry.Mark, StringComparison.Ordinal)))
                    unmarked.Add(relative + ": " + statement.Value.Trim().Split('\n')[0]);
            }
        }

        unmarked.Should().BeEmpty("a question that defaults to No and keeps a consent passes MessageBoxLayout.SecurityPrompt, "
                                  + "so automation can't answer it; one that guards only a file is listed with why");
    }

    // Each throws something away for good, or writes over a file, so Enter must mean No (#8511).
    [Fact]
    public void Every_question_listed_there_defaults_to_No()
    {
        var root = RepoTree.Root();
        NotSecurityQuestions.Where(entry => !Regex.Matches(File.ReadAllText(Path.Combine(root, entry.File)),
                    @"[^;{}]*MessageBoxLayout\.SecondButtonDefault[^;]*;")
                .Any(statement => statement.Value.Contains(entry.Mark, StringComparison.Ordinal)))
            .Should().BeEmpty();
    }

    [Fact]
    public void The_kept_consents_are_asked_as_security_prompts()
    {
        var root = RepoTree.Root();
        foreach (var file in new[] { "IDE/HexIDE/Projects/NetworkOutputConsent.cs", "IDE/HexIDE/Projects/ProjectService.OutsideSaves.cs", "IDE/HexIDE/IDE/CodeTrust.cs" })
            File.ReadAllText(Path.Combine(root, file)).Should().Contain("MessageBoxLayout.SecurityPrompt", file);
    }

    // What a trust decision reads: the add-in registry's checks, Run's code-trust question, the automation grant's route
    // and the server AI Chat tools' policy. Each setting read there widens something when changed.
    private static readonly (string File, string? Within)[] TrustReaders =
    [
        ("IDE/HexIDE/Addins/AddinRegistry.cs", null),
        ("IDE/HexIDE/IDE/CodeTrust.cs", null),
        ("IDE/HexIDE.Core/Lsp/ServerChatTools.cs", null),
        ("IDE/HexIDE.Desktop/DesktopStartup.cs", "AutomationLaunch.RouteFor("),
    ];

    [Fact]
    public void Every_setting_a_trust_decision_reads_is_marked_as_a_grant()
    {
        var root = RepoTree.Root();
        var settings = typeof(ISettingsService).GetProperties().ToDictionary(property => property.Name);
        var read = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (file, within) in TrustReaders)
        {
            var text = File.ReadAllText(Path.Combine(root, file));
            if (within is not null)
            {
                var at = text.IndexOf(within, StringComparison.Ordinal);
                at.Should().BeGreaterThan(-1, "{0} reads the automation route through {1}", file, within);
                text = text[at..text.IndexOf(';', at)];
            }
            foreach (Match access in Regex.Matches(text, @"\b\w*[Ss]ettings(?:Service)?\??\.(\w+)"))
                if (settings.ContainsKey(access.Groups[1].Value))
                    read.Add(access.Groups[1].Value);
        }

        read.Should().Contain(["LoadUnsignedAddins", "RevocationListUrl", "StartAutomation", "ServerChatTools"]);
        read.Where(name => settings[name].GetCustomAttribute<SecurityGrantAttribute>() is null).Should()
            .BeEmpty("a setting a trust decision reads carries [SecurityGrant] on ISettingsService");
    }

    [Fact]
    public void An_options_page_property_for_a_granting_setting_is_marked_the_same_way()
    {
        var grants = typeof(ISettingsService).GetProperties()
            .Where(property => property.GetCustomAttribute<SecurityGrantAttribute>() is not null)
            .ToDictionary(property => property.Name, property => property.GetCustomAttribute<SecurityGrantAttribute>()!);
        var pages = typeof(OptionsViewModel).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false } && typeof(IOptionsPage).IsAssignableFrom(type));
        var unmarked = new List<string>();
        foreach (var page in pages)
            foreach (var property in page.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!grants.TryGetValue(property.Name, out var setting))
                    continue;
                var mark = property.GetCustomAttribute<SecurityGrantAttribute>();
                if (mark is null || mark.HasDirection != setting.HasDirection || !Equals(mark.WidensTo, setting.WidensTo))
                    unmarked.Add(page.Name + "." + property.Name);
            }

        unmarked.Should().BeEmpty("an Options page's copy of a granting setting carries the setting's [SecurityGrant]");
    }

    [Fact]
    public void Every_control_bound_to_a_grant_is_marked_and_every_mark_is_on_one()
    {
        var root = RepoTree.Root();
        var owners = typeof(OptionsViewModel).Assembly.GetTypes()
            .Select(type => (type, members: type.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(member => member.GetCustomAttribute<SecurityGrantAttribute>() is not null)
                .Select(member => member is MethodInfo ? member.Name + "Command" : member.Name)
                .ToList()))
            .Where(owner => owner.members.Count > 0)
            .ToList();
        owners.Select(owner => owner.type.Name).Should().Contain(["EnvironmentGeneralPageViewModel", "DeveloperPageViewModel",
            "ServerChatToolsRow", "AddinOptionsPageViewModel"]);

        var views = Directory.EnumerateFiles(Path.Combine(root, "IDE", "HexIDE"), "*.axaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Select(file => (file, text: File.ReadAllText(file)))
            .ToList();
        var problems = new List<string>();
        var guardedSeen = 0;
        foreach (var (type, members) in owners)
        {
            var typed = views.Where(view => view.text.Contains(":" + type.Name + "\"", StringComparison.Ordinal)).ToList();
            foreach (var member in members)
            {
                var tags = typed.SelectMany(view => Regex.Matches(view.text, @"<[\w:.]+\s[^<>]*\{CompiledBinding " + member + @"[\s},][^<>]*>")
                    .Select(tag => (view.file, tag.Value))).ToList();
                if (tags.Count == 0)
                    problems.Add($"{type.Name}.{member} is bound by no view");
                foreach (var (file, tag) in tags)
                    if (!tag.Contains("AutomationGuard.IsSecurityGrant=\"True\"", StringComparison.Ordinal))
                        problems.Add($"{Path.GetFileName(file)}: the control bound to {member} lacks AutomationGuard.IsSecurityGrant");
                    else
                        guardedSeen++;
            }
        }
        var marks = views.Sum(view => Regex.Matches(view.text, "AutomationGuard\\.IsSecurityGrant=\"True\"").Count);

        problems.Should().BeEmpty();
        marks.Should().Be(guardedSeen, "every AutomationGuard mark sits on a control bound to a [SecurityGrant] member");
    }
}
