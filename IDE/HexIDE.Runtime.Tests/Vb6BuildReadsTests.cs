using HexIDE.IDE;
using HexIDE.Projects;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The files on another computer that VB6 opens as it builds a project (#7806). Which lines it opens was measured with VB6.EXE SP6
/// on 2026-12-22: docs/vb6-fidelity-oracle/which-paths-in-a-project-vb6-opens.md. The computer named here can't exist.
/// </summary>
public sealed class Vb6BuildReadsTests : IDisposable
{
    private const string Project = "Type=Exe\r\nModule=Module1; Module1.bas\r\nName=\"Prog\"\r\n";
    private const string Away = @"\\other.invalid\share\x";

    private readonly string folder = Directory.CreateTempSubdirectory("hexide-reads-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private string Written(string name, string text)
    {
        var path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private ToolchainReads Reads(string lines) => Vb6BuildReads.Elsewhere(Written("P.vbp", Project + lines + "\r\n"));

    private static string Host(string path) => Vb6ProjectPaths.ToHostPath(path);

    [Theory]
    [InlineData(@"Module=M; \\other.invalid\share\x")]
    [InlineData(@"Class=C; \\other.invalid\share\x")]
    [InlineData(@"Module=\\other.invalid\share\x")]
    [InlineData(@"Form=\\other.invalid\share\x")]
    [InlineData(@"UserControl=\\other.invalid\share\x")]
    [InlineData(@"PropertyPage=\\other.invalid\share\x")]
    [InlineData(@"UserDocument=\\other.invalid\share\x")]
    [InlineData(@"Form=F; \\other.invalid\share\x")]
    [InlineData(@"Form=""\\other.invalid\share\x""")]
    [InlineData("  module\t= M ;\t//other.invalid/share/x")]
    public void Code_on_another_computer_is_refused(string line)
    {
        var reads = Reads(line);

        reads.Refused.Should().Equal(Host(Away));
        reads.ToAgree.Should().BeEmpty();
    }

    [Theory]
    [InlineData(@"Designer=\\other.invalid\share\x")]
    [InlineData(@"RelatedDoc=\\other.invalid\share\x")]
    [InlineData(@"ResFile32=""\\other.invalid\share\x""")]
    [InlineData(@"resfile32 = //other.invalid/share/x")]
    [InlineData(@"Reference=*\G{00000000-0000-0000-0000-000000000001}#1.0#0#\\other.invalid\share\x#Thing")]
    [InlineData(@"Object={00000000-0000-0000-0000-000000000001}#1.0#0; \\other.invalid\share\x")]
    [InlineData("CompatibleMode=\"1\"\r\nCompatibleEXE32=\"\\\\other.invalid\\share\\x\"")]
    [InlineData("CompatibleEXE32=\"\\\\other.invalid\\share\\x\"\r\nCompatibleMode=\"2\"")]
    [InlineData(@"CompatibleEXE32=""\\other.invalid\share\x""")]
    [InlineData("CompatibleMode=\"0\"\r\nCompatibleMode=\"2\"\r\nCompatibleEXE32=\"\\\\other.invalid\\share\\x\"")]
    [InlineData(@"SomethingNew=""\\other.invalid\share\x""")]
    [InlineData(@"SomethingNew=1; \\other.invalid\share\x")]
    public void Anything_else_VB6_opens_there_is_asked_about(string line)
    {
        var reads = Reads(line);

        reads.ToAgree.Should().Equal(Host(Away));
        reads.Refused.Should().BeEmpty();
    }

    // VB6 opened none of these, building with /make and /outdir.
    [Theory]
    [InlineData(@"HelpFile=""\\other.invalid\share\x""")]
    [InlineData(@"IconForm=""\\other.invalid\share\x""")]
    [InlineData(@"Path32=""\\other.invalid\share\x""")]
    [InlineData(@"ExeName32=""\\other.invalid\share\x""")]
    [InlineData("CompatibleMode=\"0\"\r\nCompatibleEXE32=\"\\\\other.invalid\\share\\x\"")]
    [InlineData(@"Reference=*\A\\other.invalid\share\x")]
    [InlineData(@"Object=*\A\\other.invalid\share\x")]
    [InlineData(@"Description=""\\other.invalid\share\x""")]
    public void A_line_whose_file_VB6_does_not_open_is_not_asked_about(string line)
    {
        var reads = Reads(line);

        reads.Refused.Should().BeEmpty();
        reads.ToAgree.Should().BeEmpty();
    }

    [Fact]
    public void A_project_whose_files_are_all_here_asks_nothing()
    {
        Written("Form1.frm", "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Icon            =   \"Form1.frx\":0000\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");
        Written("Form1.frx", "x");
        Written("Module1.bas", "Attribute VB_Name = \"Module1\"\r\n");

        var reads = Reads(string.Join("\r\n",
            @"Form=Form1.frm", @"Class=C; ..\Shared\C.cls", @"Designer=D.dsr", @"RelatedDoc=notes\readme.txt", @"ResFile32=""P.res""",
            @"Reference=*\G{00020430-0000-0000-C000-000000000046}#2.0#0#..\..\Windows\System32\stdole2.tlb#OLE Automation",
            @"Object={831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0; MSCOMCTL.OCX", "CompatibleMode=\"2\"", @"CompatibleEXE32=""Old\P.exe"""));

        reads.Refused.Should().BeEmpty();
        reads.ToAgree.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Form=Form1.frm", "Form1.frm", "Picture         =   \"\\\\other.invalid\\share\\x\":0000")]
    [InlineData("Form=Form1.frm", "Form1.frm", "Text            =   $\"\\\\other.invalid\\share\\x\":0C42")]
    [InlineData("Form=Form1.frm", "Form1.frm", "OleObjectBlob   =   \"\\\\other.invalid\\share\\x\":0000  'a note")]
    [InlineData("UserControl=sub\\C.ctl", "sub/C.ctl", "Picture = \"//other.invalid/share/x\" : 0000")]
    [InlineData("PropertyPage=G.pag", "G.pag", "Picture         =   \"\\\\other.invalid\\share\\x\":0000")]
    [InlineData("Designer=D.dsr", "D.dsr", "Picture         =   \"\\\\other.invalid\\share\\x\":0000")]
    public void A_binary_file_a_form_cites_is_asked_about(string line, string file, string citation)
    {
        Written(file, "VERSION 5.00\r\nBegin VB.Form Form1 \r\n   " + citation + "\r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n");

        var reads = Reads(line);

        reads.ToAgree.Should().Equal(Host(Away));
        reads.Refused.Should().BeEmpty();
    }

    // Code after it is code, but a line that only looks like the start of it hides nothing.
    [Fact]
    public void Only_a_forms_own_description_cites_a_file()
    {
        Written("Form1.frm", "VERSION 5.00\r\nObject = \"{0}#1.0#0\"; \"\\\\other.invalid\\share\\o.ocx\"\r\nBegin VB.Form Form1 \r\nEnd\r\nAttribute VB_Name = \"Form1\"\r\n"
            + "Sub A()\r\ns = \"\\\\other.invalid\\share\\c\": Beep\r\nEnd Sub\r\n");
        Reads("Form=Form1.frm").ToAgree.Should().BeEmpty();

        Written("Form1.frm", "VERSION 5.00\r\nAttribute VB_Name = \"No\"\r\nBegin VB.Form Form1 \r\n   Picture = \"\\\\other.invalid\\share\\x\":0000\r\nEnd\r\n"
            + "Attribute VB_Name = \"Form1\"\r\n");
        Reads("Form=Form1.frm").ToAgree.Should().Equal(Host(Away));
    }

    [Fact]
    public void Each_file_is_given_once_in_the_projects_order()
    {
        var reads = Reads(string.Join("\r\n", @"RelatedDoc=\\other.invalid\b", @"ResFile32=""\\other.invalid\a""", @"RelatedDoc=\\other.invalid\b",
            @"Module=M; \\other.invalid\m", @"Class=M; \\other.invalid\m"));

        reads.ToAgree.Should().Equal(Host(@"\\other.invalid\b"), Host(@"\\other.invalid\a"));
        reads.Refused.Should().Equal(Host(@"\\other.invalid\m"));
    }

    // VB6 ends a line at a lone CR or LF too.
    [Theory]
    [InlineData("\r")]
    [InlineData("\n")]
    public void A_line_ends_where_VB6_ends_it(string end) =>
        Vb6BuildReads.Elsewhere(Written("P.vbp", "Type=Exe" + end + "Title=\"a\"" + end + "RelatedDoc=" + Away + end)).ToAgree.Should().Equal(Host(Away));

    // As a load refuses it: on Windows, a device in a member's place.
    [Theory(Skip = "Only Windows reads CON as a device", SkipUnless = nameof(OnWindows))]
    [InlineData("Module=M; CON")]
    [InlineData("Module=M; sub\\nul.bas")]
    [InlineData("Module=M; Module1.bas:hidden")]
    public void Code_that_is_a_device_or_a_stream_is_refused(string line) => Reads(line).Refused.Should().ContainSingle();

    public static bool OnWindows => OperatingSystem.IsWindows();

    // "F; C:\there\F.frm" is that file, though the whole of it would read as a file stream.
    [Fact(Skip = "Drive letters are Windows'", SkipUnless = nameof(OnWindows))]
    public void A_semicolon_before_a_local_forms_path_does_not_refuse_it() =>
        Reads("Form=F; C:\\there\\F.frm").Refused.Should().BeEmpty();

    // A mapped drive's type is read from this computer.
    [Fact(Skip = "Drive letters are Windows'", SkipUnless = nameof(OnWindows))]
    public void A_drive_mapped_to_another_computer_counts()
    {
        var file = Written("P.vbp", Project + "RelatedDoc=Q:\\docs\\a.txt\r\nModule=M; Q:\\code\\m.bas\r\n");

        var reads = Vb6BuildReads.Elsewhere(file, root => root == @"Q:\" ? DriveType.Network : DriveType.Fixed);

        reads.ToAgree.Should().Equal(@"Q:\docs\a.txt");
        reads.Refused.Should().Equal(@"Q:\code\m.bas");
    }

    private sealed class Compiler : Vb6Toolchain
    {
        public int Builds { get; private set; }

        internal override Task<Vb6CompilerRun?> RunVb6Async(string projectPath, string? outputDirectory)
        {
            Builds++;
            return Task.FromResult<Vb6CompilerRun?>(new(1, "stub"));
        }
    }

    // Whoever calls it: VB6 never starts on a file nobody agreed to, or on code from another computer at all.
    [Fact]
    public async Task The_toolchain_refuses_files_that_were_not_agreed_to()
    {
        var file = Written("P.vbp", Project + "RelatedDoc=" + Away + "\r\n");
        var compiler = new Compiler();
        var request = new ToolchainBuildRequest(new ProjectDefinition(VBProjectType.EXE, "P") { AbsolutePath = file }, file,
            Path.Combine(folder, "P.exe"), null, _ => { });

        Func<Task> unasked = () => compiler.BuildAsync(request);
        await unasked.Should().ThrowAsync<InvalidOperationException>();
        Func<Task> others = () => compiler.BuildAsync(request with { AgreedReads = [Host(@"\\other.invalid\share\y")] });
        await others.Should().ThrowAsync<InvalidOperationException>();
        compiler.Builds.Should().Be(0);

        await compiler.BuildAsync(request with { AgreedReads = compiler.ReadsElsewhere(file).ToAgree });
        compiler.Builds.Should().Be(1);

        Written("P.vbp", Project + "Module=M; " + Away + "\r\n");
        Func<Task> code = () => compiler.BuildAsync(request with { AgreedReads = [Host(Away)] });
        await code.Should().ThrowAsync<InvalidOperationException>();
        compiler.Builds.Should().Be(1);
    }
}
