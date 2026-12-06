namespace HexIDE.Tests.Infrastructure;

[ToolDescription]
public class GetDiagnosticsDescriptionTests
{
    [Fact]
    public void Workspace_diagnostics_can_include_closed_documents()
    {
        ToolSource.Tools.Single(t => t.Name == "get_diagnostics").Description.Should()
            .Contain("workspace diagnostics").And.Contain("closed ones").And.NotContain("Only OPEN");
    }
}
