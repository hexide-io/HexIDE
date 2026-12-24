using HexIDE.Forms.ViewModels;
using HexIDE.Tools;

namespace HexIDE.Tests.ViewModels;

/// <summary>
/// The context a new watch starts with (#4354, #8397), measured
/// (docs/vb6-fidelity-oracle/a-watch-and-its-context.md) but for the paused frame's with no code window active.
/// </summary>
public class WatchDialogContextTests
{
    private static readonly WatchContextModule[] Modules =
        [new("Module1", ["Helper"]), new("Module2", ["Foo"])];

    [Theory]
    // Caret in the active module's declarations: that module, with (All Procedures). Measured.
    [InlineData("Module1", null, "Module2.Foo", "Module1")]
    [InlineData("Module1", null, "(All Procedures)", "Module1")]
    // Caret inside a procedure: that one, paused there, paused elsewhere or not running.
    [InlineData("Module1", "Helper", "Module2.Foo", "Module1.Helper")]
    [InlineData("Module1", "Helper", "Module1.Other", "Module1.Helper")]
    [InlineData("Module1", "Helper", "Module1.Helper", "Module1.Helper")]
    [InlineData("Module1", "Helper", "(All Procedures)", "Module1.Helper")]
    // No code window active: the paused context; with nothing paused, (All Modules), as VB6 starts (measured, #4452).
    [InlineData(null, null, "Module2.Foo", "Module2.Foo")]
    [InlineData(null, null, "(All Procedures)", "(All Modules)")]
    public void A_new_watch_starts_where_the_caret_is(
        string? activeModule, string? caretProcedure, string pausedContext, string expected)
        => WatchDialogContextSource.DefaultContext(activeModule, caretProcedure, pausedContext, Modules)
            .Should().Be(expected);

    [Fact]
    public void With_no_modules_and_nothing_paused_the_dialog_starts_on_all_modules()
        => WatchDialogContextSource.DefaultContext(null, null, "(All Procedures)", [])
            .Should().Be("(All Modules)");
}
