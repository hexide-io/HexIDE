// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

namespace HexIDE.VbLspServer.Tests;

public class DesignerPropertyNameTests
{
    // These property lines come from VB6-saved files in https://github.com/hexide-io/HexIDE/issues/7129.
    [Theory]
    [InlineData("VB.Form", "_Band(0).Cols = 2")]
    [InlineData("VB.UserControl", "_Band(0).Cols = 2")]
    [InlineData("VB.Form", "Name:1 = \"Form1.frx\":0000")]
    [InlineData("VB.Form", "Tab(0)ContCtrlCap(1) = \"Command1\"")]
    public void A_saved_property_name_parses_in_the_whole_file(string rootType, string property)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(Source(rootType, property));

        diagnostics.Should().BeEmpty();
        tree.Should().NotBeNull();
    }

    [Theory]
    [InlineData("_Band(0).Cols 2")]
    [InlineData("Tab(0)ContCtrlCap(1 = \"Command1\"")]
    public void A_damaged_property_line_still_produces_a_diagnostic(string property)
    {
        var (diagnostics, _) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(Source("VB.Form", property));

        diagnostics.Should().Contain(diagnostic => diagnostic.Range.Start.Line == 3);
    }

    private static string Source(string rootType, string property) => ($"""
        VERSION 5.00
        Begin {rootType} Module1
           Caption = "Module1"
           {property}
        End
        Attribute VB_Name = "Module1"
        """ + "\n").ReplaceLineEndings("\r\n");
}
