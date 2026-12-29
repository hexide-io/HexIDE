using Dock.Model.Mvvm.Controls;

namespace HexIDE.Addins;

public sealed class AddinToolWindowViewModel : Tool
{
    public string AddinId { get; }
    public string WindowId { get; }
    internal bool KeepSavedWidth { get; set; }
    internal System.Collections.Generic.HashSet<Dock.Model.Core.IDockable> SizedDocks { get; } = [];

    /// <summary>Whether its add-in asked for a place among the documents (#8918).</summary>
    public bool ForDocuments { get; init; }

    /// <summary>Whether its add-in took it back, or was switched off. No layout brings it back then.</summary>
    internal bool IsWithdrawn { get; set; }

    public object? Content { get; }

    /// <summary>Told what the add-in's window threw while HexIDE was asking it something (#7890).</summary>
    internal Action<Exception>? Failed { get; set; }

    public AddinToolWindowViewModel(string id, string title, Func<object> factory, string addinId = "")
    {
        AddinId = addinId;
        WindowId = id;
        Id = addinId.Length == 0 ? id : $"addin:{addinId.Length}:{addinId}:{id}";
        Title = title;
        CanPin = false;
        CanClose = true;
        Content = factory();
    }
}
