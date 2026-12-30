using System.IO;
using Avalonia.Headless.XUnit;
using HexIDE.Bookmarks;
using HexIDE.Debugging;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A form names each of the project's own UserControls it holds by the project's name and the control's. Either can be renamed while
/// the project is open, and the form has to follow (#9259): one that names a control no project has opens without it.
/// </summary>
public sealed class PlacedControlRenameTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-placed-");
    private readonly EventBus events = new();
    private readonly IDocumentDockService documents = Substitute.For<IDocumentDockService>();
    private readonly List<string> boxes = [];

    public void Dispose() => DirectoryCleanup.DeleteWhenReleased(root);

    private string FileOf(string name) => Path.Join(root, name);
    private string Text(string name) => File.ReadAllText(FileOf(name));

    private async Task<(ProjectService Service, ProjectDefinition Project)> Open()
    {
        var windows = Substitute.For<IWindowManager>();
        windows.MessageBox(Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<MessageBoxButtons>(),
            Arg.Any<MessageBoxIcon>(), Arg.Any<Avalonia.Controls.Window?>(), Arg.Any<MessageBoxLayout>()).Returns(call =>
        {
            boxes.Add(call.ArgAt<string>(0));
            return MessageBoxResult.Ok;
        });
        var strings = Substitute.For<ILocalizationService>();
        strings.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() + " {0}");
        var (breakpoints, bookmarks) = (new BreakpointService(), new BookmarkService());
        var manager = new ProjectManager(Substitute.For<IEditorService>(), events);
        var service = new ProjectService(() => throw new InvalidOperationException(), windows, events, manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(),
            new UserSidecarService(bookmarks, breakpoints, manager), new FileBaselineStore(), strings,
            new HeaderRefresher(events, documents, breakpoints, bookmarks), InBoxRegistry.Create(), documents: documents);
        boxes.Clear();
        await service.OpenProject(FileOf("Project1.vbp"));
        return (service, manager.LoadedProjects.Single());
    }

    private const string Attributes = "Attribute VB_GlobalNameSpace = False\r\nAttribute VB_Creatable = False\r\n"
        + "Attribute VB_PredeclaredId = True\r\nAttribute VB_Exposed = False\r\n";

    private static string Placed(string indent, string name) => string.Join("\r\n" + indent, "Begin Project1.Dial " + name + " ",
        "   Height          =   1500", "   Left            =   120", "   TabIndex        =   0", "   Top             =   120",
        "   Width           =   3000", "   _ExtentX        =   5292", "   _ExtentY        =   2646", "   Value           =   42", "End") + "\r\n";

    private void Write(string file, string kind, string name, string content = "", string code = "") => File.WriteAllText(FileOf(file),
        $"VERSION 5.00\r\nBegin {kind} {name} \r\n   ClientHeight    =   3000\r\n   ClientLeft      =   60\r\n   ClientTop       =   450\r\n"
        + $"   ClientWidth     =   4500\r\n   ScaleHeight     =   3000\r\n   ScaleWidth      =   4500\r\n{content}End\r\n"
        + $"Attribute VB_Name = \"{name}\"\r\n{Attributes}{code}");

    private void WriteProject(params string[] lines) =>
        File.WriteAllText(FileOf("Project1.vbp"), $"Type=Exe\r\n{string.Join("\r\n", lines)}\r\nStartup=\"Form1\"\r\nName=\"Project1\"\r\n");

    private void WriteFiles()
    {
        WriteProject("Form=Form1.frm", "Form=Plain.frm", "UserControl=Dial.ctl", "UserControl=Outer.ctl");
        Write("Dial.ctl", "VB.UserControl", "Dial");
        Write("Outer.ctl", "VB.UserControl", "Outer", "   " + Placed("   ", "Inner1"));
        Write("Form1.frm", "VB.Form", "Form1", "   " + Placed("   ", "Dial1"), "Private Sub Form_Load()\r\n    Begin Project1.Dial\r\nEnd Sub\r\n");
        Write("Plain.frm", "VB.Form", "Plain");
    }

    private void Rename(ProjectDefinition project, string what, string to)
    {
        if (what == "project") project.Name = to;
        else ModuleRename.Apply(project.Modules.Single(module => Path.GetFileName(module.AbsolutePath) == "Dial.ctl"), to, events);
    }

    [AvaloniaTheory]
    [InlineData("project", "Shop", "Shop.Dial", false), InlineData("project", "Shop", "Shop.Dial", true)]
    [InlineData("control", "Knob", "Project1.Knob", false), InlineData("control", "Knob", "Project1.Knob", true)]
    public async Task What_holds_a_renamed_control_is_saved_with_its_new_name(string what, string to, string type, bool edited)
    {
        WriteFiles();
        var (service, project) = await Open();
        var (form, plain) = (project.Forms[0], project.Forms[1]);
        var outer = project.Modules.Single(module => module.Name == "Outer");
        (service.HasUnsavedChanges(form), service.HasUnsavedChanges(outer)).Should().Be((false, false));

        Rename(project, what, to);
        (service.HasUnsavedChanges(form), service.HasUnsavedChanges(outer)).Should().Be((true, true), "each file names the control as it was");
        service.HasUnsavedChanges(plain).Should().BeFalse("it holds none");
        if (edited) form.UpdateCode(form.Code + "'edited\r\n");
        await service.SaveProject(project, false);

        Text("Form1.frm").Should().Contain($"   Begin {type} Dial1 \r\n").And.Contain("Value           =   42");
        Text("Form1.frm").Should().Contain("    Begin Project1.Dial\r\n", "that's the program's own code");
        Text("Outer.ctl").Should().Contain($"   Begin {type} Inner1 \r\n");
        (service.HasUnsavedChanges(form), service.HasUnsavedChanges(outer)).Should().Be((false, false));

        var (_, again) = await Open();
        boxes.Should().BeEmpty("every control is there");
        again.Forms[0].Components.Select(component => component.VBTypeName).Should().Equal("VB.Form", type);
    }

    [AvaloniaTheory]
    [InlineData("project", "Shop"), InlineData("control", "Knob"), InlineData("control in its designer", "Knob")]
    public async Task Open_windows_show_that_it_is_unsaved(string what, string to)
    {
        WriteFiles();
        var (service, project) = await Open();
        using var designer = Designer(project.Forms[0]);
        using var code = Code().Initialize(project.Forms[0]);
        using var outer = Code().Initialize(project.Modules.Single(module => module.Name == "Outer"));
        using var plain = Designer(project.Forms[1]);
        using var dial = Designer(project.Modules.Single(module => module.Name == "Dial").FormPart!);
        documents.OpenDocuments.Returns([designer, code, outer, plain, dial]);
        (designer.IsModified, code.IsModified, outer.IsModified, plain.IsModified).Should().Be((false, false, false, false));

        if (what == "control in its designer")
        {
            dial.Form.Instance.SetProperty(VBProperties.NameProperty, to);
            dial.CommitLayout();
        }
        else Rename(project, what, to);

        (designer.IsModified, code.IsModified, outer.IsModified, plain.IsModified).Should().Be((true, true, true, false));
        await service.SaveProject(project, false);
        (designer.IsModified, code.IsModified, outer.IsModified).Should().Be((false, false, false));

        FormEditViewModel Designer(FormDefinition form) => new FormEditViewModel(null!, events, service, null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        CodeEditorViewModel Code() => new(Substitute.For<IWindowManager>(), Substitute.For<IEditorService>(), service, events,
            Substitute.For<ILspClient>(), Substitute.For<ISettingsService>(), Substitute.For<IStatusBarService>(),
            Substitute.For<IBookmarkService>(), Substitute.For<IBreakpointService>(), Substitute.For<HexIDE.Runtime.Debugging.IDebugController>(),
            Substitute.For<IRunScope>(), Substitute.For<ILocalizationService>());
    }

    // One whose own designer half couldn't be read has no layout to change, only a name.
    [AvaloniaFact]
    public async Task An_open_window_shows_that_a_control_without_a_designer_was_renamed()
    {
        WriteFiles();
        File.WriteAllText(FileOf("Dial.ctl"), $"Attribute VB_Name = \"Dial\"\r\n{Attributes}");
        var (service, project) = await Open();
        project.Modules.Single(module => module.Name == "Dial").FormPart.Should().BeNull();
        using var designer = new FormEditViewModel(null!, events, service, null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(project.Forms[0]);
        documents.OpenDocuments.Returns([designer]);
        designer.IsModified.Should().BeFalse();

        Rename(project, "control", "Knob");

        designer.IsModified.Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData("project", "Shop", "Project1"), InlineData("control", "Knob", "Dial")]
    public async Task With_the_old_name_back_nothing_is_unsaved(string what, string to, string back)
    {
        WriteFiles();
        var (service, project) = await Open();

        Rename(project, what, to);
        Rename(project, what, back);

        service.HasUnsavedChanges(project.Forms[0]).Should().BeFalse();
    }

    // HexIDE keeps both as text: a control it doesn't have, with what's on it, and an MDI form.
    [AvaloniaTheory]
    [InlineData("project", "Shop", "Shop.Dial"), InlineData("control", "Knob", "Project1.Knob")]
    public async Task Text_that_is_kept_as_it_was_read_follows_as_well(string what, string to, string type)
    {
        WriteProject("Form=Form1.frm", "Form=Main.frm", "UserControl=Dial.ctl");
        Write("Dial.ctl", "VB.UserControl", "Dial");
        Write("Form1.frm", "VB.Form", "Form1", "   Begin Acme.Panel Panel1 \r\n      Caption         =   \"Begin Project1.Dial Dial1\"\r\n      "
            + Placed("      ", "Dial1") + "   End\r\n");
        File.WriteAllText(FileOf("Main.frm"), "VERSION 5.00\r\nBegin VB.MDIForm Main \r\n   Caption         =   \"Main\"\r\n   ClientHeight    =   3000\r\n"
            + "   ClientLeft      =   60\r\n   ClientTop       =   450\r\n   ClientWidth     =   4500\r\n   LinkTopic       =   \"Main\"\r\n   "
            + Placed("   ", "Dial1").Replace("TabIndex ", "Align    ").Replace("=   0", "=   1  'Align Top") + $"End\r\nAttribute VB_Name = \"Main\"\r\n{Attributes}");
        var (service, project) = await Open();
        project.Forms[0].Components[0].PreservedChildSubtrees.Should().ContainSingle();

        Rename(project, what, to);
        project.Forms.Should().OnlyContain(form => service.HasUnsavedChanges(form));
        await service.SaveProject(project, false);

        Text("Form1.frm").Should().Contain($"      Begin {type} Dial1 \r\n").And.Contain("\"Begin Project1.Dial Dial1\"");
        Text("Main.frm").Should().Contain($"   Begin {type} Dial1 \r\n").And.Contain("Value           =   42");
        project.Forms.Should().OnlyContain(form => !service.HasUnsavedChanges(form));
    }

    // Its own designer half couldn't be read, so a placeholder stands for it.
    [AvaloniaFact]
    public async Task A_control_that_couldnt_be_read_is_named_after_its_project_too()
    {
        WriteFiles();
        var (_, project) = await Open();
        var broken = new ModuleDefinition(project, "Broken", ModuleKind.UserControl);
        project.AddModule(broken);

        var placeholder = ProjectLoader.BuildUserControlRegistry(project)["Project1.Broken"];
        project.Name = "Shop";

        placeholder.VBTypeName.Should().Be("Shop.Broken");
    }
}
