using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using HexIDE.Events;
using HexIDE.IDE;
using HexIDE.IO;
using HexIDE.Projects;
using HexIDE.Runtime;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Sidecar;

namespace HexIDE.Tests.Projects;

/// <summary>
/// What File > Make puts in a made program's archive (#8564): the resource file its project names, and a project file with what
/// the program reads. The package is complete in itself, so a program runs the same wherever it's copied. These go through
/// <see cref="ProjectService.MakeProject(ProjectDefinition)"/> with a stand-in for the runner, and read the archive back as a
/// made program does, with the project loader.
/// </summary>
public sealed class PackagedProjectFileTests : IDisposable
{
    // Names no other text here holds, so that finding one in the package means a path came along.
    private const string Person = "Person-7Q";
    private const string Folder = "Folder-7Q";
    private const string Beside = "Beside-7Q";

    private const string ComctlLib = "{6B7E6392-850A-101B-AFC0-4210102A8DA7}";
    private const string MsComctlLib = "{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}";

    private readonly string root = Directory.CreateTempSubdirectory("hexide-packaged-").FullName;
    private readonly List<ProjectDefinition> loaded = [];
    private readonly IWindowManager windows = Substitute.For<IWindowManager>();
    private readonly string project;
    private readonly string program;

    public PackagedProjectFileTests()
    {
        project = Directory.CreateDirectory(Path.Join(root, Person, Folder)).FullName;
        Directory.CreateDirectory(Path.Join(root, Person, Beside));
        program = Path.Join(Directory.CreateDirectory(Path.Join(root, "out")).FullName, "Book.exe");
        var standalone = Directory.CreateDirectory(Path.Join(root, "ide", "standalone")).FullName;
        File.WriteAllText(Path.Join(standalone, Vb6ProjectMaker.StandaloneRunnerName()!), "the runner");
        windows.SaveFilePickerAsync(Arg.Any<FilePickerSaveOptions>()).Returns(program);
        windows.MessageBox(default!).ReturnsForAnyArgs(MessageBoxResult.Yes);
    }

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
    }

    // Every way a line can write a path.
    private static readonly string[] Paths =
    [
        $@"{Beside}\a.x", $@"..\{Beside}\a.x", $@"C:\Work\{Person}\{Folder}\a.x", $@"C:{Person}\a.x", $@"\{Person}\a.x",
        $@"\\{Person}\share\a.x", $"../{Beside}/a.x", "..",
    ];

    // The keys whose value is what the developer typed, for the program to show or to start with, rather than a file.
    private static readonly string[] Typed =
    [
        "Type", "Name", "Title", "Startup", ProjectDefinition.ConditionalArgumentsKey, "VersionComments", "VersionCompanyName",
        "VersionFileDescription", "VersionLegalCopyright", "VersionLegalTrademarks",
    ];

    [Fact]
    public async Task A_packages_project_file_names_no_file_outside_the_package()
    {
        // Every key HexIDE knows, and some it doesn't, so a key added later is written here too.
        var keys = ProjectCodeFiles.Compiled.Keys.Except(Typed, StringComparer.OrdinalIgnoreCase)
            .Where(key => !key.Equals("ResFile32", StringComparison.OrdinalIgnoreCase))
            .Concat(["CompatibleMode", "DebugStartupOption", "NoSuchKey", "MsgHookFile"]).ToList();
        var lines = keys.SelectMany(key => Paths.SelectMany(path => new[] { $"{key}={path}", $"{key}=\"{path}\"", $"{key}=Thing; {path}" }))
            .Concat(Paths.SelectMany(path => new[]
            {
                $@"Reference=*\G{{00020430-0000-0000-C000-000000000046}}#2.0#0#{path}#OLE Automation",
                $@"Reference=*\G{{00020430-0000-0000-C000-000000000046}}#2.0#0#C:\a#b\{Person}\c.tlb#{path}",
                $@"Reference=*\A{path}", $"Object={MsComctlLib}#2.0#0; {path}", $@"Object=*\A{path}",
            }))
            .Concat(["[MS Transaction Server]", $@"AutoRefresh=C:\Work\{Person}\b", "[HexIDE]", $@"Notes=C:\Work\{Person}\c"]);
        File.WriteAllBytes(Path.Join(root, Person, Beside, "Book.res"), StringResource(101, "Hello"));
        var header = string.Concat(Paths.Select(path => $"Object = \"{MsComctlLib}#2.0#0\"; \"{path}\"\r\nObject = \"*\\A{path}\"\r\n"));
        File.WriteAllText(Path.Join(project, "Form1.frm"), Form("Form1", header));
        File.WriteAllText(Path.Join(project, "Gauge.ctl"), Form("Gauge", header).Replace("VB.Form", "VB.UserControl"));
        Write("Book.vbp", $"Type=Exe\r\nForm=Form1.frm\r\nUserControl=Gauge.ctl\r\nResFile32=\"..\\{Beside}\\Book.res\"\r\n"
                          + "Startup=\"Form1\"\r\nName=\"Book\"\r\n" + string.Join("\r\n", lines) + "\r\n");

        await Make();

        using var archive = ZipFile.OpenRead(Path.ChangeExtension(program, "dll"));
        archive.Entries.Select(e => e.FullName).Should().BeEquivalentTo("Book.vbp", "Form1.frm", "Gauge.ctl", "Resources.res");
        foreach (var entry in archive.Entries)
            foreach (var elsewhere in new[] { "7Q", Path.GetFileName(root), "hexide-make-", Environment.UserName + "\\" })
                Text(entry).Should().NotContainEquivalentOf(elsewhere, "{0} should name only files beside it", entry.FullName);
        foreach (var line in Text(archive.GetEntry("Book.vbp")!).Split("\r\n"))
            line.Replace(@"=*\G{", "={").Should().NotContainAny(@"\", "/", ":", "..");
        Text(archive.GetEntry("Form1.frm")!).Split("Begin")[0].Should().NotContainAny(@"\", "/", "..").And.Contain(MsComctlLib);
        Text(archive.GetEntry("Gauge.ctl")!).Split("Begin")[0].Should().NotContainAny(@"\", "/", "..").And.Contain(MsComctlLib);
    }

    // Everything AppInfo tells a program has a value here that isn't its default, so a line the package leaves out shows up as
    // a difference, and a member added to AppInfo has to be given a value.
    private const string About =
        "Reference=*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#..\\..\\stdole2.tlb#OLE Automation\r\n"
        + "Reference=*\\G{2A75196C-D9EB-4129-B803-931327F72D5C}#2.8#0#C:\\Libs\\msado28.tlb#Microsoft ActiveX Data Objects 2.8 Library\r\n"
        + "Object={6B7E6392-850A-101B-AFC0-4210102A8DA7}#1.3#0; COMCTL32.OCX\r\n"
        + "Object={831fdd16-0c5c-11d2-a9fc-0000f8754da1}#2.0#0; ..\\MSCOMCTL.OCX\r\n"
        + "Command32=\"/quiet\"\r\nHelpFile=\"C:\\Help\\Book.hlp\"\r\nMajorVer=3\r\nMinorVer=4\r\nRevisionVer=5\r\nAutoIncrementVer=1\r\n"
        + "Title=\"{0}\"\r\nVersionCompanyName=\"{0} Ltd\"\r\nVersionFileDescription=\"About {0}\"\r\nVersionLegalCopyright=\"(c) {0}\"\r\n"
        + "VersionLegalTrademarks=\"{0} TM\"\r\nVersionComments=\"{0} = \"\"one\"\"\"\r\nCondComp=\"Trial = -1 : Level = 7\"\r\n"
        + "MaxNumberOfThreads=1\r\nThreadPerObject=0\r\n";

    [Theory]
    [InlineData("Startup=\"Sub Main\"\r\n", 1252, "Café")]
    [InlineData("Startup=\"Form1\"\r\n", 1252, "Café")]
    [InlineData("Startup=\"form2\"\r\n", 932, "日本語")]
    [InlineData("Startup=\"(None)\"\r\n", 1251, "Книга")]
    [InlineData("", 1252, "Book")]
    [InlineData("Startup=\"Gone\"\r\nForm=..\\Elsewhere\\Gone.frm\r\n", 1252, "Book")]
    [InlineData("Startup=\"Gone\"\r\nForm=..\\Elsewhere\\Form1.frm\r\nModule=Lost; ..\\Elsewhere\\Module1.bas\r\n", 1252, "Book")]
    public async Task A_program_is_told_the_same_from_the_package_as_from_the_project(string startup, int codePage, string text)
    {
        var encoding = new Vb6TextEncoding(codePage);
        File.WriteAllBytes(Path.Join(project, "Book.res"), StringResource(101, "Hello"));
        foreach (var name in new[] { "Form1", "Form2" })
            File.WriteAllBytes(Path.Join(project, name + ".frm"), Vb6TextFile.Encode(
                Form(name, $"Object = \"{MsComctlLib}#2.0#0\"; \"MSCOMCTL.OCX\"\r\n", caption: text), encoding));
        File.WriteAllBytes(Path.Join(project, "Module1.bas"), Vb6TextFile.Encode(
            $"Attribute VB_Name = \"Module1\"\r\nPublic Const Word = \"{text}\"\r\nSub Main()\r\nEnd Sub\r\n", encoding));
        Write("Book.vbp", "Type=Exe\r\n" + About.Replace("{0}", text) + "Form=Form1.frm\r\nForm=Form2.frm\r\nModule=Module1; Module1.bas\r\n"
                          + "RelatedDoc=notes.txt\r\nResFile32=\"Book.res\"\r\nIconForm=\"Form1\"\r\n" + startup + "Name=\"Book\"\r\n"
                          + "Description=\"d\"\r\n\r\n[HexIDE]\r\nVbaBitness=64\r\nTargets=RDCore\r\n", encoding);

        var made = await Make(encoding);
        var given = loaded.Single();
        var packaged = await Unpacked();
        var (before, after) = (AppInfo.FromProject(given), AppInfo.FromProject(packaged));

        // The program's own, each its folder, its command line, and the package's copy of the resource file.
        string[] itsOwn = [nameof(AppInfo.Path), nameof(AppInfo.CommandLine), nameof(AppInfo.ResourceFilePath)];
        // Whether another copy of the program is running comes from the run, so the project gives it no value.
        foreach (var told in typeof(AppInfo).GetProperties().Where(p => p.GetMethod is { IsStatic: false, IsPublic: true }
                     && p.Name != nameof(AppInfo.HasPreviousInstance)))
        {
            told.GetValue(before).Should().NotBeEquivalentTo(told.GetValue(AppInfo.None), "{0} needs a value here, to be compared", told.Name);
            if (!itsOwn.Contains(told.Name))
                told.GetValue(after).Should().BeEquivalentTo(told.GetValue(before), options => options.WithStrictOrdering(), told.Name);
        }
        after.ControlLibraries!.Select(l => l.Name).Should().Equal("ComctlLib", "MSComctlLib");
        Win32Resources.Load(after.ResourceFilePath).Find((ushort)6, (ushort)7).Should().Equal(StringBlock(101, "Hello"));

        packaged.Should().BeEquivalentTo(given, options => options.Including(p => p.ProjectType).Including(p => p.Name)
            .Including(p => p.VbaBitness).Including(p => p.StartsAtSubMain).Including(p => p.SubMainIsImplied)
            .Including(p => p.ReferencesRead));
        packaged.StartupForm?.Name.Should().Be(given.StartupForm?.Name);
        if (given.StartupForm is null) // Otherwise the IDE writes the name of the form it found.
            packaged.StartupFormName.Should().Be(given.StartupFormName);
        ProjectTargets.Of(packaged).Should().Be(ProjectTargets.Of(given)).And.Be(ProjectTarget.RDCore);
        packaged.ConditionalArguments().Should().Equal(given.ConditionalArguments()).And.HaveCount(2);
        packaged.References.Select(r => (r.Guid, r.Version)).Should().Equal(given.References.Select(r => (r.Guid, r.Version))).And.HaveCount(2);
        packaged.Forms.Select(f => (f.Name, f.Code)).Should().Equal(given.Forms.Select(f => (f.Name, f.Code)));
        Controls(packaged).Should().Equal(Controls(given)).And.Contain("MSComctlLib.ProgressBar Progress1");
        packaged.Forms.SelectMany(f => f.ObjectReferences).Select(r => (r.Guid, r.Version)).Should()
            .Equal(given.Forms.SelectMany(f => f.ObjectReferences).Select(r => (r.Guid, r.Version))).And.HaveCount(2);
        packaged.Modules.Select(m => (m.Name, m.Kind, m.Code)).Should().Equal(given.Modules.Select(m => (m.Name, m.Kind, m.Code)));
        packaged.PreservedItemLines.Count(IsForm).Should().Be(given.PreservedItemLines.Count(IsForm));
        made.Should().BeTrue();
    }

    // VB6 writes braces and a version. The loader takes a GUID without either, and a program with this library can use StdPicture.
    [Theory]
    [InlineData("{00020430-0000-0000-C000-000000000046}", "2.0")]
    [InlineData("00020430-0000-0000-c000-000000000046", "2.0")]
    [InlineData("{00020430-0000-0000-C000-000000000046}", "")]
    [InlineData("{00020430-0000-0000-C000-000000000046}", "2,0")]
    public async Task A_program_keeps_the_standard_OLE_library_however_its_reference_is_spelled(string guid, string version)
    {
        Write("Book.vbp", $"Type=Exe\r\nReference=*\\G{guid}#{version}#0#C:\\stdole2.tlb#OLE Automation\r\n"
                          + "Module=Module1; Module1.bas\r\nStartup=\"Sub Main\"\r\nName=\"Book\"\r\n");
        Module();

        await Make();

        foreach (var told in new[] { loaded.Single(), await Unpacked() })
        {
            var interpreter = new BasicInterpreter(Substitute.For<IBasicStandardLibrary>(), new ModuleExecutionContext(),
                new ExecutionEnvironment(), "");
            VBLoader.DescribeProject(interpreter, told);
            interpreter.ReferencesStdole.Should().BeTrue();
            interpreter.ReferencesOtherLibraries.Should().BeFalse();
        }
    }

    [Fact]
    public async Task A_reference_a_program_could_never_find_is_still_one_it_has()
    {
        Write("Book.vbp", "Type=Exe\r\nReference=*\\GRubbish#x y#0#C:\\a.tlb#A\r\nObject={831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#latest#0; a.ocx\r\n"
                          + "Module=Module1; Module1.bas\r\nStartup=\"Sub Main\"\r\nName=\"Book\"\r\n");
        Module();

        await Make();

        var packaged = await Unpacked();
        packaged.References.Should().ContainSingle();
        AppInfo.FromProject(packaged).ControlLibraries!.Select(l => l.Name).Should().Equal("MSComctlLib");
        loaded.Single().References.Should().ContainSingle();
        AppInfo.FromProject(loaded.Single()).ControlLibraries!.Select(l => l.Name).Should().Equal("MSComctlLib");
    }

    [Theory]
    [InlineData("Book.res")]
    [InlineData(@"res\Strings.RES")]
    [InlineData(@"..\Beside-7Q\Module1.bas")] // whatever it's called
    public async Task A_made_programs_archive_holds_its_resource_file(string written)
    {
        var bytes = StringResource(101, "Hello");
        var file = Path.GetFullPath(Path.Join(project, written.Replace('\\', Path.DirectorySeparatorChar)));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, bytes);
        Module();
        Write("Book.vbp", $"Type=Exe\r\nModule=Module1; Module1.bas\r\nResFile32=\"{written}\"\r\nStartup=\"Sub Main\"\r\nName=\"Book\"\r\n");

        await Make();
        Directory.Delete(Path.Join(root, Person), recursive: true);

        var packaged = await Unpacked();
        File.ReadAllBytes(Win32Resources.PathFor(packaged)!).Should().Equal(bytes);
        packaged.Modules.Single().Code.Should().Contain("Sub Main");
    }

    [Fact]
    public void A_resource_file_never_takes_another_packed_files_name()
    {
        var sources = Directory.CreateDirectory(Path.Join(root, "sources")).FullName;
        File.WriteAllText(Path.Join(sources, "resources.RES"), "a member's");
        File.WriteAllText(Path.Join(sources, "Resources2.res"), "another's");
        var file = Path.Join(sources, "Book.vbp");
        File.WriteAllText(file, "Type=Exe\r\n");

        PackagedProjectFile.Write(new ProjectDefinition(VBProjectType.EXE, "Book"), sources, file, [1, 2, 3]);

        File.ReadAllText(Path.Join(sources, "resources.RES")).Should().Be("a member's");
        File.ReadAllText(Path.Join(sources, "Resources2.res")).Should().Be("another's");
        File.ReadAllBytes(Path.Join(sources, "Resources3.res")).Should().Equal(1, 2, 3);
        File.ReadAllText(file).Should().Contain("ResFile32=\"Resources3.res\"");
    }

    [Theory]
    [InlineData("Gone.res")]
    [InlineData("..")]
    [InlineData(@"\\203.0.113.9\share\a.res")]
    public async Task A_program_whose_resource_file_cant_be_read_isnt_made(string written)
    {
        var archive = Path.ChangeExtension(program, "dll");
        File.WriteAllText(program, "the earlier program");
        File.WriteAllText(archive, "the earlier archive");
        Module();
        Write("Book.vbp", $"Type=Exe\r\nModule=Module1; Module1.bas\r\nResFile32=\"{written}\"\r\nStartup=\"Sub Main\"\r\nName=\"Book\"\r\n");

        var make = () => Make();

        (await make.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*resource file*ResFile32*.vbp*");
        File.ReadAllText(program).Should().Be("the earlier program");
        File.ReadAllText(archive).Should().Be("the earlier archive");
        Directory.GetFiles(Path.GetDirectoryName(program)!).Should().HaveCount(2);
        loaded.Single().AbsolutePath.Should().Be(Path.Join(project, "Book.vbp"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ResFile32=\"\"\r\n")]
    public async Task A_program_with_no_resource_file_is_made_without_one(string line)
    {
        Module();
        Write("Book.vbp", $"Type=Exe\r\nModule=Module1; Module1.bas\r\n{line}Startup=\"Sub Main\"\r\nName=\"Book\"\r\n");

        await Make();

        using var archive = ZipFile.OpenRead(Path.ChangeExtension(program, "dll"));
        archive.Entries.Select(e => e.FullName).Should().BeEquivalentTo("Book.vbp", "Module1.bas");
    }

    // The line still names the file from the folder it was read in, as every kept line does until the project is reopened.
    [Fact]
    public void A_project_saved_in_another_folder_still_finds_its_resource_file()
    {
        var moved = new ProjectDefinition(VBProjectType.EXE, "Book")
        {
            AbsolutePath = Path.Join(root, "moved", "Book.vbp"), ItemLinesDirectory = project,
        };
        moved.UnknownPreSectionLines.Add((0, "ResFile32=\"Book.res\""));

        Win32Resources.PathFor(moved).Should().Be(Path.Join(project, "Book.res"));
    }

    private static IEnumerable<string> Controls(ProjectDefinition project) => project.Forms.SelectMany(form => form.Components)
        .Select(control => $"{control.VBTypeName} {control.GetPropertyOrDefault(VBProperties.NameProperty)}");

    private static bool IsForm(string line) => line.StartsWith("Form=", StringComparison.OrdinalIgnoreCase);

    private async Task<bool> Make(Vb6TextEncoding? encoding = null)
    {
        var projectManager = Substitute.For<IProjectManager>();
        projectManager.LoadedProjects.Returns(_ => loaded);
        projectManager.When(m => m.AddProject(Arg.Any<ProjectDefinition>())).Do(ci => loaded.Add(ci.Arg<ProjectDefinition>()));
        var sidecar = Substitute.For<IUserSidecarService>();
        sidecar.LoadAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        sidecar.SaveAsync(Arg.Any<ProjectDefinition>()).Returns(Task.CompletedTask);
        var service = new ProjectService(() => throw new InvalidOperationException("no new project"), windows,
            Substitute.For<IEventBus>(), projectManager, Substitute.For<IRecentProjectsService>(),
            Substitute.For<IReferenceLibraryService>(), sidecar, new FileBaselineStore(),
            Substitute.For<HexIDE.Localization.ILocalizationService>(), Substitute.For<IHeaderRefresher>(), InBoxRegistry.Create());
        service.HostAnsi = encoding ?? new Vb6TextEncoding(1252);
        service.WithMaker(Path.Join(root, "ide"));
        await service.OpenProject(Path.Join(project, "Book.vbp"));
        await service.MakeProject(loaded.Single());
        return File.ReadAllText(program) == "the runner";
    }

    // As HexIDE.Standalone opens a made program's archive.
    private async Task<ProjectDefinition> Unpacked()
    {
        var unpacked = Path.Join(root, "unpacked");
        ZipFile.ExtractToDirectory(Path.ChangeExtension(program, "dll"), unpacked);
        return (await new ProjectLoader().LoadAsync(Path.Join(unpacked, "Book.vbp"), Substitute.For<IDeserializeErrorSink>())).Project;
    }

    private void Write(string name, string text, Vb6TextEncoding? encoding = null) =>
        File.WriteAllBytes(Path.Join(project, name), Vb6TextFile.Encode(text, encoding ?? new Vb6TextEncoding(1252)));

    private void Module() => Write("Module1.bas", "Attribute VB_Name = \"Module1\"\r\nSub Main()\r\nEnd Sub\r\n");

    private static string Form(string name, string header, string caption = "c") =>
        $"VERSION 5.00\r\n{header}Begin VB.Form {name}\r\n   Caption         =   \"{caption}\"\r\n   ClientHeight    =   3090\r\n"
        + "   ClientWidth     =   4680\r\n   Begin MSComctlLib.ProgressBar Progress1 \r\n      Height          =   300\r\n"
        + "      Left            =   120\r\n      TabIndex        =   0\r\n      Top             =   120\r\n      Width           =   2000\r\n"
        + $"   End\r\nEnd\r\nAttribute VB_Name = \"{name}\"\r\nOption Explicit\r\n";

    private static string Text(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open(), entry.Name.EndsWith(".res", StringComparison.Ordinal) ? Encoding.Latin1 : Encoding.UTF8);
        return reader.ReadToEnd();
    }

    // Sixteen strings, each a length and its characters.
    private static byte[] StringBlock(int id, string text)
    {
        using var block = new MemoryStream();
        for (var i = 0; i < 16; i++)
        {
            var value = i == id % 16 ? text : "";
            block.Write(BitConverter.GetBytes((ushort)value.Length));
            block.Write(Encoding.Unicode.GetBytes(value));
        }
        return block.ToArray();
    }

    // A .res file with one string: the empty entry every one starts with, then a string table.
    internal static byte[] StringResource(int id, string text)
    {
        static byte[] Entry(ushort type, ushort name, byte[] data)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write((uint)data.Length);
            writer.Write(32u);
            foreach (var part in new ushort[] { 0xffff, type, 0xffff, name })
                writer.Write(part);
            writer.Write(0u);
            writer.Write((ushort)0x30);
            writer.Write((ushort)0x409);
            writer.Write(0ul);
            writer.Write(data);
            while (stream.Position % 4 != 0)
                writer.Write((byte)0);
            return stream.ToArray();
        }
        return [.. Entry(0, 0, []), .. Entry(6, (ushort)(id / 16 + 1), StringBlock(id, text))];
    }
}
