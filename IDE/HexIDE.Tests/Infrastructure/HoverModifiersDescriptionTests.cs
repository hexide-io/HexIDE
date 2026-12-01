namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// <c>hover</c>'s <c>modifiers</c> names its words and the key a document link wants (#5494). A caller on a Mac needs
/// Cmd, and <c>press_key</c>'s own description doesn't mention it, so this parameter is where a caller learns it.
/// </summary>
[ToolDescription]
public class HoverModifiersDescriptionTests
{
    private static ToolSource.Parameter Modifiers =>
        ToolSource.Tools.Single(t => t.Name == "hover").Parameters.Single(p => p.Name == "modifiers");

    [Fact]
    public void The_modifiers_description_names_each_word_and_the_command_key()
    {
        Modifiers.Description.Should().Contain("Ctrl").And.Contain("Shift").And.Contain("Alt")
            .And.Contain("Meta (also Cmd or Win)").And.Contain("Cmd on a Mac or Ctrl elsewhere");
    }

    [Fact]
    public void The_modifiers_description_says_no_key_is_pressed()
    {
        Modifiers.Description.Should().Contain("travel on the move").And.Contain("No key is pressed or released");
    }
}
