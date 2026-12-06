using System.Reflection;
using Avalonia;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Tests;

// The registry runs class constructors under its lock. Running this sweep alongside a test
// that first constructs a control can deadlock (#6184).
[CollectionDefinition(DisableParallelization = true)]
public sealed class BuiltinControlPropertyRegistrationCollection;

[Collection<BuiltinControlPropertyRegistrationCollection>]
public class BuiltinControlPropertyRegistrationTests
{
    [Fact]
    public void Builtin_controls_register_their_declared_properties()
    {
        var registry = AvaloniaPropertyRegistry.Instance;
        var unregistered = new List<string>();

        foreach (var type in typeof(VBTimer).Assembly.GetTypes())
        {
            if (type.Namespace != typeof(VBTimer).Namespace || !typeof(AvaloniaObject).IsAssignableFrom(type))
                continue;

            foreach (var field in type.GetFields(BindingFlags.DeclaredOnly | BindingFlags.Static |
                                                 BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (field.GetValue(null) is AvaloniaProperty { IsAttached: false } property &&
                    !registry.IsRegistered(type, property))
                {
                    unregistered.Add($"{type.Name}.{field.Name} (owner: {property.OwnerType.Name})");
                }
            }
        }

        unregistered.Count.Should().Be(0, "these properties must be registered on their declaring controls: {0}",
            string.Join(", ", unregistered));
    }

    // #6158 measured both registry entries independently of the CLR getter and setter.
    [Fact]
    public void Timer_registers_its_Interval_property()
    {
        AvaloniaPropertyRegistry.Instance.IsRegistered(typeof(VBTimer), VBTimer.IntervalProperty).Should().BeTrue();
    }

    [Fact]
    public void Label_does_not_register_the_Timer_Interval_property()
    {
        AvaloniaPropertyRegistry.Instance.IsRegistered(typeof(VBLabel), VBTimer.IntervalProperty).Should().BeFalse();
    }
}
