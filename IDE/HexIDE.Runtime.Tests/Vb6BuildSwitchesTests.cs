using System.Text;
using HexIDE.IDE;
using HexIDE.Runtime.Making;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// The compiler switches a VB6 project file carries: which HexIDE passes on without asking. Which lines VB6 reads was measured with
/// VB6.EXE SP6 on 2026-12-23, native code and p-code.
/// </summary>
public class Vb6BuildSwitchesTests
{
    private const string Project = "Type=Exe\r\nModule=Module1; Module1.bas\r\nName=\"Prog\"\r\n";

    private static IReadOnlyList<string> Asked(string text) => Vb6BuildSwitches.Unvouched(Encoding.Latin1.GetBytes(text));

    [Theory]
    [InlineData("/LARGEADDRESSAWARE")]
    [InlineData("/largeaddressaware")]
    [InlineData("-LARGEADDRESSAWARE")]
    [InlineData("/FIXED:NO /BASE:0x500000 /STACK:0x200000,0x1000 /SUBSYSTEM:CONSOLE")]
    [InlineData("/SUBSYSTEM:WINDOWS,5.01 /OPT:NOREF /RELEASE")]
    [InlineData("  /DYNAMICBASE\t/NXCOMPAT /TSAWARE:NO  ")]
    [InlineData("")]
    [InlineData("   ")]
    public void A_line_of_known_switches_is_not_asked_about(string switches)
    {
        Asked(Project + "\r\n[VBCompiler]\r\nLinkSwitches=" + switches + "\r\n").Should().BeEmpty();
        Asked(Project + "\r\n[vbcompiler]\r\n linkswitches =" + switches).Should().BeEmpty();
    }

    [Theory]
    [InlineData(@"/OUT:C:\there\moved.exe")]
    [InlineData(@"-out:moved.exe")]
    [InlineData(@"/MAP")]
    [InlineData(@"/MAP:""C:\with space\a.map""")]
    [InlineData(@"""/LARGEADDRESSAWARE""")]
    [InlineData(@"/PDB:x.pdb")]
    [InlineData(@"/IMPLIB:x.lib")]
    [InlineData(@"@switches.txt")]
    [InlineData(@"/BASE:@bases.txt,prog")]
    [InlineData(@"/STACK:0x200000,/OUT:x.exe")]
    [InlineData(@"/LARGEADDRESSAWARE /OUT:x.exe")]
    [InlineData(@"/OUT:x.exe /LARGEADDRESSAWARE")]
    [InlineData(@"/LARGEADDRESSAWARE/OUT:x.exe")]
    [InlineData(@"/FIXED,/OUT:x.exe")]
    [InlineData(@"/SUBSYSTEM:CONSOLE,4.0/OUT:x.exe")]
    [InlineData("/FIXED\0 /OUT:x.exe")]
    [InlineData("/FIXED\v/OUT:x.exe")]
    [InlineData("/FIXED\u00A0/OUT:x.exe")]
    [InlineData(@"/SOMETHINGNEW")]
    [InlineData(@"other.obj")]
    public void Any_other_switch_is_asked_about(string switches)
    {
        Asked(Project + "\r\n[VBCompiler]\r\nLinkSwitches=" + switches + "\r\n").Should().Equal(("LinkSwitches=" + switches).Trim());
    }

    // VB6 passed the switch on from each of these.
    [Theory]
    [InlineData("\r\n[VBCompiler]\r\nLinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[vbcompiler]\r\nLinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]\r\nlinkswitches=/MAP:a.map\r\n")]
    [InlineData("\r\n   [VBCompiler]\r\nLinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]\t\r\nLinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]\r\n LinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]\r\nLinkSwitches= /MAP:a.map\r\n")]
    [InlineData("\n[VBCompiler]\nLinkSwitches=/MAP:a.map\n")]
    [InlineData("\r\n[VBCompiler]\rLinkSwitches=/MAP:a.map\r")]
    [InlineData("\r\n[VBCompiler]\r\nFoo=\rLinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]\r\nFoo=\nLinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]LinkSwitches=/MAP:a.map\r\n")]
    [InlineData("[VBCompiler]\r\nLinkSwitches=/MAP:a.map\r\nCompilationType=")]
    [InlineData("\r\n[VBCompiler]\r\nC2Switches=-Faa.asm\r\n")]
    [InlineData("\r\n[VBCompiler]\r\nc2switches=-Faa.asm\r\n")]
    public void Every_way_of_writing_it_that_VB6_reads_is_found(string text) => Asked(Project + text).Should().ContainSingle();

    // VB6 read none of these. They're asked about all the same, so nothing turns on this reading a line exactly as VB6 does.
    [Theory]
    [InlineData("LinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[Other]\r\nLinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[ VBCompiler ]\r\nLinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]\r\nLinkSwitches =/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]\r\n;LinkSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]\r\n\"LinkSwitches\"=/MAP:a.map\r\n")]
    [InlineData("Description=\"xxxLinkSwitches=/MAP:a.map\"\r\n")]
    [InlineData("\r\n[VBCompiler]\r\nNewSwitches=/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]\r\n/MAP:a.map\r\n")]
    [InlineData("\r\n[VBCompiler]NewSwitches=/MAP:a.map\r\n")]
    public void A_line_VB6_may_not_read_is_asked_about_too(string text) => Asked(Project + text).Should().ContainSingle();

    [Fact]
    public void A_project_file_without_them_asks_nothing()
    {
        Asked(Project + "\r\n[MS Transaction Server]\r\nAutoRefresh=1\r\n").Should().BeEmpty();
        Asked(Project + "\r\n[VBCompiler]\r\n\r\nC2Switches=\r\n\r\n[Other]\r\nFoo=1\r\n").Should().BeEmpty();
    }

    [Fact]
    public void Each_line_is_given_as_written_in_the_files_own_characters()
    {
        Asked(Project + "\r\n[VBCompiler]\r\nC2Switches=-Fa\u00e9.asm\r\nLinkSwitches=/FIXED\r\n").Should().Equal("C2Switches=-Fa\u00e9.asm");
    }

    private static ToolchainBuildRequest Request(string projectFile) =>
        new(new ProjectDefinition(VBProjectType.EXE, "P") { AbsolutePath = projectFile }, projectFile,
            Path.Combine(Path.GetDirectoryName(projectFile)!, "P.exe"), null, _ => { });

    private sealed class Compiler : Vb6Toolchain
    {
        public int Builds { get; private set; }

        internal override Task<Vb6CompilerRun?> RunVb6Async(string projectPath, string? outputDirectory)
        {
            Builds++;
            return Task.FromResult<Vb6CompilerRun?>(new(1, "stub"));
        }
    }

    // Whoever calls it: VB6 never starts on switches nobody agreed to.
    [Fact]
    public async Task The_toolchain_refuses_switches_that_were_not_agreed_to()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-switches-").FullName;
        try
        {
            var file = Path.Combine(folder, "P.vbp");
            File.WriteAllText(file, Project + "\r\n[VBCompiler]\r\nLinkSwitches=/OUT:x.exe\r\n");
            var compiler = new Compiler();
            var request = Request(file);

            Func<Task> unasked = () => compiler.BuildAsync(request);
            await unasked.Should().ThrowAsync<InvalidOperationException>();
            Func<Task> others = () => compiler.BuildAsync(request with { AgreedSwitches = ["LinkSwitches=/OUT:y.exe"] });
            await others.Should().ThrowAsync<InvalidOperationException>();
            compiler.Builds.Should().Be(0);

            await compiler.BuildAsync(request with { AgreedSwitches = compiler.SwitchesToAgree(file) });
            compiler.Builds.Should().Be(1);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
