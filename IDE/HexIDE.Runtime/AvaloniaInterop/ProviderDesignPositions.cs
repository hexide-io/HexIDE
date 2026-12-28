using System;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.AvaloniaInterop;

/// <summary>
/// VB6's scale rules at design time, as the provider gives them to the IDE (#5758): <see cref="DesignPositions"/> for a
/// control's Left, Top, Width and Height, with <see cref="ControlPositionText"/>'s spelling of a large whole twip, and
/// <see cref="LineComponentClass.TwipsPerUnit"/> for a Line's endpoints.
/// </summary>
/// <remarks>
/// A form whose window isn't one of VB6's classes is an add-in's, and its positions are the model's pixels. VB6's scales were
/// looked for there too: none was found on the form, so a typed position was refused, and in a container a typed value was
/// taken as twips, so a width of 120 became 8 pixels (#8923).
/// </remarks>
internal sealed class ProviderDesignPositions : IDesignPositions
{
    public (double Width, double Height)? ClientSize(ComponentInstance root)
    {
        var client = FormClientRectangle.For(root);
        return (client.Width, client.Height);
    }

    private static bool IsVb6s(FormDefinition form)
    {
        foreach (var component in form.Components)
            if (component.BaseClass is FormComponentClass)
                return true;
        return false;
    }

    public (double Value, string Unit, string? Text) Shown(FormDefinition form, ComponentInstance component,
        PropertyClass property, double pixels)
    {
        if (!IsVb6s(form))
            return (pixels, "pixels", null);
        var value = DesignPositions.Shown(form, component, property, pixels);
        var unit = DesignPositions.Unit(form, component, property);
        // VB6's Properties window spells a large whole twip as its save does (#6141). The IDE applied this rule until #6414.
        var text = unit == "twips" && IsWholeTwip(form, component, property, pixels, value)
            ? ControlPositionText.FormatExponent(value)
            : null;
        return (value, unit, text);
    }

    private static bool IsWholeTwip(FormDefinition form, ComponentInstance component, PropertyClass property, double pixels,
        double shown)
    {
        // The row rounds to three decimals. Use the writer's precision to check that the position is a whole twip.
        var modelTwips = Math.Round(pixels * VBScaleModeExtensions.PixelToTwips, 6);
        return IsFormLeftOrTop(component, property)
            ? modelTwips == Math.Truncate(modelTwips)
            : !ReferenceEquals(component, form.Components[0]) && shown == modelTwips;
    }

    private static bool IsFormLeftOrTop(ComponentInstance component, PropertyClass property) =>
        component.VBTypeName == "VB.Form"
        && (ReferenceEquals(property, VBProperties.LeftProperty) || ReferenceEquals(property, VBProperties.TopProperty));

    // A value whose twips aren't finite is refused there by a throw; here it's an answer, so the IDE doesn't log it.
    public double? ToPixels(FormDefinition form, ComponentInstance component, PropertyClass property, double value)
    {
        if (!IsVb6s(form))
            return value;
        try
        {
            return DesignPositions.ToPixels(form, component, property, value);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    // A scale nobody has measured is refused there by a throw; here it's an answer, so the IDE doesn't log it.
    public (double X, double Y)? LineTwipsPerUnit(FormDefinition form, ComponentInstance line)
    {
        if (!IsVb6s(form))
            return null;
        try
        {
            // The contract's units are positive, so an axis that runs backwards has no answer in it.
            return LineComponentClass.TwipsPerUnit(line, form) is { X: > 0, Y: > 0 } units ? units : null;
        }
        catch (NotImplementedException)
        {
            return null;
        }
    }
}
