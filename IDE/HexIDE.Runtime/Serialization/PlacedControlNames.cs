using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Serialization;

/// <summary>
/// The project's own UserControls in designer text that HexIDE writes back as it was read: an MDI form's, and that of a control HexIDE
/// doesn't have, with what's on it. Each is named there by its project's name and its own, and either can have been renamed since (#9259).
/// </summary>
/// <remarks>
/// Such text is somebody's file that HexIDE can't read in full. So the word after a control's <c>Begin</c> is all that ever changes, and only
/// where that word named one certain UserControl of the project as it was read, which is still in the project under another name.
/// </remarks>
internal static partial class PlacedControlNames
{
    /// <summary>The UserControls that <paramref name="classes"/> stands for, by the type names a file read now calls them.</summary>
    /// <param name="project">The project the file belongs to.</param>
    /// <param name="classes">The classes the file is read with.</param>
    /// <param name="isKnown">Whether HexIDE itself has a class of a type name. The name is that one's then.</param>
    public static IReadOnlyDictionary<string, ModuleDefinition>? AtRead(ProjectDefinition project,
        IReadOnlyDictionary<string, ComponentBaseClass>? classes, Func<string, bool> isKnown)
    {
        Dictionary<string, ModuleDefinition>? named = null;
        foreach (var (type, componentClass) in classes ?? new Dictionary<string, ComponentBaseClass>())
            if (UserControlComponentClass.ModuleOf(componentClass) is { } module && !isKnown(type)
                // VB6 takes no two of one name, and nobody could say which is meant.
                && project.Modules.Count(other => other.Kind == ModuleKind.UserControl && Same(UserControlComponentClass.TypeNameOf(other), type)) <= 1)
                (named ??= new(StringComparer.OrdinalIgnoreCase))[type] = module;
        return named;
    }

    /// <summary>A line of such text, with the type name that its control has now.</summary>
    /// <param name="line">The line as it was read.</param>
    /// <param name="atRead">What <see cref="AtRead"/> gave when the text was read.</param>
    public static string AsTheyAre(string line, IReadOnlyDictionary<string, ModuleDefinition>? atRead)
    {
        if (atRead is null || ControlBegins().Match(line) is not { Success: true } begin)
            return line;
        var type = begin.Groups["type"];
        return atRead.TryGetValue(type.Value, out var module) && module.Owner.Modules.Contains(module)
               && UserControlComponentClass.TypeNameOf(module) is var now && !Same(now, type.Value)
            ? line[..type.Index] + now + line[(type.Index + type.Length)..]
            : line;
    }

    private static bool Same(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);

    // A type is two names with a dot between, and nothing follows the control's own name.
    [GeneratedRegex(@"^[ \t]*Begin[ \t]+(?<type>\w+\.\w+)[ \t]+\w+[ \t]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ControlBegins();
}
