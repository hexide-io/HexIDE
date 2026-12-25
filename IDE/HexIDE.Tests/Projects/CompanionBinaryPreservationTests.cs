using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;
using HexIDE.Tests.Infrastructure;
using HexIDE.TestSupport;

namespace HexIDE.Tests.Projects;

/// <summary>
/// Guards against destroying a companion binary on save (issue #17).
///
/// A form whose blob-backed properties HexIDE does not model has those property lines dropped on load, so
/// the save produces either a truncated companion or none at all — and "none at all" was read by the write
/// path as *delete it*. Verified destruction: 2122 bytes of `Button ListBox.frx`.
///
/// The modelled set has since grown: <c>Form.Icon</c>, <c>PictureBox.Picture</c>, <c>CommandButton.Picture</c>
/// and <c>ListBox.DragIcon</c> are all held now, which is why <c>Button ListBox.frm</c> and
/// <c>Mover ListBox.frm</c> round-trip byte for byte, companion included. They stay in the theory below
/// anyway: this guard is about a save never DESTROYING a companion, and a form that reproduces its own is
/// still the strongest case that nothing was clobbered on the way through.
///
/// A record HexIDE does not model is carried now, with the lines citing it (#60), so the loss-flag test uses
/// the one thing left that no save can reproduce: a companion cut short of a record the form cites.
///
/// The fixture is VB6's own shipped form, so it exercises the real shape rather than a contrived one. It is
/// skipped where VB6 is not installed (CI is Linux).
/// </summary>
public class CompanionBinaryPreservationTests : IDisposable
{
    private readonly string dir = Path.Join(Path.GetTempPath(), "hexide-frx-" + Guid.NewGuid().ToString("N"));

    // Found through Vb6Template (#1440): VB6_TEMPLATES may name the Template folder or the one above it, and a set
    // variable under which a form is not found fails. This class used to read HEXIDE_ROUNDTRIP_CORPUS first, then
    // VB6_TEMPLATES, and returned at a `vbp is null` guard whenever it found nothing, so each lookup that missed
    // passed without asserting anything. HEXIDE_ROUNDTRIP_CORPUS names other real projects, not the Template tree.

    public CompanionBinaryPreservationTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        GC.SuppressFinalize(this);
    }

    private readonly List<ProjectDefinition> loaded = new();

    private ProjectService MakeService()
    {
        var projectManager = Substitute.For<IProjectManager>();
        projectManager.LoadedProjects.Returns(_ => loaded);
        projectManager.When(m => m.AddProject(Arg.Any<ProjectDefinition>()))
                      .Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));

        var windowManager = Substitute.For<IWindowManager>();
        windowManager.ShowDialog(Arg.Any<IDialog>()).Returns(ci =>
        {
            if (ci.Arg<IDialog>() is SaveChangesViewModel vm) vm.Yes();
            return Task.FromResult(true);
        });

        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);

        return new ProjectService(            () => throw new InvalidOperationException("new-project dialog must not be reached"),
            windowManager,
            Substitute.For<IEventBus>(),
            projectManager,
            Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(),
            sidecar,
            new FileBaselineStore(),
            Substitute.For<HexIDE.Localization.ILocalizationService>(),
            Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
    }

    /// <summary>Copies a VB6-shipped form + its .frx into the scratch dir with a .vbp.</summary>
    private string StageVb6Form(string relativeFormPath)
    {
        var srcFrm = Vb6Template.File(relativeFormPath.Split('\\'));
        var srcFrx = Path.ChangeExtension(srcFrm, ".frx");
        if (!File.Exists(srcFrx))
            throw new FileNotFoundException($"'{srcFrm}' is in VB6's Template tree but its companion is not beside it.", srcFrx);

        var name = Path.GetFileNameWithoutExtension(srcFrm).Replace(" ", "");
        var dstFrm = Path.Join(dir, name + ".frm");
        File.Copy(srcFrm, dstFrm);
        File.Copy(srcFrx, Path.ChangeExtension(dstFrm, ".frx"));

        // The .frm references its companion by the ORIGINAL name, so rewrite those references to match. In Latin-1,
        // which maps each byte to one character and back, so the rest of the file keeps VB6's own bytes. Web
        // Browser.frm holds an ANSI byte, which a UTF-8 round trip here turned into EF BF BD.
        var text = File.ReadAllText(dstFrm, System.Text.Encoding.Latin1)
            .Replace(Path.GetFileName(srcFrx), name + ".frx", StringComparison.OrdinalIgnoreCase);
        File.WriteAllText(dstFrm, text, System.Text.Encoding.Latin1);

        var vbp = Path.Join(dir, "Test.vbp");
        File.WriteAllText(vbp, $"Type=Exe\r\nForm={name}.frm\r\nName=\"Test\"\r\n");
        return vbp;
    }

    [Vb6TemplateTheory]
    [InlineData(@"Controls\Button ListBox.frm")]   // DragIcon + 4 CommandButton.Picture — 2122 bytes
    [InlineData(@"Controls\Mover ListBox.frm")]    // 516 bytes
    [InlineData(@"Forms\Splash Screen.frm")]       // was truncated 790 -> 12
    public async Task Saving_never_shrinks_or_deletes_a_companion_it_cannot_reproduce(string relativeFormPath)
    {
        var vbp = StageVb6Form(relativeFormPath);

        var frxPath = Directory.EnumerateFiles(dir, "*.frx").Single();
        var before = await File.ReadAllBytesAsync(frxPath, TestContext.Current.CancellationToken);
        before.Length.Should().BeGreaterThan(12, "the fixture must actually carry blobs");

        var svc = MakeService();
        await svc.OpenProject(vbp);
        await svc.SaveForm(loaded.Single().Forms.Single(), saveAs: false);

        File.Exists(frxPath).Should().BeTrue("a save must never delete a companion it cannot reproduce");
        var after = await File.ReadAllBytesAsync(frxPath, TestContext.Current.CancellationToken);
        after.Should().Equal(before, "the companion holds the only copy of those images");
    }

    [Vb6TemplateFact]
    public async Task A_second_save_still_leaves_the_companion_intact()
    {
        var vbp = StageVb6Form(@"Controls\Button ListBox.frm");

        var frxPath = Directory.EnumerateFiles(dir, "*.frx").Single();
        var before = await File.ReadAllBytesAsync(frxPath, TestContext.Current.CancellationToken);

        var svc = MakeService();
        await svc.OpenProject(vbp);
        var form = loaded.Single().Forms.Single();
        await svc.SaveForm(form, saveAs: false);
        await svc.SaveForm(form, saveAs: false);

        (await File.ReadAllBytesAsync(frxPath, TestContext.Current.CancellationToken)).Should().Equal(before);
    }

    [Vb6TemplateFact]
    public async Task The_form_records_that_it_lost_binary_fidelity()
    {
        // Web Browser with its companion cut short, and this is the fourth fixture this test has had. Button
        // ListBox stopped exercising it when CommandButton.Picture and ListBox.DragIcon were modelled; Splash
        // Screen stopped when VB.Image was; Web Browser itself stopped when the records its ImageList cites
        // were carried (#60). Each time the form began reproducing its own companion, the flag correctly
        // stopped firing, and the test failed for the best possible reason.
        //
        // This one is durable: nothing can put back a record that is not in the companion. Cut at its sixth
        // picture, the companion holds five of the six records the form cites.
        var vbp = StageVb6Form(@"Forms\Web Browser.frm");
        var frxPath = Directory.EnumerateFiles(dir, "*.frx").Single();
        var companion = await File.ReadAllBytesAsync(frxPath, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(frxPath, companion[..0x0E6A], TestContext.Current.CancellationToken);

        var svc = MakeService();
        await svc.OpenProject(vbp);

        // The CONCLUSION, not one of the two mechanisms that can reach it. ProjectService.WouldLoseBlobs
        // has two arms: the explicit HasUnmodelledBinaryProperties flag, and a comparison of blobs written
        // against blobs read — the safety net for properties that are named but whose CLR type is unmapped
        // and which vanish with no diagnostic at all. Splash Screen trips the second: its Form.Icon is
        // captured, the VB.Image's Picture is not, so one blob out of two reaches the model.
        //
        // Asserting the flag alone made this test claim a regression when the arm simply changed.
        loaded.Single().Forms.Single().UnfaithfulSaveCauses
            .Should().HaveFlag(UnfaithfulSaveCause.UnreproducibleBinaryContent,
                "this is what holds the form read-only and stops the save touching the companion");
    }

    [Vb6TemplateFact]
    public async Task A_form_whose_records_HexIDE_does_not_model_saves_both_halves_as_VB6_wrote_them()
    {
        // Web Browser's six pictures sit on an NoSuchLib.ImageList, which HexIDE does not model. The ImageList
        // is carried as a preserved block, and the records its lines cite go with it (#60). The companion is
        // deleted before the save, so only a save that rebuilds it from the model can put it back.
        var vbp = StageVb6Form(@"Forms\Web Browser.frm");
        var frxPath = Directory.EnumerateFiles(dir, "*.frx").Single();
        var frmPath = Path.ChangeExtension(frxPath, ".frm");
        var companion = await File.ReadAllBytesAsync(frxPath, TestContext.Current.CancellationToken);
        var designer = await File.ReadAllBytesAsync(frmPath, TestContext.Current.CancellationToken);

        var svc = MakeService();
        await svc.OpenProject(vbp);
        loaded.Single().Forms.Single().CanSaveFaithfully.Should().BeTrue("every record the form cites is carried");
        File.Delete(frxPath);
        await svc.SaveProject(loaded.Single(), saveAs: false);

        File.Exists(frxPath).Should().BeTrue("the save wrote the companion from the model");
        (await File.ReadAllBytesAsync(frxPath, TestContext.Current.CancellationToken)).Should().Equal(companion,
            "the six records go back in the order the form cites them, as VB6 laid them out");
        (await File.ReadAllBytesAsync(frmPath, TestContext.Current.CancellationToken)).Should().Equal(designer,
            "and every citation addresses the record it did when the form was read");
    }

    [Vb6TemplateFact]
    public async Task AFormWhoseBlobsAreAllModelled_DoesNotRaiseTheLossFlag()
    {
        // The other half, and the one that keeps the flag honest. A signal that fires for everything
        // protects nothing: it would hold every form read-only forever and the burndown could never move.
        var vbp = StageVb6Form(@"Controls\Button ListBox.frm");

        var svc = MakeService();
        await svc.OpenProject(vbp);

        var form = loaded.Single().Forms.Single();
        form.HasUnmodelledBinaryProperties.Should().BeFalse(
            "every blob this form cites is on a modelled property now — Form.Icon, CommandButton.Picture "
          + "and ListBox.DragIcon — so there is nothing it cannot reproduce");
        form.CanSaveFaithfully.Should().BeTrue("and so it must no longer be held read-only");
    }

    // ------------------------------------------------------------------------------------------------
    // #148 — a save writes BOTH halves or NEITHER.
    //
    // FrxSerializer gives each record the offset of wherever it lands, so the .frm's citations are only
    // meaningful against the exact companion produced alongside them. Writing the text while refusing the
    // companion leaves citations addressing a partition that is no longer there — and because a form's
    // faithfulness is re-derived from its own citations, the damaged pair reopens as FAITHFUL.
    // ------------------------------------------------------------------------------------------------

    /// <summary>
    /// The invariant, stated directly: the two files on disk must be the two halves of ONE Serialize
    /// result. Saving is deterministic over an unchanged model, so re-serializing yields exactly what the
    /// save should have written — and any half that was skipped or written from a different run shows up.
    /// </summary>
    private static void AssertDiskHoldsOneSerializeResult(FormDefinition form, string frmPath)
    {
        var (expectedText, expectedCompanion) = new FormSerializer().Serialize(form, Path.GetFileName(frmPath));
        var frxPath = Path.ChangeExtension(frmPath, ".frx");

        Vb6TextFile.ReadAllText(frmPath).Should().Be(expectedText,
            "the designer text on disk must be the half the serializer produced");

        if (expectedCompanion is { Length: > 0 })
        {
            File.Exists(frxPath).Should().BeTrue("the form cites companion content, so it must be beside it");
            File.ReadAllBytes(frxPath).Should().Equal(expectedCompanion,
                "the companion must be the OTHER half of that same result — one written without the other "
              + "leaves every citation addressing a partition that does not exist");
        }
    }

    [Vb6TemplateFact]
    public async Task Dropping_a_blob_bearing_control_keeps_both_halves_in_step()
    {
        // Button ListBox carries five blobs across five controls, so removing one moves every offset after
        // it. That is the mutation the old gate could not survive: it compared a walk of the produced
        // companion (4) against a load-time constant (5), refused the companion write, and wrote the .frm
        // anyway — with four freshly renumbered citations pointing into the untouched five-record file.
        var vbp = StageVb6Form(@"Controls\Button ListBox.frm");

        var svc = MakeService();
        await svc.OpenProject(vbp);
        var form = loaded.Single().Forms.Single();
        var frmPath = form.AbsolutePath!;

        var blobBearing = form.Components.First(c =>
            c.BaseClass.Properties.Any(p => p.PropertyType == typeof(byte[])
                                            && c.TryGetBoxedProperty(p, out var v) && v is byte[]));
        form.UpdateComponents(form.Components.Where(c => c != blobBearing).ToList());

        await svc.SaveProject(loaded.Single(), saveAs: false);

        AssertDiskHoldsOneSerializeResult(form, frmPath);
    }

    [Vb6TemplateFact]
    public async Task A_form_that_reproduces_its_companion_is_never_denied_the_write()
    {
        // ODBC Log In was refused its companion on EVERY save while reproducing it byte for byte. The two
        // sides of the old comparison were counted by different readers: the load partitioned by cited
        // offset (3), the save walked flat length-prefixed records (2) — a reader whose own documentation
        // says it is wrong for exactly the List/ItemData records this form carries.
        //
        // A plain save hid it, because the bytes it declined to write happened to equal the bytes already
        // there. Perturbing the file on disk makes the refusal observable.
        var vbp = StageVb6Form(@"Forms\ODBC Log In.frm");

        var frxPath = Directory.EnumerateFiles(dir, "*.frx").Single();

        var svc = MakeService();
        await svc.OpenProject(vbp);
        var form = loaded.Single().Forms.Single();

        // AFTER the load, so the model does not absorb it. The last cited record runs to end-of-file, so a
        // byte appended BEFORE loading simply becomes part of that record and is faithfully written back —
        // which says nothing about whether the save wrote the companion at all. The form is edited, or the save would leave a
        // file that changed outside as it is, and the question it asks about that is answered Keep My Changes (#8538).
        form.UpdateCode(form.Code + "' edited\r\n");
        await File.WriteAllBytesAsync(frxPath, (await File.ReadAllBytesAsync(frxPath, TestContext.Current.CancellationToken)).Append((byte)0xEE).ToArray(), TestContext.Current.CancellationToken);

        (await svc.SaveForm(form, saveAs: false)).Should().BeTrue();

        File.ReadAllBytes(frxPath).Should().NotContain((byte)0xEE,
            "the form reproduces its companion exactly, so the save must write it rather than decline");
        AssertDiskHoldsOneSerializeResult(form, form.AbsolutePath!);
    }

    [Fact]
    public async Task A_companion_nothing_cites_is_left_alone_rather_than_deleted()
    {
        // A form citing nothing produces no blobs, every save, forever. Reading that as "the developer
        // cleared the last picture" deletes a file this form never referenced and never modelled — its
        // bytes are read by falling back to a flat walk and are not held anywhere else.
        //
        // The old blob-count comparison blocked this by accident. Removing it made the deletion reachable,
        // so the guard is now stated in terms of what the designer file actually cites.
        var frm = Path.Join(dir, "Bare.frm");
        await File.WriteAllTextAsync(frm, "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption = \"x\"\r\nEnd\r\nAttribute VB_Name = \"Bare\"\r\n", TestContext.Current.CancellationToken);
        var orphan = Path.ChangeExtension(frm, ".frx");
        var orphanBytes = new byte[] { 4, 0, 0, 0, 1, 2, 3, 4 };
        await File.WriteAllBytesAsync(orphan, orphanBytes, TestContext.Current.CancellationToken);

        var vbp = Path.Join(dir, "Test.vbp");
        await File.WriteAllTextAsync(vbp, "Type=Exe\r\nForm=Bare.frm\r\nName=\"Test\"\r\n", TestContext.Current.CancellationToken);

        var svc = MakeService();
        await svc.OpenProject(vbp);
        (await svc.SaveForm(loaded.Single().Forms.Single(), saveAs: false)).Should().BeTrue();

        File.Exists(orphan).Should().BeTrue("a companion this form never cited is not the save's to delete");
        File.ReadAllBytes(orphan).Should().Equal(orphanBytes);
    }

    // VB6 SP6 loaded and saved the issue's pair unchanged: https://github.com/hexide-io/HexIDE/issues/5843.
    private async Task<(ProjectService Service, FormDefinition Form, string Path)> OpenTextBoxForm(bool quoted)
    {
        var fixture = Path.Join(RepoTree.Root(), "corpus", "designer", "textbox", "Form4.frm");
        var path = Path.Join(dir, "Form4.frm");
        if (quoted)
            File.WriteAllText(path, File.ReadAllText(fixture).Replace("\"Form4.frx\":0000", "\"Hello\""));
        else
        {
            File.Copy(fixture, path);
            File.Copy(Path.ChangeExtension(fixture, ".frx"), Path.ChangeExtension(path, ".frx"));
        }

        var projectPath = Path.Join(dir, "Test.vbp");
        File.WriteAllText(projectPath, "Type=Exe\r\nForm=Form4.frm\r\nStartup=\"Form4\"\r\nName=\"Test\"\r\n");
        var service = MakeService();
        await service.OpenProject(projectPath);
        return (service, loaded.Single().Forms.Single(), path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Saving_TextBox_text_writes_the_measured_form_and_companion(bool quoted)
    {
        var (service, form, path) = await OpenTextBoxForm(quoted);
        var fixture = Path.Join(RepoTree.Root(), "corpus", "designer", "textbox", "Form4.frm");
        var companion = Path.ChangeExtension(path, ".frx");
        File.Exists(companion).Should().Be(!quoted);

        service.SerializeFormToFile(form, path).Should().BeTrue(form.UnfaithfulSaveReason);

        File.ReadAllBytes(path).Should().Equal(File.ReadAllBytes(fixture));
        File.ReadAllBytes(companion).Should().Equal(File.ReadAllBytes(Path.ChangeExtension(fixture, ".frx")));
    }

    [Fact]
    public async Task Clearing_the_last_TextBox_record_removes_the_companion_on_save()
    {
        var (service, form, path) = await OpenTextBoxForm(quoted: false);
        var textBox = form.Components.Single(c => c.BaseClass is TextBoxComponentClass);
        textBox.SetProperty(VBProperties.TextProperty, "");

        service.SerializeFormToFile(form, path).Should().BeTrue(form.UnfaithfulSaveReason);

        File.ReadAllText(path).Should().Contain("      Text            =   \"\"\r\n").And.NotContain(".frx");
        File.Exists(Path.ChangeExtension(path, ".frx")).Should().BeFalse();
        form.CitedCompanionBlobCount.Should().Be(0);
    }
}
