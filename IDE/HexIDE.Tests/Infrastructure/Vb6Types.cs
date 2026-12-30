using System.Reflection;
using System.Runtime.CompilerServices;
using HexIDE.Addins;
using HexIDE.Projects;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// VB6's project type as the Basic provider registers it (#5625): through the registry, under the provider's composed origin,
/// whose grant gives the type VB6's identity. A test that registers VB6's type does it here, so it registers it as the
/// product does.
/// </summary>
internal static class Vb6Types
{
    /// <summary>Registers VB6's type with <paramref name="types"/>, reading through <paramref name="format"/>, or VB6's own.</summary>
    internal static IDisposable Register(ContributedProjects types, HexIDE.IDE.IProjectFileFormat? format = null) =>
        types.Register(Vb6ProjectFileFormat.ProjectType(format), HexIDE.Desktop.BasicProviderComposition.Origin);

    /// <summary>A registry holding VB6's type alone.</summary>
    internal static ContributedProjects Alone()
    {
        var types = new ContributedProjects();
        Register(types);
        return types;
    }

    /// <summary>
    /// A registry whose VB6 type can't write a form or module while its code holds <paramref name="where"/>, or a project of that name:
    /// writing it throws this, as a control's writer does that isn't finished, or that is at fault (#9238).
    /// </summary>
    internal static ContributedProjects ThatThrowAt(string where, string reason)
    {
        var format = DispatchProxy.Create<HexIDE.IDE.IProjectFileFormat, ThrowingFormat>();
        ((ThrowingFormat)(object)format).Throws = (where, reason);
        var types = new ContributedProjects();
        Register(types, format);
        return types;
    }

    // Public, as the proxy's own assembly derives from it.
    public class ThrowingFormat : DispatchProxy
    {
        private readonly Vb6ProjectFileFormat vb6 = new();
        internal (string Where, string Reason) Throws { get; set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var code = args?.FirstOrDefault() switch
            {
                FormDefinition form => form.Code,
                ModuleDefinition module => module.Code,
                ProjectDefinition project => project.Name,
                _ => "",
            };
            if (method!.Name.StartsWith("Render", StringComparison.Ordinal) && code.Contains(Throws.Where, StringComparison.Ordinal))
                throw new ArithmeticException(Throws.Reason);
            return method.Invoke(vb6, BindingFlags.DoNotWrapExceptions, null, args, null);
        }
    }

    // A ProjectService a test makes without project types reads with VB6's, as the IDE does once the provider registers.
    [ModuleInitializer]
    internal static void UseVb6ByDefault() => ProjectService.DefaultTypes = Alone;
}
