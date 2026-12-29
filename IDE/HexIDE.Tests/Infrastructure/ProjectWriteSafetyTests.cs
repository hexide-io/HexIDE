using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Tests.Infrastructure;

public sealed class ProjectWriteSafetyTests
{
    [Fact]
    public void Folderless_project_refusal_names_the_menu_route_and_keeps_the_answer()
    {
        var project = StandInForms.CreateProjectWithForm("Project1");
        project.WorkingDirectory = null;
        var form = project.Forms[0];
        form.AbsolutePath = null;
        ScriptedFileDialogs.Clear();
        try
        {
            ScriptedFileDialogs.AnswerNextWith(Path.Combine(Path.GetTempPath(), "Form1.frm"));
            var refusal = ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out _);
            refusal.Should().Contain("project has no folder").And.Contain("File/Save Project1")
                .And.Contain("forms, then modules, then the project file").And.Contain("clear_file_dialog_answers");
            ScriptedFileDialogs.Pending.Should().Be(1);
        }
        finally { ScriptedFileDialogs.Clear(); }
    }

    [Vb6Format]
    [Theory]
    [InlineData(".frm", ".frx")]
    [InlineData(".ctl", ".ctx")]
    [InlineData(".pag", ".pgx")]
    public void Preserves_source_and_companion_bytes(string extension, string companionExtension)
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-2504-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var project = StandInForms.CreateProjectWithForm("Project1");
            project.AbsolutePath = Path.Combine(directory, "Project1.vbp");
            var form = project.Forms[0];
            form.AbsolutePath = Path.Combine(directory, "Form1" + extension);
            var companion = Path.ChangeExtension(form.AbsolutePath, companionExtension);
            File.WriteAllBytes(form.AbsolutePath, [0, 128, 255]);
            File.WriteAllBytes(companion, [255, 128, 0]);
            ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out var note).Should().BeNull();
            foreach (var path in new[] { form.AbsolutePath, companion })
            {
                var backup = Directory.GetFiles(directory, Path.GetFileName(path) + ".hexide-recovery-*")
                    .Should().ContainSingle().Subject;
                File.ReadAllBytes(backup).Should().Equal(File.ReadAllBytes(path));
                note.Should().StartWith(" To undo, copy ").And.Contain($"'{Path.GetFileName(backup)}'").And.Contain($"'{Path.GetFileName(path)}'")
                    .And.NotContain(directory);
            }
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Vb6Format]
    [Fact]
    public void Keeps_only_the_newest_recovery_files_for_a_document()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-2504-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var project = StandInForms.CreateProjectWithForm("Project1");
            project.AbsolutePath = Path.Combine(directory, "Project1.vbp");
            var form = project.Forms[0];
            form.AbsolutePath = Path.Combine(directory, "Form1.frm");
            for (var write = 0; write < 8; write++)
            {
                File.WriteAllText(form.AbsolutePath, "version " + write);
                ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out _).Should().BeNull();
                foreach (var file in Directory.GetFiles(directory, "Form1.frm.hexide-recovery-*"))
                    if (File.ReadAllText(file) == "version " + write)
                        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(write - 100));
            }
            Directory.GetFiles(directory, "Form1.frm.hexide-recovery-*").Select(File.ReadAllText)
                .Should().BeEquivalentTo("version 3", "version 4", "version 5", "version 6", "version 7");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    public static bool CanCreateSymbolicLinks => SymbolicLinks.RunTests;

    [Vb6Format]
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public void A_link_above_the_project_folder_is_not_refused_but_one_inside_it_is()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-2504-" + Guid.NewGuid().ToString("N"));
        var real = Path.Combine(directory, "real");
        Directory.CreateDirectory(Path.Combine(real, "inner"));
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(directory, "via"), real);
            var projectFolder = Path.Combine(directory, "via");
            var project = StandInForms.CreateProjectWithForm("Project1");
            project.AbsolutePath = Path.Combine(projectFolder, "Project1.vbp");
            var form = project.Forms[0];
            form.AbsolutePath = Path.Combine(projectFolder, "Form1.frm");
            ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out _).Should().BeNull();

            Directory.CreateSymbolicLink(Path.Combine(real, "linked"), Path.Combine(real, "inner"));
            form.AbsolutePath = Path.Combine(projectFolder, "linked", "Form1.frm");
            ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out _).Should().Contain("linked path");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    public static bool NotOnWindows => !OperatingSystem.IsWindows();

    // Off Windows, File.GetAttributes on a link stats its target as well, so a target under an automounted network path
    // was contacted before the link was refused (#7189). The walk reads the part above the link through the attributes
    // seam and never the link, whose target a read through the seam would stat.
    [Vb6Format]
    [Fact(Skip = "Windows reads a link's own attributes without following it", SkipUnless = nameof(NotOnWindows))]
    public void A_link_inside_the_project_is_refused_without_its_attributes_being_read()
    {
        var directory = ResolvedTemp.CreateDirectory("hexide-7189-");
        var inner = Directory.CreateDirectory(Path.Combine(directory, "project", "inner")).FullName;
        var link = Path.Combine(inner, "linked");
        Directory.CreateSymbolicLink(link, Directory.CreateDirectory(Path.Combine(directory, "away")).FullName);
        var attributesOf = LocalPath.Attributes;
        var asked = new List<string>();
        try
        {
            var project = StandInForms.CreateProjectWithForm("Project1");
            project.AbsolutePath = Path.Combine(directory, "project", "Project1.vbp");
            var form = project.Forms[0];
            form.AbsolutePath = Path.Combine(link, "Form1.frm");
            LocalPath.Attributes = path =>
            {
                asked.Add(path);
                return attributesOf(path);
            };

            ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out _).Should().Contain($"linked path '{link}'");
            asked.Should().Contain(inner, "the part above the link is read through the seam");
            asked.Should().NotContain(path => path == link || path.StartsWith(link + Path.DirectorySeparatorChar, StringComparison.Ordinal),
                "reading the link's attributes would stat its target");
        }
        finally
        {
            LocalPath.Attributes = attributesOf;
            Directory.Delete(directory, recursive: true);
        }
    }

    [Vb6Format]
    [Theory(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    [InlineData(false)]
    [InlineData(true)]
    public void Refuses_a_linked_companion_before_creating_any_recovery_file(bool dangling)
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-2504-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var project = StandInForms.CreateProjectWithForm("Project1");
            project.AbsolutePath = Path.Combine(directory, "Project1.vbp");
            var form = project.Forms[0];
            form.AbsolutePath = Path.Combine(directory, "Form1.frm");
            File.WriteAllText(form.AbsolutePath, "source");
            var victim = Path.Combine(directory, "victim");
            if (!dangling) File.WriteAllText(victim, "user bytes");
            File.CreateSymbolicLink(Path.ChangeExtension(form.AbsolutePath, ".frx"), victim);
            ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out _).Should().Contain("linked path");
            Directory.GetFiles(directory, "*.hexide-recovery-*").Should().BeEmpty();
            if (!dangling) File.ReadAllText(victim).Should().Be("user bytes");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    // Tidying runs after the write, so a recovery copy it can't remove must not fail the call. Windows refuses to
    // delete a file another handle holds without FileShare.Delete; Linux deletes it anyway, so the lock proves
    // nothing there.
    [Vb6Format]
    [WindowsOnlyFact]
    public void A_copy_that_cannot_be_removed_is_kept_and_named()
    {
        var directory = Path.Combine(Path.GetTempPath(), "hexide-3902-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var project = StandInForms.CreateProjectWithForm("Project1");
            project.AbsolutePath = Path.Combine(directory, "Project1.vbp");
            var form = project.Forms[0];
            form.AbsolutePath = Path.Combine(directory, "Form1.frm");
            File.WriteAllText(form.AbsolutePath, "unchanged");
            var attempt = new ProjectWriteSafety.WriteAttempt();
            ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out _, attempt).Should().BeNull();
            var backup = Directory.GetFiles(directory, "Form1.frm.hexide-recovery-*").Should().ContainSingle().Subject;
            string note;
            using (new FileStream(backup, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                note = attempt.FailureNote;
                attempt.Invoking(a => a.Dispose()).Should().NotThrow();
            }
            File.Exists(backup).Should().BeTrue();
            note.Should().Contain(backup);
            attempt.Dispose();
            File.Exists(backup).Should().BeFalse("with the lock gone, an unchanged file's copy is removed");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    public static bool LinksOffWindows => NotOnWindows && SymbolicLinks.RunTests;

    // A link named like a recovery file isn't one this write made (#7215). Five older copies, then two links, then this
    // write's own copy: counted as copies, the links would take two of the five places and three real copies would go.
    [Vb6Format]
    [Fact(Skip = SymbolicLinks.SkipReason, SkipUnless = nameof(CanCreateSymbolicLinks))]
    public void A_link_named_like_a_recovery_file_is_neither_counted_nor_removed()
    {
        var directory = ResolvedTemp.CreateDirectory("hexide-7215-");
        try
        {
            var form = FormIn(directory, out var outside, out var links);

            ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out _).Should().BeNull();

            Directory.GetFiles(Path.GetDirectoryName(form.AbsolutePath)!, "Form1.frm.hexide-recovery-*").Where(copy => new FileInfo(copy).LinkTarget is null)
                .Select(File.ReadAllText).Should().BeEquivalentTo("source", "copy 1", "copy 2", "copy 3", "copy 4");
            links.Should().AllSatisfy(link => new FileInfo(link).LinkTarget.Should().NotBeNull());
            File.ReadAllText(Path.Combine(outside, "target.txt")).Should().Be("kept");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    // Off Windows a link is asked where it leads by .NET's listing, so pruning reached a host a link beside the document
    // led to (#7215). With every entry's type unknown, each entry is read through the attributes seam unless it is a
    // link: the copies are, and the links never are.
    [Vb6Format]
    [Fact(Skip = "readdir is the listing off Windows only", SkipUnless = nameof(LinksOffWindows))]
    public void Recovery_files_are_found_without_asking_about_a_link()
    {
        var directory = ResolvedTemp.CreateDirectory("hexide-7215-");
        var entryType = FolderEntries.EntryType;
        var attributesOf = LocalPath.Attributes;
        var asked = new List<string>();
        try
        {
            var form = FormIn(directory, out _, out var links);
            var copies = Directory.GetFiles(Path.GetDirectoryName(form.AbsolutePath)!, "Form1.frm.hexide-recovery-*").Where(copy => new FileInfo(copy).LinkTarget is null).ToList();
            FolderEntries.EntryType = _ => 0;
            LocalPath.Attributes = path =>
            {
                asked.Add(path);
                return attributesOf(path);
            };

            ProjectWriteSafety.Prepare(DocumentIdentity.For(form), out _).Should().BeNull();

            asked.Should().Contain(copies);
            asked.Should().NotContain(links);
        }
        finally
        {
            FolderEntries.EntryType = entryType;
            LocalPath.Attributes = attributesOf;
            Directory.Delete(directory, recursive: true);
        }
    }

    // A form in a project folder with five recovery files an hour or more old, and beside them links named like recovery
    // files: to a file, to a folder and to nothing, all outside the project folder.
    private static FormDefinition FormIn(string directory, out string outside, out List<string> links)
    {
        var project = StandInForms.CreateProjectWithForm("Project1");
        var folder = Directory.CreateDirectory(Path.Combine(directory, "project")).FullName;
        project.AbsolutePath = Path.Combine(folder, "Project1.vbp");
        var form = project.Forms[0];
        form.AbsolutePath = Path.Combine(folder, "Form1.frm");
        File.WriteAllText(form.AbsolutePath, "source");
        for (var copy = 1; copy <= 5; copy++)
        {
            var name = form.AbsolutePath + ".hexide-recovery-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(name, "copy " + copy);
            File.SetLastWriteTimeUtc(name, DateTime.UtcNow.AddHours(-copy));
        }
        outside = Directory.CreateDirectory(Path.Combine(directory, "outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "target.txt"), "kept");
        links = [form.AbsolutePath + ".hexide-recovery-file", form.AbsolutePath + ".hexide-recovery-folder", form.AbsolutePath + ".hexide-recovery-dangling"];
        File.CreateSymbolicLink(links[0], Path.Combine(outside, "target.txt"));
        Directory.CreateSymbolicLink(links[1], outside);
        File.CreateSymbolicLink(links[2], Path.Combine(outside, "missing.txt"));
        return form;
    }
}
