using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Classic.Avalonia.Theme;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

internal sealed class VBOLE : Decorator
{
    internal VBOLE(ComponentInstance definition)
    {
        Definition = definition;
        HasObjectState = definition.GetPropertyOrDefault(VBProperties.OleObjectBlobProperty) is not null;

        // VB6 SP6's empty designer box (#5230) has the same two-pixel sunken edge as a TextBox.
        var box = new ClassicBorderDecorator
        {
            BorderStyle = ClassicBorderStyle.Sunken,
            BorderThickness = new Thickness(2),
            Background = Brushes.White,
        };
        box[!ClassicBorderDecorator.BorderDarkBrushProperty] = box.GetResourceObservable(VbSystemColor.Btnshadow.GetKey()).ToBinding();
        box[!ClassicBorderDecorator.BorderDarkDarkBrushProperty] = box.GetResourceObservable(VbSystemColor._3DDKSHADOW.GetKey()).ToBinding();
        box[!ClassicBorderDecorator.BorderLightBrushProperty] = box.GetResourceObservable(VbSystemColor._3DLIGHT.GetKey()).ToBinding();
        box[!ClassicBorderDecorator.BorderLightLightBrushProperty] = box.GetResourceObservable(VbSystemColor.Btnhighlight.GetKey()).ToBinding();
        Child = box;
    }

    internal ComponentInstance Definition { get; }
    internal bool HasObjectState { get; set; }
    internal PanelPicture EmptyDragIcon { get; } = new([]) { EmptyHandleMeasured = true };
    internal PanelPicture EmptyMouseIcon { get; } = new([]) { EmptyHandleMeasured = true };
}
