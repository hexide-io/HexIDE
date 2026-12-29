namespace HexIDE.Addins;

/// <summary>Where an add-in's window opens first. A person who moves it keeps their choice. A number HexIDE doesn't know counts as <see cref="Side"/>.</summary>
public enum ToolWindowPlace
{
    /// <summary>At the side of the main window, with the other tool windows.</summary>
    Side = 0,

    /// <summary>Among the documents, as a tab beside the code windows. For an editor or a designer.</summary>
    Documents = 1,
}
