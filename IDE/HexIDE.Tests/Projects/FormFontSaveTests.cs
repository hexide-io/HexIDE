using HexIDE.Localization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.Projects;

public sealed class FormFontSaveTests
{
    // VB6 SP6's designer save reproduced this example byte for byte (#5836, form-font-inheritance.md).
    [Fact]
    public async Task Project_save_keeps_a_TextBoxs_inherited_font_out_of_the_file()
    {
        var directory = Directory.CreateTempSubdirectory("hexide-font-save-");
        try
        {
            var fixture = Path.Join(RepoTree.Root(), "IDE", "HexIDE.Runtime.Tests", "TestData", "FormFontInheritance", "Form2.frm");
            var bytes = File.ReadAllBytes(fixture);
            var formPath = Path.Join(directory.FullName, "Form2.frm");
            File.WriteAllBytes(formPath, bytes);
            var projectPath = Path.Join(directory.FullName, "FontProbe.vbp");
            File.WriteAllText(projectPath, "Type=Exe\r\nForm=Form2.frm\r\nStartup=\"Form2\"\r\nName=\"FontProbe\"\r\n");

            ProjectDefinition project = null!;
            var manager = Substitute.For<IProjectManager>();
            manager.LoadedProjects.Returns(Array.Empty<ProjectDefinition>());
            manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(call => project = call.Arg<ProjectDefinition>());
            var service = new ProjectService(() => throw new InvalidOperationException(), Substitute.For<IWindowManager>(),
                Substitute.For<IEventBus>(), manager, Substitute.For<IRecentProjectsService>(),
                Substitute.For<IReferenceLibraryService>(), Substitute.For<IUserSidecarService>(), new FileBaselineStore(),
                Substitute.For<ILocalizationService>(), Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
            await service.OpenProject(projectPath);

            service.SerializeFormToFile(project.Forms.Single(), formPath).Should().BeTrue();
            File.ReadAllBytes(formPath).Should().Equal(bytes);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
