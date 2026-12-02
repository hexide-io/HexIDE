using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

/// <summary>
/// The language server resolves a project file's item lines by their text (#6120). It reads every project file beside a
/// document, a downloaded one included, and on Windows GetFullPath expands a short name by asking the file system, which
/// goes through a link on the way to a network host: measured on #6120, one 21 s contact per item line.
/// </summary>
public class ShortNameResolveTests
{
    private const string ShortName = @"C:\PROGRA~1";

    public static bool OnWindows => OperatingSystem.IsWindows();

    // A real short name on this machine, which GetFullPath expands: C:\PROGRA~1 wherever 8.3 names are on.
    public static bool HasShortName => OperatingSystem.IsWindows() && Directory.Exists(ShortName)
        && !string.Equals(Path.GetFullPath(ShortName), ShortName, StringComparison.OrdinalIgnoreCase);

    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void An_item_line_is_resolved_by_its_text_with_each_short_name_kept()
    {
        var folder = ShortName + @"\HexIDE-6120";

        Path.GetFullPath(folder + @"\Mod1.bas").Should().NotStartWith(ShortName, "this machine has the short name, which GetFullPath expands");
        VbProjectArguments.Resolve(folder, @"sub\..\Mod1.bas").Should().Be(folder + @"\Mod1.bas");
        VbProjectArguments.Resolve(folder, folder + @"\Mod1.bas").Should().Be(folder + @"\Mod1.bas");
    }

    [Theory(Skip = "Windows paths", SkipUnless = nameof(OnWindows))]
    [InlineData(@"C:\a~1\..\b~1\c.bas", @"C:\b~1\c.bas")]
    [InlineData(@"C:/a/b~1/./c.bas", @"C:\a\b~1\c.bas")]
    [InlineData(@"\\server\share\x~1\..\c.bas", @"\\server\share\c.bas")]
    public void A_path_is_made_full_by_its_text(string path, string expected)
    {
        VbProjectArguments.FullPathByText(path).Should().Be(expected);
    }

    // Only the process's current folder on that drive could place it, so it names nothing.
    [Theory(Skip = "Windows paths", SkipUnless = nameof(OnWindows))]
    [InlineData(@"C:x.bas")]
    [InlineData(@"D:Mod1.bas")]
    [InlineData(@"D:")]
    public void A_drive_relative_item_line_resolves_to_nothing(string relative)
    {
        VbProjectArguments.Resolve(@"C:\p", relative).Should().BeNull();
    }

    // Whether this machine can make a symbolic link, which Windows allows only with Developer Mode or elevation.
    public static bool CanLink => LinkProbe.Value;

    private static readonly Lazy<bool> LinkProbe = new(() =>
    {
        var dir = Directory.CreateTempSubdirectory("hexide-lsp-link-probe-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "target"), "");
            File.CreateSymbolicLink(Path.Combine(dir, "link"), Path.Combine(dir, "target"));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        finally { Directory.Delete(dir, true); }
    });

    // An item line no path can be made from is the project file's fault: the document beside it still opens, with nothing
    // from that project (#6120).
    [Fact]
    public void A_project_file_with_an_item_line_holding_a_NUL_gives_the_document_nothing()
    {
        var dir = Directory.CreateTempSubdirectory("hexide-lsp-nul-vbp-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "P.vbp"), "Type=Exe\nModule=Mod1; Mod1.bas\nModule=Bad; a\0b.bas\nCondComp=\"ARG = 5\"\n");
            var mod1 = Path.Combine(dir, "Mod1.bas");
            File.WriteAllText(mod1, "Attribute VB_Name = \"Mod1\"\n");

            var context = () => new VbProjectArguments().ForPath(mod1);

            context.Should().NotThrow().Which.Should().Be(VbCompilationContext.NoProject);
        }
        finally { Directory.Delete(dir, true); }
    }

    // A project file beside a document that is itself a link isn't read: one to a share has Windows contact that host as
    // the document opens (#6120). This one leads somewhere local, so reading it would give the document its arguments.
    [Fact(Skip = "Needs symbolic links", SkipUnless = nameof(CanLink))]
    public void A_project_file_that_is_a_link_is_not_read()
    {
        var dir = Directory.CreateTempSubdirectory("hexide-lsp-linked-vbp-").FullName;
        try
        {
            var real = Directory.CreateDirectory(Path.Combine(dir, "elsewhere")).FullName;
            File.WriteAllText(Path.Combine(real, "Real.vbp"), "Type=Exe\nModule=Mod1; Mod1.bas\nCondComp=\"ARG = 5\"\n");
            File.CreateSymbolicLink(Path.Combine(dir, "Linked.vbp"), Path.Combine(real, "Real.vbp"));
            var mod1 = Path.Combine(dir, "Mod1.bas");
            File.WriteAllText(mod1, "Attribute VB_Name = \"Mod1\"\n");

            new VbProjectArguments().ForPath(mod1).Should().Be(VbCompilationContext.NoProject);
        }
        finally { Directory.Delete(dir, true); }
    }
}
