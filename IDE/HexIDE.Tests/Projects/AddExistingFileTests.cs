using HexIDE.Runtime.Components;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Add File adopts a file that already exists, rather than authoring one — so the thing worth proving is
/// that an adopted member is indistinguishable from one that arrived in the <c>.vbp</c>. A module adopted
/// through a shortcut path would look right in the Project Explorer and then be rewritten on the next save,
/// which is the shape of hexide-io/HexIDE#245.
/// </summary>
public class AddExistingFileTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-addfile-" + Guid.NewGuid().ToString("N"));
    private readonly List<ProjectDefinition> loaded = new();
    private readonly FileBaselineStore baselines = new();

    public AddExistingFileTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private ProjectService MakeService()
    {
        var projectManager = Substitute.For<IProjectManager>();
        projectManager.LoadedProjects.Returns(_ => loaded);
        projectManager.When(m => m.AddProject(Arg.Any<ProjectDefinition>()))
            .Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));

        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);

        return new ProjectService(            () => throw new InvalidOperationException("new-project dialog must not be reached"),
            Substitute.For<IWindowManager>(),
            Substitute.For<IEventBus>(),
            projectManager,
            Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(),
            sidecar,
            baselines,
            Substitute.For<HexIDE.Localization.ILocalizationService>(),
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    private ProjectDefinition NewProject()
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Test")
        {
            AbsolutePath = Path.Join(dir, "Test.vbp"),
        };
        loaded.Add(project);
        return project;
    }

    private string Stage(string fileName, string content)
    {
        var path = Path.Join(dir, fileName);
        File.WriteAllText(path, content);
        return path;
    }

    private const string ModuleFile =
        "Attribute VB_Name = \"Helpers\"\r\n"
      + "Option Explicit\r\n"
      + "\r\n"
      + "Public Sub Greet()\r\n"
      + "    Debug.Print \"hi\"\r\n"
      + "End Sub\r\n";

    // #3774; measured in vb6-fidelity-oracle/a-modules-name-line-below-the-top-of-its-file.md.
    [Theory]
    [InlineData("Module", "bas", true)]
    [InlineData("Class", "cls", true)]
    [InlineData("Module", "bas", false)]
    public async Task Saving_a_loaded_project_uses_the_files_name(string kind, string extension, bool hasName)
    {
        var name = hasName ? "QName" : "WName";
        var memberPath = Stage("Odd." + extension,
            (kind == "Class" ? "VERSION 1.0 CLASS\r\nBEGIN\r\nEND\r\n" : "") +
            (hasName ? "Attribute VB_Name = \"QName\"\r\n" : "") + "Public Counter As Long\r\n");
        var projectPath = Stage("Made.vbp", $"Type=Exe\r\n{kind}=WName; Odd.{extension}\r\nName=\"Made\"\r\n");
        var service = MakeService();
        await service.OpenProject(projectPath);
        var project = loaded.Single();

        project.Modules[0].UpdateCode(project.Modules[0].Code + "' dirty\r\n");
        await service.SaveProject(project, saveAs: false);

        File.ReadAllText(projectPath).Should().Contain($"{kind}={name}; Odd.{extension}");
        File.ReadAllText(memberPath).ReplaceLineEndings("\n").Should()
            .Contain($"Attribute VB_Name = \"{name}\"\n");
        if (!hasName)
            File.ReadAllText(memberPath).Should().StartWith("Attribute VB_Name = \"WName\"");
    }

    // #5623; measured in VB6 SP6's IDE in oracle PR #6651.
    [Theory]
    [InlineData(@"..\x")]
    [InlineData("x y")]
    [InlineData("1x")]
    public async Task A_loaded_standard_module_with_an_illegal_name_keeps_its_project_line_name(string vbName)
    {
        const string body = "Public Sub Hello()\r\nEnd Sub\r\n";
        var memberPath = Stage("Odd.bas", $"Attribute VB_Name = \"{vbName}\"\r\n{body}");
        var projectPath = Stage("Made.vbp", "Type=Exe\r\nModule=WName; Odd.bas\r\nName=\"Made\"\r\n");
        var service = MakeService();
        await service.OpenProject(projectPath);
        var project = loaded.Single();
        var module = project.Modules.Single();

        module.Name.Should().Be("WName");
        module.Code.ReplaceLineEndings("\n").Should().Contain(body.ReplaceLineEndings("\n"));

        module.UpdateCode(module.Code + "' dirty\r\n");
        await service.SaveProject(project, saveAs: false);

        File.ReadLines(projectPath).Should().Contain("Module=WName; Odd.bas");
        File.ReadLines(memberPath).First().Should().Be("Attribute VB_Name = \"WName\"");
    }

    [Fact]
    public async Task A_loaded_standard_module_can_take_a_41_character_name_from_its_file()
    {
        // VB6 SP6's IDE loaded this name in oracle PR #6651.
        var name = "L" + new string('a', 40);
        Stage("Odd.bas", $"Attribute VB_Name = \"{name}\"\r\nPublic Counter As Long\r\n");
        var projectPath = Stage("Made.vbp", "Type=Exe\r\nModule=WName; Odd.bas\r\nName=\"Made\"\r\n");

        await MakeService().OpenProject(projectPath);

        loaded.Single().Modules.Single().Name.Should().Be(name);
    }

    [Vb6Format]
    [Fact]
    public async Task AnAdoptedModuleTakesItsNameFromVbNameNotTheFilename()
    {
        // The file is Utils.bas but declares itself Helpers. VB_Name is the identity code qualifies calls
        // through, so taking the filename would silently rename the module — a rename that only surfaces
        // later, as something failing to resolve.
        var path = Stage("Utils.bas", ModuleFile);
        var project = NewProject();

        var module = (await MakeService().AddExistingModule(project, path, ModuleKind.StandardModule)).Document;

        module!.Name.Should().Be("Helpers");
        module.AbsolutePath.Should().Be(path, "the file joins where it lies; nothing is copied or moved");
    }

    [Vb6Format]
    [Fact]
    public async Task AnAdoptedModuleHoldsItsBodyWithoutTheHeader()
    {
        var path = Stage("Utils.bas", ModuleFile);
        var project = NewProject();

        var module = (await MakeService().AddExistingModule(project, path, ModuleKind.StandardModule)).Document;

        module!.Code.Should().Contain("Public Sub Greet()")
            .And.NotContain("Attribute VB_Name",
                "the editor shows the body; leaving the header in Code emits it twice on the next save");
    }

    [Vb6Format]
    [Fact]
    public async Task SavingAnAdoptedModuleLeavesItByteIdentical()
    {
        // The prize. Adoption reads through the same path project load uses precisely so that the preserved
        // header survives — get that wrong and a file the developer merely ADDED comes back rewritten.
        var path = Stage("Utils.bas", ModuleFile);
        var before = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var project = NewProject();
        var service = MakeService();

        var module = (await service.AddExistingModule(project, path, ModuleKind.StandardModule)).Document;
        await service.SaveModule(module!, saveAs: false);

        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Be(before);
    }

    [Fact]
    public async Task AnAdoptedRelatedDocumentNeverEntersTheModuleCollection()
    {
        // The structural guarantee. Everything that could damage a non-code file — the interpreter, the
        // extension-based rename, the Attribute header writer — iterates Modules. Absence from that
        // collection is what makes the damage unreachable, rather than a guard someone must remember.
        var path = Stage("README.md", "# Notes\r\n");
        var project = NewProject();

        var document = await MakeService().AddExistingRelatedDocument(project, path);

        document.Name.Should().Be("README.md");
        document.AbsolutePath.Should().Be(path);
        project.RelatedDocuments.Should().ContainSingle();
        project.Modules.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdoptedRelatedDocumentIsWrittenAsRelatedDocNotAsAPreservedLine()
    {
        // OriginalItemLine exists to stop HexIDE rewriting a line it merely REINTERPRETED on read. A
        // document joining the project now has no such line, and suppressing the modern key here would
        // leave the .vbp with no record of the file at all.
        var path = Stage("README.md", "# Notes\r\n");
        var project = NewProject();

        var document = await MakeService().AddExistingRelatedDocument(project, path);

        document.OriginalItemLine.Should().BeNull();
    }

    [Fact]
    public async Task AdoptingAFileDoesNotRewriteIt()
    {
        // Adding is not saving. VB6 marks the project dirty and writes nothing until the developer says so,
        // and a related document is never rewritten by HexIDE at all.
        var path = Stage("README.md", "# Notes\r\n");
        var before = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var project = NewProject();

        await MakeService().AddExistingRelatedDocument(project, path);

        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Be(before);
        File.Exists(project.AbsolutePath).Should().BeFalse(
            "the .vbp is written when the developer saves, not as a side effect of adding");
    }

    [Vb6Format]
    [Fact]
    public async Task AnAdoptedClassKeepsItsHeaderAttributes()
    {
        const string cls =
            "VERSION 1.0 CLASS\r\n"
          + "BEGIN\r\n"
          + "  MultiUse = -1  'True\r\n"
          + "END\r\n"
          + "Attribute VB_Name = \"Widget\"\r\n"
          + "Attribute VB_GlobalNameSpace = False\r\n"
          + "Attribute VB_Creatable = True\r\n"
          + "Attribute VB_PredeclaredId = False\r\n"
          + "Attribute VB_Exposed = False\r\n"
          + "Option Explicit\r\n";
        var path = Stage("Widget.cls", cls);
        var before = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        var project = NewProject();
        var service = MakeService();

        var module = (await service.AddExistingModule(project, path, ModuleKind.ClassModule)).Document;
        await service.SaveModule(module!, saveAs: false);

        module!.Kind.Should().Be(ModuleKind.ClassModule);
        (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).Should().Be(before,
            "VB_Creatable and VB_PredeclaredId are not reconstructible from the model, so they must survive "
          + "adoption verbatim");
    }

    [Vb6Format]
    [Fact]
    public async Task AFormThatWillNotParseAddsNothing()
    {
        // A half-added form is worse than a refused one: the tree shows a node, the .vbp gains a Form= line,
        // and the file behind it was never understood.
        var path = Stage("Broken.frm", "this is not a form\r\n");
        var companion = Stage("Broken.frx", "resource");
        var project = NewProject();

        var adopted = await MakeService().AddExistingForm(project, path);

        adopted.Document.Should().BeNull();
        adopted.Refusal.Should().Be(AdoptionRefusal.CouldNotRead);
        project.Forms.Should().BeEmpty();
        baselines.TryGet(companion).Should().BeNull();
    }

    [Vb6Format]
    [Fact]
    public async Task AnAdoptedFormJoinsTheProject()
    {
        const string frm =
            "VERSION 5.00\r\n"
          + "Begin VB.Form Form1 \r\n"
          + "   Caption         =   \"Form1\"\r\n"
          + "   ClientHeight    =   3000\r\n"
          + "   ClientWidth     =   4000\r\n"
          + "End\r\n"
          + "Attribute VB_Name = \"Form1\"\r\n"
          + "Option Explicit\r\n";
        var path = Stage("Form1.frm", frm);
        var companion = Stage("Form1.frx", "resource");
        var project = NewProject();

        var form = (await MakeService().AddExistingForm(project, path)).Document;

        form.Should().NotBeNull();
        form!.AbsolutePath.Should().Be(path);
        project.Forms.Should().ContainSingle();
        baselines.Matches(companion, File.ReadAllBytes(companion)).Should().BeTrue();
    }

    [Vb6Format]
    [Fact]
    public async Task AFormNamedLikeOneTheProjectAlreadyHasLeavesNoCompanionBaseline()
    {
        var path = Stage("Form1.frm", "VERSION 5.00\r\nBegin VB.Form Form1\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        var companion = Stage("Form1.frx", "resource");
        var project = NewProject();
        project.AddModule(new ModuleDefinition(project, "Form1", ModuleKind.StandardModule));

        var adopted = await MakeService().AddExistingForm(project, path);

        adopted.Refusal.Should().Be(AdoptionRefusal.NameTaken);
        adopted.Document.Should().BeNull();
        baselines.TryGet(companion).Should().BeNull();
    }

    /// <summary>
    /// A file whose own name a project already uses does not join it. VB6 refuses to build such a project
    /// at all -- forms and modules share one namespace -- so refusing the add is the recoverable answer.
    /// </summary>
    [Vb6Format]
    [Fact]
    public async Task AModuleNamedLikeOneTheProjectAlreadyHasIsRefused()
    {
        var path = Stage("Utils.bas", ModuleFile);   // declares Attribute VB_Name = "Helpers"
        var project = NewProject();
        project.AddModule(new ModuleDefinition(project, "HELPERS", ModuleKind.StandardModule));

        var adopted = await MakeService().AddExistingModule(project, path, ModuleKind.StandardModule);

        adopted.Document.Should().BeNull();
        adopted.Refusal.Should().Be(AdoptionRefusal.NameTaken);
        adopted.Name.Should().Be("Helpers", "the refusal has to say which name it objected to");
        project.Modules.Should().ContainSingle("nothing joined, so nothing was added");
    }

    /// <summary>
    /// The cross-kind half of the same rule: a form and a standard module of one project may not share a
    /// name either, which is measured against the real compiler rather than assumed.
    /// </summary>
    [Vb6Format]
    [Fact]
    public async Task AModuleNamedLikeAFormTheProjectAlreadyHasIsRefused()
    {
        var path = Stage("Utils.bas", ModuleFile);
        var project = NewProject();
        project.AddForm(new FormDefinition(project, FormComponentClass.Instance, "Helpers"));

        var adopted = await MakeService().AddExistingModule(project, path, ModuleKind.StandardModule);

        adopted.Refusal.Should().Be(AdoptionRefusal.NameTaken);
        project.Modules.Should().BeEmpty();
    }

    [Vb6Format]
    [Fact]
    public async Task AModuleWhoseDeclaredNameIsNotAVb6NameIsRefused()
    {
        var path = Stage("Odd.bas", "Attribute VB_Name = \"My Module\"\r\nOption Explicit\r\n");
        var project = NewProject();

        var adopted = await MakeService().AddExistingModule(project, path, ModuleKind.StandardModule);

        adopted.Refusal.Should().Be(AdoptionRefusal.NameNotValid);
        adopted.Name.Should().Be("My Module");
        project.Modules.Should().BeEmpty();
    }
}
