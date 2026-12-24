// SPDX-License-Identifier: MIT
// Copyright (C) 2026 The HexIDE Authors

namespace HexIDE.VbLspServer.Tests;

/// <summary>A control with no property lines, which VB6 loads with its defaults (#8275).</summary>
public class EmptyControlBlockTests
{
    [Theory]
    [InlineData("   Begin VB.Timer Timer1 \n   End\n")]
    [InlineData("   Begin VB.Frame Frame1 \n      Begin VB.Label Label1 \n      End\n   End\n")]
    [InlineData("   Begin VB.Label Label1 \n\n   End\n")]
    [InlineData("   Begin VB.Label Label1 \n      'nothing\n   End\n")]
    [InlineData("")]
    public void It_parses_in_the_designer_prefix(string block)
    {
        var (diagnostics, tree) = VbDiagnosticsProvider.GetDiagnosticsAndTreeIncludingProtectedLines(
            $"VERSION 5.00\nBegin VB.Form Form1 \n{block}End\nAttribute VB_Name = \"Form1\"\nOption Explicit\n".ReplaceLineEndings("\r\n"));

        diagnostics.Should().BeEmpty();
        tree!.module().controlProperties().Should().NotBeNull();
    }
}
