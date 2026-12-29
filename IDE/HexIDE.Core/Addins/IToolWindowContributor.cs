namespace HexIDE.Addins;

public interface IToolWindowHandle : IDisposable
{
    void Show();
}

public interface IToolWindowContributor
{
    IToolWindowHandle Register(string id, string title, object? icon, Func<object> factory);
    IToolWindowHandle Register(string id, AddinTitle title, object? icon, Func<object> factory);

    /// <summary>
    /// Registers a window and says where it opens first. With <see cref="ToolWindowPlace.Documents"/>, registering puts its tab behind the one in
    /// front, and <see cref="IToolWindowHandle.Show"/> brings it to the front. A host that knows no places opens it at the side.
    /// </summary>
    IToolWindowHandle Register(string id, AddinTitle title, object? icon, Func<object> factory, ToolWindowPlace place) =>
        Register(id, title, icon, factory);
}
