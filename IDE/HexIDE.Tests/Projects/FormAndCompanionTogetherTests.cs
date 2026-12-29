using System.Security.AccessControl;
using System.Security.Principal;
using Avalonia.Headless.XUnit;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A form names its pictures and longer texts by where they are in its .frx, so a save that can't write the one leaves the other as it
/// was (#9013). The .frx went in first, and stayed when the .frm couldn't follow: read-only, open in another program, or on a full disk.
/// </summary>
public sealed class FormAndCompanionTogetherTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-pair-").FullName;
    private FileStream? held;

    public static bool OnWindows => OperatingSystem.IsWindows();

    public void Dispose()
    {
        AtomicFileWriter.OpenStream.Value = null;
        Free();
        Directory.Delete(directory, recursive: true);
    }

    private string At(string name) => Path.Join(directory, name);

    // A record of a .frx, as the model holds it: its length, and what it holds.
    private static byte[] Record(byte fill, int length) => [.. BitConverter.GetBytes(length), .. Enumerable.Repeat(fill, length)];

    private static readonly byte[] First = Record(1, 200), Second = Record(2, 100), Bigger = Record(3, 900),
        AsBig = Record(4, 200);

    private readonly Store known = new();
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly ILspClient server = Substitute.For<ILspClient>();

    private ProjectService Ide(List<ProjectDefinition> loaded)
    {
        var manager = Substitute.For<IProjectManager>();
        manager.LoadedProjects.Returns(loaded);
        manager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(call => loaded.Add(call.Arg<ProjectDefinition>()));
        windows.MessageBox(default!).ReturnsForAnyArgs(MessageBoxResult.Yes);
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>() switch
        {
            "Str.Dialog.Save.WriteFailed" => "not saved: {0}, or use Save As",
            "Str.Dialog.Save.CompanionNotPutBack" => "not put back: {0}",
            var key => key
        });
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        return new ProjectService(() => throw new InvalidOperationException(), windows, new EventBus(), manager,
            Substitute.For<IRecentProjectsService>(), Substitute.For<IReferenceLibraryService>(), sidecar, known,
            localization, Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create(), lspClient: () => server);
    }

    private async Task<(ProjectService Service, object Member, FormDefinition Designer)> Open(string file)
    {
        var loaded = new List<ProjectDefinition>();
        var service = Ide(loaded);
        await service.OpenProject(At("P.vbp"));
        var project = loaded.Single();
        return file.EndsWith(".frm", StringComparison.Ordinal) ? (service, project.Forms.Single(), project.Forms.Single())
            : (service, project.Modules.Single(), project.Modules.Single().FormPart!);
    }

    private static readonly string[] Designers = ["Shown.frm", "Shown.ctl", "Shown.pag"];

    private static string CompanionOf(string file) =>
        Path.ChangeExtension(file, Path.GetExtension(file) switch { ".frm" => ".frx", ".ctl" => ".ctx", _ => ".pgx" });

    private void Write(string file, bool pictures)
    {
        var companion = CompanionOf(file);
        var image = (string name, int at) => $"   Begin VB.PictureBox {name}\r\n      Height          =   975\r\n      Left            =   120\r\n"
            + (pictures ? $"      Picture         =   \"{companion}\":{at:X4}\r\n" : "")
            + "      Top             =   120\r\n      Width           =   1335\r\n   End\r\n";
        var root = Path.GetExtension(file) switch { ".frm" => "Form", ".ctl" => "UserControl", _ => "PropertyPage" };
        File.WriteAllText(At(file), $"VERSION 5.00\r\nBegin VB.{root} Shown \r\n   ClientHeight    =   3015\r\n   ClientWidth     =   4560\r\n"
            + "   ScaleHeight     =   3015\r\n   ScaleWidth      =   4560\r\n" + image("Picture1", 0) + image("Picture2", First.Length)
            + "End\r\nAttribute VB_Name = \"Shown\"\r\nAttribute VB_GlobalNameSpace = False\r\nAttribute VB_Creatable = "
            + (root == "Form" ? "False" : "True") + "\r\nAttribute VB_PredeclaredId = " + (root == "Form" ? "True" : "False")
            + "\r\nAttribute VB_Exposed = False\r\n");
        if (pictures)
            File.WriteAllBytes(At(companion), [.. First, .. Second]);
        File.WriteAllText(At("P.vbp"), $"Type=Exe\r\n{root}={file}\r\nName=\"P\"\r\n");
    }

    private static ComponentInstance Control(FormDefinition form, string name) =>
        form.Components.Single(component => component.GetPropertyOrDefault(VBProperties.NameProperty) == name);

    private void Block(string how, string file)
    {
        switch (how)
        {
            case "read-only": File.SetAttributes(At(file), FileAttributes.ReadOnly); break;
            case "open elsewhere": held = new FileStream(At(file), FileMode.Open, FileAccess.Read, FileShare.Read); break;
            case "gone before it's moved":
                // The save finds out when it moves it, with the companion in place, and so on every system.
                AtomicFileWriter.OpenStream.Value = temporary => IsFor(file, temporary) ? new Vanishing(temporary) : null!;
                break;
            default:
                AtomicFileWriter.OpenStream.Value = temporary => IsFor(file, temporary) ? throw new IOException("Disk full") : null!;
                break;
        }
    }

    private static bool IsFor(string file, string temporary) => Path.GetFileName(temporary).StartsWith(file + ".", StringComparison.Ordinal);

    // What's written to it is gone once it's closed, or in place already.
    private sealed class Vanishing(string path, string? to = null) : FileStream(path, FileMode.CreateNew, FileAccess.Write)
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (to is not null && File.Exists(Name))
                File.Move(Name, to, overwrite: true);
            File.Delete(Name);
        }
    }

    private void Free()
    {
        AtomicFileWriter.OpenStream.Value = null;
        held?.Dispose();
        foreach (var file in Directory.GetFiles(directory))
            File.SetAttributes(file, FileAttributes.Normal);
    }

    private static readonly string[] Edits = ["bigger", "as big", "one removed", "both removed", "added"];

    // A companion that's deleted needs no room, and one that isn't there can't be blocked.
    public static TheoryData<string, string, string, bool> OnAFullDisk() => Rows("both removed", "full disk");

    public static TheoryData<string, string, string, bool> NotMoved()
    {
        var rows = new TheoryData<string, string, string, bool>();
        foreach (var file in Designers)
            foreach (var edit in Edits)
                rows.Add(file, edit, "gone before it's moved", false);
        return rows;
    }

    public static TheoryData<string, string, string, bool> NotReplaceable() => Rows("added", "read-only", "open elsewhere");

    private static TheoryData<string, string, string, bool> Rows(string companionNotFor, params string[] ways)
    {
        var rows = new TheoryData<string, string, string, bool>();
        foreach (var file in Designers)
            foreach (var edit in Edits)
                foreach (var how in ways)
                {
                    rows.Add(file, edit, how, false);
                    if (edit != companionNotFor)
                        rows.Add(file, edit, how, true);
                }
        return rows;
    }

    [AvaloniaTheory]
    [MemberData(nameof(OnAFullDisk))]
    [MemberData(nameof(NotMoved))]
    public Task A_save_that_fails_leaves_both_files(string file, string edit, string how, bool companion) =>
        LeavesBoth(file, edit, how, companion);

    // Elsewhere neither keeps a file from being replaced.
    [AvaloniaTheory(Skip = "Windows only", SkipUnless = nameof(OnWindows))]
    [MemberData(nameof(NotReplaceable))]
    public Task A_file_that_cant_be_replaced_leaves_both_files(string file, string edit, string how, bool companion) =>
        LeavesBoth(file, edit, how, companion);

    private async Task LeavesBoth(string file, string edit, string how, bool companion)
    {
        Write(file, pictures: edit != "added");
        var (service, member, designer) = await Open(file);
        var (one, two) = (Control(designer, "Picture1"), Control(designer, "Picture2"));
        var (wanted, other) = edit switch
        {
            "bigger" => (Bigger, Second),
            "as big" => (AsBig, Second),
            "one removed" => (null, Second),
            "both removed" => (null, null),
            _ => (Bigger, (byte[]?)null)
        };
        void Set(byte[]? first, byte[]? second)
        {
            one.SetProperty(VBProperties.PictureProperty, first);
            two.SetProperty(VBProperties.PictureProperty, second);
        }
        bool Unsaved() => member is FormDefinition form ? service.HasUnsavedChanges(form) : service.HasUnsavedChanges((ModuleDefinition)member);
        Func<Task> save = () => member is FormDefinition form ? service.SaveForm(form, saveAs: false)
            : service.SaveModule((ModuleDefinition)member, saveAs: false);
        // As HexIDE writes it, or no edit would leave the text as it is.
        await save();
        Set(wanted, other);
        var before = Directory.GetFiles(directory).ToDictionary(path => path, File.ReadAllBytes);
        var companionKnown = known.TryGet(At(CompanionOf(file)));
        Block(how, companion ? CompanionOf(file) : file);

        var failure = (await save.Should().ThrowAsync<Exception>()).Which;
        failure.Data["HexIDE.FailedFile"].Should().Be(At(companion ? CompanionOf(file) : file), "that's the file the box names");

        Free();
        Directory.GetFiles(directory).Should().BeEquivalentTo(before.Keys, "nothing is added, left over or gone");
        foreach (var (path, bytes) in before)
            File.ReadAllBytes(path).Should().Equal(bytes, "{0} is as it was", path);
        known.TryGet(At(CompanionOf(file))).Should().Be(companionKnown, "it's no change made by another program");
        Unsaved().Should().BeTrue("the edit is still there");
        Set(edit == "added" ? null : First, edit == "added" ? null : Second);
        Unsaved().Should().BeFalse("nothing is left of the edit");
        Set(wanted, other);

        await save();
        var (_, _, again) = await Open(file);
        again.CanSaveFaithfully.Should().BeTrue();
        Control(again, "Picture1").GetPropertyOrDefault(VBProperties.PictureProperty).Should().BeEquivalentTo(wanted);
        Control(again, "Picture2").GetPropertyOrDefault(VBProperties.PictureProperty).Should().BeEquivalentTo(other);
    }

    // Only the pictures are shared (#8756).
    [AvaloniaTheory(Skip = "Needs a symbolic link", SkipUnless = nameof(CanLink))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_companion_thats_a_link_is_written_through_and_given_back(bool fails)
    {
        var (service, form, designer) = await OpenWithSharedPictures();
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        if (fails) Block("gone before it's moved", "Shown.frm");

        var save = () => service.SaveForm(form, saveAs: false);
        if (fails) await save.Should().ThrowAsync<IOException>();
        else await save();

        File.ReadAllBytes(At(Path.Join("shared", "Shown.frx"))).Should().Equal(fails ? [.. First, .. Second] : [.. Bigger, .. Second]);
        new FileInfo(At("Shown.frx")).LinkTarget.Should().Be(At(Path.Join("shared", "Shown.frx")));
    }

    // The form on disk still names its pictures, so they come back beside it. The shared file was never touched.
    [AvaloniaTheory(Skip = "Needs a symbolic link", SkipUnless = nameof(CanLink))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_thats_no_longer_needed_goes_and_is_given_back(bool fails)
    {
        var (service, form, designer) = await OpenWithSharedPictures();
        foreach (var picture in new[] { "Picture1", "Picture2" })
            Control(designer, picture).SetProperty(VBProperties.PictureProperty, null);
        if (fails) Block("gone before it's moved", "Shown.frm");

        var save = () => service.SaveForm(form, saveAs: false);
        if (fails) await save.Should().ThrowAsync<IOException>();
        else await save();

        File.ReadAllBytes(At(Path.Join("shared", "Shown.frx"))).Should().Equal([.. First, .. Second]);
        File.Exists(At("Shown.frx")).Should().Be(fails);
        if (fails) File.ReadAllBytes(At("Shown.frx")).Should().Equal([.. First, .. Second]);
        File.ReadAllText(At("Shown.frm")).Contains("Shown.frx").Should().Be(fails);
    }

    [AvaloniaFact(Skip = "Needs a symbolic link", SkipUnless = nameof(CanLink))]
    public async Task One_that_leads_elsewhere_by_the_time_its_written_isnt_written_where_it_led()
    {
        var (service, form, designer) = await OpenWithSharedPictures();
        var other = At(Path.Join("shared", "Other.frx"));
        File.Copy(At("Shown.frx"), other);
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        var changed = false;
        AtomicFileWriter.OpenStream.Value = temporary =>
        {
            if (IsFor("Shown.frx", temporary) && !changed && (changed = true))
            {
                File.Delete(At("Shown.frx"));
                File.CreateSymbolicLink(At("Shown.frx"), other);
            }
            return null!;
        };

        (await service.SaveForm(form, saveAs: false)).Should().BeTrue();

        changed.Should().BeTrue();
        File.ReadAllBytes(At(Path.Join("shared", "Shown.frx"))).Should().Equal([.. First, .. Second]);
        File.ReadAllBytes(other).Should().Equal([.. Bigger, .. Second]);
        new FileInfo(At("Shown.frx")).LinkTarget.Should().Be(other);
    }

    // The name that was picked is free, and only the pictures beside it are a link. What they lead to, nobody has named.
    [AvaloniaTheory(Skip = "Needs a symbolic link", SkipUnless = nameof(CanLink))]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_link_beside_a_picked_name_is_replaced(bool fails)
    {
        Directory.CreateDirectory(At("shared"));
        var theirs = At(Path.Join("shared", "Theirs.frx"));
        File.WriteAllBytes(theirs, Second);
        Write("Shown.frm", pictures: true);
        var (service, member, _) = await Open("Shown.frm");
        File.CreateSymbolicLink(At("Other.frx"), theirs);
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(At("Other.frm"));
        if (fails) Block("gone before it's moved", "Other.frm");

        var save = () => service.SaveForm((FormDefinition)member, saveAs: true);
        if (fails) await save.Should().ThrowAsync<IOException>();
        else (await save()).Should().BeTrue();

        File.ReadAllBytes(theirs).Should().Equal(Second);
        File.ReadAllBytes(At("Other.frx")).Should().Equal(fails ? Second : [.. First, .. Second]);
        File.Exists(At("Other.frm")).Should().Be(!fails);
    }

    private async Task<(ProjectService Service, FormDefinition Form, FormDefinition Designer)> OpenWithSharedPictures()
    {
        Write("Shown.frm", pictures: true);
        Directory.CreateDirectory(At("shared"));
        File.Move(At("Shown.frx"), At(Path.Join("shared", "Shown.frx")));
        File.CreateSymbolicLink(At("Shown.frx"), At(Path.Join("shared", "Shown.frx")));
        windows.MessageBox(default!).ReturnsForAnyArgs(MessageBoxResult.Yes);
        var (service, member, designer) = await Open("Shown.frm");
        return (service, (FormDefinition)member, designer);
    }

    // It isn't open here, so no second save would bring its pictures back.
    [AvaloniaTheory]
    [InlineData("Shown.frm")]
    [InlineData("Shown.ctl")]
    public async Task A_failed_save_as_over_another_file_leaves_that_ones_pictures(string file)
    {
        Write(file, pictures: true);
        var (service, member, designer) = await Open(file);
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        var other = "Other" + Path.GetExtension(file);
        File.WriteAllText(At(other), "another one");
        File.WriteAllBytes(At(CompanionOf(other)), Second);
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(At(other));
        var before = Directory.GetFiles(directory).ToDictionary(path => path, File.ReadAllBytes);
        Block("gone before it's moved", other);

        var save = () => member is FormDefinition form ? service.SaveForm(form, saveAs: true) : service.SaveModule((ModuleDefinition)member, saveAs: true);

        await save.Should().ThrowAsync<IOException>();
        Directory.GetFiles(directory).Should().BeEquivalentTo(before.Keys, "nothing is added, left over or gone");
        foreach (var (path, bytes) in before)
            File.ReadAllBytes(path).Should().Equal(bytes, "{0} is as it was", path);
    }

    [AvaloniaFact]
    public async Task A_project_save_that_stops_at_a_form_leaves_it_and_the_ones_after_it()
    {
        string[] names = ["One", "Two", "Three"];
        Write("Shown.frm", pictures: true);
        foreach (var name in names)
        {
            File.WriteAllText(At(name + ".frm"), File.ReadAllText(At("Shown.frm")).Replace("Shown", name));
            File.Copy(At("Shown.frx"), At(name + ".frx"));
        }
        File.WriteAllText(At("P.vbp"), "Type=Exe\r\nForm=One.frm\r\nForm=Two.frm\r\nForm=Three.frm\r\nName=\"P\"\r\n");
        var loaded = new List<ProjectDefinition>();
        var service = Ide(loaded);
        await service.OpenProject(At("P.vbp"));
        var project = loaded.Single();
        foreach (var form in project.Forms)
            Control(form, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        byte[][] Files(string name) => [File.ReadAllBytes(At(name + ".frm")), File.ReadAllBytes(At(name + ".frx"))];
        var before = names.ToDictionary(name => name, Files);
        Block("gone before it's moved", "Two.frm");

        await FluentActions.Awaiting(() => service.SaveProject(project, saveAs: false)).Should().ThrowAsync<IOException>();

        Free();
        Files("One").Should().NotBeEquivalentTo(before["One"], "it was written before the one that failed");
        Files("Two").Should().BeEquivalentTo(before["Two"], options => options.WithStrictOrdering());
        Files("Three").Should().BeEquivalentTo(before["Three"], options => options.WithStrictOrdering());
        project.Forms.Select(service.HasUnsavedChanges).Should().Equal([false, true, true]);

        await service.SaveProject(project, saveAs: false);
        project.Forms.Select(service.HasUnsavedChanges).Should().Equal([false, false, false]);
        loaded.Clear();
        await Ide(loaded).OpenProject(At("P.vbp"));
        foreach (var form in loaded.Single().Forms)
            (Control(form, "Picture1").GetPropertyOrDefault(VBProperties.PictureProperty),
                Control(form, "Picture2").GetPropertyOrDefault(VBProperties.PictureProperty)).Should().BeEquivalentTo((Bigger, Second));
    }

    public static bool AdminShareAnswers => CompanionReachableTests.AdminShareAnswers;

    // Reading one that leads to a share has Windows sign in to the host (#5946), and a save has no other reason to.
    [AvaloniaFact(Skip = @"Needs this machine's administrative share, \\localhost\<drive>$.", SkipUnless = nameof(AdminShareAnswers))]
    public async Task A_companion_that_leads_to_another_computer_isnt_read()
    {
        Write("Shown.frm", pictures: true);
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        Directory.CreateDirectory(At("elsewhere"));
        File.WriteAllBytes(At("elsewhere/There.frx"), AsBig);
        File.WriteAllText(At("Other.frm"), "another one");
        File.CreateSymbolicLink(At("Other.frx"), CompanionReachableTests.OnShare(At(@"elsewhere\There.frx")));
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(At("Other.frm"));
        Block("gone before it's moved", "Other.frm");

        await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: true)).Should().ThrowAsync<IOException>();

        File.ReadAllBytes(At("Other.frx")).Should().NotEqual(AsBig, "what's on the other computer was never read");
        LastSaid().Should().Contain($"not put back: {At("Other.frx")}");
        File.ReadAllBytes(At("elsewhere/There.frx")).Should().Equal(AsBig);
    }

    [AvaloniaTheory]
    [InlineData(2)]
    [InlineData(99)]
    public async Task A_companion_that_cant_be_put_back_at_once_is_tried_again(int refused)
    {
        Write("Shown.frm", pictures: true);
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        var before = File.ReadAllBytes(At("Shown.frx"));
        var asked = 0;
        AtomicFileWriter.OpenStream.Value = temporary => IsFor("Shown.frm", temporary) ? new Vanishing(temporary)
            : IsFor("Shown.frx", temporary) && asked++ is > 0 and var again && again <= refused ? throw new IOException("In use") : null!;
        Func<Task> save = () => service.SaveForm((FormDefinition)member, saveAs: false);

        (await save.Should().ThrowAsync<IOException>()).Which.Data["HexIDE.FailedFile"].Should().Be(At("Shown.frm"));

        Said().Should().Contain(At("Shown.frm"));
        Said().EndsWith($"not put back: {At("Shown.frx")}", StringComparison.Ordinal).Should().Be(refused == 99, "that's the last word then");
        File.ReadAllBytes(At("Shown.frx")).Should().Equal(refused == 2 ? before : [.. Bigger, .. Second]);
        service.HasUnsavedChanges((FormDefinition)member).Should().BeTrue();
        AtomicFileWriter.OpenStream.Value = null;
        await save();
        var (_, _, reopened) = await Open("Shown.frm");
        Control(reopened, "Picture1").GetPropertyOrDefault(VBProperties.PictureProperty).Should().BeEquivalentTo(Bigger);
        Control(reopened, "Picture2").GetPropertyOrDefault(VBProperties.PictureProperty).Should().BeEquivalentTo(Second);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_another_program_has_written_there_since_stays(bool removed)
    {
        Write("Shown.frm", pictures: true);
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, removed ? null : Bigger);
        if (removed)
            Control(designer, "Picture2").SetProperty(VBProperties.PictureProperty, null);
        var before = known.TryGet(At("Shown.frx"));
        Block("gone before it's moved", "Shown.frm");
        AfterTheCompanion(() => File.WriteAllText(At("Shown.frx"), "theirs"));

        await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: false)).Should().ThrowAsync<IOException>();

        File.ReadAllText(At("Shown.frx")).Should().Be("theirs");
        known.TryGet(At("Shown.frx")).Should().Be(before, "the next save has to ask about theirs");
        service.HasUnsavedChanges((FormDefinition)member).Should().BeTrue();
    }

    // A virus scanner can take a new file away.
    [AvaloniaFact]
    public async Task One_that_was_taken_away_since_comes_back()
    {
        Write("Shown.frm", pictures: true);
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        Block("gone before it's moved", "Shown.frm");
        AfterTheCompanion(() => File.Delete(At("Shown.frx")));

        await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: false)).Should().ThrowAsync<IOException>();

        File.ReadAllBytes(At("Shown.frx")).Should().Equal([.. First, .. Second]);
    }

    // In each of these no file is left that names places in a companion it doesn't fit.
    [AvaloniaTheory]
    [InlineData("as big")]
    [InlineData("added")]
    [InlineData("a new name")]
    public async Task Nothing_is_said_of_a_companion_that_harms_nobody(string edit)
    {
        Write("Shown.frm", pictures: edit != "added");
        var (service, member, designer) = await Open("Shown.frm");
        var form = (FormDefinition)member;
        await service.SaveForm(form, saveAs: false);
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, edit == "as big" ? AsBig : Bigger);
        var target = edit == "a new name" ? "New.frm" : "Shown.frm";
        if (edit == "a new name")
            File.WriteAllBytes(At("New.frx"), Second);   // left over from a form that's gone
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(At(target));
        Block("gone before it's moved", target);
        // Nobody can read or replace it, so it can't be put back.
        AfterTheCompanion(() => held = new FileStream(At(CompanionOf(target)), FileMode.Open, FileAccess.Read, FileShare.None), CompanionOf(target));

        await FluentActions.Awaiting(() => service.SaveForm(form, saveAs: edit == "a new name")).Should().ThrowAsync<IOException>();

        held.Should().NotBeNull("the companion was written");
        LastSaid().Should().StartWith("not saved: ").And.NotContain("not put back");
    }

    // The folder is on a stick that was pulled, or on a server that went away.
    [AvaloniaFact]
    public async Task A_folder_that_cant_be_reached_any_more_is_no_sign_that_the_companion_is_gone()
    {
        Write("Shown.frm", pictures: true);
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        var away = directory + "-away";
        AfterTheCompanion(() => Directory.Move(directory, away));
        try
        {
            await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: false)).Should().ThrowAsync<IOException>();
        }
        finally { Directory.Move(away, directory); }

        Said().Should().Contain($"not put back: {At("Shown.frx")}");
    }

    [AvaloniaFact]
    public async Task An_edit_of_the_code_alone_leaves_nothing_to_put_back()
    {
        Write("Shown.frm", pictures: true);
        var (service, member, _) = await Open("Shown.frm");
        var form = (FormDefinition)member;
        await service.SaveForm(form, saveAs: false);
        form.UpdateCode(form.Code + "' edited\r\n");
        var before = known.TryGet(At("Shown.frx"));
        Block("gone before it's moved", "Shown.frm");
        AfterTheCompanion(() => held = new FileStream(At("Shown.frx"), FileMode.Open, FileAccess.Read, FileShare.None));

        await FluentActions.Awaiting(() => service.SaveForm(form, saveAs: false)).Should().ThrowAsync<IOException>();

        Said().Should().NotContain("not put back", "it holds what it held");
        known.TryGet(At("Shown.frx")).Should().Be(before);
    }

    [AvaloniaFact]
    public async Task A_put_back_that_worked_and_was_reported_as_failed_is_one_that_worked()
    {
        Write("Shown.frm", pictures: true);
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        var (before, bytes, asked) = (known.TryGet(At("Shown.frx")), File.ReadAllBytes(At("Shown.frx")), 0);
        AtomicFileWriter.OpenStream.Value = temporary => IsFor("Shown.frm", temporary) ? new Vanishing(temporary)
            : IsFor("Shown.frx", temporary) && asked++ > 0 ? new Vanishing(temporary, At("Shown.frx")) : null!;

        await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: false)).Should().ThrowAsync<IOException>();

        File.ReadAllBytes(At("Shown.frx")).Should().Equal(bytes);
        Said().Should().NotContain("not put back");
        known.TryGet(At("Shown.frx")).Should().Be(before);
    }

    // The box before it asked whether to replace the form.
    private string LastSaid() =>
        (string)windows.ReceivedCalls().Last(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox)).GetArguments()[0]!;

    private string Said() =>
        (string)windows.ReceivedCalls().Single(call => call.GetMethodInfo().Name == nameof(IWindowManager.MessageBox)).GetArguments()[0]!;

    // A file server can lose the answer and not the move.
    [AvaloniaFact]
    public async Task A_move_that_was_made_after_all_leaves_the_new_pair()
    {
        Write("Shown.frm", pictures: true);
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        AfterTheCompanion(() => File.Move(Directory.GetFiles(directory, "Shown.frm.*.tmp").Single(), At("Shown.frm"), overwrite: true));

        await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: false)).Should().ThrowAsync<IOException>();

        known.Matches(At("Shown.frm"), File.ReadAllBytes(At("Shown.frm"))).Should().BeTrue("it's no change made by another program");
        service.HasUnsavedChanges((FormDefinition)member).Should().BeTrue("the person was told that it wasn't saved");
        var (_, _, again) = await Open("Shown.frm");
        Control(again, "Picture1").GetPropertyOrDefault(VBProperties.PictureProperty).Should().BeEquivalentTo(Bigger);
        Control(again, "Picture2").GetPropertyOrDefault(VBProperties.PictureProperty).Should().BeEquivalentTo(Second);
    }

    // The same one step earlier: the companion's own move was made, and the save stops there with the form as it was.
    [AvaloniaFact]
    public async Task A_companion_that_was_replaced_after_all_is_put_back()
    {
        Write("Shown.frm", pictures: true);
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, Bigger);
        var (files, before, asked) = (new[] { "Shown.frm", "Shown.frx" }.Select(name => File.ReadAllBytes(At(name))).ToArray(), known.TryGet(At("Shown.frx")), 0);
        AtomicFileWriter.OpenStream.Value = temporary =>
            IsFor("Shown.frx", temporary) && asked++ == 0 ? new Vanishing(temporary, At("Shown.frx")) : null!;

        var failure = (await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: false)).Should().ThrowAsync<IOException>()).Which;

        failure.Data["HexIDE.FailedFile"].Should().Be(At("Shown.frx"));
        File.ReadAllBytes(At("Shown.frm")).Should().Equal(files[0]);
        File.ReadAllBytes(At("Shown.frx")).Should().Equal(files[1]);
        known.TryGet(At("Shown.frx")).Should().Be(before);
        service.HasUnsavedChanges((FormDefinition)member).Should().BeTrue();
        Said().Should().NotContain("not put back");
        Directory.GetFiles(directory, "*.tmp").Should().BeEmpty();
    }

    // What HexIDE knows of the companion changes right after the file does, and before the form's own file is moved.
    private void AfterTheCompanion(Action happens, string companion = "Shown.frx")
    {
        known.Changed = path =>
        {
            if (path != At(companion))
                return;
            known.Changed = null;
            happens();
        };
    }

    private sealed class Store : IFileBaselineStore
    {
        private readonly FileBaselineStore store = new();
        public Action<string>? Changed { get; set; }

        public FileBaseline? TryGet(string path) => store.TryGet(path);
        public void Record(string path, byte[] content) { store.Record(path, content); Changed?.Invoke(path); }
        public void Record(string path, string content) => store.Record(path, content);
        public void Record(string path, FileBaseline baseline) => store.Record(path, baseline);
        public bool Matches(string path, byte[] diskContent) => store.Matches(path, diskContent);
        public void Remove(string path) { store.Remove(path); Changed?.Invoke(path); }
        public IReadOnlyDictionary<string, FileBaseline> Snapshot() => store.Snapshot();
    }

    // Its folder lets others read it, and the file itself doesn't.
    [AvaloniaTheory]
    [InlineData("bigger")]
    [InlineData("both removed")]
    public async Task A_companion_that_comes_back_is_open_to_nobody_new(string edit)
    {
        Write("Shown.frm", pictures: true);
        var frx = At("Shown.frx");
        if (OperatingSystem.IsWindows())
        {
            var closed = new FileSecurity();
            closed.SetSecurityDescriptorSddlForm($"D:P(A;;FA;;;{WindowsIdentity.GetCurrent().User})", AccessControlSections.Access);
            new FileInfo(frx).SetAccessControl(closed);
        }
        else
            File.SetUnixFileMode(frx, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        // Windows marks a list it has worked out itself with AI, which says nothing about who may do what.
        string Allowed(string? path = null) => OperatingSystem.IsWindows()
            ? new FileInfo(path ?? frx).GetAccessControl(AccessControlSections.Access).GetSecurityDescriptorSddlForm(AccessControlSections.Access)
                .Replace("D:PAI(", "D:P(")
            : File.GetUnixFileMode(path ?? frx).ToString();
        var before = Allowed();
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, edit == "bigger" ? Bigger : null);
        if (edit == "both removed")
            Control(designer, "Picture2").SetProperty(VBProperties.PictureProperty, null);
        Block("gone before it's moved", "Shown.frm");

        await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: false)).Should().ThrowAsync<IOException>();

        File.ReadAllBytes(frx).Should().Equal([.. First, .. Second]);
        File.WriteAllText(At("new.txt"), "");
        Allowed(At("new.txt")).Should().NotBe(before, "a file made here is open to more, or this would show nothing");
        Allowed().Should().Be(before);
    }

    // Reading it first is only for putting it back, and a save that needs none goes on without.
    [AvaloniaFact(Skip = "Needs a symbolic link", SkipUnless = nameof(CanLink))]
    public async Task A_companion_that_cant_be_read_is_replaced_as_ever()
    {
        Write("Shown.frm", pictures: true);
        var (service, member, _) = await Open("Shown.frm");
        File.WriteAllText(At("Other.frm"), "another one");
        File.CreateSymbolicLink(At("Other.frx"), At("nowhere.frx"));
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(At("Other.frm"));

        (await service.SaveForm((FormDefinition)member, saveAs: true)).Should().BeTrue();

        File.ReadAllBytes(At("Other.frx")).Should().Equal([.. First, .. Second]);
        File.Exists(At("nowhere.frx")).Should().BeFalse();
    }

    public static bool SomeAreUnreadable => OperatingSystem.IsWindows() ? IDE.WindowsRightsOnSaveTests.IsRefused : !Environment.IsPrivilegedProcess;

    [AvaloniaFact(Skip = "This process may read any file", SkipUnless = nameof(SomeAreUnreadable))]
    public async Task One_that_cant_be_read_ends_the_save_before_anything_is_written()
    {
        Write("Shown.frm", pictures: true);
        var (service, member, _) = await Open("Shown.frm");
        File.WriteAllText(At("Other.frm"), "another one");
        File.WriteAllBytes(At("Other.frx"), Second);
        if (OperatingSystem.IsWindows())
        {
            // Its owner may replace it, and nobody may read it.
            var closed = new FileSecurity();
            closed.SetSecurityDescriptorSddlForm("D:P(A;;0x10116;;;OW)", AccessControlSections.Access);
            new FileInfo(At("Other.frx")).SetAccessControl(closed);
        }
        else
            File.SetUnixFileMode(At("Other.frx"), UnixFileMode.UserWrite);
        windows.SaveFilePickerAsync(Arg.Any<Avalonia.Platform.Storage.FilePickerSaveOptions>(), Arg.Any<string?>()).Returns(At("Other.frm"));
        var before = new FileInfo(At("Other.frx")).LastWriteTimeUtc;

        await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: true)).Should().ThrowAsync<UnauthorizedAccessException>();

        LastSaid().Should().StartWith("not saved: ").And.Contain(At("Other.frx")).And.NotContain("not put back");
        File.ReadAllText(At("Other.frm")).Should().Be("another one");
        new FileInfo(At("Other.frx")).LastWriteTimeUtc.Should().Be(before);
        Directory.GetFiles(directory, "*.tmp").Should().BeEmpty();
        File.Delete(At("Other.frx"));   // tidying up can't touch it as it is
    }

    public static bool CanLink => !OperatingSystem.IsWindows() || SymbolicLinks.RunTests;

    [AvaloniaTheory]
    [InlineData("bigger", new[] { 2, 2 })]
    [InlineData("added", new[] { 1, 3 })]
    [InlineData("both removed", new[] { 1 })]
    public async Task A_language_server_is_told_of_the_way_there_and_the_way_back(string edit, int[] told)
    {
        Write("Shown.frm", pictures: edit != "added");
        var (service, member, designer) = await Open("Shown.frm");
        Control(designer, "Picture1").SetProperty(VBProperties.PictureProperty, edit == "both removed" ? null : Bigger);
        if (edit == "both removed")
            Control(designer, "Picture2").SetProperty(VBProperties.PictureProperty, null);
        server.ClearReceivedCalls();
        Block("gone before it's moved", "Shown.frm");

        await FluentActions.Awaiting(() => service.SaveForm((FormDefinition)member, saveAs: false)).Should().ThrowAsync<IOException>();

        server.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(ILspClient.NotifyWatchedFile))
            .Select(call => ((string)call.GetArguments()[0]!, (int)call.GetArguments()[1]!))
            .Should().Equal(told.Select(kind => (At("Shown.frx"), kind)));
    }
}
