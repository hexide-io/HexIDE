using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Antlr4.Runtime;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.IDE;

namespace HexIDE.Runtime.Interpreter;

public partial class VB6BuiltIns
{
    private readonly IBasicStandardLibrary stdLib;

    /// <summary>
    /// The application name <c>MsgBox</c> / <c>InputBox</c> put in the caption when the caller omits the
    /// Title argument — <c>App.Title</c>. Set by the interpreter that owns these builtins.
    /// </summary>
    /// <remarks>
    /// Returns null when there is no project behind the program (the test harness, the bare interpreter):
    /// an omitted title then stays omitted all the way to the host, which supplies its own last-resort
    /// caption. Substituting an empty string here instead would look like a deliberately blank title and
    /// lose the distinction #131 exists to keep.
    /// </remarks>
    public Func<string?>? AppTitle { get; set; }

    /// <summary>
    /// Taken when a message box opens: answers, when it closes, whether the run that opened it has ended since. End was
    /// reached, the debugger is tearing the run down, or a new run has begun. The last is why this is taken at the
    /// start rather than asked at the end: Restart ends one run and begins the next in a single turn, and the box's
    /// answer arrives after both, when nothing about the new run says the old one ended.
    /// </summary>
    public Func<Func<bool>>? WatchRunEnd { get; set; }

    internal Func<IDisposable>? HoldFormsForMessageBox { get; set; }

    /// <summary>The program's events, which a box that is up tells so. None in a run without forms.</summary>
    internal EventPump? Events { get; set; }

    private Task<T> Up<T>(Task<T> box) => Events is { } events ? events.UnderWindow(box) : box;

    /// <summary>Set by the program: an InputBox opens over its forms.</summary>
    internal Action? InputTaken { get; set; }

    // The 713-entry flat name-to-value table that used to live here is gone. It could not answer VB6
    // correctly: the qualifier SELECTS, so vbCancel is 2 through VBA and 0 through VBRUN, and a
    // library-blind map has to be wrong about one of them. It also built every value through
    // Vb6Value(int) and its magnitude rule, so small constants came back Integer where VB6 reports
    // Long - a wrong type on ~700 values.
    //
    // VB6InBoxLibraries holds the structured replacement, measured from the real type libraries:
    // 728 constants in 77 enums and 2 constant modules across four libraries. See
    // docs/vb6-inbox-constants.md.

    public VB6BuiltIns(IBasicStandardLibrary stdLib)
    {
        this.stdLib = stdLib;
    }

    /// <summary>What <c>Command</c> answers: the project's command line arguments, empty where it has none.</summary>
    internal string CommandLine { get; set; } = "";

    /// <summary>
    /// What <c>Erl</c> answers, a Long (#2528): the line number at or above where the latest trapped error was raised, in the
    /// procedure that trapped it and in source order, set as the error is trapped, and 0 again wherever VB6 clears Err itself.
    /// The program's own <c>Err.Clear</c> leaves it.
    /// </summary>
    internal long Erl { get; set; }

    /// <summary>The program's open files (#1145), which FreeFile and EOF read and the file statements use.</summary>
    internal VbFiles Files { get; } = new();

    /// <summary>The program's connections to other computers (#6394).</summary>
    internal Net.ProgramConnections Connections { get; } = new();

    /// <summary>The run is over, however it ended: its connections and files close. <c>Close</c> and <c>Reset</c> in a program close its files only.</summary>
    internal void CloseAtEnd(bool byError = false)
    {
        // What the program has printed goes to the disk first. If that fails, as on a full one, its connections still end.
        try
        {
            Files.CloseAll();
        }
        finally
        {
            Connections.End(byError);
        }
    }

    // #4302 measures these LongLong inputs only. Other intrinsic uses need #1548's oracle rows.
    private static readonly HashSet<string> LongLongInputs = new(StringComparer.OrdinalIgnoreCase)
    { "CLngLng", "CLngPtr", "CInt", "CLng", "CDbl", "CStr", "TypeName", "VarType", "Hex", "Oct", "Str", "Format", "LenB", "Abs", "Int", "Fix", "Sgn" };

    internal VbaBitness VbaBitness { get; init; }

    /// <summary>The run's <c>BasicInterpreter.RDCoreAdditions</c>: <c>LoadPicture</c> then also reads PNG (#4967).</summary>
    internal bool RDCoreAdditions { get; init; }

    internal Func<Vb6Value, string, Task<Vb6Value>>? ResolveDefaultForUse { get; set; }

    public async Task<Vb6Value?> EvaluateBuiltInFunction(string name, List<Vb6Value> args, bool compareText = false)
    {
        if (IsLongLongConversion(name) && VbaBitness != VbaBitness.Bit64
            && !(VbaBitness == VbaBitness.Bit32 && name.Equals("CLngPtr", StringComparison.OrdinalIgnoreCase)))
            return null;
        if (IsLongLongConversion(name) && args.Count != 1)
            throw new NotImplementedException("This argument count for a LongLong conversion is unmeasured (#1548)");
        CheckIntrinsicArgumentCount(name, args);

        // An unknown name is not a built-in, and its callers say so loudly ("Sub or Function not defined", or not
        // implemented). Found first, so that an object argument cannot turn that into a trappable 438.
        BuiltinFn? fn = null;
        var isAsync = string.Equals(name, "msgbox", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "inputbox", StringComparison.OrdinalIgnoreCase);
        if (!isAsync && !Builtins.TryGetValue(name, out fn))
            return null;

        for (var i = 0; i < args.Count; i++)
            if (args[i].IsLeftOut && MayBeLeftOut(name, i))
                args[i] = Vb6Value.Missing;
            else
                args[i] = HalfCharacterAsUsed(name, i, args.Count, args[i]);

        CheckOddByteArguments(name, args);
        CheckValueBeforeObject(name, args);
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (ReadsArgumentValue(name, i)
                && !(i > 0 && name.Equals("Format", StringComparison.OrdinalIgnoreCase))
                && ResolveDefaultForUse is { } resolve)
                arg = await resolve(arg, name.Equals("Format", StringComparison.OrdinalIgnoreCase) ? "Format"
                    : name.Equals("Abs", StringComparison.OrdinalIgnoreCase) ? "Abs" : name);
            arg = ArgumentAsUsed(name, i, arg);
            if (arg.IsNull && !args[i].IsNull && NullOfAnObjectRaises(name, args, i))
                throw InvalidUseOfNull();
            args[i] = HalfCharacterAsUsed(name, i, args.Count, arg);
            CheckOddByteArgument(name, i, args.Count, args[i]);
            if (args[i].Type == Vb6Value.ValueType.LongLong
                && (i != 0 || !LongLongInputs.Contains(name)
                    || name.Equals("LenB", StringComparison.OrdinalIgnoreCase)
                        && args is not IntrinsicArgumentValues { LenVariableSize: 8 }))
                throw new NotImplementedException($"Use of LongLong by {name} in this argument is unmeasured (#1548)");
        }

        // The two async builtins await the standard library; every other builtin is in the sync registry.
        if (string.Equals(name, "msgbox", StringComparison.OrdinalIgnoreCase))
            return await MsgBox(args);
        if (string.Equals(name, "inputbox", StringComparison.OrdinalIgnoreCase))
            return await InputBox(args);
        return fn!(this, args, compareText);
    }

    // With a Null these give Null, or count it as False, but an object whose default member is Null is 94 in them, a control too, as a DTPicker without a
    // date is. In every other function the two are alike (measured for 105 calls, with the object in a Variant, As Object and As its class).
    private static bool NullOfAnObjectRaises(string name, List<Vb6Value> args, int index) => name.ToUpperInvariant() switch
    {
        "YEAR" or "MONTH" or "DAY" or "WEEKDAY" or "HOUR" or "MINUTE" or "SECOND" or "STR" or "HEX" or "OCT" or "IIF" => index == 0,
        "PARTITION" => true,
        "STRING" => index == 1,
        // Nothing is read after a condition that holds.
        "SWITCH" => index % 2 == 0 && args.Count % 2 == 0
            && !Enumerable.Range(0, index / 2).Any(i => args[2 * i] is var before && !IsNothing(before) && before.Value is not Avalonia.Controls.Control && Holds(before)),
        _ => false,
    };

    /// <summary>
    /// The arguments that VB6's own functions take as Variants, so that one left out further up counts as not written here:
    /// <c>Mid("abc", 2, v)</c> is "bc". In every other argument it's an Error value, and 13 (measured for 100 of them, #7995).
    /// </summary>
    private static bool MayBeLeftOut(string name, int index) => name.ToUpperInvariant() switch
    {
        "FORMAT" or "SPLIT" or "JOIN" => index == 1,
        "DELETESETTING" => index is 1 or 2,
        "MID" or "MIDB" => index == 2,
        "RND" or "CURDIR" or "FREEFILE" or "DIR" or "ERROR" or "LOADPICTURE" => index == 0,
        "IRR" or "INPUTBOX" => index >= 1,
        "MSGBOX" => index >= 2,
        "PMT" or "FV" or "PV" or "NPER" or "RATE" or "GETSETTING" => index >= 3,
        "IPMT" or "PPMT" or "DDB" => index >= 4,
        _ => false,
    };

    // Measured (#959, p41): these typed value arguments convert before a class in the text slot is read.
    // Keep the existing order for object numeric arguments and other combinations, which were not measured.
    private static void CheckValueBeforeObject(string name, IReadOnlyList<Vb6Value> args)
    {
        var (text, number) = name.ToUpperInvariant() switch
        {
            "LEFT" or "MID" => (0, 1),
            "REPLACE" => (0, 3),
            "SPLIT" => (0, 2),
            "INSTR" => (1, 3),
            _ => (-1, -1)
        };
        if (number >= 0 && Supplied(args, number) && args[text].Value is VbObject
            && args[number].Type == Vb6Value.ValueType.String)
            _ = AsInt(args[number]);
        if (string.Equals(name, "Left", StringComparison.OrdinalIgnoreCase)
            && args[0].Value is VbObject && args[1].IsNull)
            throw InvalidUseOfNull();
    }

    /// <summary>
    /// A built-in's argument as that function uses it. An object stands for its default member wherever a value is
    /// wanted (ObjectAsValue), which is almost everywhere: measured for the conversions, the string functions, Split,
    /// a UBound dimension, a Join delimiter and a Filter switch. The exceptions, all measured:
    /// <list type="bullet">
    /// <item><c>TypeName</c>, <c>IsObject</c> and <c>IsMissing</c> ask about the argument itself, <c>Array</c>
    /// holds its arguments as elements, and <c>IIf</c>, <c>Choose</c> and <c>Switch</c> return one of theirs (#1461, #1464, #8112);</item>
    /// <item><c>VarType</c> and the Is functions read the default member when there is one, and otherwise answer about
    /// the object, with no 438;</item>
    /// <item>the array that <c>LBound</c>, <c>UBound</c>, <c>Join</c> and <c>Filter</c> take first. An object there
    /// is not read at all: each raises 13 for any object, a class whose default member returns an array included
    /// (measured, native and in the IDE), and the function's own array check raises that 13;</item>
    /// <item><c>Join</c>'s delimiter, which VB6 reads only when the array has an element (measured: <c>Join(Array(), k)</c>
    /// is "" with no 438). <c>Join</c> reads it itself, after that check.</item>
    /// <item><c>Filter</c>'s match, switch and compare, which VB6 reads one at a time, right to left, each as it is
    /// converted (measured: <c>Filter(d, k, "x")</c> is the switch's 13, not k's 438). Read here, every object would come
    /// before every value. <c>Filter</c> reads them itself.</item>
    /// </list>
    /// </summary>
    private static bool ReadsArgumentValue(string name, int index)
    {
        // Picture/resource functions and the financials accept only measured argument shapes; other conversions refuse there.
        if ((index == 0 && string.Equals(name, "Shell", StringComparison.OrdinalIgnoreCase))
            || name.StartsWith("LoadRes", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "LoadPicture", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Pmt", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "FV", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "PV", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "NPer", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "IPmt", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "PPmt", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Rate", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "NPV", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "IRR", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "MIRR", StringComparison.OrdinalIgnoreCase)) return false;
        if (TakesTheArgumentItself.Contains(name) || (index == 0 && TakesAnArrayFirst.Contains(name))
            || (index >= 1 && TakesItsChoicesThemselves.Contains(name))
            // Every second argument of Switch is one that it returns (measured, #8112).
            || (index % 2 == 1 && string.Equals(name, "Switch", StringComparison.OrdinalIgnoreCase))
            || (index == 1 && string.Equals(name, "Join", StringComparison.OrdinalIgnoreCase))
            || string.Equals(name, "Filter", StringComparison.OrdinalIgnoreCase)
            // GetSetting reads its default only when it is the answer (measured, #1562).
            || (index == 3 && string.Equals(name, "GetSetting", StringComparison.OrdinalIgnoreCase)))
            return false;
        return true;
    }

    private static void CheckOddByteArguments(string name, IReadOnlyList<Vb6Value> args)
    {
        for (var i = 0; i < args.Count; i++) CheckOddByteArgument(name, i, args.Count, args[i]);
    }

    // What takes a String of an odd number of bytes as its first argument, and the functions that hand back an argument as it is. Each was
    // measured (#4576, #8828).
    private static readonly System.Collections.Generic.HashSet<string> ReadHalfCharacters = new(StringComparer.OrdinalIgnoreCase)
    {
        "Len", "LenB", "TypeName", "VarType", "IsNull", "StrConv", "AscB", "MidB", "LeftB", "RightB", "CStr", "CVar",
        "Left", "Right", "Mid", "UCase", "LCase", "Trim", "LTrim", "RTrim", "StrReverse", "Replace", "Split", "StrComp",
    };
    private static readonly System.Collections.Generic.HashSet<string> PassHalfCharactersOn = new(StringComparer.OrdinalIgnoreCase)
        { "IIf", "Choose", "Switch", "Array" };

    // A String of an odd number of bytes as each of these reads it (measured): a number takes the half as a character, and a text to
    // look for or in goes without it.
    private static Vb6Value HalfCharacterAsUsed(string name, int index, int count, Vb6Value arg) => !arg.IsOddByteString ? arg
        : (name.ToUpperInvariant(), index) switch
        {
            ("ABS" or "SGN" or "SQR" or "INT" or "FIX" or "ROUND" or "HEX" or "OCT" or "CHR" or "SPACE" or "STRING" or "STR" or "VAL"
                or "ISNUMERIC" or "CINT" or "CLNG" or "CDBL" or "CSNG" or "CBYTE" or "CCUR" or "CDEC" or "CBOOL" or "CDATE" or "WEEKDAY", 0)
                or ("LEFT" or "MID" or "DATEADD", 1) => arg.AsNumberText(),
            ("INSTR", _) when index == (count >= 3 ? 1 : 0) || index == (count >= 3 ? 2 : 1) => arg.WholeCharacters(),
            ("INSTRREV", 0 or 1) or ("ASC" or "ASCW", 0) or ("REPLACE" or "SPLIT" or "STRING", 1) => arg.WholeCharacters(),
            _ => arg,
        };

    private static void CheckOddByteArgument(string name, int index, int count, Vb6Value arg)
    {
        if (arg.IsOddByteString
            && !(index == 0 && ReadHalfCharacters.Contains(name)) && !PassHalfCharactersOn.Contains(name)
            && !(index == 1 && name.Equals("StrComp", StringComparison.OrdinalIgnoreCase))
            && !(name.Equals("InStrB", StringComparison.OrdinalIgnoreCase)
                && (index == (count >= 3 ? 1 : 0) || index == (count >= 3 ? 2 : 1))))
            throw Vb6Value.OddBytesNotImplemented(name);
    }

    private static readonly HashSet<string> RoundsItsArgument = new(StringComparer.OrdinalIgnoreCase) { "Abs", "Int", "Fix", "Round" };

    private static Vb6Value ArgumentAsUsed(string name, int index, Vb6Value arg)
    {
        if (!ReadsArgumentValue(name, index)) return arg;
        // Switch converts its conditions itself, up to the first that holds: Switch(True, 1, o, 2) is 1 with o Nothing (measured, #8112).
        if (string.Equals(name, "Switch", StringComparison.OrdinalIgnoreCase) && (arg.Value is Avalonia.Controls.Control || IsNothing(arg)))
            return arg;
        if (ReadsADefaultMemberIfAny.Contains(name))
            return ObjectAsValue.DefaultMemberIfAny(arg);
        // In these four a Variant's object is what it is in arithmetic: Nothing is 13 and a Collection 438. In every other function they're 91
        // and 450 (measured, #8795, and for Abs of a Collection #8155).
        if (index == 0 && RoundsItsArgument.Contains(name))
            return ObjectAsValue.IsNothingInAVariant(arg) ? throw new VBRunTimeException(VBStandardError.TypeMismatch) : ObjectAsValue.Operand(arg, null);
        return ObjectAsValue.Scalar(arg, null);
    }

    // CVar among them: CVar of an object is the object, whether its default member wants an argument, as a Collection's
    // does, or not (measured, #1466: TypeName(CVar(k)) is "K1" and IsObject(CVar(k)) True for a class with a default Value).
    private static readonly HashSet<string> TakesTheArgumentItself = new(StringComparer.OrdinalIgnoreCase)
        { "TypeName", "IsObject", "IsMissing", "Array", "CVar", "ObjPtr", "StrPtr", "VarPtr" };

    internal static readonly HashSet<string> ReadsADefaultMemberIfAny = new(StringComparer.OrdinalIgnoreCase)
        { "VarType", "IsNumeric", "IsEmpty", "IsNull", "IsDate", "IsError", "IsArray" };

    private static readonly HashSet<string> TakesAnArrayFirst = new(StringComparer.OrdinalIgnoreCase)
        { "LBound", "UBound", "Join", "Filter" };

    // IIf's parts and Choose's choices, which each returns as it was given: an object comes back as the object (measured).
    private static readonly HashSet<string> TakesItsChoicesThemselves = new(StringComparer.OrdinalIgnoreCase)
        { "IIf", "Choose" };

    // ---- Built-in function registry ----
    // Per-group partial files (VB6BuiltIns.Strings.cs, .Math.cs, …) register into this table. It is consulted
    // strictly LAST in name resolution (after local vars/arrays and user procedures), so a user `Function Left()`
    // shadows the intrinsic. The delegate carries `self` (for stateful builtins like Rnd) and the calling
    // module's Option Compare; either may be unused.
    internal delegate Vb6Value BuiltinFn(VB6BuiltIns self, IReadOnlyList<Vb6Value> args, bool compareText);

    private static readonly Dictionary<string, BuiltinFn> Builtins = BuildRegistry();

    /// <summary>Whether <paramref name="name"/> is a built-in function this interpreter implements.</summary>
    public static bool IsBuiltInFunction(string name) => Builtins.ContainsKey(name);

    /// <summary>A built-in function by name, for a caller with no interpreter: an <c>#If</c>'s conversions (#1112), which
    /// take no state, so it passes no <c>self</c>.</summary>
    internal static bool TryGetBuiltIn(string name, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out BuiltinFn? function) =>
        Builtins.TryGetValue(name, out function);

    private static Dictionary<string, BuiltinFn> BuildRegistry()
    {
        var d = new Dictionary<string, BuiltinFn>(StringComparer.OrdinalIgnoreCase);
        RegisterStrings(d);
        RegisterConversion(d);
        RegisterMath(d);
        RegisterFinancial(d);
        RegisterDepreciation(d);
        RegisterArray(d);
        RegisterResources(d);
        RegisterInspection(d);
        d["LoadPicture"] = (self, args, _) => PanelPicture.Load(args, self.Files, png: self.RDCoreAdditions);
        RegisterDateTime(d);
        RegisterFormat(d);
        RegisterColor(d);
        RegisterChoice(d);
        RegisterSettings(d);
        RegisterInteraction(d);
        // The command line, a String (measured): empty in a made program run with none.
        d["Command"] = (self, a, _) => a.Count == 0
            ? new Vb6Value(self.CommandLine)
            : throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        // No IME: Long zero, measured on en-GB in #2551.
        d["IMEStatus"] = (_, a, _) => a.Count == 0
            ? new Vb6Value(0L)
            : throw new NotImplementedException("IMEStatus arguments are not implemented (#2551)");
        d["Erl"] = (self, a, _) => a.Count == 0
            ? new Vb6Value(self.Erl)
            : throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);
        // FreeFile is an Integer, 1 with nothing open, and FreeFile(1) the first from 256 (measured, #1145).
        d["FreeFile"] = (self, a, _) => new Vb6Value(self.Files.FreeFile(Supplied(a, 0) ? AsInt(a[0]) : 0));
        d["CurDir"] = (self, a, _) => new Vb6Value(self.Files.CurDir(Supplied(a, 0) ? PathArgument(a[0]) : ""));
        d["FileLen"] = (self, a, _) => new Vb6Value((long)self.Files.FileLength(AsStr(a[0])));
        // Whole seconds, as Now is (measured, #783), and as the file time showed when a fraction was still cut off.
        d["FileDateTime"] = (self, a, _) => a[0].IsNull ? throw InvalidUseOfNull()
            : new Vb6Value(VbDate.FromDateTime(WholeSeconds(self.Files.FileDateTime(AsStr(a[0])))));
        d["GetAttr"] = (self, a, _) => new Vb6Value((long)self.Files.GetAttributes(AsStr(a[0])));
        d["Dir"] = (self, a, _) => new Vb6Value(self.Files.Dir(Supplied(a, 0) ? PathArgument(a[0]) : null, Supplied(a, 1) ? AsInt(a[1]) : 0));
        d["FileAttr"] = (self, a, _) =>
        {
            var number = Convert.ToInt32(NumericArgument(a[0], Vb6Value.ValueType.Integer).Value);
            // ReturnType converts as CInt, including banker's rounding (#4145).
            return new Vb6Value(self.Files.FileAttr(number, Supplied(a, 1)
                ? Convert.ToInt64(NumericArgument(a[1], Vb6Value.ValueType.Integer).Value) : 1));
        };
        d["EOF"] = (self, a, _) => new Vb6Value(self.Files.Eof(AsInt(a[0])));
        // LOF, Loc and Seek are Longs, and Input a String (measured, #1645). Input's file number may be written #n: the
        // expression executor reads it as a file number, for InputB too (#4895).
        d["LOF"] = (self, a, _) => new Vb6Value(self.Files.Length(AsInt(a[0])) is var length and <= uint.MaxValue ? (long)unchecked((int)length)
            : throw new VBRunTimeException(VBStandardError.BadFileNameOrNumber));   // a Long's 32 bits, and 52 past them, where FileLen goes on (measured)
        d["Loc"] = (self, a, _) => new Vb6Value(self.Files.Loc(AsInt(a[0])));
        d["Seek"] = (self, a, _) => new Vb6Value(self.Files.SeekPosition(AsInt(a[0])));
        d["Input"] = (self, a, _) => a.Count == 2
            ? new Vb6Value(self.Files.Read(AsInt(a[1]), AsInt(a[0])))
            : throw new VBCompileErrorException("Syntax error");
        d["InputB"] = (self, a, _) => a.Count == 2
            ? Vb6Value.FromStringBytes(self.Files.ReadBytes(AsInt(a[1]), AsInt(a[0])))
            : throw new VBCompileErrorException("Syntax error");
        // DoEvents, for code run with no window, as a module test's is: nothing can be waiting, so it does nothing. A program
        // running in a window reaches BasicInterpreter.CallBuiltIn first, which runs what is waiting, as VB6 does (#766).
        // VB6 returns the open-form count; Integer 0 lets both `DoEvents` and `x = DoEvents` run (documented approximation).
        d["DoEvents"] = (_, _, _) => new Vb6Value(0);
        foreach (var name in new List<string>(d.Keys))
        {
            var function = d[name];
            d[name] = (self, args, text) =>
            {
                CheckOddByteArguments(name, args);
                return function(self, args, text);
            };
        }
        return d;
    }

    // ---- shared coercion helpers (the VB6Visitor.TryUnpack ones aren't reachable here) ----
    private static string AsStr(Vb6Value v) => VbDisplay.ToText(v);

    /// <summary>
    /// Was argument <paramref name="i"/> actually supplied at the call site?
    ///
    /// A SKIPPED argument (`Split(s, , 2)`) arrives as <see cref="Vb6Value.Missing"/>, not as Empty — that
    /// is what <c>ExpressionExecutor</c> puts in a blank slot. Testing for Empty instead, as this used to,
    /// meant the default was never selected and `AsInt(Missing)` then threw Err 13 on a perfectly ordinary
    /// call. (#190)
    ///
    /// An EXPLICITLY passed Empty is supplied, and the two are genuinely different in VB6 — measured:
    /// `Split("a b c", , 2)` splits on the default space and gives two elements, while `Dim e : Split("a b
    /// c", e, 2)` uses "" as the delimiter and gives the whole string back. So this tests Missing only.
    ///
    /// Only a MIDDLE argument can be skipped: VB6 rejects a trailing `f(x, )` as a syntax error (measured),
    /// so a short list really does mean "the rest were omitted".
    /// </summary>
    // The Variant CurDir and Dir take. Null and Empty are 13 (measured, #1561 and #8022).
    private static string PathArgument(Vb6Value v) =>
        v.IsNull || v.Type == Vb6Value.ValueType.EmptyVariant ? throw new VBRunTimeException(VBStandardError.TypeMismatch) : AsStr(v);

    private static bool Supplied(IReadOnlyList<Vb6Value> a, int i) =>
        a.Count > i && !a[i].IsBlank;

    // An argument VB6 declares As Long, read as CLng reads it: Empty is 0, True -1, Null 94, and past a Long 6 (measured, #8138).
    private static int AsInt(Vb6Value v)
    {
        if (v.Value is int i) return i;
        if (v.Value is byte b) return b;
        var d = Math.Round(AsDouble(v), MidpointRounding.ToEven);
        return d is >= int.MinValue and <= int.MaxValue ? (int)d : throw new VBRunTimeException(VBStandardError.Overflow);
    }

    private static double AsDouble(Vb6Value v)
    {
        if (v.Value is bool bo) return bo ? -1 : 0;
        if (v.IsNull) throw InvalidUseOfNull();
        if (v.Type == Vb6Value.ValueType.EmptyVariant) return 0;
        if (Vb6Value.TryNumericToDouble(v, out var d)) return d;
        // A NUMERIC string is a valid operand in VB6 and a non-numeric one is Err 13 — measured: `Abs("5")`
        // is 5 (as a Double), `Abs(" 5 ")` is 5, `Abs("&H10")` is 16, `Abs("5abc")` and `Abs("")` are both
        // Err 13. Rejecting every string, as this used to, was wrong in one direction only, and the defect
        // report that found it described it as the opposite. ToNum is the interpreter's already-pinned
        // string→number rule, so this shares one parser with CDbl and coercion-on-store rather than
        // growing a second one that can drift. (#190)
        if (v.Type == Vb6Value.ValueType.String) return ToNum(v);
        throw new VBRunTimeException(VBStandardError.TypeMismatch);
    }

    // A box's text, title or first answer, and null where it isn't given. Null is 94, and Empty no text (measured, #7995).
    private static string? BoxText(List<Vb6Value> args, int i) =>
        !Supplied(args, i) ? null : args[i].IsNull ? throw new VBRunTimeException(VBStandardError.InvalidUseOfNull) : VbDisplay.ToText(args[i]);

    // A box's help file and its context, which HexIDE has no use for: one without the other is 5 (measured, #7995).
    private static void CheckHelp(List<Vb6Value> args, int helpFile)
    {
        if (Supplied(args, helpFile) != Supplied(args, helpFile + 1))
            throw InvalidCall();
        if (BoxText(args, helpFile) is not null)
            _ = NumericArgument(args[helpFile + 1], Vb6Value.ValueType.Long);
    }

    private async Task<Vb6Value> InputBox(List<Vb6Value> args)
    {
        var prompt = BoxText(args, 0);
        // InputBox(Prompt, [Title], [Default], ...) — the Title was read, but an omitted one arrived as
        // "" and so could never take the application-name default. Same null-vs-empty rule as MsgBox.
        var caption = BoxText(args, 1);
        caption ??= AppTitle?.Invoke();
        var defaultText = BoxText(args, 2);
        // Its place on the screen, which HexIDE has no use for.
        for (var i = 3; i < 5; i++)
            if (Supplied(args, i))
                _ = NumericArgument(args[i], Vb6Value.ValueType.Single);
        CheckHelp(args, 5);
        var runEnded = WatchRunEnd?.Invoke();
        InputTaken?.Invoke();
        var result = await Up(stdLib.InputBox(prompt ?? "", caption, defaultText ?? ""));
        // A box closed because its run ended answers nothing, as a MsgBox does, and the statement is abandoned with the
        // run. Cancel, which a person can press, is also null, and is "" (#1010 review: after Restart, the old run's
        // InputBox in Form_Load would otherwise hand it "" and its Load carry on beside the new run).
        if (result is null && runEnded?.Invoke() == true)
            throw new OperationCanceledException("The run ended while an input box was waiting for an answer");
        return (result ?? "");
    }

    private async Task<Vb6Value> MsgBox(List<Vb6Value> args)
    {
        var text = BoxText(args, 0);
        // The style is a Long, coerced as CLng does. It was read only when it arrived as an Integer, so every Long
        // was style 0, an OK button and no icon: every in-box constant is a Long, so `vbYesNo + vbQuestion` showed
        // OK alone and its Yes branch could never run. Measured: a Long, "4" and 4.5 (banker's: 4) are all Yes/No;
        // Empty is OK; Null is 94, "abc" 13, Nothing 91 and an array 13, all before any dialog.
        // An omitted style (`MsgBox "x", , "t"`) is Missing, not supplied, and stays 0.
        var style = (VBMsgBoxStyle)(Supplied(args, 1)
            ? (int)Convert.ToInt64(NumericArgument(args[1], Vb6Value.ValueType.Long).Value)
            : 0);
        // A style with any field out of range is a plain OK box with no icon, whatever its other fields say. Measured:
        // buttons 6 to 15 (6 + vbCritical shows no icon), an icon of 80 or 112 beside vbYesNo, and a default button of
        // 1024 beside vbYesNo all give OK alone. So do 70000 and -1, whose icon field is 112 and 240. The flags above
        // the default button (4096, 65536, 524288) leave vbYesNo as it is.
        if ((int)(style & VBMsgBoxStyle.ButtonsBits) > (int)VBMsgBoxStyle.vbRetryCancel
            || (int)(style & VBMsgBoxStyle.IconBits) > (int)VBMsgBoxStyle.vbInformation
            || (int)(style & VBMsgBoxStyle.DefaultButtonBits) > (int)VBMsgBoxStyle.vbDefaultButton4)
            style = VBMsgBoxStyle.vbOKOnly;
        var styleIcon = style & VBMsgBoxStyle.IconBits;
        var styleButtons = style & VBMsgBoxStyle.ButtonsBits;
        var icon = default(MessageBoxIcon);
        var buttons = MessageBoxButtons.Ok;
        if (styleIcon == VBMsgBoxStyle.vbCritical)
            icon = MessageBoxIcon.Error;
        else if (styleIcon == VBMsgBoxStyle.vbExclamation)
            icon = MessageBoxIcon.Warning;
        else if (styleIcon == VBMsgBoxStyle.vbQuestion)
            icon = MessageBoxIcon.Question;
        else if (styleIcon == VBMsgBoxStyle.vbInformation)
            icon = MessageBoxIcon.Information;

        if (styleButtons == VBMsgBoxStyle.vbOKOnly)
            buttons = MessageBoxButtons.Ok;
        else if (styleButtons == VBMsgBoxStyle.vbOKCancel)
            buttons = MessageBoxButtons.OkCancel;
        else if (styleButtons == VBMsgBoxStyle.vbAbortRetryIgnore)
            buttons = MessageBoxButtons.AbortRetryIgnore;
        else if (styleButtons == VBMsgBoxStyle.vbYesNoCancel)
            buttons = MessageBoxButtons.YesNoCancel;
        else if (styleButtons == VBMsgBoxStyle.vbYesNo)
            buttons = MessageBoxButtons.YesNo;
        else if (styleButtons == VBMsgBoxStyle.vbRetryCancel)
            buttons = MessageBoxButtons.RetryCancel;

        // MsgBox(Prompt, [Buttons], [Title], ...). The Title argument used to be dropped on the floor,
        // so every message box came out captionless however it was called.
        //
        // null and "" are NOT the same thing here, which is why this is not `?? ""`: VB6 shows an
        // explicitly empty title as empty, and substitutes the application name only when the argument
        // was OMITTED. Collapsing the two would make `MsgBox "x", 0, ""` sprout a caption the author
        // deliberately suppressed. Supplying the omitted-case default is the caller's job — and properly
        // it is App.Title, which does not exist yet (#136).
        var title = BoxText(args, 2);
        CheckHelp(args, 3);
        // Omitted (null) takes App.Title, as in VB6. An explicitly empty title is NOT omitted and stays
        // empty — see #131 — so this substitutes only for null.
        title ??= AppTitle?.Invoke();

        var runEnded = WatchRunEnd?.Invoke();
        var layout = MessageBoxLayout.None;
        if ((style & VBMsgBoxStyle.vbMsgBoxRight) != 0)
            layout |= MessageBoxLayout.Right;
        if ((style & VBMsgBoxStyle.vbMsgBoxRtlReading) != 0)
            layout |= MessageBoxLayout.RtlReading;
        // #827: measured in rgb-qbcolor-and-msgboxs-style.md. A missing default falls back to the first.
        var defaultButton = style & VBMsgBoxStyle.DefaultButtonBits;
        if (defaultButton == VBMsgBoxStyle.vbDefaultButton2)
            layout |= MessageBoxLayout.SecondButtonDefault;
        else if (defaultButton == VBMsgBoxStyle.vbDefaultButton3
            && buttons is MessageBoxButtons.AbortRetryIgnore or MessageBoxButtons.YesNoCancel)
            layout |= MessageBoxLayout.ThirdButtonDefault;
        MessageBoxResult result;
        // Every loaded form refuses input while the box waits (SP6 native and p-code, oracle #834). The hold is
        // counted across overlapping boxes and survives a form hiding and showing; the event pump is unchanged.
        using (HoldFormsForMessageBox?.Invoke())
            result = await Up(stdLib.MsgBox(text ?? "", title, buttons, icon, layout));
        // None is a box that went away without an answer. The hosts answer a person's close themselves, as Windows does
        // (measured: OK alone answers vbOK, a box with Cancel answers vbCancel, and Yes/No and Abort/Retry/Ignore
        // have no close), and keep a box waiting when its owner hides. So None means HexIDE closed the box:
        //  - The run that opened it has ended, or is ending. No answer is right, and the statement is abandoned, as the
        //    run is. Asked of the run that opened the box, not the one going now: after Restart, the old run's
        //    statement carried on beside the new run with a Cancel nobody pressed.
        //  - Otherwise, a host or a test that reports a close as None, and the close's own answer stands. It used to be
        //    vbOK for every kind, so closing `If MsgBox("Delete all?", vbOKCancel) = vbOK` deleted all.
        //  - A box with no close has no such answer, and a statement that carried on, or stopped in silence, would be
        //    a wrong result. That is raised as a fault, so the run ends and says why.
        if (result == MessageBoxResult.None)
        {
            if (runEnded?.Invoke() == true)
                throw new OperationCanceledException("The run ended while a message box was waiting for an answer");
            result = Dialogs.MessageBox.AnswerOnClose(buttons) ?? throw new InvalidOperationException(
                "A message box with no close went away without an answer, while the run went on");
        }
        var vbResult = result switch
        {
            MessageBoxResult.Ok => VBMsgBoxResult.vbOK,
            MessageBoxResult.Cancel => VBMsgBoxResult.vbCancel,
            MessageBoxResult.Abort => VBMsgBoxResult.vbAbort,
            MessageBoxResult.Retry => VBMsgBoxResult.vbRetry,
            MessageBoxResult.Ignore => VBMsgBoxResult.vbIgnore,
            MessageBoxResult.Yes => VBMsgBoxResult.vbYes,
            MessageBoxResult.No => VBMsgBoxResult.vbNo,
            MessageBoxResult.TryAgain => VBMsgBoxResult.vbOK,
            MessageBoxResult.Continue => VBMsgBoxResult.vbOK,
            _ => throw new ArgumentOutOfRangeException()
        };
        // A Long: TypeName(MsgBox(...)) is "Long", measured.
        return new Vb6Value((long)vbResult);
    }

    // Mid / UCase / LCase moved to VB6BuiltIns.Strings.cs; LBound / UBound to VB6BuiltIns.Array.cs.

    /// <summary>An unqualified in-box constant. Resolved in VB6's reference order — VBA, VBRUN, VB,
    /// stdole — first match wins, which is what makes a bare <c>vbCancel</c> answer VBA's 2 rather than
    /// VBRUN's 0 (measured). The caller must check the project's own declarations first: a user
    /// <c>Enum</c> or <c>Const</c> of the same name wins over any library.</summary>
    public bool TryGetBuiltInConstant(string name, out Vb6Value constant)
        => VB6InBoxLibraries.TryBare(name, out constant)
           || TryControlLibraryConstant(name, out constant);

    /// <summary>
    /// The in-box control libraries the project references, in its order (#1082). Their constants resolve after the four
    /// in-box libraries, and only while the project references the library: a bare
    /// <c>ccScrollingSmooth</c> without MSCOMCTL.OCX is an undeclared variable, as in VB6. The 5.0 and 6.0 libraries
    /// declare their 152 shared names with the same values in the same enums (measured), so their order never changes a value.
    /// </summary>
    internal IReadOnlyList<Components.InBox.RuntimeLibrary> ControlLibraries { get; set; } = [];

    private bool TryControlLibraryConstant(string name, out Vb6Value constant)
    {
        foreach (var library in ControlLibraries)
            if (library.TryBare(name, out constant))
                return true;
        constant = default;
        return false;
    }
}
