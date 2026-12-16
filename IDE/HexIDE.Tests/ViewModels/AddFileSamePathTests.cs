namespace HexIDE.Tests.ViewModels;

/// <summary>Add File's check for a file the project already carries (#6908).</summary>
public class AddFileSamePathTests
{
    // Add File compares the picked file with every member the project carries. Making a member's path full with GetFullPath
    // expanded a short name through a folder that had become a link to another computer since the project loaded, which
    // reached the host: measured for #6908 with a SYN to port 445 on Add File, and the thread in GetFullPath under SamePath
    // and TryOpenAlreadyCarried. The stand-in is #6906's: a link to C:\ whose C:\PROGRA~1 the walk can't read. On main the
    // member's short spelling through the link expands to the long one, and the two match.
    public static bool CanStandInWithAFile => HexIDE.Tests.Projects.PostLoadLinkReachTests.CanStandIn
        && Directory.EnumerateFiles(@"C:\PROGRA~1").Any();

    [Fact(Skip = @"Needs symbolic links on Windows, C:\PROGRA~1 as a short name, and a file in it",
        SkipUnless = nameof(CanStandInWithAFile))]
    public void A_member_through_a_link_off_this_computer_is_compared_by_its_text()
    {
        var attributesOf = HexIDE.IO.LocalPath.Attributes;
        var directory = Path.Combine(Path.GetTempPath(), "hexide-6908-" + Guid.NewGuid());
        var link = Path.Combine(directory, "L");
        Directory.CreateDirectory(directory);
        try
        {
            Directory.CreateSymbolicLink(link, @"C:\");
            var name = Path.GetFileName(Directory.EnumerateFiles(@"C:\PROGRA~1").First());
            var carried = Path.Combine(link, "PROGRA~1", name);
            var picked = Path.Combine(link, Path.GetFileName(Path.GetFullPath(@"C:\PROGRA~1")), name);
            HexIDE.IO.LocalPath.Attributes = path => path.StartsWith(@"C:\PROGRA~1", StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("stands in for a computer the walk won't contact")
                : attributesOf(path);

            MainViewViewModel.SamePath(carried, picked, share: null).Should().BeFalse(
                "the carried member leads off this computer, so its short name is not expanded through the link");
            MainViewViewModel.SamePath(picked, picked, share: null).Should().BeTrue("one spelling still matches itself");
        }
        finally
        {
            HexIDE.IO.LocalPath.Attributes = attributesOf;
            if (Directory.Exists(link)) Directory.Delete(link);
            Directory.Delete(directory, true);
        }
    }

}
