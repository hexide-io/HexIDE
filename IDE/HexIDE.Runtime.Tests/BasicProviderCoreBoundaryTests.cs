using System.Reflection;
using System.Runtime.Loader;
using Avalonia.Controls;
using AwesomeAssertions.Execution;
using HexIDE.IO;
using HexIDE.Language;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Tests;

public class BasicProviderCoreBoundaryTests
{
    // #6039 moves the CommandButton's Style property and enum to the Basic provider.
    [Fact]
    public void Core_declares_no_CommandButton_Style_enum()
    {
        typeof(VBProperties).Assembly.GetTypes().Should().NotContain(type => type.Name == "VBButtonStyle");
    }

    [Fact]
    public void Core_declares_no_CommandButton_Style_property()
    {
        typeof(VBProperties).GetField("ButtonStyleProperty", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Should().BeNull();
    }

    [Fact]
    public void CommandButton_Style_enum_belongs_to_the_Basic_provider()
    {
        typeof(VBLoader).Assembly.GetTypes().Should().ContainSingle(type => type.Name == "VBButtonStyle");
    }

    [Fact]
    public void Building_a_CommandButton_registers_its_Style_property()
    {
        _ = CommandButtonComponentClass.Instance;
        VBProperties.PropertiesByName["Style"].Should().Contain(CommandButtonProperties.ButtonStyleProperty);
    }

    // #6342 moves the Form's BorderStyle and the FileListBox's filters to the Basic provider.
    [Fact]
    public void Core_declares_no_Form_BorderStyle_enum()
    {
        typeof(VBProperties).Assembly.GetTypes().Should().NotContain(type => type.Name == "VBFormBorderStyle");
    }

    [Fact]
    public void Form_BorderStyle_enum_belongs_to_the_Basic_provider()
    {
        typeof(VBLoader).Assembly.GetTypes().Should().ContainSingle(type => type.Name == "VBFormBorderStyle");
    }

    [Theory]
    [InlineData("FormBorderStyleProperty")]
    [InlineData("ArchiveProperty")]
    [InlineData("HiddenProperty")]
    [InlineData("NormalProperty")]
    [InlineData("PatternProperty")]
    [InlineData("ReadOnlyProperty")]
    [InlineData("SystemProperty")]
    public void Core_declares_no_Form_BorderStyle_or_FileListBox_filter_property(string fieldName)
    {
        typeof(VBProperties).GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Should().BeNull();
    }

    // Each #6039 walk needs its own static state: another test may already have initialised interop.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_property_can_register_during_a_member_walk(bool writing)
    {
        var isolated = new AssemblyLoadContext(null, isCollectible: true);
        try
        {
            var core = isolated.LoadFromAssemblyPath(typeof(VBProperties).Assembly.Location);
            var provider = isolated.LoadFromAssemblyPath(typeof(VBLoader).Assembly.Location);
            var properties = core.GetType(typeof(VBProperties).FullName!, throwOnError: true)!;
            var names = (System.Collections.IDictionary)properties.GetProperty(nameof(VBProperties.PropertiesByName))!.GetValue(null)!;
            var styles = (System.Collections.IList)names["Style"]!;
            // Start with a nonmatching entry so both walks advance after interop registers the button property.
            styles.Clear();
            styles.Add(properties.GetField(nameof(VBProperties.ShapeProperty))!.GetValue(null));
            var value = provider.GetType("HexIDE.Runtime.Interpreter.Vb6Value", throwOnError: true)!;
            var receiver = value.GetConstructor([typeof(Control)])!.Invoke([new Control()]);
            var members = provider.GetType("HexIDE.Runtime.Interpreter.ControlMembers", throwOnError: true)!;

            if (writing)
            {
                members.GetMethod("TryWrite", BindingFlags.NonPublic | BindingFlags.Static)!
                    .Invoke(null, [receiver, "Style", null, System.Activator.CreateInstance(value)])
                    .Should().Be(false);
            }
            else
            {
                var read = (Task)members.GetMethod("Read", BindingFlags.NonPublic | BindingFlags.Static)!
                    .Invoke(null, [receiver, "Style", null, null, null, null, false])!;
                System.Func<Task> act = () => read;
                (await act.Should().ThrowAsync<System.Exception>()).Which.GetType().FullName
                    .Should().Be(typeof(HexIDE.Runtime.Interpreter.VBMethodOrDataMemberNotFoundException).FullName);
            }
        }
        finally
        {
            isolated.Unload();
        }
    }

    // #5810 row 7: the path a project file wrote for a loaded member is the provider's (LoadedMemberPaths), not a
    // settable property of Core's member types.
    [Theory]
    [InlineData(typeof(FormDefinition))]
    [InlineData(typeof(ModuleDefinition))]
    [InlineData(typeof(RelatedDocumentDefinition))]
    public void Core_member_types_carry_no_loaded_member_path(Type type)
    {
        type.GetProperty("LoadedMemberPath", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Should().BeNull();
    }

    // #6013 moves the run refusal to the Basic provider and exposes the shared tokenizer's entry points.
    [Fact]
    public void MDI_form_run_refusal_belongs_to_the_Basic_provider()
    {
        using var scope = new AssertionScope();
        typeof(VBProperties).Assembly.GetTypes().Should().NotContain(type => type.Name == "MDIFormRunRefusal");
        typeof(VBLoader).Assembly.GetTypes().Should().ContainSingle(type => type.Name == "MDIFormRunRefusal");
    }

    [Theory]
    [InlineData(nameof(ReadOnlyRegions.ProcedureBoundary))]
    [InlineData(nameof(ReadOnlyRegions.AttributeLinesIn))]
    public void Read_only_region_helpers_are_public(string methodName)
    {
        typeof(ReadOnlyRegions).GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)
            .Should().NotBeNull();
    }

    // #5810 row 8: the path helpers the Basic provider calls are public in Core, and only those members.
    [Theory]
    [InlineData(typeof(LocalPath), nameof(LocalPath.ShareOf))]
    [InlineData(typeof(LocalPath), nameof(LocalPath.FullPath))]
    [InlineData(typeof(LocalPath), nameof(LocalPath.RelativePath))]
    [InlineData(typeof(LocalPath), nameof(LocalPath.ExpandedIfLocal))]
    [InlineData(typeof(ProjectPathReach), nameof(ProjectPathReach.MayOpen))]
    [InlineData(typeof(ProjectPathReach), nameof(ProjectPathReach.MayRead))]
    [InlineData(typeof(RegularFileCheck), nameof(RegularFileCheck.IsKnownIrregular))]
    public void Path_helpers_the_Basic_provider_calls_are_public(Type type, string method)
    {
        type.IsPublic.Should().BeTrue();
        type.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Should().NotBeNull();
    }

    [Fact]
    public void Not_a_regular_file_exception_is_public()
    {
        typeof(NotARegularFileException).IsPublic.Should().BeTrue();
    }

    // The walk reads LocalPath.Attributes, a test seam. LocalPath is public now, so the seam must stay settable only by
    // Core and its grantees: no public getter or setter.
    [Fact]
    public void LocalPath_attributes_seam_is_not_public()
    {
        var seam = typeof(LocalPath).GetProperty("Attributes", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        seam.Should().NotBeNull();
        seam!.GetMethod!.IsPublic.Should().BeFalse();
        seam.SetMethod!.IsPublic.Should().BeFalse();
    }

    // #6304 gives both callers a Core helper they can use without the internal grant.
    [Fact]
    public void New_form_client_rectangle_helper_is_public()
    {
        typeof(NewFormClientRectangle).IsPublic.Should().BeTrue();
        typeof(NewFormClientRectangle).GetMethod(nameof(NewFormClientRectangle.Apply), BindingFlags.Public | BindingFlags.Static)
            .Should().NotBeNull();
    }

    [Fact]
    public void FormDefinition_declares_no_default_client_rectangle_method()
    {
        typeof(FormDefinition).GetMethod("SetDefaultClientRectangle", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            .Should().BeNull();
    }

    // #5810 exposes the confined-path helpers the Basic provider uses without Core's internal grant.
    [Fact]
    public void Confined_path_helper_is_public()
    {
        typeof(ConfinedPath).IsPublic.Should().BeTrue();
    }

    [Theory]
    [InlineData(nameof(ConfinedPath.IsFileName))]
    [InlineData(nameof(ConfinedPath.Join))]
    public void Confined_path_members_used_by_the_Basic_provider_are_public(string methodName)
    {
        typeof(ConfinedPath).GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)
            .Should().NotBeNull();
    }

    // #6303 (part of #5810) exposes the Core members the Basic provider uses to read forms and projects.
    [Fact]
    public void Form_nesting_limit_is_public()
    {
        using var scope = new AssertionScope();
        typeof(FormNesting).IsPublic.Should().BeTrue();
        typeof(FormNesting).GetField(nameof(FormNesting.MaxControlLevel), BindingFlags.Public | BindingFlags.Static)
            .Should().NotBeNull();
    }

    [Fact]
    public void HexIDE_project_section_reader_is_public()
    {
        using var scope = new AssertionScope();
        typeof(HexIdeProjectSection).IsPublic.Should().BeTrue();
        typeof(HexIdeProjectSection).GetMethod(nameof(HexIdeProjectSection.Lines), BindingFlags.Public | BindingFlags.Static)
            .Should().NotBeNull();
    }

    // #5810 row 6: a run engine reports the parser's wording through RunFailure's public contract, set only at
    // construction. The IDE reads it as plain text (MainViewViewModel, get_last_runtime_error).
    [Fact]
    public void RunFailure_parser_detail_is_public_and_init_only()
    {
        var property = typeof(HexIDE.IDE.RunFailure).GetProperty(nameof(HexIDE.IDE.RunFailure.ParserDetail),
            BindingFlags.Public | BindingFlags.Instance);
        property.Should().NotBeNull();
        property!.GetMethod!.IsPublic.Should().BeTrue();
        property.SetMethod!.IsPublic.Should().BeTrue();
        property.SetMethod.ReturnParameter.GetRequiredCustomModifiers()
            .Should().Contain(typeof(System.Runtime.CompilerServices.IsExternalInit));
    }

    // #6415: with the last row gone, Core grants the Basic provider no internals, so the compiler keeps it to Core's
    // public surface. Core's grants to the provider's test projects are separate names, and stay. Row 9's helper has since
    // left Core for the provider (#6414), so Core is found through a contract that stays there.
    [Fact]
    public void Core_grants_the_Basic_provider_no_internals()
    {
        typeof(IDesignPositions).Assembly.GetName().Name.Should().Be("HexIDE.Core");
        typeof(IDesignPositions).Assembly.GetCustomAttributes<System.Runtime.CompilerServices.InternalsVisibleToAttribute>()
            .Select(grant => grant.AssemblyName)
            .Should().NotContain(name => string.Equals(name, "HexIDE.Runtime", StringComparison.Ordinal));
    }

    // #6214: a running program formats and reads text in the culture these two hold. Their setters aren't public, so no
    // add-in can set them through HexIDE's API. Core's is reached through its InternalsVisibleTo, which doesn't name
    // HexIDE.Runtime (pinned above); the provider's through its own, which names the standalone runner.
    [Fact]
    public void Only_a_host_sets_the_culture_a_running_program_uses()
    {
        var region = typeof(HexIDE.IDE.UserRegion).GetProperty(nameof(HexIDE.IDE.UserRegion.Culture))!;
        var locale = typeof(HexIDE.Runtime.Interpreter.VbLocale).GetProperty(nameof(HexIDE.Runtime.Interpreter.VbLocale.Default))!;

        using var scope = new AssertionScope();
        foreach (var property in new[] { region, locale })
        {
            property.GetMethod!.IsPublic.Should().BeTrue("the provider reads {0}", property.Name);
            property.SetMethod.Should().NotBeNull();
            property.SetMethod!.IsPublic.Should().BeFalse("an add-in setting {0}.{1} would change a running program's culture",
                property.DeclaringType!.Name, property.Name);
            property.SetMethod.IsAssembly.Should().BeTrue("{0}.{1}'s setter is internal, reached through its assembly's InternalsVisibleTo",
                property.DeclaringType!.Name, property.Name);
        }
    }
}
