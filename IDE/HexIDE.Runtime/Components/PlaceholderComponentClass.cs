using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Components;

public class PlaceholderComponentClass : ComponentBaseClass
{
    private readonly string _typeName;
    internal ModuleDefinition? Module { get; }

    private PlaceholderComponentClass(string typeName, ModuleDefinition? module = null) : base([])
    {
        _typeName = typeName;
        Module = module;
    }

    public override string Name => ClassName;

    public override string VBTypeName => Module is null ? _typeName : UserControlComponentClass.TypeNameOf(Module);

    protected override Control InstantiateInternal(ComponentInstance instance) =>
        new Border
        {
            [ControlFont.NotImplementedProperty] = _typeName.ToLowerInvariant() is
                "vb.drivelistbox" or "vb.dirlistbox" or "vb.filelistbox" or "vb.data",
            Background = new SolidColorBrush(Color.Parse("#C0C0C0")),
            BorderBrush = new SolidColorBrush(Color.Parse("#808080")),
            BorderThickness = new Avalonia.Thickness(1),
            Child = new TextBlock
            {
                Text = Name,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 9,
                Foreground = new SolidColorBrush(Colors.Black),
            }
        };

    public static PlaceholderComponentClass ForType(string typeName) => new(typeName);

    /// <summary>For a UserControl of the project whose designer half couldn't be read. It's named as any other is.</summary>
    internal static PlaceholderComponentClass ForControl(ModuleDefinition module) => new(UserControlComponentClass.TypeNameOf(module), module);
}
