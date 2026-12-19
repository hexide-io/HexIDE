using HexIDE.Runtime.Components;

namespace HexIDE.IDE;

/// <summary>Reports which designer properties the format could not read from companion records.</summary>
public interface IUnreadableDesignerProperties
{
    /// <summary>Returns the names of the properties the format left unset because it could not read their records.</summary>
    IReadOnlyCollection<string> UnreadableProperties(ComponentInstance instance);
}
