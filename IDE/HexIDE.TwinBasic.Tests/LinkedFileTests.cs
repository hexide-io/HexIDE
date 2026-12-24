using System.Collections.Immutable;
using System.Text;

namespace HexIDE.TwinBasic.Tests;

/// <summary>
/// A file twinBASIC keeps outside the project, saved by BETA 1064: flag 8, with the file's path as the entry's content
/// (docs/twinbasic-oracle/a-linked-file.md).
/// </summary>
public sealed class LinkedFileTests : IDisposable
{
    private const string Files = "tb1064-01-linked-files.twinproj", Form = "tb1064-02-linked-form.twinproj";
    private readonly string directory = Path.Combine(Path.GetTempPath(), "hexide-linked-" + Guid.NewGuid());

    public LinkedFileTests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, true);

    [Theory]
    [InlineData(Files, "RelMod.twin", @"\NewProject\Sources\RelMod.twin")]
    [InlineData(Files, "AbsMod.twin", @"C:\tbo\abs\AbsMod.twin")]
    [InlineData(Files, "UpMod.twin", @"..\up\UpMod.twin")]
    [InlineData(Files, "NetMod.twin", @"\\localhost\C$\tbo\net\NetMod.twin")]
    [InlineData(Files, "Legacy.bas", @"\NewProject\Sources\Legacy.bas")]
    [InlineData(Files, "Thing.cls", @"\NewProject\Sources\Thing.cls")]
    [InlineData(Form, "RelMod.twin", @"\café Ω 日\RelMod.twin")]
    [InlineData(Form, "Form1.twin", @"\NewProject\Sources\Form1.twin")]
    [InlineData(Form, "Form1.tbform", @"\NewProject\Sources\Form1.tbform")]
    public void A_linked_entry_has_a_path_and_no_text(string fixture, string name, string path)
    {
        var linked = Document(Open(fixture), name);
        linked.ReadText().Should().Be(new ArchiveText(ArchiveTextStatus.Linked, null));
        linked.LinkedPath.Should().Be(path);
    }

    [Fact]
    public void An_embedded_entry_beside_linked_ones_reads_as_before()
    {
        var form = Document(Open(Files), "Form1.twin");
        form.ReadText().Text.Should().Contain("Class Form1");
        form.LinkedPath.Should().BeNull();
    }

    [Theory]
    [InlineData(0u, ArchiveTextStatus.Available)]
    [InlineData(1u, ArchiveTextStatus.Available)] // 1 and 2 hide an entry
    [InlineData(3u, ArchiveTextStatus.Available)]
    [InlineData(8u, ArchiveTextStatus.Linked)]
    [InlineData(9u, ArchiveTextStatus.Linked)]
    [InlineData(4u, ArchiveTextStatus.UnknownFlags)]
    [InlineData(16u, ArchiveTextStatus.UnknownFlags)]
    [InlineData(24u, ArchiveTextStatus.UnknownFlags)] // linked, and something else besides
    [InlineData(0x80000000u, ArchiveTextStatus.UnknownFlags)]
    public void Only_an_entry_whose_flags_are_known_shows_its_content_as_text(uint flags, ArchiveTextStatus status)
    {
        var document = Document(Create(flags), "Main.twin");
        document.ReadText().Status.Should().Be(status);
        document.ReadText().Text.Should().Be(status == ArchiveTextStatus.Available ? "content" : null);
        document.LinkedPath.Should().Be(status == ArchiveTextStatus.Linked ? "content" : null);
    }

    [Fact]
    public void Saving_another_source_gives_every_link_back_byte_for_byte()
    {
        var snapshot = Open(Files);
        var form = Document(snapshot, "Form1.twin");
        var edited = form.ReadText().Text + "' edited\r\n";
        ArchiveProjectSave.Save(snapshot, new Dictionary<ArchiveEntryIdentity, string> { [form.Identity] = edited });

        // The one change is Form1's own content and revision, so putting those back gives the file twinBASIC saved.
        var saved = Read(snapshot.ContainerPath);
        Document(saved, "Form1.twin").ReadText().Text.Should().Be(edited);
        using var restored = new MemoryStream();
        TwinBasicContainerWriter.Write(saved.Container with
        { Root = (TwinBasicDirectory)Replace(saved.Container.Root, "Form1.twin", form.File) },
            restored, cancellationToken: TestContext.Current.CancellationToken);
        restored.ToArray().Should().Equal(Fixture(Files));
    }

    [Theory]
    [InlineData(8u)]
    [InlineData(4u)]
    public void Text_for_an_entry_that_holds_none_is_never_written(uint flags)
    {
        var snapshot = Create(flags);
        var before = File.ReadAllBytes(snapshot.ContainerPath);
        Action save = () => ArchiveProjectSave.Save(snapshot, new Dictionary<ArchiveEntryIdentity, string>
        { [Document(snapshot, "Main.twin").Identity] = "Module Main" });
        save.Should().Throw<ArchiveSaveException>().Where(e => e.Failure == ArchiveSaveFailure.CannotRoundTrip);
        File.ReadAllBytes(snapshot.ContainerPath).Should().Equal(before);
    }

    [Theory]
    [InlineData(0u, true)]
    [InlineData(1u, true)]
    [InlineData(8u, false)]
    [InlineData(4u, false)]
    public void Only_an_entry_whose_flags_are_known_and_not_linked_can_be_renamed_or_deleted(uint flags, bool offered)
    {
        var snapshot = Create(flags);
        var before = File.ReadAllBytes(snapshot.ContainerPath);
        var identity = Document(snapshot, "Main.twin").Identity;
        foreach (var operation in new[] { ArchiveStructureOperation.Rename, ArchiveStructureOperation.Delete })
        {
            ArchiveProjectStructure.CanEdit(snapshot, identity, operation).Should().Be(offered);
            if (offered) continue;
            Action save = () => ArchiveProjectStructure.Save(snapshot, identity, operation, "Other");
            save.Should().Throw<ArchiveStructureException>().Where(e => e.Failure == ArchiveStructureFailure.Unmeasured);
        }
        File.ReadAllBytes(snapshot.ContainerPath).Should().Equal(before);
    }

    [Theory]
    [InlineData(0u, "Standard DLL")]
    [InlineData(8u, null)]
    [InlineData(4u, null)]
    public void Settings_the_project_does_not_hold_are_never_read(uint flags, string? buildType)
    {
        var settings = """{"project.buildType": "Standard DLL", "project.depAware": true}""";
        var project = new TwinBasicContainer(1, new("Project", 0, 0, 0,
            [new TwinBasicFile("Settings", 0, flags, 4, [.. Encoding.UTF8.GetBytes(settings)], [])]));
        TwinBasicCompilationConstants.BuildTypeOf(project).Should().Be(buildType);
        Func<CompilerStub> stub = () => CompilerStub.ForProject(project);
        if (flags == 0) stub().DepAware.Should().BeTrue();
        else stub.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void A_path_too_long_to_show_is_cut()
    {
        var path = Document(Create(8, new string('x', 5000)), "Main.twin").LinkedPath;
        path.Should().Be(new string('x', 1024) + "…");
    }

    [Fact]
    public void Bytes_that_are_not_UTF8_still_show_something()
    {
        var file = new TwinBasicFile("Main.twin", 0, 8, 0, [(byte)'a', 0xFF, (byte)'b'], []);
        Document(Create(file), "Main.twin").LinkedPath.Should().Be("a\uFFFDb");
    }

    private ArchiveProjectSnapshot Open(string fixture)
    {
        var path = Path.Combine(directory, "project.twinproj");
        File.WriteAllBytes(path, Fixture(fixture));
        return Read(path);
    }

    private ArchiveProjectSnapshot Create(uint flags, string content = "content") =>
        Create(new TwinBasicFile("Main.twin", 5, flags, 0, [.. Encoding.UTF8.GetBytes(content)], []));

    private ArchiveProjectSnapshot Create(TwinBasicFile file)
    {
        var path = Path.Combine(directory, "project.twinproj");
        using (var output = File.Create(path))
            TwinBasicContainerWriter.Write(new(1, new("Project", 0, 0, 0,
                [new TwinBasicDirectory("Sources", 0, 0, 3, [file])])), output);
        return Read(path);
    }

    private static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static ArchiveProjectSnapshot Read(string path)
    {
        using var input = File.OpenRead(path);
        return ArchiveProjectSnapshot.Read(input, path, cancellationToken: TestContext.Current.CancellationToken);
    }

    private static ArchiveProjectDocument Document(ArchiveProjectSnapshot snapshot, string name) =>
        (ArchiveProjectDocument)((ArchiveProjectFolder)snapshot.Root.Children.Single(c => c.Name == "Sources"))
        .Children.Single(c => c.Name == name);

    private static TwinBasicEntry Replace(TwinBasicEntry entry, string name, TwinBasicFile with) =>
        entry is TwinBasicDirectory folder
            ? folder with { Children = folder.Children.Select(c => Replace(c, name, with)).ToImmutableArray() }
            : entry.Name == name ? with : entry;
}
