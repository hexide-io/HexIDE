using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Events;

/// <summary>
/// A reload made a contributed project's module read-only, or made it one that can be edited again (#7797). The counterpart of
/// <see cref="FormReadOnlyChangedEvent"/>.
/// </summary>
public sealed record ModuleReadOnlyChangedEvent(ModuleDefinition Module) : IEvent;
