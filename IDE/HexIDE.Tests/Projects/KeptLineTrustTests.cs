using System.Reflection;
using System.Text.RegularExpressions;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.Projects;

/// <summary>
/// A project's file can name code HexIDE doesn't load: a designer, a UserDocument, a resource file, or a member it couldn't read.
/// VB6 compiles those all the same, so a build, an external debugger and a language server wait on them as on the project's
/// other files. HexIDE's own F5 doesn't, since it never runs them.
/// </summary>
public sealed class KeptLineTrustTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-kept-lines-").FullName;
    private readonly HashSet<string> marked = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> asked = [];
    private readonly Func<string, FileAttributes> attributes = LocalPath.Attributes;

    public void Dispose()
    {
        LocalPath.Attributes = attributes;
        Directory.Delete(directory, recursive: true);
    }

    [Theory]
    [InlineData("Designer=Report.dsr", "Report.dsr")]
    [InlineData("designer = Report.dsr", "Report.dsr")]
    [InlineData("UserDocument=Page.dob", "Page.dob")]
    [InlineData("UserDocument=Page; Page.dob", "Page.dob")]
    [InlineData("ResFile32=\"Strings.res\"", "Strings.res")]
    [InlineData("ResFile32=Strings.res", "Strings.res")]
    [InlineData(@"Designer=sub\Report.dsr", "Report.dsr")]
    // HexIDE carries a Module= line's file as a document when it isn't VB6 source by its extension. VB6 compiles it.
    [InlineData("Module=Notes; Notes.txt", "Notes.txt")]
    [InlineData("Class=Notes; Notes.txt", "Notes.txt")]
    public async Task A_downloaded_file_a_kept_line_names_is_asked_about_before_anything_but_HexIDE_builds_it(string line, string file)
    {
        var path = Write(file.StartsWith("Report", StringComparison.Ordinal) && line.Contains('\\') ? Path.Join("sub", file) : file);
        var project = await Load(line);
        marked.Add(path);
        var trust = Trust();

        trust.Unapproved(project).Should().ContainSingle().Which.Should().Be(new UntrustedFile(path, CodeOrigin.Downloaded));
        trust.ReachEvidence(project).Should().ContainSingle().Which.Path.Should().Be(path, "a language server reads the project's file itself");
        trust.Unapproved(project, hexIdeRuns: true).Should().BeEmpty("HexIDE never runs it");
    }

    // The load drops a member it can't find, and the file can arrive afterwards.
    [Fact]
    public async Task A_member_missing_at_the_load_is_asked_about_once_it_is_there()
    {
        var project = await Load("Form=Later.frm");
        project.Forms.Should().BeEmpty();
        var path = Write("Later.frm");
        marked.Add(path);

        Trust().Unapproved(project).Select(file => file.Path).Should().Equal(path);
    }

    // An old project often names a member by an absolute path this computer doesn't have. It leads nowhere else, so there is
    // nothing to ask, however its line is written: a path after "Name; " has its colon past a drive letter's place, and must not
    // be read whole as a file stream.
    [Theory]
    [InlineData(@"Module=modUtil; C:\hexide-no-such-folder\modUtil.bas")]
    [InlineData(@"Class=clsUtil; C:\hexide-no-such-folder\clsUtil.cls")]
    [InlineData(@"UserControl=ctlUtil; C:\hexide-no-such-folder\ctlUtil.ctl")]
    [InlineData(@"UserDocument=docUtil; C:\hexide-no-such-folder\docUtil.dob")]
    [InlineData(@"Form=C:\hexide-no-such-folder\Form9.frm")]
    [InlineData(@"Designer=C:\hexide-no-such-folder\Report.dsr")]
    public async Task A_member_missing_from_an_absolute_path_on_this_computer_asks_nothing(string line)
    {
        var project = await Load(line);
        project.RefusedMembers.Should().BeEmpty();
        var trust = Trust();

        trust.Unapproved(project).Should().BeEmpty();
        trust.ReachEvidence(project).Should().BeEmpty();
    }

    // Each part of a line that could be its path is still judged.
    [Theory]
    [InlineData(@"UserDocument=Page; \\192.0.2.1\hexide\Page.dob", @"\\192.0.2.1\hexide\Page.dob")]
    [InlineData(@"UserDocument=\\192.0.2.1\hexide\Page;1.dob", @"\\192.0.2.1\hexide\Page;1.dob")]
    public async Task A_path_on_another_computer_is_found_on_either_side_of_a_semicolon(string line, string written)
    {
        Trust().Unapproved(await Load(line)).Should().ContainSingle().Which.Written.Should().Be(written);
    }

    [Theory]
    [InlineData("RelatedDoc=Notes.txt")]
    [InlineData("Path32=\"Notes.txt\"")]
    [InlineData("HelpFile=\"Notes.txt\"")]
    [InlineData("Name=\"Notes.txt\"")]
    public async Task A_file_no_build_compiles_is_not_asked_about(string line)
    {
        marked.Add(Write("Notes.txt"));

        Trust().Unapproved(await Load(line)).Should().BeEmpty();
    }

    // VB6 stops reading keys at the first section header (measured), so a line after it compiles nothing.
    [Fact]
    public async Task A_line_after_a_section_header_is_not_asked_about()
    {
        marked.Add(Write("Report.dsr"));

        Trust().Unapproved(await Load("[Custom]\r\nDesigner=Report.dsr")).Should().BeEmpty();
    }

    // Nothing has judged a kept line's path when it's asked about, so it's judged first. This records every question the walk
    // asks the file system, and the mark isn't read at all.
    [Theory]
    [InlineData(@"Designer=\\192.0.2.1\hexide\Report.dsr")]
    [InlineData("Designer=//192.0.2.1/hexide/Report.dsr")]
    [InlineData(@"UserDocument=\\192.0.2.1\hexide\Page.dob")]
    [InlineData(@"ResFile32=""\\192.0.2.1\hexide\Strings.res""")]
    public async Task One_on_another_computer_is_named_as_written_and_nothing_reaches_for_it(string line)
    {
        var project = await Load(line);
        var touched = new List<string>();
        LocalPath.Attributes = path => { touched.Add(path); return attributes(path); };
        var trust = Trust();

        var file = trust.Unapproved(project).Should().ContainSingle().Subject;

        file.Origin.Should().Be(CodeOrigin.Refused);
        file.Written.Should().Be(line[(line.IndexOf('=') + 1)..].Trim('"'));
        touched.Concat(asked).Should().NotContain(path => path.Contains("192.0.2.1"));
        trust.Unapproved(project, hexIdeRuns: true).Should().BeEmpty();
    }

    public static bool CanLink => HexIDE.Tests.Infrastructure.SymbolicLinks.RunTests;

    [Fact(Skip = HexIDE.Tests.Infrastructure.SymbolicLinks.SkipReason, SkipUnless = nameof(CanLink))]
    public async Task One_through_a_link_off_this_computer_is_not_read()
    {
        var away = Directory.CreateDirectory(Path.Join(directory, "away")).FullName;
        File.WriteAllText(Path.Join(away, "Report.dsr"), "x");
        Directory.CreateSymbolicLink(Path.Join(directory, "L"), away);
        var project = await Load(@"Designer=L\Report.dsr");
        // The walk asks about the real path, and a Mac's temporary folder is itself reached through a link.
        var real = Infrastructure.ResolvedTemp.Resolve(away);
        LocalPath.Attributes = path => path.StartsWith(real, StringComparison.OrdinalIgnoreCase)
            ? throw new IOException("stands in for a computer the walk won't contact")
            : attributes(path);

        Trust().Unapproved(project).Should().ContainSingle().Which.Origin.Should().Be(CodeOrigin.Refused);
        asked.Should().NotContain(path => path.Contains("Report.dsr"), "its mark isn't looked for");
    }

    // A Yes allows the project's files to run. It doesn't let a language server follow the paths the project names elsewhere (#7484).
    [Fact]
    public async Task A_Yes_to_running_lets_no_language_server_be_told_of_one_on_another_computer()
    {
        var project = await Load(@"Designer=\\192.0.2.1\hexide\Report.dsr");
        var trust = Trust();

        (await trust.AskAsync(project.Name, trust.Unapproved(project))).Should().BeTrue();

        trust.Unapproved(project).Should().BeEmpty();
        trust.ReachEvidence(project).Should().ContainSingle().Which.Origin.Should().Be(CodeOrigin.Refused);
    }

    // The member the load refused is recorded there too, and it's one file.
    [Fact]
    public async Task A_member_the_load_refused_is_asked_about_before_a_build_and_listed_once()
    {
        var project = await Load(@"Module=Remote; \\192.0.2.1\hexide\Remote.bas");
        project.RefusedMembers.Should().ContainSingle();
        var trust = Trust();

        trust.Unapproved(project).Should().ContainSingle().Which.Written.Should().Be(@"\\192.0.2.1\hexide\Remote.bas");
        trust.ReachEvidence(project).Should().ContainSingle();
    }

    // HexIDE holds no copy of these files to compare, so a Yes can't be shown to be about what's in one, and its mark stays.
    [Fact]
    public async Task A_Yes_leaves_the_mark_on_a_file_HexIDE_never_read()
    {
        var path = Write("Report.dsr");
        marked.Add(path);
        var project = await Load("Designer=Report.dsr");
        var trust = Trust();

        (await trust.AskAsync(project.Name, trust.Unapproved(project))).Should().BeTrue();

        trust.Unapproved(project).Should().BeEmpty("a Yes holds for the session");
        trust.MarkToKeep(path).Should().NotBeNull();
        Trust().Unapproved(project).Should().ContainSingle("the next session asks again");
    }

    // A file can be a member, a kept line's and recovered code's at once. It's asked about once, as the first of them has it, and
    // Module1's, which is fine where it's loaded, is still asked about where a backup put code back.
    [Fact]
    public async Task A_file_named_more_than_once_is_asked_about_once_in_the_order_it_is_found()
    {
        const string far = @"\\192.0.2.1\hexide\Far.dsr";
        var shared = Write("Shared.bas");
        var report = Write("Report.dsr");
        marked.UnionWith([shared, report]);
        var project = await Load("Module=Shared; Shared.bas\r\nModule=Again; Shared.bas\r\nDesigner=Report.dsr\r\nDesigner=Report.dsr\r\n"
            + $"UserDocument=Shared.bas\r\nDesigner={far}\r\nDesigner={far}");
        project.Modules.Should().HaveCount(3);
        var own = project.Modules[0].AbsolutePath!;
        var trust = Trust();
        trust.Recovered(project.Modules[0], own, "Module1");
        trust.Recovered(project.Modules[1], report, "Shared");
        trust.Recovered(project.Modules[2], null, "Again");

        trust.Unapproved(project).Select(file => (file.Written ?? file.Path, file.Origin)).Should().Equal(
            (shared, CodeOrigin.Downloaded), (report, CodeOrigin.Downloaded), (far, CodeOrigin.Refused),
            (own, CodeOrigin.Downloaded), ("Again", CodeOrigin.Downloaded));
        trust.Unapproved(project, hexIdeRuns: true).Select(file => file.Path).Should().Equal(shared, own, report, "Again");
    }

    /// <summary>
    /// Every key HexIDE names in its own source is classed in <see cref="ProjectCodeFiles.Compiled"/>: those the project
    /// format's constants hold, and those read by name.
    /// </summary>
    [Fact]
    public void Every_project_file_key_HexIDE_knows_is_classed_as_compiled_or_not()
    {
        var constants = new[] { typeof(Vb6ProjectPaths), typeof(SerializedProject), typeof(ProjectDefinition) }
            .SelectMany(type => type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            .Where(field => field.IsLiteral && field.FieldType == typeof(string) && field.Name.EndsWith("Key", StringComparison.Ordinal))
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        constants.Should().Contain([Vb6ProjectPaths.DesignerKey, SerializedProject.ReferenceKey], "or this reads the wrong classes");
        var source = Path.Join(RepoTree.Root(), "IDE");
        var read = new[] { "HexIDE.Core", "HexIDE.Runtime", "HexIDE" }
            .SelectMany(project => Directory.EnumerateFiles(Path.Join(source, project), "*.cs", SearchOption.AllDirectories))
            .Where(file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar))
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), "PreSectionValue\\(\"(\\w+)\"\\)").Select(match => match.Groups[1].Value))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        read.Should().Contain("ResFile32", "or this reads the wrong files");

        constants.Union(read, StringComparer.OrdinalIgnoreCase).Where(key => !ProjectCodeFiles.Compiled.ContainsKey(key))
            .Should().BeEmpty("a new key says in ProjectCodeFiles.Compiled whether VB6 compiles the file it names, so none goes unasked about");
        ProjectCodeFiles.Compiled.Where(key => key.Value).Select(key => key.Key).Should().BeEquivalentTo(
            "Form", "Module", "Class", "UserControl", "PropertyPage", "UserDocument", "Designer", "ResFile32");
    }

    private string Write(string name)
    {
        var path = Path.Join(directory, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "x");
        return LocalPath.Comparable(path);
    }

    private async Task<ProjectDefinition> Load(string line)
    {
        var path = Path.Join(directory, "P.vbp");
        File.WriteAllText(path, $"Type=Exe\r\nModule=Module1; Module1.bas\r\n{(line.StartsWith('[') ? "" : line + "\r\n")}Startup=\"Sub Main\"\r\n"
            + $"Name=\"P\"\r\n{(line.StartsWith('[') ? line + "\r\n" : "")}");
        File.WriteAllText(Path.Join(directory, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n");
        return (await new ProjectLoader().LoadAsync(path, Substitute.For<IDeserializeErrorSink>())).Project;
    }

    private CodeTrust Trust()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var windows = Substitute.For<IWindowManager>();
        windows.MessageBox(default!).ReturnsForAnyArgs(MessageBoxResult.Yes);
        return new CodeTrust(windows, localization, path =>
        {
            asked.Add(path);
            return marked.Contains(path);
        });
    }
}
