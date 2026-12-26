using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Tests.Infrastructure;
using static HexIDE.Tests.Projects.HeldOuterLineFormSaveTests;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A designer file whose <c>Begin</c> or <c>BeginProperty</c> is still open where its code begins, or where the file ends. Read on,
/// the open block took the code for its own lines, and a save wrote the file without it. VB6 SP6 refuses each of the forms marked
/// measured here (native and p-code, 2026-12-25); the others follow the same rule.
/// </summary>
public sealed class UnclosedDesignerTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("hexide-unclosed-");

    public void Dispose() => directory.Delete(recursive: true);

    private const string Button = "Begin VB.CommandButton Command1\r\nCaption = \"One\"\r\nEnd\r\n";
    private const string Code = "Option Explicit\r\nPrivate Sub A()\r\n    End\r\nEnd Sub\r\nPublic Sub B()\r\nEnd Sub\r\n";

    private static string Attributes(string name) => $"Attribute VB_Name = \"{name}\"\r\nAttribute VB_Exposed = False\r\n";

    private static string Whole(string root, string name) =>
        $"VERSION 5.00\r\nBegin VB.{root} {name}\r\n"
        + "Begin VB.Frame Frame1\r\nBegin VB.Frame Frame2\r\n" + Button + "End\r\nEnd\r\n"
        + "Begin VB.Label Label1\r\nBeginProperty Font\r\nName = \"Arial\"\r\nEndProperty\r\nEnd\r\n"
        + "End\r\n" + Attributes(name) + Code;

    // Each way to break Whole.
    private static string Break(string whole, string how)
    {
        int At(string text) => whole.IndexOf(text, StringComparison.Ordinal);
        string Marked(string text, string mine, string theirs) =>
            whole.Replace(text, $"<<<<<<< HEAD\r\n{mine}=======\r\n{theirs}>>>>>>> other\r\n");
        string Without(string before, string line) => whole.Remove(At(before) + before.Length, line.Length);
        return how switch
        {
            "whole" => whole,
            "a control's End" => Without("Caption = \"One\"\r\n", "End\r\n"),                            // measured
            "a nested frame's End" => Without(Button, "End\r\n"),
            "the root's End" => Without("EndProperty\r\nEnd\r\n", "End\r\n"),                             // measured
            "an EndProperty" => Without("Name = \"Arial\"\r\n", "EndProperty\r\n"),
            "no Attribute lines either" => Without("Caption = \"One\"\r\n", "End\r\n").Replace(whole[At("Attribute")..At("Option")], ""),
            "no Attribute lines, and a Type first" => Without("EndProperty\r\nEnd\r\n", "End\r\n")
                .Replace(whole[At("Attribute")..At("Option")], "").Replace("Option Explicit\r\n", "Option Explicit\r\nPrivate Type T\r\nn As Long\r\nEnd Type\r\n"),
            "git's marks round a property" => Marked("Caption = \"One\"\r\n", "Caption = \"Mine\"\r\n", "Caption = \"Theirs\"\r\n"),
            "git's marks with the base shown" => Marked("Caption = \"One\"\r\n", "Caption = \"Mine\"\r\n||||||| base\r\nCaption = \"One\"\r\n", "Caption = \"Theirs\"\r\n"),
            "git's marks round a control" => Marked(Button, "", Button),
            "git's marks in a property block" => Marked("Name = \"Arial\"\r\n", "Name = \"Mine\"\r\n", "Name = \"Theirs\"\r\n"),
            "git's marks round the root's End" => Marked("EndProperty\r\nEnd\r\nEnd\r\n", "EndProperty\r\nEnd\r\nEnd\r\n", "EndProperty\r\nEnd\r\n' Theirs\r\nEnd\r\n"),
            "<<<<<<< HEAD" or "||||||| base" or ">>>>>>> other" => whole.Replace("Caption", how + "\r\nCaption"),
            "cut in a control" => whole[..(At("Caption = \"One\"") + 4)],                                 // measured
            "cut in a property block" => whole[..At("EndProperty")],
            "cut before the root's End" => whole[..(At("EndProperty\r\nEnd\r\n") + 18)],                  // measured
            _ => throw new ArgumentOutOfRangeException(nameof(how)),
        };
    }

    public static TheoryData<string> Broken =>
    [
        "a control's End", "a nested frame's End", "the root's End", "an EndProperty", "no Attribute lines either",
        "no Attribute lines, and a Type first",
        "git's marks round a property", "git's marks with the base shown", "git's marks round a control",
        "git's marks in a property block", "git's marks round the root's End",
        "<<<<<<< HEAD", "||||||| base", ">>>>>>> other",
        "cut in a control", "cut in a property block", "cut before the root's End",
    ];

    private readonly List<string> told = [];

    private async Task<(ProjectService Service, ProjectDefinition Project)> Open(string member)
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var windows = Substitute.For<IWindowManager>();
        // Keep My Changes, where a save finds a version it couldn't read (#8538).
        windows.ShowDialog(Arg.Any<HexIDE.Forms.ViewModels.FileConflictViewModel>()).Returns(true);
        windows.WhenForAnyArgs(w => w.MessageBox(default!)).Do(call => told.Add(call.ArgAt<string>(0)));
        var (service, manager, _) = CreateService(windows, localization, new EventBus());
        var path = Path.Join(directory.FullName, "P.vbp");
        File.WriteAllText(path, $"Type=Exe\r\n{member}\r\nName=\"P\"\r\n");
        await service.OpenProject(path);
        return (service, manager.LoadedProjects.Single());
    }

    private string Write(string file, string text)
    {
        var path = Path.Join(directory.FullName, file);
        File.WriteAllText(path, text);
        return path;
    }

    [Vb6Format]
    [AvaloniaTheory]
    [MemberData(nameof(Broken))]
    public async Task A_form_is_refused_and_its_file_is_left_alone(string how)
    {
        var text = Break(Whole("Form", "Form1"), how);
        var path = Write("Form1.frm", text);

        var (service, project) = await Open("Form=Form1.frm");

        project.Forms.Should().BeEmpty();
        // Where the next line isn't one a block can hold, the reader says which it was, as VB6 does (#7916).
        told.Should().Contain(message => message.Contains("Str.ProjectLoad.InvalidForm") || message.Contains("Str.ProjectLoad.ParseFailed"));
        await service.SaveProject(project, saveAs: false);
        File.ReadAllText(path).Should().Be(text);
        File.ReadAllText(Path.Join(directory.FullName, "P.vbp")).Should().Contain("Form=Form1.frm");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("whole", Code)]
    // Measured: with one End too many after a button, VB6 loads the form, and then can't compile what follows the early end.
    [InlineData("one End too many", "End\r\n" + "End\r\n")]
    public async Task A_form_whose_blocks_all_close_opens_with_its_code(string how, string before)
    {
        var text = Whole("Form", "Form1");
        Write("Form1.frm", how == "whole" ? text : text.Replace(Button, Button + "End\r\n"));

        var (_, project) = await Open("Form=Form1.frm");

        var code = project.Forms.Single().Code;
        code.Should().EndWith(Code);
        if (how != "whole") code.Should().StartWith("Begin VB.Label Label1").And.Contain(before);
    }

    // A text of the same characters isn't a mark, VB6 reads past a line of ======= alone, and marks outside the blocks are kept,
    // all as before.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Caption = \"One\"", "Caption = \"=======\"", "\"=======\"")]
    [InlineData("Caption = \"One\"", "Caption = \"<<<<<<< HEAD\"", "\"<<<<<<< HEAD\"")]
    [InlineData("Caption = \"One\"", "=======\r\nCaption = \"One\"", "\"One\"")]
    [InlineData("Begin VB.Form Form1", "<<<<<<< HEAD\r\n=======\r\n>>>>>>> other\r\nBegin VB.Form Form1", "<<<<<<< HEAD")]
    [InlineData("Attribute VB_Exposed = False", "<<<<<<< HEAD\r\n=======\r\n>>>>>>> other", ">>>>>>> other")]
    [InlineData("Public Sub B()\r\n", "Public Sub B()\r\n<<<<<<< HEAD\r\n    A\r\n=======\r\n    B\r\n>>>>>>> other\r\n", "<<<<<<< HEAD\r\n    A\r\n=======")]
    public async Task The_same_characters_elsewhere_still_open_and_are_kept(string from, string to, string kept)
    {
        var path = Write("Form1.frm", Whole("Form", "Form1").Replace(from, to));
        var (service, project) = await Open("Form=Form1.frm");

        var form = project.Forms.Single();
        form.UpdateCode(form.Code + "' typed\r\n");
        await service.SaveProject(project, saveAs: false);

        var saved = File.ReadAllText(path);
        saved.Should().Contain(kept).And.EndWith("' typed\r\n");
        if (to.StartsWith("=======", StringComparison.Ordinal)) saved.Should().NotContain("=======", "VB6 drops it too");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [MemberData(nameof(Broken))]
    public async Task A_reload_keeps_the_form_that_is_open(string how)
    {
        var path = Write("Form1.frm", Whole("Form", "Form1"));
        var (service, project) = await Open("Form=Form1.frm");
        var form = project.Forms.Single();
        var (code, components) = (form.Code, form.Components);
        File.WriteAllText(path, Break(Whole("Form", "Form1"), how));

        (await service.ReloadFormFromDisk(form)).Should().BeFalse();

        form.Code.Should().Be(code);
        form.Components.Should().BeSameAs(components);
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("UserControl", "ctl", "whole")]
    [InlineData("UserControl", "ctl", "a nested frame's End")]
    [InlineData("UserControl", "ctl", "the root's End")]
    [InlineData("UserControl", "ctl", "cut in a property block")]
    [InlineData("UserControl", "ctl", "git's marks round a property")]
    [InlineData("PropertyPage", "pag", "whole")]
    [InlineData("PropertyPage", "pag", "a nested frame's End")]
    [InlineData("PropertyPage", "pag", "the root's End")]
    [InlineData("PropertyPage", "pag", "cut in a property block")]
    [InlineData("PropertyPage", "pag", "git's marks round a property")]
    public async Task A_UserControl_or_property_page_opens_as_text_when_it_is_broken_and_is_saved_as_it_was(string root, string extension, string how)
    {
        var text = Break(Whole(root, "Part1"), how);
        var path = Write($"Part1.{extension}", text);

        var (service, project) = await Open($"{root}=Part1.{extension}");

        var module = project.Modules.Single();
        if (how == "whole")
        {
            module.FormPart.Should().NotBeNull();
            module.Code.Should().EndWith(Code);
            return;
        }
        module.FormPart.Should().BeNull();
        module.Code.Should().Be(text);
        module.UpdateCode(text + "' typed\r\n");
        await service.SaveProject(project, saveAs: false);
        File.ReadAllText(path).Should().Be(text + "' typed\r\n");
    }

    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("UserControl", "ctl", "the root's End")]
    [InlineData("UserControl", "ctl", "cut in a control")]
    [InlineData("UserControl", "ctl", "git's marks round a control")]
    [InlineData("PropertyPage", "pag", "the root's End")]
    [InlineData("PropertyPage", "pag", "cut in a control")]
    [InlineData("PropertyPage", "pag", "git's marks round a control")]
    public async Task A_reload_keeps_the_UserControl_or_property_page_that_is_open(string root, string extension, string how)
    {
        var path = Write($"Part1.{extension}", Whole(root, "Part1"));
        var (service, project) = await Open($"{root}=Part1.{extension}");
        var module = project.Modules.Single();
        module.UpdateCode(module.Code + "' first\r\n");
        await service.SaveProject(project, saveAs: false);
        var saved = File.ReadAllText(path);
        File.WriteAllText(path, Break(Whole(root, "Part1"), how));

        (await service.ReloadModuleFromDisk(module)).Should().BeFalse();

        module.Code.Should().EndWith(Code + "' first\r\n").And.NotContain("Begin VB.");
        module.UpdateCode(module.Code + "' typed since\r\n");
        await service.SaveProject(project, saveAs: false);
        File.ReadAllText(path).Should().Be(saved + "' typed since\r\n");
    }
}
