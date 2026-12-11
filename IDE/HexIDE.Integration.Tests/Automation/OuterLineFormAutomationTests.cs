using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Desktop.Server;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Components;

namespace HexIDE.Integration.Tests.Automation;

public class OuterLineFormAutomationTests
{
    [AvaloniaFact]
    public async Task A_quiet_form_write_returns_the_resize_refusal()
    {
        await using var owned = new RealComposition();
        var setup = owned.Composition;
        var directory = Directory.CreateTempSubdirectory("hexide-form-6736-");
        try
        {
            var projectPath = Path.Join(directory.FullName, "P.vbp");
            var formPath = Path.Join(directory.FullName, "Form1.frm");
            File.WriteAllText(projectPath, "Type=Exe\r\nForm=Form1.frm\r\nStartup=\"Form1\"\r\nName=\"P\"\r\n");
            File.WriteAllText(formPath, DesignerClientSizeTests.HeldOuterLineFrm);
            var original = File.ReadAllBytes(formPath);
            await setup.ProjectService.OpenProject(projectPath);
            var form = setup.ProjectManager.LoadedProjects.Single().Forms.Single();
            form.Components[0].SetProperty(VBProperties.HeightProperty, 240d);
            using var context = new IdeContext(setup.ProjectManager, setup.DocumentDockService, setup.LspClient,
                setup.EditorService, setup.ProjectRunnerService, setup.ProjectService, setup.EventBus,
                setup.BookmarkService, setup.BreakpointService, setup.DebugController, setup.Root, setup.ToolBoxViewModel,
                setup.ProfileService, setup.AddinProjectTemplateService, setup.LanguageSwitchService, setup.Capture,
                setup.Pseudonyms, setup.LocalizationService, setup.SettingsService);

            var reply = await new HexIdeTools(context).SetFileContentAsync(form.Name, form.Code + "\r\n' edit\r\n");

            reply.Success.Should().BeFalse();
            reply.Error.Should().Contain("Undo the size change in Form1 before saving (#6736)");
            File.ReadAllBytes(formPath).Should().Equal(original);
            form.Code.Should().Contain("' edit");
        }
        finally
        {
            setup.ProjectManager.UnloadAllProjects();
            directory.Delete(recursive: true);
        }
    }
}
