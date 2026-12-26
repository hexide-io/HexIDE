using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Components;

/// <summary>
/// VB6's scale rules at design time (#5758): the units a control's Left, Top, Width and Height are shown in, and the units a
/// Line's endpoints are held in. The provider whose forms these are registers one, through
/// <c>IHexIdeHost.RegisterDesignPositions</c>. The Properties window, the toolbar's readout, the form designer and
/// automation ask it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Each call is contained, and each answer is checked before it's used.</b> A throw is logged, and so is an answer the IDE
/// can't use: a shown value or pixels that aren't finite, a size below zero, a unit that isn't one VB6's Properties window
/// shows, or a Line unit that isn't finite and above zero. That call then answers as though no positions were registered.
/// </para>
/// <para>
/// <b>A shown text is checked against its own answer's value.</b> The Properties window shows it only where it is at most
/// 32 characters and reads, under the invariant culture with no white space or group separators, as exactly that value.
/// Any other text is logged and dropped, and the window shows the value as a number, in its unit, as it does for an answer
/// with no text (#6414).
/// </para>
/// <para>
/// <b>What the IDE does without an answer.</b> A position is shown as the model holds it, in pixels, with no unit. A value
/// typed in is refused, and nothing changes. A Line is laid out and drawn as though its units were twips, but isn't moved,
/// since a move written in twips would be wrong in any other scale.
/// </para>
/// </remarks>
public interface IDesignPositions
{
    /// <summary>
    /// The value the Properties window shows for <paramref name="property"/>, one of <paramref name="component"/>'s Left,
    /// Top, Width and Height, from the model's <paramref name="pixels"/>, the unit it's in, and how the window spells it.
    /// </summary>
    /// <returns>
    /// The value; the unit as a reply names it: <c>twips</c>, <c>points</c>, <c>pixels</c>, <c>characters</c>,
    /// <c>inches</c>, <c>millimetres</c>, <c>centimetres</c> or <c>user units</c>; and the text the Properties window shows
    /// in place of the value's number, or null to show the number. A text is another spelling of the same value, such as
    /// VB6's <c>2.45745e5</c> for 245745 twips. Only the Properties window shows it.
    /// </returns>
    (double Value, string Unit, string? Text) Shown(FormDefinition form, ComponentInstance component, PropertyClass property,
        double pixels);

    /// <summary>
    /// The model's pixels for <paramref name="value"/>, typed into the Properties window in the unit <see cref="Shown"/>
    /// gives, or null for a value no position can hold.
    /// </summary>
    double? ToPixels(FormDefinition form, ComponentInstance component, PropertyClass property, double value);

    /// <summary>
    /// How many twips one unit of <paramref name="line"/>'s container is, across and down: the scale its X1, Y1, X2 and Y2
    /// are held in. Null for a scale the provider can't run: the designer lays the Line out and draws it as though its
    /// units were twips, and refuses to move it (#5759).
    /// </summary>
    (double X, double Y)? LineTwipsPerUnit(FormDefinition form, ComponentInstance line);

    /// <summary>
    /// The width and height in pixels at which the designer draws <paramref name="root"/>'s client area, or null to
    /// draw it at the model size.
    /// </summary>
    (double Width, double Height)? ClientSize(ComponentInstance root) => null;
}
