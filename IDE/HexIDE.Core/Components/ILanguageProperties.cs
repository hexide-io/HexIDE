namespace HexIDE.Runtime.Components;

/// <summary>
/// Whether a control has a property in its own language, which HexIDE's designer may not have. Optional: a class that can't say
/// doesn't implement it. A tool asked for such a property then says so, and doesn't take the name for a misspelling (#8567).
/// </summary>
public interface ILanguageProperties
{
    /// <summary>Whether the language's control has a property <paramref name="name"/>, whatever its case.</summary>
    bool HasLanguageProperty(string name);
}
