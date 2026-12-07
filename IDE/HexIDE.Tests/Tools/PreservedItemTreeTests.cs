using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Projects;
using HexIDE.Tools;

namespace HexIDE.Tests.Tools;

public class PreservedItemTreeTests
{
    [Theory]
    [InlineData(@"Form=Forms\Lost.frm", "Lost.frm", false)]
    [InlineData(@"Module=Lost; Forms\Lost.bas", "Lost", false)]
    [InlineData(@"Class=Lost; Forms\Lost.cls", "Lost", false)]
    [InlineData(@"UserControl=Forms\Lost.ctl", "Lost.ctl", false)]
    [InlineData(@"PropertyPage=Forms\Lost.pag", "Lost.pag", false)]
    [InlineData(@"UserDocument=Lost; Forms\Lost.dob", "Lost", true)]
    public void Preserved_members_are_visible_with_their_path_and_status(string line, string name, bool unsupported)
    {
        var definition = StandInForms.CreateProjectWithForm("P");
        var anchor = Path.Combine(Path.GetTempPath(), "hexide-missing-" + Guid.NewGuid());
        definition.AbsolutePath = Path.Combine(anchor, "P.vbp");
        definition.PreservedItemLines.Add(line);
        using var project = CreateNode(definition);

        var directory = project.Elements.OfType<DirectoryViewModel>().Should().ContainSingle().Subject;
        directory.Name.Should().Be("Forms");
        var node = directory.Children.Should().ContainSingle().Subject.Should().BeOfType<PreservedItemViewModel>().Subject;
        node.Name.Should().Be(name);
        node.IsMissing.Should().BeTrue();
        node.IsUnsupported.Should().Be(unsupported);
        node.AbsolutePath.Should().StartWith(Path.Combine(anchor, "Forms") + Path.DirectorySeparatorChar);
        node.AccessibleName.Should().Be(line);
        definition.PreservedItemLines.Should().Equal(line);
    }

    [Fact]
    public void Existing_unsupported_member_is_not_reported_missing_and_keeps_its_original_directory_after_save_as()
    {
        var anchor = Path.Combine(Path.GetTempPath(), "hexide-kept-" + Guid.NewGuid());
        Directory.CreateDirectory(anchor);
        try
        {
            File.WriteAllText(Path.Combine(anchor, "Doc.dob"), "");
            var definition = StandInForms.CreateProjectWithForm("P");
            definition.AbsolutePath = Path.Combine(anchor, "Elsewhere", "P.vbp");
            definition.ItemLinesDirectory = anchor;
            definition.PreservedItemLines.Add("UserDocument=Doc; Doc.dob");
            var tool = CreateTool();
            using var project = new ProjectViewModel(tool, definition);

            var node = project.Elements.OfType<PreservedItemViewModel>().Should().ContainSingle().Subject;
            node.IsMissing.Should().BeFalse();
            node.IsUnsupported.Should().BeTrue();
            node.AbsolutePath.Should().Be(Path.Combine(anchor, "Doc.dob"));
            node.LocationCaption.Should().Be("..");
            tool.SelectedItem = node;
            File.WriteAllText(Path.Combine(anchor, "Broken.frm"), "not a loadable form");
            definition.PreservedItemLines.Add("Form=Broken.frm");
            definition.AbsolutePath = Path.Combine(anchor, "P.vbp");
            var selected = tool.SelectedItem.Should().BeOfType<PreservedItemViewModel>().Subject;
            project.Elements.Should().Contain(selected);
            selected.AbsolutePath.Should().Be(node.AbsolutePath);
            selected.LocationCaption.Should().BeNull();
            var unloaded = project.Elements.OfType<PreservedItemViewModel>().Single(n => n.Line == "Form=Broken.frm");
            unloaded.IsMissing.Should().BeFalse();
            unloaded.IsUnsupported.Should().BeFalse("a failed load does not make a supported file type unsupported");
        }
        finally { Directory.Delete(anchor, true); }
    }

    // A kept line comes from the project file, so a downloaded one chooses it. Asking whether \\host\share\x exists has
    // Windows connect to that host, offering the signed-in account's credentials, as the Explorer draws the node (#5920).
    // 192.0.2.1 is reserved for documentation and never answers.
    [Theory]
    [InlineData(@"Module=Remote; \\192.0.2.1\hexide\Remote.bas")]
    [InlineData(@"Form=\\192.0.2.1\hexide\Remote.frm")]
    [InlineData(@"Class=Remote; //192.0.2.1/hexide/Remote.cls")]
    public void A_kept_member_the_project_may_not_reach_shows_missing_and_is_never_touched(string line)
    {
        KeptAndNeverTouched(line);
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    // A device or a stream is one only on Windows (#5959): elsewhere the same names are ordinary files, asked about as any is.
    [Theory(Skip = "A device or a stream is Windows'.", SkipUnless = nameof(OnWindows))]
    [InlineData(@"Module=Device; NUL.bas")]
    [InlineData(@"Module=Hidden; Hidden.bas:secret")]
    public void On_Windows_a_kept_device_or_stream_shows_missing_and_is_never_touched(string line)
    {
        KeptAndNeverTouched(line);
    }

    private void KeptAndNeverTouched(string line)
    {
        var asked = new List<string>();
        var original = PreservedItemViewModel.FileExists;
        PreservedItemViewModel.FileExists = path => { asked.Add(path); return false; };
        try
        {
            var definition = StandInForms.CreateProjectWithForm("P");
            definition.AbsolutePath = Path.Combine(Path.GetTempPath(), "hexide-reach-" + Guid.NewGuid(), "P.vbp");
            definition.PreservedItemLines.Add(line);
            using var project = CreateNode(definition);

            var node = AllNodes(project.Elements).OfType<PreservedItemViewModel>().Should().ContainSingle().Subject;
            node.IsMissing.Should().BeTrue();
            asked.Should().BeEmpty();
        }
        finally { PreservedItemViewModel.FileExists = original; }
    }

    // .NET takes \??\UNC\host\share\x as fully qualified, with that whole prefix as its root (#5932). Windows only: elsewhere
    // the same text is an ordinary local path.
    [WindowsOnlyFact]
    public void A_kept_member_behind_the_nt_namespace_prefix_is_never_touched()
    {
        var asked = new List<string>();
        var original = PreservedItemViewModel.FileExists;
        PreservedItemViewModel.FileExists = path => { asked.Add(path); return false; };
        // An unreachable host's attributes throw, which also ends in a refusal, so only this record shows the contact.
        var originalAttributes = HexIDE.TypeLibrary.TypeLibReader.Attributes;
        HexIDE.TypeLibrary.TypeLibReader.Attributes = p => { asked.Add(p); throw new FileNotFoundException(p); };
        try
        {
            var definition = StandInForms.CreateProjectWithForm("P");
            definition.AbsolutePath = Path.Combine(Path.GetTempPath(), "hexide-reach-" + Guid.NewGuid(), "P.vbp");
            definition.PreservedItemLines.Add(@"Module=Remote; \??\UNC\192.0.2.1\hexide\Remote.bas");
            using var project = CreateNode(definition);

            var node = AllNodes(project.Elements).OfType<PreservedItemViewModel>().Should().ContainSingle().Subject;
            node.IsMissing.Should().BeTrue();
            asked.Should().BeEmpty();
        }
        finally
        {
            PreservedItemViewModel.FileExists = original;
            HexIDE.TypeLibrary.TypeLibReader.Attributes = originalAttributes;
        }
    }

    // As before: a kept member the project may reach is looked for where its line puts it.
    [Fact]
    public void A_kept_local_member_is_looked_for()
    {
        var asked = new List<string>();
        var original = PreservedItemViewModel.FileExists;
        PreservedItemViewModel.FileExists = path => { asked.Add(path); return false; };
        try
        {
            var definition = StandInForms.CreateProjectWithForm("P");
            var anchor = Path.Combine(Path.GetTempPath(), "hexide-reach-" + Guid.NewGuid());
            definition.AbsolutePath = Path.Combine(anchor, "P.vbp");
            definition.PreservedItemLines.Add(@"Module=Lost; Forms\Lost.bas");
            using var project = CreateNode(definition);

            var node = AllNodes(project.Elements).OfType<PreservedItemViewModel>().Should().ContainSingle().Subject;
            node.IsMissing.Should().BeTrue();
            asked.Should().Contain(Path.Combine(anchor, "Forms", "Lost.bas"));
        }
        finally { PreservedItemViewModel.FileExists = original; }
    }

    // A kept member on a mapped network drive other than the project's own (#6001): shown missing, and nothing on that drive
    // is asked, not even whether the file exists. Asking reaches the drive's server, as a UNC path's host is reached.
    [WindowsOnlyFact]
    public void A_kept_member_on_another_network_drive_is_never_touched()
    {
        var anchor = Path.Combine(Path.GetTempPath(), "hexide-reach-" + Guid.NewGuid());
        var other = char.ToUpperInvariant(anchor[0]) == 'Y' ? 'X' : 'Y';
        var asked = KeptMemberAsks(anchor, [other], $@"Module=Remote; {other}:\Shared\Remote.bas", out var node);

        node.IsMissing.Should().BeTrue();
        asked.Should().BeEmpty();
    }

    // A kept member on the network drive the project was opened from is looked for, as one on the share it was opened from
    // is: opening the project reached that drive already (#6001). The temp folder's own drive stands in for it.
    [WindowsOnlyFact]
    public void A_kept_member_on_the_projects_own_network_drive_is_looked_for()
    {
        var anchor = Path.Combine(Path.GetTempPath(), "hexide-reach-" + Guid.NewGuid());
        var asked = KeptMemberAsks(anchor, [char.ToUpperInvariant(anchor[0])], @"Module=Kept; Kept.bas", out var node);

        node.IsMissing.Should().BeTrue();
        asked.Should().Contain(Path.Combine(anchor, "Kept.bas"));
    }

    // Every path asked about while the letters given are network drives: whether the file exists, and any component's
    // attributes on a network drive other than the project's own.
    private static List<string> KeptMemberAsks(string anchor, char[] networkDrives, string line, out PreservedItemViewModel node)
    {
        var asked = new List<string>();
        var (fileExists, driveTypeOf, attributes) =
            (PreservedItemViewModel.FileExists, HexIDE.IO.LocalPath.DriveTypeOf, HexIDE.IO.LocalPath.Attributes);
        PreservedItemViewModel.FileExists = path => { asked.Add(path); return false; };
        HexIDE.IO.LocalPath.DriveTypeOf = root => networkDrives.Contains(char.ToUpperInvariant(root[0])) ? DriveType.Network : driveTypeOf(root);
        HexIDE.IO.LocalPath.Attributes = path =>
        {
            var drive = char.ToUpperInvariant(path[0]);
            if (!networkDrives.Contains(drive) || drive == char.ToUpperInvariant(anchor[0]))
                return attributes(path);
            asked.Add(path);
            throw new DirectoryNotFoundException(path);
        };
        try
        {
            var definition = StandInForms.CreateProjectWithForm("P");
            definition.AbsolutePath = Path.Combine(anchor, "P.vbp");
            definition.PreservedItemLines.Add(line);
            using var project = CreateNode(definition);
            node = AllNodes(project.Elements).OfType<PreservedItemViewModel>().Should().ContainSingle().Subject;
            _ = node.IsMissing;
        }
        finally
        {
            PreservedItemViewModel.FileExists = fileExists;
            HexIDE.IO.LocalPath.DriveTypeOf = driveTypeOf;
            HexIDE.IO.LocalPath.Attributes = attributes;
        }
        return asked;
    }

    private static IEnumerable<object> AllNodes(IEnumerable<object> elements) =>
        elements.SelectMany(element => element is DirectoryViewModel directory
            ? AllNodes(directory.Children).Prepend(element)
            : [element]);

    private static ProjectViewModel CreateNode(HexIDE.Runtime.ProjectElements.ProjectDefinition definition) =>
        new(CreateTool(), definition);

    private static ProjectToolViewModel CreateTool() =>
        new(new HexIDE.Debugging.RunScope(), Substitute.For<IProjectManager>(), Substitute.For<IEventBus>(),
            Substitute.For<IProjectService>(), Substitute.For<IEditorService>(), Substitute.For<ILocalizationService>());
}
