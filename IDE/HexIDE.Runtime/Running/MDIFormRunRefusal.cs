using System;

namespace HexIDE.Runtime.Running;

// Kept distinct so the IDE can translate its own refusal without translating a program's Err.Description (#5313).
internal sealed class MDIFormRunRefusal(string? feature = null, string? message = null)
    : NotImplementedException(message ?? "Running an MDI form is not implemented (#5313).")
{
    internal string? Feature { get; } = feature;
    internal int Issue { get; private init; } = 5313;

    internal static MDIFormRunRefusal For(string feature) => For(feature, 5313);

    internal static MDIFormRunRefusal For(string feature, int issue) =>
        new(feature, $"{feature} is not implemented (#{issue}).") { Issue = issue };

    internal static MDIFormRunRefusal Child() =>
        new("Form.MDIChild", "Running an MDI child form is not implemented (#5313).");

    internal static MDIFormRunRefusal ControlsAndMenus() =>
        new("MDIForm (Control, Menu)", "An MDI form's controls and menus are not implemented (#5313).");

    internal static MDIFormRunRefusal AutoShowChildren() =>
        new("MDIForm.AutoShowChildren", "This use of MDIForm.AutoShowChildren is not implemented (#5313).");
}
