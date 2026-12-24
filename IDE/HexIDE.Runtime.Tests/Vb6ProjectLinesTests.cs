using System.Text;
using HexIDE.IDE;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The strict reading of a VB6 project file before VB6 builds it: a file whose lines can't be read for certain isn't built, and the
/// message says which line.
/// </summary>
public sealed class Vb6ProjectLinesTests : IDisposable
{
    private const string Head = "Type=Exe\r\nModule=Module1; Module1.bas\r\nStartup=\"Sub Main\"\r\n";
    private const string Named = Head + "ExeName32=\"Prog.exe\"\r\n";
    private readonly string folder = Directory.CreateTempSubdirectory("hexide-vbplines-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static byte[] Bytes(string text) => Encoding.Latin1.GetBytes(text);
    private static Vb6ProjectLines.Program Read(string text) => Vb6ProjectLines.Read(Bytes(text));
    private static string Refusal(string text) =>
        FluentActions.Invoking(() => Read(text)).Should().Throw<InvalidOperationException>().Which.Message;

    // A file as VB6 saves it, with the sections VB6 and add-ins write after the keys.
    [Fact]
    public void A_file_as_VB6_saves_it_is_read()
    {
        Read(Head + "HelpFile=\"\"\r\nTitle=\"P\"\r\nExeName32=\"Prog.exe\"\r\nPath32=\"..\\bin\"\r\nCommand32=\"\"\r\nName=\"P\"\r\n"
                + "HelpContextID=\"0\"\r\nCompatibleMode=\"0\"\r\nVersionCompanyName=\"Caf\u00e9 \u00ab\u00ad\u00bb\"\r\nCompilationType=0\r\n\r\n"
                + "[MS Transaction Server]\r\nAutoRefresh=1\r\n\r\n[VBCompiler]\r\nLinkSwitches=/LARGEADDRESSAWARE\r\n")
            .Should().Be(new Vb6ProjectLines.Program("Prog.exe", @"..\bin"));
    }

    // VB6 built each of these, reading the same lines.
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\r\n")]
    public void Other_line_ends_that_both_read_alike_are_read(string end)
    {
        Read(Named.Replace("\r\n", end)).Name.Should().Be("Prog.exe");
        Read(Named.TrimEnd()).Name.Should().Be("Prog.exe", "the last line may have no end");
        Read(Named + "\r").Name.Should().Be("Prog.exe");
    }

    // VB6 gave the program exactly this name.
    [Theory]
    [InlineData("Prog.exe")]
    [InlineData("PROG")]
    [InlineData("my_prog-2.0.exe")]
    [InlineData("-1.exe")]
    [InlineData("123")]
    public void A_plain_program_name_may_have_no_quotes(string name)
    {
        Read(Head + $"ExeName32={name}\r\n").Name.Should().Be(name);
        Checking(Head + $"ExeName32={name}\r\n", InFolder(name)).Should().NotThrow();
        Refusal(Head + $"ExeName32={name}\r\nExeName32={name}\r\n").Should().StartWith("line 5 of the project file is a second ExeName32 line");
    }

    [Fact]
    public void A_keys_case_changes_nothing()
    {
        Read(Head + "exename32=\"Prog.exe\"\r\nPATH32=\"bin\"\r\n").Should().Be(new Vb6ProjectLines.Program("Prog.exe", "bin"));
    }

    // VB6 reads a line with one in its value as it does without, and goes on to the next.
    [Fact]
    public void A_zero_byte_in_another_value_or_ending_the_file_changes_nothing()
    {
        const string text = Head + "Title=\"a\0b\"\r\nHelpFile=\"\"\0\0\r\nExeName32=\"Prog.exe\"\r\n[x]\r\ny=1\0\r\n";
        Read(text).Name.Should().Be("Prog.exe");
        Read(text + "\0\0").Name.Should().Be("Prog.exe");
        Read(text + "\0\0\r\n").Name.Should().Be("Prog.exe");
    }

    [Theory]
    [InlineData(Named + "Title=\"x\"\rName=\"P\"\r\n", "line 5 of the project file has a line end in the middle of it")]
    [InlineData(Named + "Title=\"x\"\r Name=\"P\"\r\n", "line 5 of the project file has a line end in the middle of it")]
    [InlineData(Named + "Title=\"x\"\r\rName=\"P\"\r\n", "line 5 of the project file has a line end in the middle of it")]
    [InlineData(Named + "ExeName32=\"Other.exe\"\r\n", "line 5 of the project file is a second ExeName32 line")]
    [InlineData(Named + "Path32=\"a\"\r\n\r\nPath32=\"b\"\r\n", "line 7 of the project file is a second Path32 line")]
    [InlineData(Named + "Path32=\"\"\r\npath32=\"b\"\r\n", "line 6 of the project file is a second path32 line")]
    [InlineData(Named + "Titl\u00e9=\"x\"\r\n", "line 5 of the project file has a character before the = that isn't plain ASCII, or that can't be seen")]
    [InlineData(Named + "[x]\r\nTitl\u00e9=\"x\"\r\n", "line 6 of the project file has a character before the = that isn't plain ASCII, or that can't be seen")]
    [InlineData("\u00ef\u00bb\u00bf" + Named, "line 1 of the project file has a character before the = that isn't plain ASCII, or that can't be seen")]
    [InlineData(Named + "\u00e9\r\n", "line 5 of the project file has a character that isn't plain ASCII, or that can't be seen")]
    [InlineData(Named + "Path32=\"C:bin\"\r\n", "line 5 of the project file gives Path32 as neither a whole path nor one from the project's folder")]
    [InlineData(Named + "[x][y]\r\n", "line 5 of the project file isn't a plain section heading")]
    [InlineData(Named + "[x]y=1\r\n", "line 5 of the project file isn't a plain section heading")]
    [InlineData(Named + "Title=\"x\u0001\"\r\n", "line 5 of the project file has a control character in it")]
    [InlineData(Named + "Path32=bin\r\n", "line 5 of the project file doesn't give Path32 as VB6 writes it, in plain quotes")]
    public void A_line_that_can_not_be_read_for_certain_is_refused_by_its_number(string text, string why)
    {
        Refusal(text).Should().Be(why + ", so nothing was built.");
    }

    // None is as VB6 writes it, so none is built.
    [Theory]
    [InlineData("ExeName32=")]
    [InlineData("ExeName32")]
    [InlineData("ExeName32=\"Prog.exe")]
    [InlineData("ExeName32=Prog.exe\"")]
    [InlineData("ExeName32=\"")]
    [InlineData("ExeName32= Prog.exe")]
    [InlineData("ExeName32=Prog.exe ")]
    [InlineData(" ExeName32=Prog.exe")]
    [InlineData("ExeName32=My Prog.exe")]
    [InlineData("ExeName32=..\\Prog.exe")]
    [InlineData("ExeName32=../Prog.exe")]
    [InlineData("ExeName32=C:Prog.exe")]
    [InlineData("ExeName32=Prog.exe,1")]
    [InlineData("ExeName32=Prog.exe;1")]
    [InlineData("ExeName32='Prog.exe'")]
    [InlineData("ExeName32=Caf\u00e9.exe")]
    [InlineData("ExeName32=Prog.exe\0")]
    [InlineData("ExeName32=\"a\"b\"")]
    [InlineData("ExeName32=\"a\"\"b\"")]
    [InlineData("ExeName32=\"Prog.exe\0\"")]
    [InlineData("ExeName32=\"Prog.exe\"\0")]
    [InlineData("ExeName32= \"Prog.exe\"")]
    [InlineData("ExeName32 =\"Prog.exe\"")]
    [InlineData(" ExeName32=\"Prog.exe\"")]
    [InlineData("ExeName32=\"Prog.exe\" ")]
    [InlineData("ExeName32=\"Prog.exe\",1")]
    [InlineData("\tPath32=\"bin\"")]
    [InlineData("Path32=..\\bin")]
    [InlineData("[x")]
    [InlineData("[")]
    [InlineData("[x] y")]
    [InlineData("[x]=1")]
    [InlineData("\u00a0[x]")]
    [InlineData("\u0085")]
    [InlineData("\0")]
    [InlineData("Ti\0tle=\"x\"")]
    [InlineData("\u00ef\u00bb\u00bfType=Exe")]
    public void A_line_that_is_not_plain_is_refused(string line)
    {
        Refusal(Head + line + "\r\nName=\"P\"\r\n").Should().StartWith("line 4 of the project file ");
    }

    [Fact]
    public void Every_other_byte_in_a_key_or_a_heading_is_refused()
    {
        for (var b = 0; b < 256; b++)
        {
            var c = (char)b;
            if (c is >= ' ' and <= '~' or '\n')
                continue;
            Refusal(Named + $"Tit{c}le=\"x\"\r\n").Should().StartWith("line 5 ", "byte {0:x2} in a key", b);
            Refusal(Named + $"[Oth{c}er]\r\n").Should().StartWith("line 5 ", "byte {0:x2} in a heading", b);
        }
    }

    // VB6 writes both before any heading, so one after it is refused whatever the heading, and whatever its value.
    [Theory]
    [InlineData("[Other]", "ExeName32=\"Prog.exe\"", "an ExeName32")]
    [InlineData("[Other]", "exename32=Prog.exe", "an exename32")]
    [InlineData("[VBCompiler]", "  ExeName32 = \"a\"b\"", "an ExeName32")]
    [InlineData("[MS Transaction Server]", "ExeName32", "an ExeName32")]
    [InlineData("  [Other]", "Path32=\"bin\"", "a Path32")]
    [InlineData("[Other]", "\tPath32=", "a Path32")]
    public void A_line_for_the_program_after_a_heading_is_refused(string heading, string line, string which)
    {
        var why = $" of the project file is {which} line after a section heading, where VB6 doesn't write one, so nothing was built.";
        Refusal(Named + heading + "\r\n" + line + "\r\n").Should().Be("line 6" + why);
        Refusal(Head + heading + "\r\n\r\nAutoRefresh=1\r\n" + line + "\r\n").Should().Be("line 7" + why);
    }

    [Fact]
    public void Any_other_line_after_a_heading_is_read_past()
    {
        Read(Named + "[Other]\r\nExeName=\"x\"\r\nPath=\"y\"\r\nExeName321=1\r\nTitle=\"ExeName32=z\"\r\n").Should()
            .Be(new Vb6ProjectLines.Program("Prog.exe", null));
    }

    private string InFolder(params string[] parts) => Path.Join([folder, .. parts]);
    private Action Checking(string text, string program) =>
        () => Vb6ProjectLines.CheckProgram(Bytes(text), InFolder("P.vbp"), program);

    [Fact]
    public void The_program_the_lines_give_is_the_one_that_may_be_made()
    {
        Checking(Named, InFolder("Prog.exe")).Should().NotThrow();
        Checking(Named + "Path32=\"\"\r\n", InFolder("Prog.exe")).Should().NotThrow();
        Checking(Named + "Path32=\"bin\\out\"\r\n", InFolder("bin", "out", "Prog.exe")).Should().NotThrow();
        Checking(Named + "Path32=\"../bin/\"\r\n", Path.Join(Path.GetDirectoryName(folder), "bin", "Prog.exe")).Should().NotThrow();
        // With no name, or an empty one, VB6 names the program after the project file and takes no notice of Path32.
        Checking(Head + "Path32=\"bin\"\r\n", InFolder("P.exe")).Should().NotThrow();
        Checking(Head + "ExeName32=\"\"\r\n", InFolder("P.exe")).Should().NotThrow();
        Checking(Head.Replace("Exe", "OleDll"), InFolder("P.dll")).Should().NotThrow();
    }

    [Fact]
    public void Any_other_program_is_refused()
    {
        const string why = "the project file names another program than the one HexIDE was about to make, so nothing was "
            + "built. Open the project again, and build it again.";
        Checking(Named, InFolder("Other.exe")).Should().Throw<InvalidOperationException>().WithMessage(why);
        Checking(Named, InFolder("bin", "Prog.exe")).Should().Throw<InvalidOperationException>().WithMessage(why);
        Checking(Named + "Path32=\"bin\"\r\n", InFolder("Prog.exe")).Should().Throw<InvalidOperationException>().WithMessage(why);
        Checking(Head + "ExeName32=\"..\\Prog.exe\"\r\n", InFolder("Prog.exe")).Should().Throw<InvalidOperationException>().WithMessage(why);
        Checking(Head + "ExeName32=..\r\n", InFolder("Prog.exe")).Should().Throw<InvalidOperationException>().WithMessage(why);
        Checking(Head, InFolder("Prog.exe")).Should().Throw<InvalidOperationException>().WithMessage(why);
        Checking(Head + "Path32=\"bin\"\r\n", InFolder("bin", "P.exe")).Should().Throw<InvalidOperationException>().WithMessage(why);
    }

    [Theory]
    [InlineData("C:bin")]
    [InlineData(@"\bin")]
    [InlineData("/bin")]
    [InlineData("C:")]
    [InlineData(@"\")]
    [InlineData("bin:s")]
    public void A_folder_that_needs_a_current_folder_or_drive_is_refused(string path)
    {
        Refusal(Named + $"Path32=\"{path}\"\r\n").Should().Be(
            "line 5 of the project file gives Path32 as neither a whole path nor one from the project's folder, so nothing was built.");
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

    // Before any question, and again as the build starts, whoever asks for it.
    [Theory]
    [InlineData(Named + "ExeName32=\"Other.exe\"\r\n")]
    [InlineData(Named + "[x\r\n")]
    public async Task VB6_never_starts_on_a_file_that_can_not_be_read_for_certain(string text)
    {
        var file = InFolder("P.vbp");
        await File.WriteAllBytesAsync(file, Bytes(text), TestContext.Current.CancellationToken);
        var compiler = new Compiler();

        FluentActions.Invoking(() => compiler.SwitchesToAgree(file)).Should().Throw<InvalidOperationException>();
        await FluentActions.Awaiting(() => compiler.BuildAsync(Request(file, "Prog.exe"))).Should().ThrowAsync<InvalidOperationException>();

        compiler.Builds.Should().Be(0);
    }

    [Fact]
    public async Task VB6_never_starts_when_the_file_names_another_program()
    {
        var file = InFolder("P.vbp");
        await File.WriteAllBytesAsync(file, Bytes(Named), TestContext.Current.CancellationToken);
        var compiler = new Compiler();

        await FluentActions.Awaiting(() => compiler.BuildAsync(Request(file, "Judged.exe"))).Should().ThrowAsync<InvalidOperationException>();
        compiler.Builds.Should().Be(0);

        await compiler.BuildAsync(Request(file, "Prog.exe"));
        compiler.Builds.Should().Be(1);
    }

    private ToolchainBuildRequest Request(string file, string program) =>
        new(new ProjectDefinition(VBProjectType.EXE, "P") { AbsolutePath = file }, file, InFolder(program), null, _ => { });
}
