using System.Reflection;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.Tests;

public class VBPropertiesFieldTests
{
    // #6306: components and the designer use these descriptors by reference.
    [Fact]
    public void Public_property_fields_are_readonly()
    {
        var writable = typeof(VBProperties).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => typeof(PropertyClass).IsAssignableFrom(field.FieldType) && !field.IsInitOnly)
            .Select(field => field.Name)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        writable.Length.Should().Be(0, "these VBProperties fields must be readonly: {0}",
            string.Join(", ", writable));
    }
}
