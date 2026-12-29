using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Printing;

/// <summary>The PDF device is the collection's only entry. Each lookup returns a fresh Printer object (#7107, #7240).</summary>
internal sealed class VbPrinters(bool metric) : ICSharpAsyncProxy
{
    private const int Count = 1;

    internal VbPrinter NewPrinter() => new(metric);

    internal Vb6Value Item(IReadOnlyList<Vb6Value> args)
    {
        if (args.Count != 1 || args[0].Value is not (string or byte or int or long or float or double or decimal))
            throw Refused("Item arguments");
        var index = Convert.ToInt32(VB6BuiltIns.NumericArgument(args[0], Vb6Value.ValueType.Integer).Value);
        return index >= 0 && index < Count
            ? new Vb6Value(NewPrinter())
            : throw new VBRunTimeException(VBStandardError.SubscriptOutOfRange);
    }

    internal bool TryNext(ref int position, out Vb6Value value)
    {
        if (position < Count)
        {
            position++;
            value = new Vb6Value(NewPrinter());
            return true;
        }
        value = default;
        return false;
    }

    private static NotImplementedException Refused(string member) => new($"Printers.{member} is not implemented (#7107)");

    void ICSharpProxy.Call(string method, List<Vb6Value> args) =>
        throw new InvalidOperationException("Printers calls must be awaited");

    public Task<Vb6Value?> CallAsync(string method, List<Vb6Value> args) =>
        Task.FromResult<Vb6Value?>(method.ToLowerInvariant() switch
        {
            "count" when args.Count == 0 => new Vb6Value(Count),
            "item" => Item(args),
            _ => throw Refused(method),
        });
}
