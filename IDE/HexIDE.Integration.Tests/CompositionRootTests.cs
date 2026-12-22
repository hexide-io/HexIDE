using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests;

public class CompositionRootTests
{
    [AvaloniaFact]
    public async Task Root_returns_the_same_view_model_on_each_read()
    {
        await using var owned = new RealComposition();
        var first = owned.Composition.Root;

        owned.Composition.Root.Should().BeSameAs(first);
    }

    [AvaloniaFact]
    public async Task Reading_Root_again_keeps_the_saved_Immediate_pane_in_its_dock()
    {
        var path = Path.Combine(UserDataPath.Directory, "dock-layout.json");
        var previous = File.Exists(path) ? File.ReadAllBytes(path) : null;
        var layout = LayoutManifest.Default with
        {
            Tools = LayoutManifest.Default.Tools.Select(t => t.Key == "immediate" ? t with { Open = true } : t).ToArray(),
        };
        try
        {
            File.WriteAllText(path, LayoutManifestJson.Serialize(layout));
            await using var owned = new RealComposition();
            var first = owned.Composition.Root;
            var owner = first.Immediate.Owner;
            owner.Should().NotBeNull("the saved layout opens the Immediate pane (#4587)");

            var second = owned.Composition.Root;

            second.Immediate.Should().BeSameAs(first.Immediate);
            first.Immediate.Owner.Should().BeSameAs(owner);
        }
        finally
        {
            if (previous is null) File.Delete(path);
            else File.WriteAllBytes(path, previous);
        }
    }

    // #6002: the editor service the IDE composes gives a carried file's editor the project service's write gate. The
    // project service is an optional argument there, so a composition that stopped passing it would write carried files
    // by no outside-folder rule at all, and nothing else would say so.
    [AvaloniaFact]
    public async Task A_carried_file_the_composition_opens_asks_the_project_service_before_writing()
    {
        await using var owned = new RealComposition();
        var composition = owned.Composition;
        var directory = Directory.CreateTempSubdirectory("hexide-carried-gate-").FullName;
        var project = new HexIDE.Runtime.ProjectElements.ProjectDefinition(HexIDE.Runtime.ProjectElements.VBProjectType.EXE, "P");
        HexIDE.Forms.ViewModels.RelatedDocumentEditorViewModel? editor = null;
        try
        {
            var path = Path.Join(directory, "Notes.txt");
            File.WriteAllText(path, "notes\r\n");
            var notes = new HexIDE.Runtime.ProjectElements.RelatedDocumentDefinition(project, "Notes.txt", path);
            project.AddRelatedDocument(notes);
            // The main view lays out the dock a document opens in.
            _ = composition.Root;

            composition.EditorService.EditRelatedDocument(notes);

            editor = composition.DocumentDockService.OpenDocuments
                .OfType<HexIDE.Forms.ViewModels.RelatedDocumentEditorViewModel>().Should().ContainSingle().Subject;
            editor.WriteGate.Should().NotBeNull("every carried file's write goes through ProjectService.MayWriteCarriedFile");
        }
        finally
        {
            composition.EventBus.Publish(new HexIDE.Events.ProjectUnloadedEvent(project));
            editor?.Dispose();
            Directory.Delete(directory, recursive: true);
        }
    }

    // #5984, #6486: Options lists and forgets consents through OutsideSaveConsent.Profile and NetworkOutputConsent.Profile.
    // A project service the composition gave other instances would keep allowing what Options forgot, until a restart, and
    // write it back into the profile at its next grant.
    [AvaloniaFact]
    public async Task The_project_service_asks_the_consents_options_forgets()
    {
        await using var owned = new RealComposition();

        var service = owned.Composition.ProjectService.Should().BeOfType<HexIDE.Projects.ProjectService>().Subject;
        var page = new HexIDE.Forms.ViewModels.Options.ProjectConsentsPageViewModel(owned.Composition.LocalizationService);

        page.Saves.Should().BeSameAs(service.OutsideSaves);
        page.Programs.Should().BeSameAs(service.NetworkOutput);
    }

    // A launch file starts nothing without the question before it (#1209). A service composed without one refuses every
    // launch file, and one with a store of its own would forget a Yes, or bring back a command a later Yes replaced.
    [AvaloniaFact]
    public async Task A_launch_file_is_asked_about_through_the_consent_the_profile_keeps()
    {
        await using var owned = new RealComposition();

        owned.Composition.ExternalDebugger.Gate.Should().BeOfType<HexIDE.Debugging.DebugLaunchGate>()
            .Which.Consent.Should().BeSameAs(HexIDE.Debugging.AdapterCommandConsent.Profile);
    }
}
