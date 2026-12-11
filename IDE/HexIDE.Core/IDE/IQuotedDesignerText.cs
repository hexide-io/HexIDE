using HexIDE.Runtime.ProjectElements;

namespace HexIDE.IDE;

/// <summary>Reports the properties the designer writer would quote with a line break or NUL.</summary>
public interface IQuotedDesignerText
{
    /// <summary>Returns the form-qualified property names, including control array indices.</summary>
    IReadOnlyList<string> UnwritableQuotedProperties(FormDefinition form, string fileName);
}
