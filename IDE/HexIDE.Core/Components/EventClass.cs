using System;

namespace HexIDE.Runtime.Components;

public class EventClass
{
    public EventClass(string name, params ReadOnlySpan<EventClassArgument> arguments)
    {
        Name = name;
        Arguments = arguments.ToArray();
    }

    public string Name { get; }
    public EventClassArgument[] Arguments { get; }
}

public class EventClassArgument
{
    public EventClassArgument(string defaultName, string type)
    {
        DefaultName = defaultName;
        Type = type;
    }

    public string DefaultName { get; }
    public string Type { get; }

    // Whether the event passes this argument ByVal, as its type library declares it. VB6's stub then writes `ByVal`, and
    // VB6 refuses a handler with a statement in it that takes the argument by reference (measured, #6457).
    public bool PassedByValue { get; init; }
}