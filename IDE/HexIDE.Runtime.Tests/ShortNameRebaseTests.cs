using System.IO;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Tests;

/// <summary>
/// A Save As to another folder rebases each kept line by its text (#6120). A kept line is often one the reach check
/// refused, and on Windows GetFullPath expands a short name by asking the file system, which goes through a link on the
/// way to a network host. A short name is expanded only once the walk keeps the path on this computer, so a project folder
/// spelled short and a destination spelled long still give the plain relative path.
/// </summary>
public class ShortNameRebaseTests
{
    private const string ShortName = @"C:\PROGRA~1";

    // A real short name on this machine, which GetFullPath expands: C:\PROGRA~1 wherever 8.3 names are on.
    public static bool HasShortName => OperatingSystem.IsWindows() && Directory.Exists(ShortName)
        && !string.Equals(Path.GetFullPath(ShortName), ShortName, StringComparison.OrdinalIgnoreCase);

    [Fact(Skip = @"Needs a short name that GetFullPath expands, C:\PROGRA~1", SkipUnless = nameof(HasShortName))]
    public void A_kept_line_is_rebased_across_a_short_and_a_long_spelling_of_one_folder()
    {
        var longName = Path.GetFullPath(ShortName);

        SerializedProject.RebasePath(@"a\b.bas", ShortName + @"\HexIDE-6120\p", longName + @"\HexIDE-6120\q")
            .Should().Be(@"..\p\a\b.bas");
        SerializedProject.RebasePath(@"a\b.bas", longName + @"\HexIDE-6120\p", ShortName + @"\HexIDE-6120\q")
            .Should().Be(@"..\p\a\b.bas");
    }
}
