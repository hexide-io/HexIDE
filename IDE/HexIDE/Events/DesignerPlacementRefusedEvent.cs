namespace HexIDE.Events;

internal sealed record DesignerPlacementRefusedEvent(string Message) : IEvent;
