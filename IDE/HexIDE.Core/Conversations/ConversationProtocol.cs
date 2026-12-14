namespace HexIDE.Conversations;

/// <summary>
/// Which protocol a recorded connection speaks, where the record needs to know.
/// </summary>
/// <remarks>
/// The two share a handshake's names but not its directions: a language client sends <c>initialized</c>, and a
/// debug adapter raises it as an event. An unarmed connection keeps the handshake's content and nothing else, so
/// a frame named <c>initialized</c> going the other way is not kept (#7115).
/// </remarks>
public enum ConversationProtocol
{
    /// <summary>The Language Server Protocol, which a connection speaks unless told otherwise.</summary>
    LanguageServer,

    /// <summary>The Debug Adapter Protocol.</summary>
    DebugAdapter,
}
