namespace HexIDE.Runtime.Interpreter;

internal interface IIndexedControlCollection
{
    IEnumerable<Vb6Value> EnumerateByIndex();
}

internal sealed class ControlCollectionModifiedException()
    : VBRunTimeException(new VBStandardError(35606, "Control's collection has been modified"));

internal static class ControlCollectionEnumeration
{
    // Measured on VB6 SP6, native and p-code (#8071). Each Next goes to whatever follows the current item at that moment,
    // so a sort inside the loop is no error and moves the rest of the walk with it. Any Add or Remove since the loop began
    // is 35606, even where the count is back to what it was or the list is empty. Clear isn't counted: alone, it ends the loop.
    internal static IEnumerable<Vb6Value> ByIndex<T>(IReadOnlyList<T> items, Func<int> changes) where T : class, ICSharpProxy
    {
        var before = changes();
        T? current = null;
        for (var at = 0; ; at++)
        {
            if (changes() != before)
                throw new ControlCollectionModifiedException();
            if (items.Count == 0)
                yield break;
            // Look for the current item only when a sort has moved it.
            if (current is not null && !ReferenceEquals(items[at - 1], current))
                for (at = 1; !ReferenceEquals(items[at - 1], current); at++) { }
            if (at >= items.Count)
                yield break;
            current = items[at];
            yield return new Vb6Value(current);
        }
    }
}
