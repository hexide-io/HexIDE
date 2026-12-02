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
}
