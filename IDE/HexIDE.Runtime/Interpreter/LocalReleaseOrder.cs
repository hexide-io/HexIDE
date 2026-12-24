using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// The order a procedure's variables let go of their objects in as it ends (#8014). VB6 takes them from a table of names with
/// sixteen places, by the hash Windows documents as <c>LHashValOfNameSys</c>, and the last name put in a place comes first.
/// Declared or not, an array or a parameter, makes no difference. Measured, native and p-code:
/// docs/vb6-fidelity-oracle/the-order-a-procedures-locals-let-go-of-their-objects.md.
/// </summary>
internal static class LocalReleaseOrder
{
    private const int Places = 16;

    /// <summary><paramref name="slots"/>, given in the order their names were met, put in VB6's order. One with no name, as a
    /// ParamArray's copy of a value has none, comes first.</summary>
    public static List<int> Of(List<int> slots, Dictionary<string, int> names)
    {
        var places = new Dictionary<int, int>();
        foreach (var (name, slot) in names)
            places[slot] = Place(name);
        return slots.Select((slot, met) => (slot, met, place: places.GetValueOrDefault(slot, -1)))
            .OrderBy(entry => entry.place).ThenBy(entry => entry.place < 0 ? entry.met : -entry.met)
            .Select(entry => entry.slot).ToList();
    }

    // Checked against oleaut32's own answers for 300,000 names of letters, digits and underscores. An accented letter counts as
    // its base letter there. Which order VB6 gives a name with one isn't measured.
    internal static int Place(string name)
    {
        var hash = 0x0DEADBEEu;
        foreach (var letter in name)
            hash = unchecked(hash * 37 + Weight(letter));
        return (int)(hash % 65599 % Places);
    }

    private static uint Weight(char letter)
    {
        if (letter > 127)
            letter = letter.ToString().Normalize(NormalizationForm.FormD)[0];
        return char.ToUpper(letter, CultureInfo.InvariantCulture) switch { 'W' => 'V', 'Y' => 'U', var other => other };
    }
}
