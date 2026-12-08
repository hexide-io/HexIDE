using HexIDE.Addins;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Projects;
using HexIDE.Tests.Infrastructure;

namespace HexIDE.Tests.ViewModels.Options;

/// <summary>
/// Options' list of what projects were allowed to do outside their folders, and its Forget (#5984, #6486). Each test keeps
/// its consents in a profile of its own. The save path through the project service is in <c>SaveOutsideFolderTests</c>.
/// </summary>
public sealed class ProjectConsentsPageViewModelTests : IDisposable
{
    private readonly string root = ResolvedTemp.CreateDirectory("hexide-consents-");
    private readonly Func<string, FileAttributes> attributesOf = HexIDE.IO.LocalPath.Attributes;
    private readonly List<string> networkReads = [];

    private string SaveFile => Path.Join(root, "profile", "save-outside-consent.json");
    private string ProgramFile => Path.Join(root, "profile", "network-output-consent.json");
    private string Project => Path.Join(root, "P", "P.vbp");
    private string Group => Path.Join(root, "G.vbg");

    public ProjectConsentsPageViewModelTests()
    {
        // A grant can name a folder on another computer. Every attribute read of one is recorded and refused, so listing or
        // forgetting it that asked would contact nobody, and would show here.
        HexIDE.IO.LocalPath.Attributes = path =>
        {
            if (path.StartsWith(@"\\203.0.113.", StringComparison.Ordinal) || path.StartsWith("//203.0.113.", StringComparison.Ordinal))
            {
                networkReads.Add(path);
                throw new IOException("the network path was not found");
            }
            return attributesOf(path);
        };
    }

    public void Dispose()
    {
        HexIDE.IO.LocalPath.Attributes = attributesOf;
        try { Directory.Delete(root, recursive: true); } catch (IOException) { }
    }

    private OutsideSaveConsent Saves() => new(() => new ConsentStore(SaveFile));
    private NetworkOutputConsent Programs() => new(() => new ConsentStore(ProgramFile));

    private string Common(string name) => Path.Join(root, "Common", name);

    [Fact]
    public void Each_kept_save_grant_is_listed_with_its_file_and_the_project_or_group_it_was_given_for()
    {
        var saves = Saves();
        saves.Grant(Project, Common("Util.bas"));
        saves.Grant(Group, Path.Join(root, "Other", "Q.vbp"));

        var page = new ProjectConsentsPageViewModel(saves, Programs());

        page.IsEmpty.Should().BeFalse();
        page.Grants.Select(grant => (grant.Use, grant.Target, grant.Owner)).Should().BeEquivalentTo([
            ("A save may write this file", HexIDE.IO.LocalPath.Comparable(Common("Util.bas")), $"For {Path.GetFullPath(Project)}"),
            ("A save may write this file", HexIDE.IO.LocalPath.Comparable(Path.Join(root, "Other", "Q.vbp")), $"For {Path.GetFullPath(Group)}"),
        ]);
        page.Grants.Should().OnlyContain(grant => grant.ForgetName.StartsWith("Forget " + grant.Target + " for ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_profile_with_nothing_kept_says_so()
    {
        var page = new ProjectConsentsPageViewModel(Saves(), Programs());

        page.Grants.Should().BeEmpty();
        page.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void Forget_and_OK_forgets_that_grant_alone_and_it_stays_forgotten_when_another_is_kept_later()
    {
        var saves = Saves();
        saves.Grant(Project, Common("A.bas"));
        saves.Grant(Project, Common("B.bas"));
        var page = new ProjectConsentsPageViewModel(saves, Programs());

        page.ForgetCommand.Execute(page.Grants.Single(grant => grant.Target.EndsWith("A.bas", StringComparison.Ordinal)));
        page.SaveToSettings();
        // The next Yes writes the profile again. A copy of the consents held anywhere but here would write A back with it.
        saves.Grant(Project, Common("C.bas"));

        saves.Allows(Project, Common("A.bas")).Should().BeFalse("it was forgotten, so the next save asks");
        saves.Allows(Project, Common("B.bas")).Should().BeTrue("another file's grant is untouched");
        var reread = Saves();
        reread.Allows(Project, Common("A.bas")).Should().BeFalse("the profile no longer holds it");
        reread.Kept().Select(kept => Path.GetFileName(kept.Target)).Should().Equal("B.bas", "C.bas");
        page.Grants.Should().ContainSingle(grant => grant.Target.EndsWith("B.bas", StringComparison.Ordinal));
    }

    [Fact]
    public void Forget_without_OK_forgets_nothing()
    {
        var saves = Saves();
        saves.Grant(Project, Common("A.bas"));
        var page = new ProjectConsentsPageViewModel(saves, Programs());

        page.ForgetCommand.Execute(page.Grants.Single());
        page.IsEmpty.Should().BeTrue();
        // Cancel: the dialog reloads its pages and saves none.
        page.LoadFromSettings();

        page.Grants.Should().ContainSingle();
        saves.Allows(Project, Common("A.bas")).Should().BeTrue();
        Saves().Allows(Project, Common("A.bas")).Should().BeTrue();
    }

    [Fact]
    public void Restore_defaults_forgets_nothing()
    {
        var saves = Saves();
        saves.Grant(Project, Common("A.bas"));
        var page = new ProjectConsentsPageViewModel(saves, Programs());

        page.RestoreDefaults();
        page.SaveToSettings();

        saves.Allows(Project, Common("A.bas")).Should().BeTrue();
    }

    // A Yes to Run covers Make, so a folder with both is one row, and forgetting it makes Make and Run ask again (#6486).
    [Fact]
    public void A_program_folder_is_one_row_and_forgetting_it_asks_again_for_Make_and_Run_there_only()
    {
        var programs = Programs();
        var shared = @"\\203.0.113.170\s\bin";
        var other = @"\\203.0.113.171\s\bin";
        programs.Grant(Project, shared, NetworkOutputUse.Make);
        programs.Grant(Project, shared, NetworkOutputUse.Run);
        programs.Grant(Project, other, NetworkOutputUse.Make);
        networkReads.Clear();
        var page = new ProjectConsentsPageViewModel(Saves(), programs);

        page.Grants.Select(grant => (grant.Use, grant.Target)).Should().BeEquivalentTo([
            ("Make and Run with VB6 may use the program in this folder", HexIDE.IO.LocalPath.FullPath(shared)),
            ("Make with VB6 may write the program in this folder", HexIDE.IO.LocalPath.FullPath(other)),
        ]);

        page.ForgetCommand.Execute(page.Grants.Single(grant => grant.Target.Contains(".170", StringComparison.Ordinal)));
        page.SaveToSettings();
        networkReads.Should().BeEmpty("listing and forgetting a folder on another computer reads nothing there");

        programs.Allows(Project, shared, NetworkOutputUse.Make).Should().BeFalse();
        programs.Allows(Project, shared, NetworkOutputUse.Run).Should().BeFalse();
        programs.Allows(Project, other, NetworkOutputUse.Make).Should().BeTrue();
        Programs().Allows(Project, shared, NetworkOutputUse.Make).Should().BeFalse("the profile no longer holds either use");
    }

    [Fact]
    public void Listing_and_forgetting_a_save_grant_for_another_computer_reads_nothing_there()
    {
        var saves = Saves();
        saves.Grant(Project, @"\\203.0.113.172\s\Util.bas");
        networkReads.Clear();

        var page = new ProjectConsentsPageViewModel(saves, Programs());
        page.ForgetCommand.Execute(page.Grants.Single());
        page.SaveToSettings();

        networkReads.Should().BeEmpty();
        saves.Allows(Project, @"\\203.0.113.172\s\Util.bas").Should().BeFalse();
    }
}
