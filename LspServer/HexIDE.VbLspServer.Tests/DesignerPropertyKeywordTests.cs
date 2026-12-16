// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

namespace HexIDE.VbLspServer.Tests;

public class DesignerPropertyKeywordTests
{
    // The carried control and its string-valued Scale property are from https://github.com/hexide-io/HexIDE/issues/6962.
    [Theory]
    [InlineData("Scale = \"Celsius\"")]
    [InlineData("Scale = 100")]
    [InlineData("Circle = 1")]
    [InlineData("PSet = 1")]
    [InlineData("Currency = 1")]
    [InlineData("BeginProperty Axis\n         Scale = 1\n      EndProperty")]
    [InlineData("BeginProperty Scale\n      EndProperty")]
    [InlineData("BeginProperty Circle\n      EndProperty")]
    [InlineData("BeginProperty PSet\n      EndProperty")]
    [InlineData("BeginProperty Currency\n      EndProperty")]
    [InlineData("Line = 1")]
    public void A_keyword_can_name_a_designer_property(string property)
    {
        var source = ($"""
            VERSION 5.00
            Begin VB.Form Form1
               Caption = "Form1"
               Begin NoSuchLib.Gauge Gauge1
                  _ExtentX = 100
                  _ExtentY = 100
                  _Version = 65536
                  {property}
               End
            End
            Attribute VB_Name = "Form1"
            Private Sub Form_Load()
                Debug.Print "ran"
            End Sub
            """ + "\n").ReplaceLineEndings("\r\n");

        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(source);

        diagnostics.Should().BeEmpty();
        tree.Should().NotBeNull();
    }
}
