namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// Named arguments, `Foo c:=5, a:=1` (#1465). Measured with vb6.exe, native and p-code identical (the oracle's "Named
/// arguments"): a named argument goes to the parameter of its name, in any case, after the positional ones; and the
/// arguments are evaluated in <b>parameter</b> order, not the order written: `Foo c:=F("c"), a:=F("a")` evaluates a first,
/// as `Mid(Start:=F(…), String:=F(…))` evaluates String first. So a named argument reaches here unevaluated
/// (<see cref="CallArg.Deferred"/>), and is evaluated once it has been placed.
/// </summary>
/// <summary>
/// An in-box object whose members take named arguments, as a Collection's do (`c.Add x, Key:="k"`, #1471): each member's
/// parameter names in order, and how many of them are required. A member it doesn't name takes none.
/// </summary>
internal interface INamedParameterSource
{
    bool TryGetParameters(string member, out IReadOnlyList<string> names, out int required);
}

internal static class NamedArguments
{
    public static bool Any(IReadOnlyList<CallArg> args)
    {
        foreach (var arg in args)
            if (arg.Name is not null)
                return true;
        return false;
    }

    /// <summary>
    /// The arguments in parameter order, a blank or omitted one Missing, each named one evaluated in that order. VB6's
    /// compile errors are raised before any named one is evaluated, as the statement runs (measured): a name no parameter has
    /// is "Named argument not found", one given twice or naming a parameter a positional argument already filled "Named
    /// argument already specified", any name where there's a ParamArray "Argument in ParamArray may not be named", a required parameter left out
    /// <paramref name="notOptional"/>, and more positional arguments than parameters "Wrong number of arguments or invalid
    /// property assignment", as it is with none named. An unnamed argument after a named one is the value a Property Let or Set is
    /// given, which is the last parameter's.
    /// </summary>
    /// <remarks>
    /// A call through an object variable is <paramref name="lateBound"/>. VB6 evaluates every argument first, in the order written, and
    /// then raises 448 for the unknown name, 446 for any other where there's a ParamArray, 450 for too many, 449 for fewer than the required parameters, and
    /// 450 for the rest (measured, #8230).
    /// </remarks>
    public static async Task<IReadOnlyList<CallArg>> Arrange(IReadOnlyList<CallArg> args, IReadOnlyList<string> parameters,
        Func<int, bool> isRequired, Func<int, bool>? isParamArray = null, string notOptional = "Argument not optional", bool lateBound = false)
    {
        if (!Any(args))
            return args;
        if (lateBound)
            args = await EvaluatedAsWritten(args, parameters, isRequired, isParamArray);
        var placed = new CallArg?[parameters.Count];
        var named = 0;
        while (named < args.Count && args[named].Name is null)
            named++;
        // A ParamArray takes the rest. Positional arguments that reach it leave no parameter a name could fill, so the loop below
        // refuses every named one, and those it took need not be kept.
        if (named > placed.Length && !(placed.Length > 0 && isParamArray?.Invoke(placed.Length - 1) == true))
            throw Refused("Wrong number of arguments or invalid property assignment");
        for (var i = 0; i < named && i < placed.Length; i++)
            placed[i] = args[i];
        for (var i = named; i < args.Count; i++)
        {
            var index = args[i].Name is { } name ? IndexOf(parameters, name) : placed.Length - 1;
            // No argument may be named where there's a ParamArray, whatever the name (measured, #7580).
            if (HasParamArray(parameters, isParamArray))
                throw Refused("Argument in ParamArray may not be named");
            if (index < 0)
                throw Refused("Named argument not found");
            if (placed[index] is not null)
                throw Refused("Named argument already specified");
            placed[index] = args[i];
        }
        for (var p = 0; p < placed.Length; p++)
            if (placed[p] is null && isRequired(p))
                throw Refused(notOptional);
        var last = placed.Length - 1;
        while (last >= 0 && placed[last] is null)
            last--;
        var arranged = new List<CallArg>(last + 1);
        for (var p = 0; p <= last; p++)
            arranged.Add(placed[p] is { Deferred: { } evaluate } ? await evaluate() : placed[p] ?? new CallArg(Vb6Value.Missing, null, Omitted: true));
        return arranged;

        Exception Refused(string compileError) => lateBound
            ? new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment)
            : new VBCompileErrorException(compileError);
    }

    private static async Task<IReadOnlyList<CallArg>> EvaluatedAsWritten(IReadOnlyList<CallArg> args, IReadOnlyList<string> parameters,
        Func<int, bool> isRequired, Func<int, bool>? isParamArray)
    {
        var evaluated = new List<CallArg>(args.Count);
        foreach (var arg in args)
            evaluated.Add(arg.Deferred is { } evaluate ? await evaluate() with { Name = arg.Name } : arg);
        foreach (var arg in args)
            if (arg.Name is { } name && IndexOf(parameters, name) is var index && (index < 0 || HasParamArray(parameters, isParamArray)))
                throw new VBRunTimeException(index < 0 ? VBStandardError.NamedArgumentNotFound : VBStandardError.ObjectDoesntSupportNamedArguments);
        var required = 0;
        for (var p = 0; p < parameters.Count; p++)
            if (isRequired(p)) required++;
        if (args.Count < required)
            throw new VBRunTimeException(VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
        return evaluated;
    }

    private static bool HasParamArray(IReadOnlyList<string> parameters, Func<int, bool>? isParamArray)
    {
        for (var p = 0; isParamArray is not null && p < parameters.Count; p++)
            if (isParamArray(p))
                return true;
        return false;
    }

    private static int IndexOf(IReadOnlyList<string> parameters, string name)
    {
        for (var p = 0; p < parameters.Count; p++)
            if (string.Equals(parameters[p], name, StringComparison.OrdinalIgnoreCase))
                return p;
        return -1;
    }
}
