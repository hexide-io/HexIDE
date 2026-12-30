using System;
using System.Collections.Generic;
using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Components;

public class UserControlComponentClass : ComponentBaseClass
{
    private readonly string _typeName;
    private readonly FormDefinition _formPart;
    private readonly IReadOnlyDictionary<string, ComponentBaseClass> _registry;

    private UserControlComponentClass(string typeName, FormDefinition formPart,
        IReadOnlyDictionary<string, ComponentBaseClass> registry) : base([])
    {
        _typeName = typeName;
        _formPart = formPart;
        _registry = registry;
    }

    public override bool IsContainer => true;

    public override string Name => ClassName;

    /// <summary>
    /// Its project's name and its own, as they are now, which is what a form that holds one of these is saved with. Saved with the
    /// names it was read under, a form named a control that no project had once either was renamed (#9259).
    /// </summary>
    public override string VBTypeName => _formPart.OwningModule is { } module ? TypeNameOf(module) : _typeName;

    internal static string TypeNameOf(ModuleDefinition module) => $"{module.Owner.Name}.{module.Name}";

    /// <summary>The project's UserControl that a class stands for, and null for any other class.</summary>
    internal static ModuleDefinition? ModuleOf(IComponentClass componentClass) => componentClass switch
    {
        UserControlComponentClass control => control._formPart.OwningModule,
        PlaceholderComponentClass placeholder => placeholder.Module,
        _ => null,
    };

    internal FormDefinition Definition => _formPart;

    internal bool ContainsDefinition(string typeName, FormDefinition? existing)
    {
        var visited = new HashSet<FormDefinition>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<UserControlComponentClass>();
        pending.Push(this);
        while (pending.TryPop(out var control))
        {
            if (control.VBTypeName.Equals(typeName, StringComparison.OrdinalIgnoreCase)
                || ReferenceEquals(control._formPart, existing))
                return true;
            if (!visited.Add(control._formPart))
                continue;
            foreach (var component in control._formPart.Components)
                if (component.BaseClass is UserControlComponentClass child)
                    pending.Push(child);
        }
        return false;
    }

    internal bool Setting(string name, bool fallback = false) =>
        AvaloniaInterop.UserControlMembers.Setting(
            _formPart.Components.First(c => c.BaseClass is FormComponentClass), name, fallback);


    // A UserControl whose .ctl saves Enabled = False is disabled where it is placed, and so is what it holds (measured,
    // #1101).
    protected override Control InstantiateInternal(ComponentInstance instance) => Instantiate(instance, showDefinition: true);

    // Attach builds the running contents. Building designer contents first would expand the same controls twice.
    internal Control InstantiateForRuntime(ComponentInstance instance) =>
        ApplyInstanceProperties(instance, Instantiate(instance, showDefinition: false), forRun: true);

    private Control Instantiate(ComponentInstance instance, bool showDefinition)
    {
        var root = _formPart.Components.First(c => c.BaseClass is FormComponentClass);
        var keys = root.UnknownRawProperties.FirstOrDefault(p => p.Name.Equals("AccessKeys", System.StringComparison.OrdinalIgnoreCase));
        var line = keys.Name is null ? "" : keys.Lines[0];
        var first = line.IndexOf('"');
        var last = line.LastIndexOf('"');
        var accessKeys = first >= 0 && last > first ? line[(first + 1)..last] : "";
        var contents = showDefinition && !root.GetPropertyOrDefault(FormDeserializer.UserControlExpansionBlockedOnRereadProperty)
            ? VBLoader.SpawnComponentsForDesigner(_formPart, _registry)
            : new Canvas { ClipToBounds = true };
        var control = new VBUserControl(contents, accessKeys, _formPart, instance.UnknownRawProperties.ToArray());
        control.IsEnabled = root.GetPropertyOrDefault(VBProperties.EnabledProperty);
        AvaloniaInterop.UserControlMembers.Register(control, root);
        return control;
    }

    public override bool TryGetChildHost(Control control, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Canvas? host)
    {
        host = control is VBUserControl uc ? uc.ContainerHost : null;
        return host is not null;
    }

    public static UserControlComponentClass ForModule(string typeName, FormDefinition formPart,
        IReadOnlyDictionary<string, ComponentBaseClass> registry) => new(typeName, formPart, registry);
}
