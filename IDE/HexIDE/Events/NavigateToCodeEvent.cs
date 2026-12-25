using HexIDE.IDE;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Events;

public class CreateOrNavigateToSubEvent : IEvent
{
    /// <param name="firstThereIs">Go to the first event procedure the object has, by name, and to <paramref name="sub"/> only
    /// when it has none: where a double-click in VB6's designer goes (#8356).</param>
    public CreateOrNavigateToSubEvent(FormDefinition form, string sub, string objectName, string eventName, bool firstThereIs = false)
    {
        FirstThereIs = firstThereIs;
        Form = form;
        Sub = sub;
        ObjectName = objectName;
        EventName = eventName;
    }

    public FormDefinition Form { get; }
    public string Sub { get; }
    public string ObjectName { get; }
    public string EventName { get; }
    public bool FirstThereIs { get; }
}

public class NavigateToDeclarationsEvent(FormDefinition form) : IEvent
{
    public FormDefinition Form { get; } = form;
}
