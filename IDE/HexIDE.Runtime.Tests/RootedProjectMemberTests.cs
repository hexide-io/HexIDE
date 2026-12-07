using System.IO;
using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

// #5896's latest brief defines these path and save rules. Root-relative resolution is reasoned, not a VB6 measurement.
public sealed class RootedProjectMemberTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("hexide-rooted-member-").FullName;
    private readonly List<string> asked = [];
    private string ProjectPath => Path.Join(directory, "project", "P.vbp");

    public RootedProjectMemberTests() => Directory.CreateDirectory(Path.GetDirectoryName(ProjectPath)!);
    public void Dispose() => Directory.Delete(directory, recursive: true);

    private sealed class Sink : IDeserializeErrorSink
    {
        public List<string> Keys { get; } = [];
        public void LogError(string error) => throw new InvalidOperationException(error);
        public void LogError(string key, string fallback, params object[] arguments) => Keys.Add(key);
    }

    private ProjectLoader Loader() => new() { FileExists = path => { asked.Add(path); return File.Exists(path); } };

    private static string Line(string kind, string path) => kind switch
    {
        "Module" or "Class" => $"{kind}=Util; {path}",
        _ => $"{kind}={path}",
    };

    private string WriteMember(string kind)
    {
        var (extension, content) = kind switch
        {
            "Form" => ("frm", "VERSION 5.00\r\nBegin VB.Form Util\r\nEnd\r\nAttribute VB_Name = \"Util\"\r\n"),
            "UserControl" => ("ctl", "VERSION 5.00\r\nBegin VB.UserControl Util\r\nEnd\r\nAttribute VB_Name = \"Util\"\r\n"),
            "PropertyPage" => ("pag", "VERSION 5.00\r\nBegin VB.PropertyPage Util\r\nEnd\r\nAttribute VB_Name = \"Util\"\r\n"),
            "Class" => ("cls", "VERSION 1.0 CLASS\r\nBEGIN\r\nEND\r\nAttribute VB_Name = \"Util\"\r\n"),
            "RelatedDoc" => ("txt", "A carried document."),
            _ => ("bas", "Attribute VB_Name = \"Util\"\r\n'code\r\n"),
        };
        var path = Path.Join(directory, "Util." + extension);
        File.WriteAllText(path, content);
        return path;
    }

    private static string RootRelative(string path) => "\\" + path[Path.GetPathRoot(path)!.Length..].Replace('/', '\\');
    private static string WrittenDrive(string path) => path.Replace('/', '\\');

    private async Task<ProjectDefinition> Load(string line, Sink sink, ProjectLoader? loader = null) =>
        (await (loader ?? Loader()).LoadTextAsync(ProjectPath, $"Type=Exe\r\n{line}\r\nName=\"P\"\r\n", new(1252), sink)).Project;

    private static string? MemberPath(ProjectDefinition project, string kind) => kind switch
    {
        "Form" => project.Forms.Should().ContainSingle().Which.AbsolutePath,
        "RelatedDoc" => project.RelatedDocuments.Should().ContainSingle().Which.AbsolutePath,
        _ => project.Modules.Should().ContainSingle().Which.AbsolutePath,
    };

    [Theory]
    [InlineData("Form")]
    [InlineData("Module")]
    [InlineData("Class")]
    [InlineData("UserControl")]
    [InlineData("PropertyPage")]
    [InlineData("RelatedDoc")]
    public async Task A_root_relative_member_loads_from_the_project_folders_root(string kind)
    {
        var path = WriteMember(kind);
        var sink = new Sink();
        var project = await Load(Line(kind, RootRelative(path)), sink);

        MemberPath(project, kind).Should().Be(path);
        sink.Keys.Should().BeEmpty();
    }

    [Fact]
    public async Task A_root_relative_member_also_loads_when_the_project_path_is_relative()
    {
        var path = WriteMember("Module");
        var projectPath = Path.GetRelativePath(Environment.CurrentDirectory, ProjectPath);
        var sink = new Sink();
        var project = (await Loader().LoadTextAsync(projectPath,
            $"Type=Exe\r\nModule=Util; {RootRelative(path)}\r\n", new(1252), sink)).Project;

        MemberPath(project, "Module").Should().Be(path);
        sink.Keys.Should().BeEmpty();
    }

    [WindowsOnlyFact]
    public async Task Drive_members_of_every_kind_load()
    {
        foreach (var kind in new[] { "Form", "Module", "Class", "UserControl", "PropertyPage", "RelatedDoc" })
        {
            var path = WriteMember(kind);
            var sink = new Sink();
            var project = await Load(Line(kind, WrittenDrive(path)), sink);
            MemberPath(project, kind).Should().Be(path);
            sink.Keys.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("Form")]
    [InlineData("Module")]
    [InlineData("Class")]
    [InlineData("UserControl")]
    [InlineData("PropertyPage")]
    [InlineData("RelatedDoc")]
    public async Task A_rooted_line_round_trips_and_survives_Save_As_on_the_same_drive(string kind)
    {
        var line = Line(kind, RootRelative(WriteMember(kind)));
        var project = await Load(line, new Sink());

        new ProjectSerializer().Serialize(project, ProjectPath).ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
        new ProjectSerializer().Serialize(project, Path.Join(directory, "elsewhere", "P.vbp"))
            .ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
    }

    [WindowsOnlyFact]
    public async Task Drive_lines_round_trip_and_survive_Save_As_on_the_same_drive()
    {
        foreach (var kind in new[] { "Form", "Module", "Class", "UserControl", "PropertyPage", "RelatedDoc" })
        {
            var line = Line(kind, WrittenDrive(WriteMember(kind)));
            var project = await Load(line, new Sink());
            new ProjectSerializer().Serialize(project, ProjectPath).ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
            new ProjectSerializer().Serialize(project, Path.Join(directory, "elsewhere", "P.vbp"))
                .ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
        }
    }

    [Theory]
    [InlineData("Form", @"Form=moved\Util.frm")]
    [InlineData("Module", @"Module=Util; moved\Util.bas")]
    [InlineData("Class", @"Class=Util; moved\Util.cls")]
    [InlineData("UserControl", @"UserControl=moved\Util.ctl")]
    [InlineData("PropertyPage", @"PropertyPage=moved\Util.pag")]
    [InlineData("RelatedDoc", @"RelatedDoc=moved\Util.txt")]
    public async Task A_moved_member_writes_its_new_relative_path(string kind, string expected)
    {
        var path = WriteMember(kind);
        var project = await Load(Line(kind, RootRelative(path)), new Sink());
        var moved = Path.Join(Path.GetDirectoryName(ProjectPath), "moved", Path.GetFileName(path));
        if (kind == "RelatedDoc")
            project.RelatedDocuments.Single().AbsolutePath = moved;
        var text = new ProjectSerializer().Serialize(project, ProjectPath, _ => moved);
        text.ReplaceLineEndings("\n").Split('\n').Should().Contain(expected);
    }

    [UnixOnlyFact]
    public async Task A_drive_path_off_Windows_is_missing_without_a_lookup_even_with_a_matching_C_folder()
    {
        Directory.CreateDirectory(Path.Join(Path.GetDirectoryName(ProjectPath), "C:", "Shared"));
        File.WriteAllText(Path.Join(Path.GetDirectoryName(ProjectPath), "C:", "Shared", "Util.bas"), "Attribute VB_Name = \"Util\"\r\n");
        const string line = @"Module=Util; C:\Shared\Util.bas";
        var sink = new Sink();
        var project = await Load(line, sink);
        sink.Keys.Should().Equal("Str.ProjectLoad.MemberNotFound");
        asked.Should().BeEmpty();
        project.Modules.Should().BeEmpty();
        project.PreservedItemLines.Should().Equal(line);
    }

    [WindowsOnlyTheory]
    [InlineData(@"Form=C:Util.frm")]
    [InlineData(@"Module=Util; C:Util.bas")]
    [InlineData(@"Class=Util; C:Util.cls")]
    [InlineData(@"UserControl=C:Util.ctl")]
    [InlineData(@"RelatedDoc=C:Util.txt")]
    public async Task A_drive_relative_member_is_missing_without_a_lookup(string line)
    {
        var sink = new Sink();
        var project = await Load(line, sink);
        sink.Keys.Should().Equal("Str.ProjectLoad.MemberNotFound");
        asked.Should().BeEmpty();
        project.PreservedItemLines.Should().Equal(line);
    }

    // #6005: off Windows a letter and a colon, with no separator after it, is an ordinary file name. HexIDE writes one
    // there for a member saved under such a name, so it has to load again and move with the project.
    [UnixOnlyTheory]
    [InlineData("Form", "C:")]
    [InlineData("Module", "a:")]
    [InlineData("Class", "C:")]
    [InlineData("UserControl", "a:")]
    [InlineData("PropertyPage", "C:")]
    [InlineData("RelatedDoc", "a:")]
    public async Task Off_Windows_a_name_with_a_colon_loads_from_the_project_folder_and_moves_with_a_Save_As(string kind, string prefix)
    {
        var source = WriteMember(kind);
        var name = prefix + Path.GetFileName(source);
        var path = Path.Join(Path.GetDirectoryName(ProjectPath), name);
        File.Move(source, path);
        var line = Line(kind, name);
        var sink = new Sink();

        var project = await Load(line, sink);

        sink.Keys.Should().BeEmpty();
        MemberPath(project, kind).Should().Be(path);
        new ProjectSerializer().Serialize(project, ProjectPath).ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
        new ProjectSerializer().Serialize(project, Path.Join(directory, "elsewhere", "P.vbp"))
            .ReplaceLineEndings("\n").Split('\n').Should().Contain(Line(kind, @"..\project\" + name));
    }

    [UnixOnlyFact]
    public async Task Off_Windows_a_kept_line_naming_a_colon_name_moves_with_a_Save_As_and_a_drive_path_does_not()
    {
        var project = await Load("Module=Gone; c:Gone.bas", new Sink());
        project.PreserveItemLine(@"Class=Away; D:\Shared\Away.cls", 2);

        var lines = new ProjectSerializer().Serialize(project, Path.Join(directory, "elsewhere", "P.vbp"))
            .ReplaceLineEndings("\n").Split('\n');

        lines.Should().Contain(@"Module=Gone; ..\project\c:Gone.bas");
        lines.Should().Contain(@"Class=Away; D:\Shared\Away.cls");
    }

    [Fact]
    public async Task A_network_member_is_refused_without_a_lookup_and_its_line_stays()
    {
        const string line = @"Module=Util; \\host\share\x.bas";
        var sink = new Sink();
        var project = await Load(line, sink);
        sink.Keys.Should().Equal("Str.ProjectLoad.MemberRefused");
        asked.Should().BeEmpty();
        project.PreservedItemLines.Should().Equal(line);
        new ProjectSerializer().Serialize(project, Path.Join(directory, "elsewhere", "P.vbp"))
            .ReplaceLineEndings("\n").Split('\n').Should().Contain(line);
    }

    [WindowsOnlyFact]
    public async Task A_different_mapped_network_drive_is_refused_without_a_member_lookup()
    {
        var ownRoot = Path.GetPathRoot(ProjectPath)!;
        var otherRoot = ownRoot.Equals(@"Z:\", StringComparison.OrdinalIgnoreCase) ? @"Y:\" : @"Z:\";
        var roots = new List<string>();
        var loader = new ProjectLoader
        {
            FileExists = path => { asked.Add(path); return File.Exists(path); },
            DriveTypeOf = root => { roots.Add(root); return DriveType.Network; },
        };
        var line = Line("Module", otherRoot + @"Shared\Util.bas");
        var sink = new Sink();
        var project = await Load(line, sink, loader);

        sink.Keys.Should().Equal("Str.ProjectLoad.MemberRefused");
        roots.Should().Equal(otherRoot);
        asked.Should().BeEmpty();
        project.PreservedItemLines.Should().Equal(line);
    }

    [WindowsOnlyFact]
    public async Task A_member_on_the_projects_own_mapped_drive_still_loads()
    {
        var path = WriteMember("Module");
        var roots = new List<string>();
        var loader = new ProjectLoader
        {
            DriveTypeOf = root => { roots.Add(root); return DriveType.Network; },
        };
        var sink = new Sink();
        var project = await Load(Line("Module", WrittenDrive(path)), sink, loader);

        MemberPath(project, "Module").Should().Be(path);
        sink.Keys.Should().BeEmpty();
        roots.Should().BeEmpty("the project's own drive is already in use");
    }

    [WindowsOnlyFact]
    public async Task Save_As_to_another_drive_qualifies_loaded_and_kept_root_relative_lines_but_leaves_UNC_alone()
    {
        var path = WriteMember("Module");
        var written = RootRelative(path);
        var project = await Load(Line("Module", written), new Sink());
        project.PreserveItemLine(@"Class=Missing; \Shared\Missing.cls", 2);
        project.PreserveItemLine(@"Module=Remote; \\host\share\x.bas", 3);
        var drive = Path.GetPathRoot(ProjectPath)![..2];
        var destination = drive.Equals("D:", StringComparison.OrdinalIgnoreCase) ? @"E:\Elsewhere\P.vbp" : @"D:\Elsewhere\P.vbp";

        var lines = new ProjectSerializer().Serialize(project, destination).ReplaceLineEndings("\n").Split('\n');
        lines.Should().Contain("Module=Util; " + drive + written);
        lines.Should().Contain("Class=Missing; " + drive + @"\Shared\Missing.cls");
        lines.Should().Contain(@"Module=Remote; \\host\share\x.bas");
    }

    // #6005: a Save As that changes the root, between a share and a drive or two shares, keeps naming the same file.
    // Written unchanged, the line would name a file under the new root. Only paths are compared: nothing is looked up.
    [WindowsOnlyTheory]
    [InlineData(@"\Shared\Util.bas", @"\\host\share\P", @"D:\P", @"\\host\share\Shared\Util.bas")]
    [InlineData(@"\Shared\Util.bas", @"D:\P", @"\\host\share\P", @"D:\Shared\Util.bas")]
    [InlineData(@"\Shared\Util.bas", @"\\host\share\P", @"\\other\share\P", @"\\host\share\Shared\Util.bas")]
    [InlineData(@"\Shared\Util.bas", @"\\host\share\P", @"\\HOST\Share\Q", @"\Shared\Util.bas")]
    [InlineData(@"\Shared\Util.bas", @"D:\P", @"d:\Q", @"\Shared\Util.bas")]
    [InlineData(@"\\host\share\Util.bas", @"\\host\share\P", @"D:\P", @"\\host\share\Util.bas")]
    public void A_root_relative_line_keeps_naming_its_file_when_a_Save_As_changes_the_root(
        string written, string from, string to, string expected) =>
        SerializedProject.RebasePath(written, from, to).Should().Be(expected);

    // #5810 row 7: the loaded path lives in the provider's table, keyed by the member. A member of the same file with no
    // entry, as a new one has, saves its path relative to the project: never the rooted text, and never anywhere else.
    [Fact]
    public async Task A_member_with_no_loaded_path_saves_relative_to_the_project_as_a_new_one_does()
    {
        var path = WriteMember("Module");
        var line = Line("Module", RootRelative(path));
        var loaded = await Load(line, new Sink());
        new ProjectSerializer().Serialize(loaded, ProjectPath).ReplaceLineEndings("\n").Split('\n').Should().Contain(line);

        var fresh = new ProjectDefinition(VBProjectType.EXE, "P");
        fresh.AddModule(new ModuleDefinition(fresh, "Util", ModuleKind.StandardModule) { AbsolutePath = path });

        new ProjectSerializer().Serialize(fresh, ProjectPath).ReplaceLineEndings("\n").Split('\n')
            .Should().Contain(@"Module=Util; ..\Util.bas").And.NotContain(line);
    }
}
