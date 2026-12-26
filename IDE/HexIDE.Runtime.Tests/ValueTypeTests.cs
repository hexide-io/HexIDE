using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Tests;

/// <summary>Two value types are the same when they hold the same type and are both an array or both not (#6997).</summary>
public class ValueTypeTests
{
    private static List<Vb6Value.ValueType> Every()
    {
        List<Vb6Value.ValueType> types = [];
        foreach (var primitive in Enum.GetValues<Vb6Value.ValueTypePrimitive>())
        {
            var single = new Vb6Value.ValueType(primitive, false);
            var array = new Vb6Value.ValueType(primitive, true);
            types.AddRange([single, array, new(single, true), new(single, false), new(array, true), new(array, false), new(new Vb6Value.ValueType(array, true), true)]);
        }
        return types;
    }

    // The Either they hold compares itself the slow way, which is what the comparison has to agree with.
    [Fact]
    public void They_compare_as_what_they_hold()
    {
        var types = Every();
        var wrong = from a in types from b in types
            let same = a.Type.Equals(b.Type) && a.IsArray == b.IsArray
            where (a == b) != same || a.Equals(b) != same || (a != b) == same || same && a.GetHashCode() != b.GetHashCode()
            select $"{a} and {b}";

        wrong.Should().BeEmpty();
    }

    [Fact]
    public void An_array_of_Longs_is_the_same_however_it_was_made()
    {
        var array = new Vb6Value.ValueType(Vb6Value.ValueType.Long, true);

        (array == new Vb6Value.ValueType(Vb6Value.ValueTypePrimitive.Long, true)).Should().BeTrue();
        (array == Vb6Value.ValueType.Long).Should().BeFalse();
        (array == new Vb6Value.ValueType(array, true)).Should().BeFalse();
        (array == null).Should().BeFalse();
    }
}
