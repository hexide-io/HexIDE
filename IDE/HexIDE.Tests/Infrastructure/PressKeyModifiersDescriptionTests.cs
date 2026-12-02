namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// <c>press_key</c>'s <c>modifiers</c> names every word its parser accepts and identifies the Meta key (#6104).
/// </summary>
[ToolDescription]
public class PressKeyModifiersDescriptionTests
{
    private static ToolSource.Parameter Modifiers =>
        ToolSource.Tools.Single(t => t.Name == "press_key").Parameters.Single(p => p.Name == "modifiers");

    [Fact]
    public void The_modifiers_description_names_each_word_and_the_meta_key()
    {
        Modifiers.Description.Should().Contain("Ctrl (or Control)").And.Contain("Shift").And.Contain("Alt")
            .And.Contain("Meta (also Cmd or Win)").And.Contain("⌘ key on a Mac").And.Contain("Windows (or Super) key");
    }
}
