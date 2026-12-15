namespace HexIDE.IDE;

/// <summary>
/// Marks a dialog's or a card's view model as asking the person a security question: whether to trust code, to let an
/// add-in load, to let a server write a file, or to let an assistant act. The answer is the person's, so the automation
/// tools never give it: every verb that would answer such a prompt is refused, while the tools that only look at it
/// still see it (#6996, after #1121).
/// </summary>
/// <remarks>
/// An add-in may mark its own view models. A mark only narrows what automation can do there, so it needs no grant.
/// </remarks>
public interface ISecurityPrompt
{
    /// <summary>Whether it is asking now. A view model that asks only some of the time, such as a chat message that is
    /// an approval card, says when.</summary>
    bool IsSecurityPrompt => true;
}
