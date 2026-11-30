using HexIDE.IDE;

namespace HexIDE.Events;

/// <summary>
/// A message for the status bar from somewhere that doesn't hold it, such as the project service, which says there which
/// files a save left unwritten (#5920). The main view shows it for a while, as other temporary messages are shown.
/// </summary>
public sealed record StatusMessageEvent(string Message) : IEvent;
