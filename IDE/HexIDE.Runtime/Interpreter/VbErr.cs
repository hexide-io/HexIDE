using System.Collections.Generic;
using System.Globalization;

namespace HexIDE.Runtime.Interpreter;

/// <summary>A CSharp object that exposes VB6-style get/set properties by name (e.g. <c>Err.Number</c>). The
/// member read/write sites consult this after the <see cref="ICSharpProxy"/> method path.</summary>
public interface ICSharpPropertyBag
{
    bool TryGetProperty(string name, out Vb6Value value);
    bool TrySetProperty(string name, Vb6Value value);
}

/// <summary>A property write that can wait for a host dialog before the next VB statement runs.</summary>
public interface ICSharpAsyncPropertyBag
{
    ValueTask<bool> TrySetPropertyAsync(string name, Vb6Value value);
}

/// <summary>The global <c>Err</c> object (one per program, VB6-correct). Methods (<c>Raise</c>/<c>Clear</c>)
/// arrive through <see cref="ICSharpProxy.Call"/>; the error properties
/// through <see cref="ICSharpPropertyBag"/>. The block-level error trap re-populates it via <see cref="Capture"/>.
/// </summary>
public class VbErr(Func<string>? projectName = null) : ICSharpProxy, ICSharpPropertyBag
{
    public long Number { get; set; }

    /// <summary>
    /// The error's text. Once anything has set it, a Raise that gives none keeps it, whatever it is, the empty string
    /// included; only <see cref="Clear"/> makes a Raise take the number's standard text again (measured, #877).
    /// </summary>
    public string Description
    {
        get => unmeasuredDescription
            ? throw new NotImplementedException("This ListView error description is unmeasured (#1085)") : description;
        set
        {
            unmeasuredDescription = false;
            description = value;
            descriptionSet = true;
        }
    }

    /// <summary>What <c>Error$</c> gives for this error (measured, #8836): its description once anything has set it, the empty string
    /// included, and otherwise its number's text. With number 0 it's empty, whatever the description. A ListView error whose description
    /// isn't measured (#1085) gives its number's text.</summary>
    internal string Text => Number == 0 ? "" : descriptionSet && !unmeasuredDescription ? description : VbErrorMessages.For(Number);

    public string Source { get; set; } = "";
    public string HelpFile { get; set; } = "";
    public long HelpContext { get; set; }

    private string description = "";
    private bool descriptionSet;
    private bool unmeasuredDescription;

    public void Clear()
    {
        Number = 0;
        unmeasuredDescription = false;
        description = "";
        descriptionSet = false;
        Source = "";
        HelpFile = "";
        HelpContext = 0;
    }

    /// <summary>Populate from a trapped error, keeping its raising project or explicit Raise source (#1483).</summary>
    public void Capture(VBRunTimeException ex)
    {
        Source = ex.VbSource ?? projectName?.Invoke() ?? "";
        Number = ex.Error.ErrNo;
        HelpFile = ex.VbHelpFile ?? "";
        HelpContext = ex.VbHelpContext ?? DefaultHelpContext(Number);
        Description = ex.Error.Description ?? "";
        unmeasuredDescription = ex is ListViewItems.ListViewError { HasDescription: false };
    }

    // Err.Raise Number, [Source], [Description], [HelpFile], [HelpContext] — sets the fields then throws. With no
    // Description it keeps the one already set: Raise 11 then Raise 13 is 13 with "Division by zero" (measured, #877).
    public void Raise(long number, string? source = null, string? description = null,
        string? helpFile = null, long? helpContext = null)
    {
        // No number to raise: 5 as VB6 raises it itself, and nothing that was given with it counts (measured on both sides of 65535, #8116 and #8869).
        if (number is 0 or > ushort.MaxValue)
            (number, source, description, helpFile, helpContext) = (5, null, null, null, null);
        number = MapNumber(number);
        if (number == 0)
        {
            // &H800A0000 retains Description and Source (#5977). A prior nonzero Number is unmeasured.
            // Keep clearing Number, HelpFile and HelpContext as before.
            Number = 0;
            HelpFile = "";
            HelpContext = 0;
            return;
        }
        Number = number;
        if (source != null)
            Source = source;
        else if (Source.Length == 0)
            Source = projectName?.Invoke() ?? "";
        // What the program set before stays, and so does the last error's, until Err.Clear or an error of VB6's own. With a text of its own, or one that was set
        // before, every error has a topic of its own (measured, #8869).
        HelpContext = helpContext ?? (HelpContext != 0 ? HelpContext
            : number < 0 ? 1000440 : description is not null || descriptionSet ? OwnHelpTopic + number : DefaultHelpContext(number));
        Description = description ?? (descriptionSet ? Description : StandardDescription(number));
        HelpFile = helpFile ?? HelpFile;
        throw new VBRunTimeException(new VBStandardError((int)number, Description))
            { VbSource = Source, VbHelpFile = HelpFile, VbHelpContext = HelpContext };
    }

    public void Call(string method, List<Vb6Value> args)
    {
        // Raise's number, source and description are values: an object stands for its default member (measured:
        // `Err.Raise w` raises 42, and a class with none raises 438). Without this an object raised number 0.
        for (var i = 0; i < Math.Min(3, args.Count); i++)
            args[i] = ObjectAsValue.Scalar(args[i], null);
        // Its source and description may be left out further up (measured, #7995).
        for (var i = 1; i < args.Count; i++)
            if (args[i].IsLeftOut)
                args[i] = Vb6Value.Missing;
        switch (method.ToLowerInvariant())
        {
            case "clear":
                Clear();
                break;
            case "raise":
                if (args.Count < 1)
                    throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
                Raise(ToLong(args[0]),
                    args.Count >= 2 ? VbDisplay.ToTextOrNull(args[1]) : null,
                    args.Count >= 3 ? VbDisplay.ToTextOrNull(args[2]) : null,
                    args.Count >= 4 && !args[3].IsMissing ? HelpFileValue(args[3]) : null,
                    args.Count >= 5 && !args[4].IsMissing ? HelpContextValue(args[4]) : null);
                break;
            default:
                throw new VBRunTimeException(VBStandardError.MethodOrDataMemberNotFound, "Err." + method);
        }
    }

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        switch (name.ToLowerInvariant())
        {
            case "number":      value = new Vb6Value(Number); return true;     // VB6 Err.Number is a Long
            case "description": value = new Vb6Value(Description); return true;
            case "helpfile":    value = new Vb6Value(HelpFile); return true;
            case "helpcontext": value = new Vb6Value(HelpContext); return true;
            case "lastdllerror": value = new Vb6Value(0L); return true;
            case "source":      value = new Vb6Value(Source); return true;
        }
        value = default;
        return false;
    }

    public bool TrySetProperty(string name, Vb6Value value)
    {
        switch (name.ToLowerInvariant())
        {
            case "number":      Number = MapNumber(ToLong(value)); return true;
            case "description": Description = VbDisplay.ToText(value.AsNumberText()); return true;
            case "helpfile":    HelpFile = HelpFileValue(value); return true;
            case "helpcontext": HelpContext = HelpContextValue(value); return true;
            case "lastdllerror": throw new VBCompileErrorException("Can't assign to read-only property");
            case "source":      Source = VbDisplay.ToText(value); return true;
        }
        return false;
    }

    private static string HelpFileValue(Vb6Value value) => value.Type == Vb6Value.ValueType.String
        ? (string)value.WithoutOddBytes("VbErr text use").Value!
        : throw new NotImplementedException("Err.HelpFile assignment conversion is not measured (#2527)");

    private static long HelpContextValue(Vb6Value value)
    {
        if (value.Type == Vb6Value.ValueType.String
            && int.TryParse((string)value.WithoutOddBytes("VbErr text use").Value!, NumberStyles.Integer, VbLocale.Current, out var parsed))
            return parsed;
        if ((value.Type == Vb6Value.ValueType.Integer || value.Type == Vb6Value.ValueType.Long
             || value.Type == Vb6Value.ValueType.Byte || value.Type == Vb6Value.ValueType.Single
             || value.Type == Vb6Value.ValueType.Double || value.Type == Vb6Value.ValueType.Currency)
            && Vb6Value.TryNumericToDouble(value, out var number)
            && number >= int.MinValue && number <= int.MaxValue && number == Math.Truncate(number))
            return (long)number;
        throw new NotImplementedException("Err.HelpContext assignment conversion is not measured (#2527)");
    }

    private const long OwnHelpTopic = 1000000;

    // Without a text, a number that VB6 has one for has its topic, and any other topic 95 (measured for every number from 1 to 65535 in VB6's IDE, #2527 and
    // #8869). In a made EXE every number up to 746 has its own.
    private static long DefaultHelpContext(long number) =>
        OwnHelpTopic + (VbErrorMessages.For(number) == VbErrorMessages.ApplicationDefined ? 95 : number);

    // As an assignment to a Long: "3.7" is 4, "abc" is 13 and Null is 94 (measured, #8116).
    private static long ToLong(Vb6Value v) =>
        Convert.ToInt64(VbNumeric.CoerceOnStore(v, Vb6Value.ValueType.Long, null).Value, CultureInfo.InvariantCulture);

    // The text Err.Raise takes when given no Description: the same table Error(n) answers from, measured (#1560). A
    // number HexIDE raises with words of its own, such as 340, is application-defined here, as it is in vb6.exe.
    private static string StandardDescription(long number) => number < 0
        ? HresultDescription.For((int)number) : VbErrorMessages.For(number);

    // Measured in vb6.exe SP6 IDE, native and p-code: #4730 / oracle PR #4731.
    private static long MapNumber(long number)
    {
        if (number is >= unchecked((int)0x800a0000) and <= unchecked((int)0x800affff))
            return number & 0xffff;
        return number switch
        {
            unchecked((int)0x80040154) or unchecked((int)0x800401e3) or unchecked((int)0x800401f3) => 429,
            unchecked((int)0x80004001) => 445,
            unchecked((int)0x80004002) => 430,
            unchecked((int)0x80004004) => 287,
            unchecked((int)0x8007000e) => 7,
            unchecked((int)0x80070005) => 70,
            unchecked((int)0x80070057) => 5,
            unchecked((int)0x80020003) or unchecked((int)0x80020006) => 438,
            unchecked((int)0x80020004) => 448,
            unchecked((int)0x80020005) => 13,
            unchecked((int)0x80020008) => 458,
            unchecked((int)0x8002000a) => 6,
            unchecked((int)0x8002000e) => 450,
            unchecked((int)0x80030002) => 432,
            _ => number
        };
    }
}
