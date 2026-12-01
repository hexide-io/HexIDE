using System.Reflection;
using AwesomeAssertions.Execution;
using HexIDE.Language;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.Tests;

public class BasicProviderCoreBoundaryTests
{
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
}
