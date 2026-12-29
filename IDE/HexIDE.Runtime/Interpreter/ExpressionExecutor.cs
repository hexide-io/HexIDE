using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Antlr4.Runtime.Tree;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Printing;

namespace HexIDE.Runtime.Interpreter;

public partial class ExpressionExecutor : VB6Visitor<Task<object?>>
{
    private readonly BasicInterpreter interpreter;
    private readonly ExecutionEnvironment env;

    // Threaded per-activation alongside env (see StatementExecutor for why these are not ambient interpreter
    // fields): the module this expression is being evaluated in, and the enclosing activation's `With` targets.
    private readonly ModuleInfo currentModule;

    // The bare name a read last found unclaimed, which VB6 would declare there. A read does not declare it (see the read), but
    // ResolveArg does, when that name is the argument it is resolving (#1505).
    private VB6Parser.ICS_S_VariableOrProcedureCallContext? unclaimedRead;
    private readonly WithTargets withTargets;

    // The enclosing activation's per-statement temporary-frame stack (Phase 4.2b) — shared by reference with the
    // owning StatementExecutor, so a `New` object or a call result created while evaluating this expression is
    // adopted into (and terminated by) the current statement's frame.
    private readonly Stack<List<Vb6Value>> stmtFrames;

    protected override Task<object?> DefaultResult { get; } = Task.FromResult<object?>(null);

    internal ExpressionExecutor(BasicInterpreter interpreter,
        ExecutionEnvironment env,
        ModuleInfo currentModule,
        WithTargets withTargets,
        Stack<List<Vb6Value>>? stmtFrames = null)
    {
        this.interpreter = interpreter;
        this.env = env;
        this.currentModule = currentModule;
        this.withTargets = withTargets;
        this.stmtFrames = stmtFrames ?? new Stack<List<Vb6Value>>();
    }

    /// <param name="libraryQualified">Written with its library, as <c>VBA.Array(1, 2)</c> is.</param>
    public async Task<Vb6Value?> EvaluateFunction(string name, List<Vb6Value> args, bool libraryQualified = false)
    {
        if (await interpreter.CallBuiltIn(name, args, currentModule.PrePass.OptionCompareText) is not { } result)
            return null;
        // Array starts at the Option Base of the module the call is written in, and keeps those bounds wherever it goes.
        // VBA.Array starts at 0 whatever the module says, and so do Split and Filter (measured, #7999).
        if (!libraryQualified && name.Equals("Array", StringComparison.OrdinalIgnoreCase))
            ((VBArray)result.Value!).StartAt(currentModule.PrePass.ArrayBase);
        if (result.Value is BasicInterpreter.LibraryObject)
            return interpreter.AdoptNewTemp(result, stmtFrames);
        // VBA.Len is a Variant whatever it's given, where Len follows its argument (measured, #8838).
        return libraryQualified && name.Equals("Len", StringComparison.OrdinalIgnoreCase) ? result.AsVariant() : IntrinsicAsRead(name, args, result);
    }

    // Which intrinsics VB6 types and which return a Variant, measured one by one (#987, native and p-code: a Select Case
    // on each result against `Case Is < N.4`, or `Case Is > 9` for text, and its product past an Integer's or a Long's
    // ceiling). A name not listed was not run and reads as it always has. CSng was measured with #234: two CSng results
    // whose sum is past a Single's ceiling raise Err 6, where two Variant Singles widen to Double.
    // AscW and ChrW, and Str (" 19" is read as 19 against `Case Is > 10`), were measured with #1134, and CVar with #1466.
    // Val, CDate and Timer, and Space, DateSerial, Now, Date and Time, were measured with #1646 by what Put writes, which is
    // the static type itself: a Variant's goes with its type first, a typed value bare (Val("2") is 8 bytes of Double, and
    // Space(1) is 08 00 01 00 20).
    // #985 (oracle PR #5186), a-typed-selector-and-a-variant-one.md, "The rest of the intrinsics, and a test for
    // Doubles": always-typed results go here; results measured only with literals go in TypedArgumentIntrinsics.
    // Variant arguments to the latter remain unmeasured and keep today's behaviour.
    private static readonly HashSet<string> TypedIntrinsics = new(StringComparer.OrdinalIgnoreCase)
    {
        "Sgn", "Asc", "AscW", "CInt", "CLng", "CLngLng", "CLngPtr", "CByte", "CSng", "CStr", "UBound", "LBound", "Replace", "StrReverse", "Val", "CDate", "Timer", "CDbl", "CCur", "CBool", "Sqr", "FreeFile", "Join",
        // Given a Variant too (measured, #8838).
        "IsNumeric", "IsDate", "IsEmpty", "IsNull", "IsArray", "IsObject", "IsError", "VarType", "TypeName",
        "FormatNumber", "FormatPercent", "FormatCurrency", "MonthName", "WeekdayName", "RGB", "Log", "Sin", "Cos", "Atn", "Dir", "ObjPtr",
    };

    private static readonly HashSet<string> VariantIntrinsics = new(StringComparer.OrdinalIgnoreCase)
    {
        "Hour", "Minute", "Second", "Day", "Month", "Year", "Weekday", "IIf", "Choose", "Switch",
        "Mid", "Left", "Right", "Trim", "LTrim", "LCase", "UCase", "Hex", "Oct", "String", "Format", "Chr", "ChrW",
        "Str", "CVar", "CVDate", "Space", "DateSerial", "Now", "Date", "Time",
        // The same page's "A Variant, by the same tests" (#985). Round is one whatever its argument's type.
        "Round", "CDec", "DateDiff", "DatePart", "DateAdd", "TimeSerial", "RTrim", "StrConv", "MidB", "Command",
        "DateValue", "TimeValue",   // #8838
        // Measured with #8987: beside a number, a text that isn't one raises nothing. Split and Filter give their array in a Variant, so an
        // element read from the call itself is one too.
        "Environ", "CurDir", "Error", "Partition", "LeftB", "RightB", "Input", "InputB", "Split", "Filter",
    };

    // Typed when given typed arguments, and a Variant's when given a Variant (measured: `Len(v)`, `InStr(v, "5")` and
    // `Abs(v)` widen, `Len("abcde")`, `Abs(n)` and `InStr("abcd5", "5")` overflow). `Int` and `Fix` do the same (#985).
    private static readonly HashSet<string> ArgumentTypedIntrinsics = new(StringComparer.OrdinalIgnoreCase) { "Len", "InStr", "Abs", "Int", "Fix" };
    private static readonly HashSet<string> TypedArgumentIntrinsics = new(StringComparer.OrdinalIgnoreCase)
    {
        "Rnd", "Tan", "Exp", "Pmt", "FV", "NPer", "AscB", "LenB", "InStrB", "InStrRev", "QBColor", "StrComp", "FormatDateTime",
    };

    private static Vb6Value IntrinsicAsRead(string name, List<Vb6Value> args, Vb6Value result)
    {
        if (TypedIntrinsics.Contains(name))
            return result.AsFixedType();
        if (VariantIntrinsics.Contains(name))
            return result.AsVariant();
        var argumentTyped = ArgumentTypedIntrinsics.Contains(name);
        if (!argumentTyped && !TypedArgumentIntrinsics.Contains(name) || args.Count == 0)
            return result;
        if (args.Exists(a => a.HeldAsVariant))
            return argumentTyped ? result.AsVariant() : result;
        return args.TrueForAll(a => a.HasFixedType) ? result.AsFixedType() : result;
    }

    public async Task<(Vb6Value, Vb6Value)> GetTwoValues(VB6Parser.ValueStmtContext[] context) => await GetTwoValuesFast(context);

    private async ValueTask<(Vb6Value, Vb6Value)> GetTwoValuesFast(VB6Parser.ValueStmtContext[] context)
    {
        if (context.Length != 2)
            throw new Exception("This should only be called for two operands instructions");
        // Every binary operator's operands come through here: an object stands for its default member (#174).
        // A control stands for its default member too (#5504).
        // Only Like still does; arithmetic, the logical operators and comparisons have their own below.
        var leftRaw = await EvaluateValueFast(context[0]);
        var left = await OperandDefault(leftRaw, OperandOf.Like);
        // An object in a Variant whose default is Nothing is 13 here, but an object variable that is Nothing on the right is 91 before that (measured).
        if (leftRaw.Value is VbObject && ObjectAsValue.IsInAVariant(leftRaw) && ObjectAsValue.IsNothingInAVariant(left))
        {
            var beside = await EvaluateValueFast(context[1]);
            throw new VBRunTimeException(context[0], beside.Value is null && beside.Type == Vb6Value.ValueType.Object && !ObjectAsValue.IsInAVariant(beside)
                ? VBStandardError.ObjectVariableOrWithBlockVariableNotSet : VBStandardError.TypeMismatch);
        }
        left = ObjectAsValue.Scalar(left, context[0]);
        var rightRaw = await EvaluateValueFast(context[1]);
        var right = await OperandDefault(rightRaw, OperandOf.Like);
        return rightRaw.Value is VbObject && ObjectAsValue.IsInAVariant(rightRaw) && ObjectAsValue.IsNothingInAVariant(right)
            ? throw new VBRunTimeException(context[1], VBStandardError.TypeMismatch) : (left, ObjectAsValue.Scalar(right, context[1]));
    }

    private enum OperandOf { Arithmetic, BesideNothing, Comparison, Like }

    private ValueTask<Vb6Value> OperandDefault(Vb6Value value, OperandOf use, string? function = null) =>
        HasDefault(value) ? ReadOperandDefault(value, use, function) : interpreter.ResolveDefaultMember(value, callerFrames: stmtFrames);

    private bool HasDefault(Vb6Value value) => value.Value is VbObject obj && interpreter.DefaultMemberOf(value, obj) is not null;

    // An operand whose default member gives an object in its turn, or Nothing (measured, 154 rows of up to 18 operators, native and p-code:
    // docs/vb6-fidelity-oracle/an-object-used-as-a-value.md). Nothing is a Variant's Nothing: 13 in arithmetic and logic, or Null beside a Null for
    // `+ - * /`, and 91 in a comparison. An object is read for its own default, but not in arithmetic with the first one in a Variant: 13 too.
    private async ValueTask<Vb6Value> ReadOperandDefault(Vb6Value value, OperandOf use, string? function)
    {
        // One that needs an index is 450 in arithmetic and logic, and 449 in a comparison and Like (measured, #174).
        var given = await interpreter.ReadDefaultMemberOfOperand(value,
            function ?? (use is OperandOf.Arithmetic or OperandOf.BesideNothing ? BasicInterpreter.Operand : null), stmtFrames);
        if (!BasicInterpreter.IsObjectResult(given))
            return given;
        if (use == OperandOf.BesideNothing)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (use == OperandOf.Comparison)
            return given;
        return use == OperandOf.Arithmetic && ObjectAsValue.IsInAVariant(value) ? Vb6Value.Nothing.AsVariant() : await NestedDefault(given);
    }

    private static bool GaveAnObject(Vb6Value operand, Vb6Value given) =>
        operand.Value is VbObject && !ReferenceEquals(operand.Value, given.Value) && BasicInterpreter.IsObjectResult(given);

    private async ValueTask<Vb6Value> NestedDefault(Vb6Value given) => given.Value switch
    {
        null => Vb6Value.Nothing.AsVariant(),
        VbObject when HasDefault(given) => await interpreter.ResolveDefaultMember(given, callerFrames: stmtFrames),
        _ => throw BasicInterpreter.NestedDefaultMember(),
    };

    // The default member's value, or the object itself where it has none.
    private async ValueTask<Vb6Value> DefaultIfAny(Vb6Value given) =>
        given.Value is Control ? ControlMembers.DefaultIfAny(given) : await interpreter.ResolveDefaultMember(given, callerFrames: stmtFrames);

    // The operands of arithmetic and of the logical operators, where a Variant that holds Nothing is 13, or Null beside a Null for
    // `+ - * /`, and so is one that holds a Collection or an object without a default member: those have no value to give, and raise nothing
    // beside a Null (measured, #8795 and #8155).
    private async ValueTask<(Vb6Value, Vb6Value)> GetOperandsFast(VB6Parser.ValueStmtContext[] context, bool nullAnswers = false)
    {
        Vb6Value left;
        if (nullAnswers)
        {
            var given = await EvaluateValueFast(context[0]);
            if (HasNoValue(given) && (await EvaluateValueFast(context[1])).IsNull)
                return (Vb6Value.Null, Vb6Value.Null);
            left = ObjectAsValue.Operand(await OperandDefault(given, OperandOf.Arithmetic), context[0]);
        }
        else
            left = await EvaluateOperandFast(context[0]);
        Vb6Value right;
        if (ObjectAsValue.IsNothingInAVariant(left))
            right = await OperandBesideNothing(await EvaluateValueFast(context[1]), context[1]);
        else if (nullAnswers && left.IsNull)
        {
            var given = await EvaluateValueFast(context[1]);
            right = HasNoValue(given) ? Vb6Value.Null : ObjectAsValue.Operand(await OperandDefault(given, OperandOf.Arithmetic), context[1]);
        }
        else
            right = await EvaluateOperandFast(context[1]);
        if (!ObjectAsValue.IsNothingInAVariant(left) && !ObjectAsValue.IsNothingInAVariant(right))
            return (left, right);
        if (nullAnswers && (left.IsNull || right.IsNull))
            return (Vb6Value.Null, Vb6Value.Null);
        throw new VBRunTimeException(context[0], VBStandardError.TypeMismatch);
    }

    private static bool HasNoValue(Vb6Value value) => ObjectAsValue.IsInAVariant(value)
        && value.Value is VbCollection or VbObject { ClassDef: { Kind: InterpreterModuleKind.Class, PrePass.DeclaresDefaultMember: false } };

    private ValueTask<Vb6Value> EvaluateOperandFast(IParseTree arg)
    {
        var value = EvaluateValueFast(arg);
        if (!value.IsCompletedSuccessfully)
            return AwaitOperand(value, arg);
        var scalar = OperandDefault(value.Result, OperandOf.Arithmetic);
        return scalar.IsCompletedSuccessfully
            ? new(ObjectAsValue.Operand(scalar.Result, arg as Antlr4.Runtime.ParserRuleContext)) : AwaitResolvedOperand(scalar, arg);
    }

    private static async ValueTask<Vb6Value> AwaitResolvedOperand(ValueTask<Vb6Value> value, IParseTree arg) =>
        ObjectAsValue.Operand(await value, arg as Antlr4.Runtime.ParserRuleContext);

    private async ValueTask<Vb6Value> AwaitOperand(ValueTask<Vb6Value> value, IParseTree arg) =>
        ObjectAsValue.Operand(await OperandDefault(await value, OperandOf.Arithmetic), arg as Antlr4.Runtime.ParserRuleContext);

    // To the right of a Variant's Nothing, an object in a Variant isn't read for its value: it's 13 beside a Collection, which has none to give
    // here, and beside an object whose default is Null or Nothing. The other way round it's read, and Null gives Null (measured, #8795).
    private async ValueTask<Vb6Value> OperandBesideNothing(Vb6Value right, Antlr4.Runtime.ParserRuleContext context) =>
        right.Value is VbObject or VbCollection && ObjectAsValue.IsInAVariant(right)
            ? throw new VBRunTimeException(context, VBStandardError.TypeMismatch)
            : ObjectAsValue.Operand(await OperandDefault(right, OperandOf.BesideNothing), context);

    private static Vb6Value OnlyOperand(Vb6Value value, Antlr4.Runtime.ParserRuleContext context) => ObjectAsValue.IsNothingInAVariant(value)
        ? throw new VBRunTimeException(context, VBStandardError.TypeMismatch) : value;

    public async Task<(Vb6Value, Vb6Value)> GetTwoValuesSameTypesOrNull(VB6Parser.ValueStmtContext[] context)
    {
        var (left, right, _, _) = await GetComparisonValues(context);
        return (left, right);
    }

    private async Task<(Vb6Value Left, Vb6Value Right, bool FixedType, bool HeldAsVariant)> GetComparisonValues(
        VB6Parser.ValueStmtContext[] context)
    {
        var leftRaw = await EvaluateValueFast(context[0]);
        var leftGiven = await OperandDefault(leftRaw, OperandOf.Comparison);
        var leftNested = GaveAnObject(leftRaw, leftGiven);
        var leftValue = leftNested ? leftGiven : ObjectAsValue.Scalar(leftGiven, context[0]);
        var rightRaw = await EvaluateValueFast(context[1]);
        var rightGiven = await OperandDefault(rightRaw, OperandOf.Comparison);
        var rightNested = GaveAnObject(rightRaw, rightGiven);
        // Two of them, each in a Variant, are 13 whatever they stand for (measured).
        if (leftNested && rightNested && ObjectAsValue.IsInAVariant(leftRaw) && ObjectAsValue.IsInAVariant(rightRaw))
            throw new VBRunTimeException(context[0], VBStandardError.TypeMismatch);
        if (leftNested)
            leftValue = ObjectAsValue.Scalar(await NestedDefault(leftGiven), context[0]);
        var rightValue = ObjectAsValue.Scalar(rightNested ? await NestedDefault(rightGiven) : rightGiven, context[1]);
        var (left, right) = PrepareComparisonValues(context, leftRaw, rightRaw, leftValue, rightValue);
        // The comparison's Boolean inherits the operands' marks before either is converted (#7946).
        return (left, right, leftValue.HasFixedType && rightValue.HasFixedType, leftValue.HeldAsVariant || rightValue.HeldAsVariant);
    }

    private static (Vb6Value, Vb6Value) PrepareComparisonValues(VB6Parser.ValueStmtContext[] context,
        Vb6Value leftRaw, Vb6Value rightRaw, Vb6Value leftValue, Vb6Value rightValue)
    {
        if (leftValue.IsOddByteString || rightValue.IsOddByteString)
        {
            if (leftValue.IsText && rightValue.IsText)
                return (leftValue, rightValue);
            (leftRaw, rightRaw) = (leftRaw.AsNumberText(), rightRaw.AsNumberText());
            (leftValue, rightValue) = (leftValue.AsNumberText(), rightValue.AsNumberText());
        }
        if (!leftValue.IsNull && !rightValue.IsNull
            && (leftValue.Type == Vb6Value.ValueType.AutomationUnsignedLong || rightValue.Type == Vb6Value.ValueType.AutomationUnsignedLong))
        {
            if (context[0].Parent is VB6Parser.VsCompareContext comparison && comparison.EQ() != null)
                throw new VBRunTimeException(context[0], VBStandardError.VariableUsesATypeNotSupportedInVisualBasic);
            throw new NotImplementedException("Comparison of an unsigned Automation Long is unmeasured (#4513)");
        }
        if (leftValue.Type == Vb6Value.ValueType.LongLong || rightValue.Type == Vb6Value.ValueType.LongLong)
        {
            if (leftValue.IsNull || rightValue.IsNull)
                return (leftValue, rightValue);
            // Excel x64 comparison domains, #4302 / oracle PR #4383.
            var partner = leftValue.Type == Vb6Value.ValueType.LongLong ? rightValue : leftValue;
            if (partner.Type == Vb6Value.ValueType.Currency)
                throw new NotImplementedException("LongLong comparison with Currency is unmeasured (#1548)");
            if (partner.Type == Vb6Value.ValueType.Single || partner.Type == Vb6Value.ValueType.Double
                || partner.Type == Vb6Value.ValueType.String || partner.Type == Vb6Value.ValueType.Date)
            {
                double Number(Vb6Value v) => v.Type == Vb6Value.ValueType.String ? VB6BuiltIns.ToNum(v) : AsDouble(v);
                return (new Vb6Value(Number(leftValue)), new Vb6Value(Number(rightValue)));
            }
            if (partner.Type == Vb6Value.ValueType.Decimal || partner.Type == Vb6Value.ValueType.Byte
                || partner.Type == Vb6Value.ValueType.Boolean || partner.Type == Vb6Value.ValueType.Integer
                || partner.Type == Vb6Value.ValueType.Long || partner.Type == Vb6Value.ValueType.LongLong
                || partner.Type == Vb6Value.ValueType.EmptyVariant)
                return (VbNumeric.Narrow(leftValue, Vb6Value.ValueType.Decimal, context[0]),
                    VbNumeric.Narrow(rightValue, Vb6Value.ValueType.Decimal, context[1]));
            throw new NotImplementedException("This LongLong comparison domain is unmeasured (#1548)");
        }
        if ((leftValue.Type == Vb6Value.ValueType.Error || rightValue.Type == Vb6Value.ValueType.Error)
            && leftValue.Type != rightValue.Type)
            throw new VBRunTimeException(context[0], VBStandardError.TypeMismatch);
        if (leftValue.Value is VBArray || rightValue.Value is VBArray)
            throw new VBRunTimeException(context[0], VBStandardError.TypeMismatch);   // beside Null too (measured, #8138)
        if (leftValue.Type == Vb6Value.ValueType.Null || rightValue.Type == Vb6Value.ValueType.Null)
            return (leftValue, rightValue);

        // #7912: docs/vb6-fidelity-oracle/a-date-compared-with-a-number.md. Beside a number, a Boolean or Empty a Date is its serial.
        // With both typed the two compare as Doubles, so a Date 46378.3 isn't a Single 46378.3. With either a Variant's the serial
        // compares as any Double does below, by the other's own type: then they are equal, and a Date 0.00001 is a Currency 0.
        static bool BesideDate(Vb6Value.ValueType t) =>
            NumericRank(t) >= 0 || t == Vb6Value.ValueType.Boolean || t == Vb6Value.ValueType.EmptyVariant;
        if (leftValue.Type == Vb6Value.ValueType.Date && BesideDate(rightValue.Type)
            || rightValue.Type == Vb6Value.ValueType.Date && BesideDate(leftValue.Type))
        {
            var typed = leftValue.HasFixedType && rightValue.HasFixedType;
            Vb6Value Compared(Vb6Value v) => v.Type == Vb6Value.ValueType.Date ? new Vb6Value(AsDouble(v))
                : !typed ? v
                : v.Type == Vb6Value.ValueType.Boolean ? BooleanAs(v, Vb6Value.ValueType.Double)
                : PromoteNumeric(v, Vb6Value.ValueType.Double);
            leftValue = Compared(leftValue);
            rightValue = Compared(rightValue);
        }

        // Empty coerces to its partner's ZERO — 0 for a numeric, "" for a String, False for a Boolean. That
        // is the whole character of the value: it has not decided what it is yet, so `Empty = 0`,
        // `Empty = ""` and `Empty = False` are ALL True (measured). Only the numeric half was handled, which
        // nothing noticed while the `Empty` literal was unwritable — an un-assigned Variant is the only other
        // way to reach this, and comparing one against "" is rarer than writing the keyword.
        //
        // Date is not in the set, as a Date beside anything but a Date or a String is its serial by then (#7912).
        static bool ComparesAgainstEmpty(Vb6Value.ValueType t) =>
            NumericRank(t) >= 0 || t == Vb6Value.ValueType.String || t == Vb6Value.ValueType.Boolean;

        if (leftValue.Type == Vb6Value.ValueType.EmptyVariant && ComparesAgainstEmpty(rightValue.Type))
            leftValue = new Vb6Value(rightValue.Type);
        if (rightValue.Type == Vb6Value.ValueType.EmptyVariant && ComparesAgainstEmpty(leftValue.Type))
            rightValue = new Vb6Value(leftValue.Type);

        if (leftValue.Type == rightValue.Type)
            return (leftValue, rightValue);

        // #211: docs/vb6-fidelity-oracle/a-string-compared-with-a-number.md. These are operator
        // rules, deliberately separate from Select Case's conversion toward its selector.
        var stringOnLeft = leftValue.Type == Vb6Value.ValueType.String;
        if (stringOnLeft != (rightValue.Type == Vb6Value.ValueType.String))
        {
            var text = stringOnLeft ? leftValue : rightValue;
            var number = stringOnLeft ? rightValue : leftValue;
            if (NumericRank(number.Type) >= 0 || number.Type == Vb6Value.ValueType.Boolean || number.Type == Vb6Value.ValueType.Date)
            {
                // VB6 has no Decimal outside a Variant (#211).
                var numberInVariant = number.HeldAsVariant || number.Type == Vb6Value.ValueType.Decimal;

                if (text.HeldAsVariant && numberInVariant)
                    return stringOnLeft ? (new Vb6Value(1), new Vb6Value(0)) : (new Vb6Value(0), new Vb6Value(1));
                if (numberInVariant)
                {
                    // Option Compare Text follows the two-String path too; this rule's Text mode is unmeasured.
                    number = VbNumeric.CoerceOnStore(number, Vb6Value.ValueType.String, context[0]);
                    return stringOnLeft ? (text, number) : (number, text);
                }

                var target = number.Type == Vb6Value.ValueType.Currency || number.Type == Vb6Value.ValueType.Boolean || number.Type == Vb6Value.ValueType.Date
                    ? number.Type : Vb6Value.ValueType.Double;
                try
                {
                    text = VbNumeric.CoerceOnStore(text, target, context[0]);
                }
                catch (VBRunTimeException e) when (text.HeldAsVariant && e.Error.ErrNo == VBStandardError.TypeMismatch.ErrNo)
                {
                    // A nonnumeric Variant String sorts above the typed number, with no conversion error.
                    return stringOnLeft ? (new Vb6Value(1), new Vb6Value(0)) : (new Vb6Value(0), new Vb6Value(1));
                }
                number = VbNumeric.CoerceOnStore(number, target, context[0]);
                // Date ordering uses its serial; keep the existing handling of other Date pairs.
                if (target == Vb6Value.ValueType.Date)
                {
                    text = new Vb6Value(AsDouble(text));
                    number = new Vb6Value(AsDouble(number));
                }
                return stringOnLeft ? (text, number) : (number, text);
            }
        }

        // A Boolean beside a number takes the number's type, as that type's conversion takes it: True is -1, and for a Byte
        // 255, its bits. Measured: `True = -1`, `True < 0` and `CDbl(-1) >= True` are True, and `CByte(1) > True` is False.
        // A chained comparison reaches this, since `3 = 3 < 4` is (3 = 3) < 4 (#1074).
        if (leftValue.Type == Vb6Value.ValueType.Boolean && NumericRank(rightValue.Type) >= 0)
            leftValue = BooleanAs(leftValue, rightValue.Type);
        if (rightValue.Type == Vb6Value.ValueType.Boolean && NumericRank(leftValue.Type) >= 0)
            rightValue = BooleanAs(rightValue, leftValue.Type);
        if (leftValue.Type == rightValue.Type)
            return (leftValue, rightValue);

        return PrepareNumericComparison(leftValue, rightValue)
            ?? throw new VBRunTimeException(context[0], VBStandardError.TypeMismatch);
    }

    internal static (Vb6Value Left, Vb6Value Right)? PrepareNumericComparison(Vb6Value leftValue, Vb6Value rightValue)
    {
        // #229: comparison domains are pair-specific; arithmetic has its own tables in VbNumeric.
        var lr = NumericRank(leftValue.Type);
        var rr = NumericRank(rightValue.Type);
        if (lr < 0 || rr < 0)
            return null;
        if (lr == rr)
            return (leftValue, rightValue);

        var target = lr >= rr ? leftValue.Type : rightValue.Type;
        // The four exceptional pairs override the remaining domains.
        var pair = (Math.Min(lr, rr), Math.Max(lr, rr));
        target = pair switch
        {
            (3, 6) => Vb6Value.ValueType.Single,
            (2, 3) => Vb6Value.ValueType.Double,
            (4, 6) => Vb6Value.ValueType.Currency,
            (5, 6) => Vb6Value.ValueType.Decimal,
            _ => target
        };
        // Out-of-range comparisons still order without raising a conversion overflow.
        if ((target == Vb6Value.ValueType.Currency || target == Vb6Value.ValueType.Decimal) &&
            (Math.Abs(AsDouble(leftValue)) >= (target == Vb6Value.ValueType.Currency ? 922337203685477.5807 : (double)decimal.MaxValue) ||
             Math.Abs(AsDouble(rightValue)) >= (target == Vb6Value.ValueType.Currency ? 922337203685477.5807 : (double)decimal.MaxValue)))
            target = Vb6Value.ValueType.Double;
        return (PromoteNumeric(leftValue, target), PromoteNumeric(rightValue, target));
    }

    private static Vb6Value BooleanAs(Vb6Value boolean, Vb6Value.ValueType target)
    {
        var isTrue = boolean.Value is true;
        return target == Vb6Value.ValueType.Byte
            ? new Vb6Value((byte)(isTrue ? 255 : 0))
            : PromoteNumeric(new Vb6Value(isTrue ? -1 : 0), target);
    }

    // --- 2.2 numeric widening helpers (superseded by VbNumeric in 2.3) ---

    private static int NumericRank(Vb6Value.ValueType t)
    {
        if (t == Vb6Value.ValueType.Byte) return 0;
        if (t == Vb6Value.ValueType.Integer) return 1;
        if (t == Vb6Value.ValueType.Long) return 2;
        if (t == Vb6Value.ValueType.Single) return 3;
        if (t == Vb6Value.ValueType.Currency) return 4;
        if (t == Vb6Value.ValueType.Decimal) return 5;
        if (t == Vb6Value.ValueType.Double) return 6;
        return -1;   // not a numeric subtype (String, Date, Boolean, ...)
    }

    private static Vb6Value PromoteNumeric(Vb6Value v, Vb6Value.ValueType target)
    {
        if (v.Type == target)
            return v;
        if (target == Vb6Value.ValueType.Integer)
            return new Vb6Value((int)AsLong(v));                     // reached only from Byte
        if (target == Vb6Value.ValueType.Long)
            return new Vb6Value(AsLong(v));
        if (target == Vb6Value.ValueType.Single)
            return new Vb6Value((float)AsDouble(v));
        if (target == Vb6Value.ValueType.Currency)
            return VbNumeric.Narrow(v, Vb6Value.ValueType.Currency, null);
        if (target == Vb6Value.ValueType.Decimal)
            return Vb6Value.NewDecimal(AsDecimal(v));
        if (target == Vb6Value.ValueType.Double)
            return new Vb6Value(AsDouble(v));
        return v;
    }

    private static long AsLong(Vb6Value v) => v.Value switch
    {
        byte b => b,
        int i => i,
        long l => l,
        _ => (long)AsDouble(v)
    };

    private static decimal AsDecimal(Vb6Value v) => v.Value switch
    {
        byte b => b,
        int i => i,
        long l => l,
        float f => VbNumeric.FloatingToDecimal(f, 7),
        double d => VbNumeric.FloatingToDecimal(d),
        decimal m => m,
        _ => 0m
    };

    private static double AsDouble(Vb6Value v) => Vb6Value.TryNumericToDouble(v, out var d) ? d : 0.0;

    public async Task<(Vb6Value, Vb6Value)> GetTwoValuesSameTypes(VB6Parser.ValueStmtContext[] context)
    {
        var (leftValue, rightValue) = await GetTwoValuesSameTypesOrNull(context);
        if (leftValue.Type != rightValue.Type)
            throw new VBRunTimeException(context[0], VBStandardError.TypeMismatch);
        return (leftValue, rightValue);
    }

    public override Task<object?> Visit(IParseTree tree)
    {
        EnsureExpressionStack(tree);
        return base.Visit(tree);
    }

    private static void EnsureExpressionStack(IParseTree tree)
    {
        // Flat operator chains pass the parser's nesting guard but still recurse through the evaluator.
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new VBRunTimeException(tree as Antlr4.Runtime.ParserRuleContext, VBStandardError.OutOfStackSpace);
    }

    public override async Task<object?> VisitChildren(IRuleNode node)
    {
      object? result = null;
      int childCount = node.ChildCount;
      for (int i = 0; i < childCount; ++i) // && this.ShouldVisitNextChild(node, result)
      {
          object? nextResult = await node.GetChild(i).Accept<Task<object?>>((IParseTreeVisitor<Task<object?>>) this);
          result = nextResult; //this.AggregateResult(result, Task.FromResult(nextResult));
      }
      return result;
    }

    public async Task<Vb6Value> EvaluateValue(IParseTree arg) => await EvaluateValueFast(arg);

    internal ValueTask<Vb6Value> EvaluateValueFast(IParseTree arg)
    {
        var evaluated = Visit(arg);
        return evaluated.IsCompletedSuccessfully ? new(ValueOf(evaluated.Result, arg)) : AwaitValue(evaluated, arg);
    }

    private static Vb6Value ValueOf(object? value, IParseTree arg) => value is Vb6Value vb6Value
        ? vb6Value : throw new NotImplementedException($"{arg.GetType()} expression is not supported");

    private static async ValueTask<Vb6Value> AwaitValue(Task<object?> value, IParseTree arg) => ValueOf(await value, arg);

    /// <summary>
    /// <see cref="EvaluateValue"/> where a value is wanted, not an object: an operand, a condition, a bound, a Select
    /// Case. A class instance there stands for its default member (<see cref="ObjectAsValue"/>).
    /// </summary>
    public async Task<Vb6Value> EvaluateScalar(IParseTree arg) => await EvaluateScalarFast(arg);

    internal ValueTask<Vb6Value> EvaluateScalarFast(IParseTree arg)
    {
        var value = EvaluateValueFast(arg);
        if (!value.IsCompletedSuccessfully)
            return AwaitScalar(value, arg);
        var scalar = interpreter.ResolveDefaultMember(value.Result, callerFrames: stmtFrames);
        return scalar.IsCompletedSuccessfully
            ? new(ObjectAsValue.Scalar(scalar.Result, arg as Antlr4.Runtime.ParserRuleContext)) : AwaitResolvedScalar(scalar, arg);
    }

    private static async ValueTask<Vb6Value> AwaitResolvedScalar(ValueTask<Vb6Value> value, IParseTree arg) =>
        ObjectAsValue.Scalar(await value, arg as Antlr4.Runtime.ParserRuleContext);

    private async ValueTask<Vb6Value> AwaitScalar(ValueTask<Vb6Value> value, IParseTree arg) =>
        ObjectAsValue.Scalar(await interpreter.ResolveDefaultMember(await value, callerFrames: stmtFrames), arg as Antlr4.Runtime.ParserRuleContext);

    internal async Task<List<int>> ResolveSubscripts(IReadOnlyList<Vb6Value> values)
    {
        var resolved = new List<Vb6Value>();
        foreach (var value in values)
            resolved.Add(await interpreter.ResolveDefaultMember(value, callerFrames: stmtFrames));
        return Subscripts(resolved);
    }

    /// <summary>
    /// The argument slots of a call, blanks included.
    ///
    /// <para>The grammar's <c>argsCall</c> makes each <c>argCall</c> optional, so a blank argument —
    /// <c>Foo 1, , 3</c>, which VB6 allows freely — produces no node at all. Reading
    /// <c>context.argCall()</c> therefore yields only the arguments that were written, and everything
    /// after a blank silently shifts one position left: in <c>MsgBox "x", , vbCritical</c> the icon
    /// constant, written in the Title position, arrived as Buttons and set an icon nobody asked for.</para>
    ///
    /// <para>Positions come from the separators instead: slots = commas + 1, each holding the argument
    /// written between them or <c>null</c> for a blank.</para>
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<VB6Parser.ArgsCallContext, IReadOnlyList<VB6Parser.ArgCallContext?>> argumentSlots = new();
    private static readonly IReadOnlyList<VB6Parser.ArgCallContext?> noArguments = [];

    // Shared by every call through the same argument list, so read-only: a caller that changed it would change every later call.
    internal static IReadOnlyList<VB6Parser.ArgCallContext?> ArgSlots(VB6Parser.ArgsCallContext? context) =>
        context is null ? noArguments : argumentSlots.GetValue(context, ReadArgSlots);

    private static IReadOnlyList<VB6Parser.ArgCallContext?> ReadArgSlots(VB6Parser.ArgsCallContext context)
    {
        var slots = new List<VB6Parser.ArgCallContext?>();
        if (context?.children is null) return noArguments;

        VB6Parser.ArgCallContext? pending = null;
        var sawAnything = false;
        var trailingComma = false;
        foreach (var child in context.children)
        {
            switch (child)
            {
                case VB6Parser.ArgCallContext arg:
                    pending = arg;
                    trailingComma = false;
                    sawAnything = true;
                    break;
                case ITerminalNode t when t.Symbol.Type is VB6Parser.COMMA or VB6Parser.SEMICOLON:
                    trailingComma = t.Symbol.Type == VB6Parser.COMMA;
                    slots.Add(pending);
                    pending = null;
                    sawAnything = true;
                    break;
            }
        }
        if (trailingComma)
            throw new VBCompileErrorException("Syntax error");
        // The final slot closes at the end of the list rather than at a separator.
        if (sawAnything) slots.Add(pending);
        return slots.ToArray();
    }

    public Task<List<Vb6Value>> EvaluateCallArgs(VB6Parser.ArgsCallContext? context, Func<Task>? beforeLast = null) =>
        EvaluateCallArgs(context, beforeLast, preserveOmissions: false);

    internal Task<List<Vb6Value>> EvaluateIndexArgs(VB6Parser.ArgsCallContext? context, Func<Task>? beforeLast = null) =>
        EvaluateCallArgs(context, beforeLast, preserveOmissions: true);

    /// <summary>
    /// The indexes of what may be an object, each with the variable it names: a default member takes its index <c>ByRef</c>
    /// unless it says otherwise, so <c>MakeBag()(v)</c> can write to <c>v</c>, as <c>b.Item(v)</c> does (#8357, measured).
    /// <paramref name="parameters"/> and <paramref name="late"/> are what <see cref="ResolveCallArgs"/> says.
    /// </summary>
    internal async Task<List<Vb6Value>> EvaluateDefaultMemberArgs(VB6Parser.ArgsCallContext? context, Func<Task>? beforeLast = null,
        IReadOnlyList<ParamInfo>? parameters = null, bool late = false)
    {
        foreach (var slot in ArgSlots(context))
            if (slot?.valueStmt() is VB6Parser.VsAssignContext || slot?.BYREF() is not null || slot?.PARAMARRAY() is not null)
                return await EvaluateIndexArgs(context, beforeLast);
        return CallArgumentValues.FromCallArgs(await ResolveCallArgs(context, beforeLast, parameters, late));
    }

    private async Task<List<Vb6Value>> EvaluateCallArgs(VB6Parser.ArgsCallContext? context, Func<Task>? beforeLast,
        bool preserveOmissions)
    {
        var slots = ArgSlots(context);
        List<Vb6Value> callArgs = preserveOmissions ? new CallArgumentValues(slots.Count) : new(slots.Count);
        foreach (var arg in slots)
        {
            if (beforeLast is not null && callArgs.Count == slots.Count - 1)
                await beforeLast();
            if (arg is null)
            {
                if (callArgs is CallArgumentValues values)
                    values.AddArgument(Vb6Value.Missing, omitted: true);
                else
                    callArgs.Add(Vb6Value.Missing);
                continue;
            }
            if (arg.BYREF() != null)
                throw new NotImplementedException("ByReference arguments are not supported");
            if (arg.PARAMARRAY() != null)
                throw new NotImplementedException("PARAMARRAY arguments are not supported");

            callArgs.Add(await EvaluateValueFast(arg.valueStmt()));
        }
        if (beforeLast is not null && slots.Count == 0)
            await beforeLast();

        return callArgs;
    }

    // Like EvaluateCallArgs, but also captures each argument's caller slot when it is a bare lvalue, so a
    // ByRef parameter can alias it. Used for user-procedure calls (builtins take values only). `parameters` are the procedure's, where it's
    // known: a ByVal one takes the object of a Variant in parentheses, and in a late-bound call every one does (measured, #8885).
    public async Task<List<CallArg>> ResolveCallArgs(VB6Parser.ArgsCallContext? context, Func<Task>? beforeLast = null,
        IReadOnlyList<ParamInfo>? parameters = null, bool late = false)
    {
        var result = new List<CallArg>();
        var named = false;
        var slots = ArgSlots(context);
        foreach (var arg in slots)
        {
            if (beforeLast is not null && result.Count == slots.Count - 1)
                await beforeLast();
            // A blank slot has no lvalue to alias, so it can never be ByRef.
            if (arg is null)
            {
                if (named)
                    throw new VBCompileErrorException("Syntax error");
                result.Add(new CallArg(Vb6Value.Missing, null, Omitted: true));
                continue;
            }
            if (arg.PARAMARRAY() != null)
                throw new NotImplementedException("ParamArray arguments are not yet supported");
            // A named argument, `c:=5` (#1465), is placed and evaluated by the call's binding (NamedArguments), in parameter
            // order, which is the order VB6 evaluates them in. A positional one after it is VB6's "Syntax error" (measured).
            if (arg.valueStmt() is VB6Parser.VsAssignContext assign)
            {
                named = true;
                var value = assign.valueStmt();
                var byVal = arg.BYVAL() != null;
                var name = assign.implicitCallStmt_InStmt().GetText();
                var takes = Takes(value, parameters?.FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
                result.Add(new CallArg(Vb6Value.Missing, null, Name: name, Deferred: async () => await ResolveArg(value, byVal, takes)));
                continue;
            }
            if (named)
                throw new VBCompileErrorException("Syntax error");
            result.Add(await ResolveArg(arg.valueStmt(), arg.BYVAL() != null, Takes(arg.valueStmt(), parameters?.ElementAtOrDefault(result.Count))));
        }
        if (beforeLast is not null && slots.Count == 0)
            await beforeLast();
        return result;

        ParenthesesTake Takes(VB6Parser.ValueStmtContext argument, ParamInfo? parameter) =>
            argument is not VB6Parser.VsStructContext ? ParenthesesTake.Value
            : late || parameter is { ByRef: false, ParamArray: false } ? ParenthesesTake.Object
            : parameter is { ParamArray: false, IsArray: false } && interpreter.TakesObject(parameter)
                ? ParenthesesTake.ObjectWithDefault : ParenthesesTake.Value;
    }

    // What an argument in parentheses takes of a Variant's object, by the parameter it's for (measured, #8885).
    private enum ParenthesesTake
    {
        /// <summary>The value of a variable's, and the object that a call hands back.</summary>
        Value,

        /// <summary>The object, whatever the Variant is.</summary>
        Object,

        /// <summary>As <see cref="Value"/>, but an object without a default member raises the error of reading it. A ByRef parameter declared as an object.</summary>
        ObjectWithDefault,
    }

    /// <summary>The index of the default member of the object that <paramref name="holder"/> holds, as in <c>h(1)</c> and <c>h(1) = 2</c>.</summary>
    internal Task<List<CallArg>> ResolveDefaultIndex(VB6Parser.ArgsCallContext? context, Vb6Value holder, bool let, Func<Task>? beforeLast = null) =>
        holder.Value is VbObject obj
            ? ResolveCallArgs(context, beforeLast, DefaultParameters(obj.ClassDef, let), BasicInterpreter.IsLateBound(holder))
            : ResolveCallArgs(context, beforeLast);

    /// <summary>The same for a store whose variable may hold an array or something else instead.</summary>
    internal Task<List<Vb6Value>> EvaluateStoreIndexes(VB6Parser.ArgsCallContext context, Vb6Value holder)
    {
        // `Dim h As New C1` may not have its object yet.
        var declared = holder.Value is VbObject obj ? obj.ClassDef
            : holder.Value is null ? interpreter.ProjectClassFor(holder.DeclaredAs ?? "") : null;
        // `b(v) = 5` can write to `v` as well, where b's default member takes it ByRef (#8357). An array's subscripts can't.
        if (holder.Value is VBArray)
            return EvaluateIndexArgs(context);
        return declared is null ? EvaluateDefaultMemberArgs(context)
            : EvaluateDefaultMemberArgs(context, null, DefaultParameters(declared, let: true), BasicInterpreter.IsLateBound(holder));
    }

    private static IReadOnlyList<ParamInfo>? DefaultParameters(ModuleInfo module, bool let)
    {
        if (module.PrePass.DefaultMember is not { } member)
            return null;
        if (member.Kind != PrePass.DefaultMemberKind.Property)
            return module.PrePass.Procedures.GetValueOrDefault(member.Name)?.Parameters;
        var property = module.PrePass.Properties.GetValueOrDefault(member.Name);
        return (let ? property?.Let ?? property?.Get : property?.Get)?.Parameters;
    }

    // One argument, with what a ByRef parameter needs to alias it. A call-site ByVal keyword (or a non-lvalue like a literal
    // or `(x)`) forces a copy.
    /// <summary>An operand as a ByRef argument resolves it: its slot, the field or element it names, or just its value (#1646).</summary>
    internal async Task<CallArg> ResolveByRef(VB6Parser.ValueStmtContext valueStmt) => await ResolveArg(valueStmt, byVal: false);

    private async ValueTask<CallArg> ResolveArg(VB6Parser.ValueStmtContext valueStmt, bool byVal, ParenthesesTake takes = ParenthesesTake.Value)
    {
        // `Draw (v)` with v a Variant: a ByVal parameter gets the object, whatever its type, and a ByRef one its value (measured, #8885).
        if (takes != ParenthesesTake.Value && valueStmt is VB6Parser.VsStructContext group)
        {
            var given = await ReadParentheses(group, takesObject: takes == ParenthesesTake.Object);
            if (takes == ParenthesesTake.ObjectWithDefault && given.IsObject
                && given.Value is null or VbCollection or VbObject { ClassDef: { Kind: InterpreterModuleKind.Class, HostedControl: false, PrePass.DefaultMember: null } })
                given = ObjectAsValue.Scalar(given, group);
            return new CallArg(given, null);
        }
        if (!byVal && await TryGetArgElement(valueStmt) is var (elementValue, element))
            return new CallArg(elementValue, null, element);
        unclaimedRead = null;
        if (!byVal && valueStmt is VB6Parser.VsICSContext ics
            && ics.implicitCallStmt_InStmt() is { } call && call.iCS_S_MembersCall() is { } members)
        {
            EnsureExpressionStack(valueStmt);
            if (await TryGetQualifiedArg(call, members) is { } qualified)
                return qualified;
            IByRefTarget? target = null;
            var memberValue = ValueOf(await ResolveImplicitCall(call, reference => target = reference), valueStmt);
            target ??= TryGetArgField(valueStmt);
            if (target is UdtFieldRef field && members.iCS_S_MemberCall().Length == 1
                && members.iCS_S_VariableOrProcedureCall() is { } owner
                && TryGetMemberArgSlot(owner.ambiguousIdentifier().CachedText(), out var slot)
                && !interpreter.ExecutionContext.State.HasRefTarget(slot))
                field.PointerOwner = new SlotRef(interpreter.ExecutionContext.State, slot);
            return new CallArg(memberValue, null, target);
        }
        var value = await EvaluateValueFast(valueStmt);
        int? location = byVal ? null : TryGetArgLocation(valueStmt) ?? DeclareUnclaimed(valueStmt);
        return new CallArg(value, location);
    }

    /// <summary>
    /// An intrinsic's arguments. With any named (`Mid(String:=s, Start:=2)`, #1465), each is placed by the intrinsic's
    /// parameter names and evaluated in parameter order (VB6BuiltIns.ArrangeIntrinsicArguments); otherwise as
    /// <see cref="EvaluateCallArgs"/> evaluates them.
    /// </summary>
    public Task<List<Vb6Value>> EvaluateIntrinsicArgs(string name, VB6Parser.ArgsCallContext? context) =>
        EvaluateIntrinsicArgs(name, context, libraryQualified: false);

    internal async Task<List<Vb6Value>> EvaluateIntrinsicArgs(string name, VB6Parser.ArgsCallContext? context, bool libraryQualified)
    {
        var slots = ArgSlots(context);
        var objectPointer = name.Equals("ObjPtr", StringComparison.OrdinalIgnoreCase);
        var storagePointer = name.Equals("StrPtr", StringComparison.OrdinalIgnoreCase)
            || name.Equals("VarPtr", StringComparison.OrdinalIgnoreCase);
        if (await NamedCallArgs(context) is { } args)
        {
            var arranged = await VB6BuiltIns.ArrangeIntrinsicArguments(name,
                storagePointer ? args.Select(arg => arg with { Deferred = null }).ToArray() : args);
            // Validate the name first, then retain the operand's storage identity (#4145).
            if (slots.Count == 1 && slots[0]?.valueStmt() is VB6Parser.VsAssignContext assign)
            {
                if (storagePointer)
                    return await EvaluatePointerArgs(name, assign.valueStmt());
                if (objectPointer && arranged is VB6BuiltIns.IntrinsicArgumentValues objectArgs)
                    MarkObjectPointerOperand(objectArgs, assign.valueStmt());
            }
            return arranged;
        }
        // Input/InputB(n, #f): the second argument may be a file number written with its # (#1645, #4895).
        if ((name.Equals("Input", StringComparison.OrdinalIgnoreCase) || name.Equals("InputB", StringComparison.OrdinalIgnoreCase))
            && slots.Count == 2 && slots[0] is { } count
            && slots[1]?.valueStmt() is VB6Parser.VsFileNumberContext file)
        {
            var input = new VB6BuiltIns.IntrinsicArgumentValues(2);
            input.AddArgument(await EvaluateValueFast(count.valueStmt()), false);
            input.AddArgument(new Vb6Value(await FileNumber(file)), false);
            return input;
        }
        if (storagePointer)
        {
            PointerIdentities.CheckArgumentCount(slots.Count);
            if (slots[0]?.valueStmt() is not { } pointerOperand)
                throw new NotImplementedException("Unmeasured pointer argument shape (#7708)");
            return await EvaluatePointerArgs(name, pointerOperand);
        }
        if (objectPointer)
            PointerIdentities.CheckArgumentCount(slots.Count);
        var values = await EvaluateCallArgs(context);
        var result = new VB6BuiltIns.IntrinsicArgumentValues(values.Count);
        for (var i = 0; i < values.Count; i++)
            result.AddArgument(values[i], slots[i] is null);
        if (objectPointer && slots[0]?.valueStmt() is { } objectOperand)
            MarkObjectPointerOperand(result, objectOperand);
        if (name.StartsWith("Str", StringComparison.OrdinalIgnoreCase) && name.TrimEnd('$').Length == 3)
            result.IsTypedVariable = slots.Count == 1 && slots[0]?.valueStmt() is { } shown && IsTypedStorage(shown, values[0]);
        var len = name.Equals("Len", StringComparison.OrdinalIgnoreCase);
        if ((len || name.Equals("LenB", StringComparison.OrdinalIgnoreCase))
            && values.Count == 1
            && slots[0]?.valueStmt() is { } operand)
        {
            if (values[0].Value is VbUdt wideRecord)
                wideRecord.RefuseUnmeasuredLongLongLayout();
            if (len && values[0].Value is VbUdt record)
                result.LenVariableSize = record.FixedRecordLength();
            // Len sizes a declared scalar, but a Variant still sizes its text (#780, measured). So does LenB, and a number that is
            // not a variable is the same compile error for it (#1510, measured).
            var location = TryGetArgLocation(operand);
            var state = interpreter.ExecutionContext.State;
            // #7577 and #1510 measured the padded size of four-byte-aligned Types with multiple fixed-width scalar fields.
            if (!len && !libraryQualified && location is { } recordSlot && !state.IsVariant(recordSlot)
                && values[0].Value is VbUdt paddedRecord
                && VbUdtLayout.ScalarLayout(paddedRecord) is { FieldCount: > 1, Alignment: 4 } layout)
                result.LenVariableSize = layout.Size;
            // An Integer, as a number's size is (measured for String * 5, #179, and String * 6, #8740). One too long for an
            // Integer wasn't measured, and stays the Long it was.
            if (!len && location is { } fixedString && state.FixedStringWidthOf(fixedString) is { } width && width * 2L <= short.MaxValue)
                result.FixedStringByteLength = width * 2;
            // VBA.Len sizes a Type field's text (#4933). The storage reads measured for #6940 are for bare Len.
            // What's read as a Variant has its text's length, also where it's a ByRef parameter that shares a typed variable (measured, #8986).
            var type = values[0].HeldAsVariant ? null : location is { } slot ? state.DeclaredTypeOf(slot)
                : !libraryQualified ? LenStorageType(operand, values[0]) : null;   // LenB of a field or an element too (#8138)
            result.LenVariableSize ??= type == Vb6Value.ValueType.Byte ? 1
                : type == Vb6Value.ValueType.Integer || type == Vb6Value.ValueType.Boolean ? 2
                : type == Vb6Value.ValueType.Long || type == Vb6Value.ValueType.Single ? 4
                : type == Vb6Value.ValueType.LongLong && location is not null
                    || type == Vb6Value.ValueType.Double || type == Vb6Value.ValueType.Currency || type == Vb6Value.ValueType.Date ? 8
                : null;
            // Only a typed one. A Variant's is its text's length: `Len(rs!ID)` and `Len(v + 1)` with a number in them (measured, #8823).
            if (location is null && operand is not VB6Parser.VsStructContext
                && !values[0].IsOddByteString && !values[0].HeldAsVariant
                && (Vb6Value.TryNumericToDouble(values[0], out _)
                    || values[0].Value is bool && name.Equals("LenB", StringComparison.OrdinalIgnoreCase))   // LenB(True), measured
                && (operand is not VB6Parser.VsICSContext ics
                    || ics.implicitCallStmt_InStmt()?.iCS_S_VariableOrProcedureCall() is { } bare
                        && bare.typeHint() is null))
                throw new VBCompileErrorException("Variable required - can't assign to this expression");
        }
        return result;
    }

    // Whether an argument is a typed variable's own storage: a variable, `Module1.x`, a Type's field or an array's element. A class's field, a
    // function, a constant, `(x)` and any Variant aren't. Only in such an argument does Str put a space before a Date or a Boolean (measured
    // in 17 places, #8138).
    private bool IsTypedStorage(VB6Parser.ValueStmtContext argument, Vb6Value value)
    {
        if (!value.HasFixedType || argument is not VB6Parser.VsICSContext written || written.implicitCallStmt_InStmt() is not { } call)
            return false;
        if (TryGetArgLocation(argument) is { } slot)
            return interpreter.ExecutionContext.State.DeclaredTypeOf(slot) is not null;
        if (call.iCS_S_ProcedureOrArrayCall()?.ambiguousIdentifier()?.CachedText() is { } array)
            return !CallsItself(array) && env.TryGetVariableLocation(array, out var held) && interpreter.ExecutionContext.State[held].Value is VBArray;
        if (call.iCS_S_MembersCall() is not { } chain || chain.dictionaryCallStmt() is not null)
            return false;
        // The value the chain starts from, and what's left of it: a variable, an element, a With's, or a variable named through its module.
        var members = chain.iCS_S_MemberCall();
        var name = chain.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier()?.CachedText() ?? chain.iCS_S_ProcedureOrArrayCall()?.ambiguousIdentifier()?.CachedText();
        Vb6Value start;
        if (name is null)
        {
            if (!withTargets.TryPeek(out start))
                return false;
        }
        else if (env.TryGetVariableLocation(name, out var lead))
            start = interpreter.ExecutionContext.State[lead];
        else
        {
            if (!interpreter.TryResolveQualifier(name, currentModule, out var qualifier))
                return false;
            var first = 0;
            var module = qualifier.Kind == BasicInterpreter.QualifierKind.Module ? qualifier.Module : null;
            if (qualifier.Kind == BasicInterpreter.QualifierKind.Project && members.Length > 1
                && interpreter.TryResolveQualifier(MemberName(members[0]), currentModule, out var inner) && inner.Kind == BasicInterpreter.QualifierKind.Module)
                (module, first) = (inner.Module, 1);
            else if (qualifier.Kind == BasicInterpreter.QualifierKind.Project)
                module = interpreter.ExporterOf(MemberName(members[0]));
            if (module is null || !module.ModuleEnv.TryGetOwnVariableLocation(MemberName(members[first]), out var own)
                || interpreter.ExecutionContext.State.IsConstant(own))
                return false;
            start = interpreter.ExecutionContext.State[own];
            members = members[(first + 1)..];
        }
        if (members.Length == 0)
            return true;
        // Through an object on the way, it's that class's field again.
        foreach (var member in members[..^1])
            if (start.Value is not VbUdt record)
                break;
            else if (!record.TryGet(MemberName(member), out start))
                return false;
        return start.Value is VbUdt || start.Value is VBArray { ElementType: var element } && element == Vb6Value.ValueType.UserDefinedType;
    }

    // Inspect the storage after evaluating the operand so a subscript or other expression runs only once (#6940).
    private Vb6Value.ValueType? LenStorageType(VB6Parser.ValueStmtContext operand, Vb6Value value)
    {
        if (!value.HasFixedType)
            return null;

        var state = interpreter.ExecutionContext.State;
        if (operand is VB6Parser.VsStructContext)
        {
            while (operand is VB6Parser.VsStructContext group && group.valueStmt() is [var inner])
                operand = inner;
            return operand is VB6Parser.VsICSContext parenthesised
                && parenthesised.implicitCallStmt_InStmt()?.iCS_S_VariableOrProcedureCall() is { } variableRead
                && variableRead.typeHint() is null
                && TryGetArgLocation(operand) is { } slot ? state.DeclaredTypeOf(slot) : null;
        }
        if (operand is not VB6Parser.VsICSContext ics || ics.implicitCallStmt_InStmt() is not { } call)
            return null;
        if (call.iCS_S_ProcedureOrArrayCall() is { } indexed)
            return LenArrayElementType(env, indexed);

        if (call.iCS_S_MembersCall() is not { } membersCall || membersCall.dictionaryCallStmt() is not null)
            return null;
        var members = membersCall.iCS_S_MemberCall();
        if (membersCall.iCS_S_VariableOrProcedureCall() is not { } lead)
            return membersCall.iCS_S_ProcedureOrArrayCall() is null && membersCall.iCS_S_DictionaryCall() is null
                && withTargets.TryPeek(out var target) && target.Value is VbUdt
                ? TryGetUdtField(target, members)?.DeclaredType : null;
        if (lead.typeHint() is not null || lead.dictionaryCallStmt() is not null)
            return null;
        var leadName = lead.ambiguousIdentifier().CachedText();
        if (env.TryGetVariableLocation(leadName, out var receiver))
            return LenMemberType(env, leadName, receiver, members, value);

        if (!interpreter.TryResolveQualifier(leadName, currentModule, out var qualifier))
            return null;
        if (qualifier.Kind == BasicInterpreter.QualifierKind.Project && members is [var moduleName, _, ..]
            && moduleName.iCS_S_VariableOrProcedureCall() is { } modulePart
            && modulePart.typeHint() is null && modulePart.dictionaryCallStmt() is null
            && interpreter.TryResolveQualifier(MemberName(moduleName), currentModule, out var inProject))
            (qualifier, members) = (inProject, members[1..]);
        var qualified = members[0];
        var qualifiedName = MemberName(qualified);
        if ((qualifier.Kind == BasicInterpreter.QualifierKind.Project ? interpreter.ExporterOf(qualifiedName) : qualifier.Module) is not { } module)
            return null;

        var ownModule = ReferenceEquals(module, currentModule);
        if (!ownModule && !module.PrePass.PublicVariables.Contains(qualifiedName)
            || BasicInterpreter.TryGetModuleProcedure(module, qualifiedName, out var procedure, own: false)
                && (!procedure.IsPrivate || ownModule))
            return null;
        // `Len(Module1.r.N)` is the field's size, as `Len(r.N)` is (measured, #9007).
        if (members.Length > 1)
            return qualified.iCS_S_VariableOrProcedureCall() is { } holder && holder.typeHint() is null && holder.dictionaryCallStmt() is null
                && module.ModuleEnv.TryGetOwnVariableLocation(qualifiedName, out var record)
                ? LenMemberType(module.ModuleEnv, qualifiedName, record, members[1..], value) : null;
        if (qualified.iCS_S_ProcedureOrArrayCall() is { } qualifiedIndex)
            return module.PrePass.PublicVariables.Contains(qualifiedName) ? LenArrayElementType(module.ModuleEnv, qualifiedIndex) : null;
        if (qualified.iCS_S_VariableOrProcedureCall() is { } variable
            && variable.typeHint() is null && variable.dictionaryCallStmt() is null
            && module.ModuleEnv.TryGetOwnVariableLocation(qualifiedName, out var qualifiedSlot)
            && !state.IsConstant(qualifiedSlot) && !state.IsReadOnly(qualifiedSlot))
            return state.DeclaredTypeOf(qualifiedSlot);
        return null;
    }

    // The type that Len goes by for what a chain names in a variable: a record's field, an element of one, or a class's field.
    private Vb6Value.ValueType? LenMemberType(ExecutionEnvironment scope, string leadName, int receiver, VB6Parser.ICS_S_MemberCallContext[] members, Vb6Value value)
    {
        var state = interpreter.ExecutionContext.State;
        if (TryGetUdtField(state[receiver], members) is { } field)
            return field.DeclaredType;
        // An element of a Type's array field: 2 for Len and LenB of t.A(1), with A(2) As Integer (measured, #8138).
        if (members is [var last] && last.iCS_S_ProcedureOrArrayCall() is { } element && element.typeHint() is null
            && state.TryRead(receiver, out var record) && record.Value is VbUdt)
            return value.Type;
        if (members is not [var member])
            return null;
        if (member.iCS_S_VariableOrProcedureCall() is { } fieldName && fieldName.typeHint() is null
            && fieldName.dictionaryCallStmt() is null && !scope.VariantParameters.Contains(leadName)
            && state.DeclaredClassOf(receiver) is { } className && interpreter.ProjectClassFor(className) is { } classModule
            && state.TryRead(receiver, out var reference) && reference.Value is VbObject instance
            && ReferenceEquals(instance.ClassDef, classModule))
        {
            var name = fieldName.ambiguousIdentifier().CachedText();
            var fieldType = classModule.PrePass.PublicVariables.Contains(name)
                && instance.InstanceEnv.TryGetOwnVariableLocation(name, out var fieldSlot)
                ? state.DeclaredTypeOf(fieldSlot) : null;
            var getterType = classModule.PrePass.Properties.TryGetValue(name, out var property)
                && property.Get is { IsPrivate: false, IsFriend: false, ReturnsVariant: false, ReturnsObject: false } getter
                ? getter.ReturnType : (Vb6Value.ValueType?)null;
            // A public field or Property Get of any numeric type, Boolean, Currency and Date included, is never a
            // variable to Len (VB6 SP6, native and p-code: #6947's rows in oracle PR #6982, and every other type's
            // in #7031's 2026-12-14 measurement). A String or Variant member keeps its text's length. An Integer
            // Property Get is reasoned from the rest, all of which refuse. LongLong is VBA 7's and unmeasured.
            if (IsLenNumericType(fieldType) || IsLenNumericType(getterType))
                throw new VBCompileErrorException("Variable required - can't assign to this expression");
            if (fieldType == Vb6Value.ValueType.LongLong || getterType == Vb6Value.ValueType.LongLong)
                throw new NotImplementedException("Len of a LongLong class member is unmeasured (#7031)");
        }
        return null;
    }

    private static bool IsLenNumericType(Vb6Value.ValueType? type) => type == Vb6Value.ValueType.Byte
        || type == Vb6Value.ValueType.Integer || type == Vb6Value.ValueType.Long || type == Vb6Value.ValueType.Single
        || type == Vb6Value.ValueType.Double || type == Vb6Value.ValueType.Currency || type == Vb6Value.ValueType.Date
        || type == Vb6Value.ValueType.Boolean;

    private Vb6Value.ValueType? LenArrayElementType(ExecutionEnvironment scope, VB6Parser.ICS_S_ProcedureOrArrayCallContext indexed)
    {
        var state = interpreter.ExecutionContext.State;
        if (indexed.typeHint() is not null || indexed.dictionaryCallStmt() is not null
            || ParenGroups(indexed) is not [{ }] || indexed.ambiguousIdentifier() is not { } identifier)
            return null;
        var name = identifier.CachedText();
        return !scope.VariantParameters.Contains(name) && scope.TryGetVariableLocation(name, out var location)
            && state.IsDeclaredArray(location) && state.TryRead(location, out var holder) && holder.Value is VBArray array
            ? array.ElementType : null;
    }

    /// <summary>
    /// A file number: any expression, after a <c>#</c> or without one, as in <c>Close 3</c>. It's made an Integer, so 40000 is 6 and Null 94
    /// (measured, #8787).
    /// </summary>
    internal async Task<int> FileNumber(VB6Parser.ValueStmtContext valueStmt)
    {
        var operand = valueStmt is VB6Parser.VsFileNumberContext hashed ? hashed.valueStmt() : valueStmt;
        var value = await EvaluateScalarFast(operand);
        // A whole array or record isn't compiled, unless a Variant holds it.
        if (value.Value is VBArray or VbUdt)
            throw value.HeldAsVariant ? new VBRunTimeException(operand, VBStandardError.TypeMismatch) : new VBCompileErrorException("Type mismatch");
        return Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, operand).Value,
            System.Globalization.CultureInfo.InvariantCulture);
    }

    internal Task<int> FileNumber(VB6Parser.FileNumberContext fileNumber) => FileNumber(fileNumber.valueStmt());

    // As a value anywhere else a # doesn't compile: x = #i, EOF(#1) and CStr(#i) are each "Syntax error" (measured, #1645, #8787).
    public override Task<object?> VisitVsFileNumber(VB6Parser.VsFileNumberContext context) =>
        throw new VBCompileErrorException("Syntax error");

    // The direct field forms use only the storage of a Type variable. Inspect the receiver so a refused object
    // property cannot instantiate an As New class, load a form, or call a getter.
    internal UdtFieldRef? DirectUdtField(string owner, string member) =>
        interpreter.ExecutionContext.TryInspectVariable(env, owner, out var value)
        && !value.HeldAsVariant && value.Value is VbUdt record && record.Has(member)
            ? new UdtFieldRef(record, member)
            : null;

    /// <summary>
    /// The arguments to a member of an in-box object, such as a Collection's <c>Add</c>. With any named (`Key:=`), each is
    /// placed by the member's parameter names and evaluated in parameter order, as an intrinsic's are (#1471); an object
    /// that has no measured parameter list for the member refuses them (#1474, #7584).
    /// </summary>
    public async Task<List<Vb6Value>> EvaluateMemberArgs(Vb6Value reference, string member, VB6Parser.ArgsCallContext? context)
    {
        var target = reference.Value;
        // They write into the variable, element or field they're given (#6394).
        if (target is VBWinsock && VBWinsock.WritesInto(member))
            return CallArgumentValues.FromCallArgs(ArgSlots(context).Any(slot => slot?.valueStmt() is VB6Parser.VsAssignContext)
                ? throw new NotImplementedException($"Named arguments to {member} are not implemented yet (#6394)") : await ResolveCallArgs(context));
        var control = ControlMethodParameters.IsTarget(target);
        var source = target is VbClipboard && BasicInterpreter.IsLateBound(reference) ? null
            : target as INamedParameterSource ?? (control ? new ControlMethodParameters(target!) : null);
        if (source is null || await NamedCallArgs(context) is not { } args)
        {
            var positional = await EvaluateCallArgs(context, beforeLast: null, preserveOmissions: target is VbCollection);
            // #4741: a Long array declared as such is a compile error as the name in WriteProperty.
            if (target is VbPropertyBag && VbPropertyBag.IsEarlyBound(reference)
                && member.Equals("WriteProperty", StringComparison.OrdinalIgnoreCase) && positional.Count is 2 or 3
                && positional[0].Value is VBArray { ElementType: var element } && element == Vb6Value.ValueType.Long
                && !positional[0].HeldAsVariant && ArgSlots(context)[0]?.valueStmt() is { } operand
                && TryGetArgLocation(operand) is { } location && interpreter.ExecutionContext.State.IsDeclaredArray(location))
                throw new VBCompileErrorException("Type mismatch");
            // An object is sent as its default member's value, unless a Variant holds it (measured, #6394).
            if (target is VBWinsock && member.Equals("SendData", StringComparison.OrdinalIgnoreCase)
                && positional is [{ HeldAsVariant: false, Value: VbObject or Control } sent])
                return [await DefaultIfAny(sent)];
            return positional;
        }
        // A control or form held as Object/Variant takes no names, even correct or repeated ones (#1474), while one
        // declared as its own class (`As ListBox`, `As TextBox`, `As Form`, `As Form1`) binds them (measured).
        // `As Control` takes no names either (#4737, SP6 native/p-code).
        // Keep the reference's binding before unwrapping a form, and retain the existing evaluation of positional
        // prefixes: their side effects before a late-bound refusal were not measured.
        if (control && (reference.HeldAsVariant || string.Equals(reference.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase)
            || string.Equals(reference.DeclaredAs, "Control", StringComparison.OrdinalIgnoreCase)))
            throw new VBRunTimeException(VBStandardError.NamedArgumentNotFound);
        if (source is ControlMethodParameters parameters && parameters.IsDrawingStatement(member))
            throw new VBCompileErrorException("Syntax error");
        if (!source.TryGetParameters(member, out var names, out var required))
            throw new NotImplementedException($"Named arguments to {member} are not implemented yet (#7723)");
        if (control && names.Count == 0)
            throw new VBCompileErrorException("Wrong number of arguments or invalid property assignment");
        // A blank written for a required parameter doesn't supply it, as in `Form1.Move , 900` (a-forms-move.md).
        if (control || source is VbClipboard)
            for (var i = 0; i < required && i < args.Count && args[i].Name is null; i++)
                if (args[i].Omitted)
                    throw new VBCompileErrorException("Argument not optional");
        var arranged = await NamedArguments.Arrange(args, names, i => i < required);
        return CallArgumentValues.FromCallArgs(arranged);
    }

    /// <summary>
    /// Collection (#1471) and standalone PropertyBag (#4741) member errors depend on the declared receiver type.
    /// Early-bound compile errors surface as the statement runs; Object and Variant calls raise the measured runtime errors.
    /// Anything else is called as it is.
    /// </summary>
    internal static async Task<T> AsBound<T>(Vb6Value reference, string member, Func<Task<T>> call)
    {
        try
        {
            return await call();
        }
        catch (VBCompileErrorException refused) when (reference.Value is VbCollection && IsLateBoundMemberRead(reference)
            && VbCollection.LateBound(refused, member) is { } lateBound)
        {
            throw lateBound;
        }
        catch (VBCompileErrorException refused) when (reference.Value is VbPropertyBag
            && VbPropertyBag.LateBound(reference, refused, member) is { } bagError)
        {
            throw bagError;
        }
    }

    private async Task<List<Vb6Value>> EvaluatePointerArgs(string name, VB6Parser.ValueStmtContext pointerOperand)
    {
        var stringPointer = name.Equals("StrPtr", StringComparison.OrdinalIgnoreCase);
        if (stringPointer && pointerOperand is VB6Parser.VsLiteralContext literal && literal.literal().NOTHING() is not null)
            throw new VBCompileErrorException("Invalid use of object");
        var arg = await ResolveByRef(pointerOperand);
        arg.Value.RefuseOddBytes(name);
        var state = interpreter.ExecutionContext.State;
        if (!arg.Value.HeldAsVariant && arg.Location is { } arraySlot && state.IsDeclaredArray(arraySlot)
            && arg.Value.Value is VBArray array
            && (!stringPointer || array.IsDynamic && array.ElementType == Vb6Value.ValueType.Long))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);

        var pointers = state.Pointers;
        long identity;
        if (stringPointer)
            identity = StringPointer(pointers, PointerOperandValue(pointerOperand, arg.Value));
        else if (arg.Location is { } location)
            identity = state.VariableIdentity(location);
        else if (arg.Ref is { } target)
            identity = pointers.Target(target);
        else if (arg.Value.Type == Vb6Value.ValueType.Integer)
            identity = pointerOperand is VB6Parser.VsLiteralContext
                ? pointers.IntegerTemporary(env)
                : pointers.Allocate();
        else if (arg.Value.Type == Vb6Value.ValueType.Long
            && pointerOperand is VB6Parser.VsAddContext add && add.PLUS() is not null
            && IsLongVariable(add.valueStmt(0))
            && add.valueStmt(1) is VB6Parser.VsLiteralContext right
            && right.literal().INTEGERLITERAL() is not null && LiteralValue(right.literal()).Type == Vb6Value.ValueType.Integer)
            identity = pointers.LongTemporary(env, EnclosingStatement(pointerOperand), pointerOperand);
        else
            throw new NotImplementedException("VarPtr temporary is unmeasured (#7708)");
        var pointerArgs = new VB6BuiltIns.IntrinsicArgumentValues(1) { PointerIdentity = identity };
        pointerArgs.AddArgument(arg.Value, false);
        return pointerArgs;
    }

    private static object EnclosingStatement(Antlr4.Runtime.RuleContext node)
    {
        while (node is not VB6Parser.BlockStmtContext && node.Parent is { } parent)
            node = parent;
        return node;
    }

    private bool IsLongVariable(VB6Parser.ValueStmtContext operand) =>
        operand is VB6Parser.VsICSContext ics
        && ics.implicitCallStmt_InStmt()?.iCS_S_VariableOrProcedureCall() is { } variable
        && !env.VariantParameters.Contains(variable.ambiguousIdentifier().CachedText())
        && TryGetArgLocation(operand) is { } slot
        && interpreter.ExecutionContext.State.DeclaredTypeOf(slot) == Vb6Value.ValueType.Long;

    private void MarkObjectPointerOperand(VB6BuiltIns.IntrinsicArgumentValues args, VB6Parser.ValueStmtContext operand)
    {
        args.PointerOperandIsVariable = TryGetArgLocation(operand) is not null;
        args[0] = PointerOperandValue(operand, args[0]);
    }

    // The first read of an implicit Variant returns Empty before the slot can supply its declared view (#171, #1505).
    private Vb6Value PointerOperandValue(VB6Parser.ValueStmtContext operand, Vb6Value value) =>
        value.Type == Vb6Value.ValueType.EmptyVariant && unclaimedRead is not null
        && operand is VB6Parser.VsICSContext ics
        && ReferenceEquals(ics.implicitCallStmt_InStmt()?.iCS_S_VariableOrProcedureCall(), unclaimedRead)
            ? value.AsVariant() : value;

    private static long StringPointer(PointerIdentities pointers, Vb6Value value)
    {
        var type = value.Type;
        if (type == Vb6Value.ValueType.String)
            return pointers.Of(value.StringBuffer);
        // #7716 also measured the direct Null and CVErr operands.
        if (value.IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        if (type == Vb6Value.ValueType.Error)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (type == Vb6Value.ValueType.Integer
            || value.HeldAsVariant && type == Vb6Value.ValueType.EmptyVariant
            || !value.HeldAsVariant && (type == Vb6Value.ValueType.Long || type == Vb6Value.ValueType.Double
                || type == Vb6Value.ValueType.Boolean || value.HasFixedType
                    && (type == Vb6Value.ValueType.Date || type == Vb6Value.ValueType.Currency)))
            return pointers.Of(new Vb6Value(VbDisplay.ToText(value)).StringBuffer);
        throw new NotImplementedException("StrPtr conversion is unmeasured (#7708)");
    }

    // A call's arguments with a named one among them, each named argument left for the call to place and evaluate in
    // parameter order (#1465); null when none is named.
    private async Task<List<CallArg>?> NamedCallArgs(VB6Parser.ArgsCallContext? context)
    {
        var slots = ArgSlots(context);
        var anyNamed = false;
        foreach (var arg in slots)
            if (arg?.valueStmt() is VB6Parser.VsAssignContext)
                anyNamed = true;
        if (!anyNamed)
            return null;
        var args = new List<CallArg>();
        var named = false;
        foreach (var arg in slots)
        {
            if (arg is null)
            {
                if (named)
                    throw new VBCompileErrorException("Syntax error");
                args.Add(new CallArg(Vb6Value.Missing, null, Omitted: true));
                continue;
            }
            if (arg.BYREF() != null)
                throw new NotImplementedException("ByReference arguments are not supported");
            if (arg.PARAMARRAY() != null)
                throw new NotImplementedException("PARAMARRAY arguments are not supported");
            if (arg.valueStmt() is VB6Parser.VsAssignContext assign)
            {
                named = true;
                var value = assign.valueStmt();
                args.Add(new CallArg(Vb6Value.Missing, null, Name: assign.implicitCallStmt_InStmt().GetText(),
                    Deferred: async () => new CallArg(await EvaluateValueFast(value), null)));
                continue;
            }
            if (named)
                throw new VBCompileErrorException("Syntax error");
            args.Add(new CallArg(await EvaluateValueFast(arg.valueStmt()), null));
        }
        return args;
    }

    // A constant, a user Const or an Enum member, has no location to pass: VB6 passes it through a temporary, so a ByRef
    // parameter's write leaves it as it was, raising nothing (measured, #1001: a module Const, a local one, a typed one
    // and an Enum member, each through `v As Variant`, an untyped `v` and an `x As Integer`). It was aliased, so the
    // write overwrote a Const, and was refused for an Enum member.
    // A name nothing claims, passed as an argument, is declared there, as VB6 declares it, so a ByRef parameter writes into it
    // (measured, #1505: `Bump a12` twice, with `Sub Bump(x)`, leaves an Integer 2). It was passed as a copy, and the write was
    // lost. Only the bare name the read has just found unclaimed: a name that is a Function is called, and `(a12)` is a copy,
    // as in VB6.
    private int? DeclareUnclaimed(VB6Parser.ValueStmtContext valueStmt)
    {
        if (valueStmt is not VB6Parser.VsICSContext ics
            || ics.implicitCallStmt_InStmt()?.iCS_S_VariableOrProcedureCall() is not { } name
            || !ReferenceEquals(name, unclaimedRead))
            return null;
        StatementExecutor.AllocImplicitVariable(interpreter, env, currentModule, name.ambiguousIdentifier().CachedText());
        return TryGetArgLocation(valueStmt);
    }

    // A name written with its type character is the variable too, `Bump i%` and `App t$` writing into the caller's (measured,
    // #742). The read that evaluated the argument has already checked the character, or declared the name with it.
    private int? TryGetArgLocation(VB6Parser.ValueStmtContext valueStmt)
    {
        if (valueStmt is VB6Parser.VsICSContext ics
            && ics.implicitCallStmt_InStmt()?.iCS_S_VariableOrProcedureCall() is { } vp
            && vp.dictionaryCallStmt() == null
            && env.TryGetVariableLocation(vp.ambiguousIdentifier().CachedText(), out var loc)
            && !interpreter.ExecutionContext.State.IsConstant(loc)
            && !interpreter.ExecutionContext.State.IsReadOnly(loc))
            return loc;
        if (valueStmt is VB6Parser.VsICSContext arrayIcs
            && arrayIcs.implicitCallStmt_InStmt()?.iCS_S_ProcedureOrArrayCall() is { } call
            && ParenGroups(call) is [null]
            && call.ambiguousIdentifier() is { } name
            && env.TryGetVariableLocation(name.GetText(), out var arrayLocation)
            && interpreter.ExecutionContext.State.IsDeclaredArray(arrayLocation)
            && !env.VariantParameters.Contains(name.GetText()))
            return arrayLocation;
        return null;
    }

    /// <summary>
    /// A standard module's variable written with a qualifier as an argument, <c>Module2.G</c>, <c>Project1.Module2.G</c> or
    /// <c>Project1.G</c>, with what the bare name gives a ByRef parameter to alias: its slot, its element or its field (#7920).
    /// Null for anything else, a form's or a class's variable among them, which VB6 reads through the object and passes as a
    /// copy (measured).
    /// </summary>
    private async Task<CallArg?> TryGetQualifiedArg(Antlr4.Runtime.ParserRuleContext call,
        VB6Parser.ICS_S_MembersCallContext written)
    {
        var members = written.iCS_S_MemberCall();
        if (written.dictionaryCallStmt() is not null || written.iCS_S_VariableOrProcedureCall() is not { } lead
            || interpreter.ExecutionContext.TryInspectVariable(env, lead.GetText(), out _)
            || !interpreter.TryResolveQualifier(lead.GetText(), currentModule, out var qualifier))
            return null;
        var module = qualifier.Kind == BasicInterpreter.QualifierKind.Module ? qualifier.Module : null;
        if (qualifier.Kind == BasicInterpreter.QualifierKind.Project)
        {
            if (members.Length > 1 && MemberArgs(members[0]) is null
                && interpreter.TryResolveQualifier(MemberName(members[0]), currentModule, out var inProject))
            {
                module = inProject.Kind == BasicInterpreter.QualifierKind.Module ? inProject.Module : null;
                members = members[1..];
            }
            // `Project1.G`, whatever the caller's own names are. An ambiguous one is refused here.
            else
                module = interpreter.ExporterOf(MemberName(members[0]));
        }
        if (module is null)
            return null;

        var first = members[0];
        var name = MemberName(first);
        // Another module's Private variable isn't VB6's to pass. What a read makes of one is unchanged.
        if (!module.PrePass.PublicVariables.Contains(name) && !ReferenceEquals(module, currentModule)
            || !module.ModuleEnv.TryGetOwnVariableLocation(name, out var slot))
            return null;
        var state = interpreter.ExecutionContext.State;
        if (state.IsConstant(slot) || state.IsReadOnly(slot)
            || await interpreter.ReadVariable(module.ModuleEnv, name) is not (true, var held))
            return null;

        var indexed = first.iCS_S_ProcedureOrArrayCall();
        if ((indexed?.typeHint() ?? first.iCS_S_VariableOrProcedureCall()?.typeHint()) is { } hint)
            RefuseMismatchedVariableCharacter(slot, held, hint);
        var value = held;
        ArrayElementRef? element = null;
        if (indexed is not null)
        {
            // `Module2.A()` is the whole array. `Module2.A(1)` is its element, with the subscripts evaluated once.
            if (held.Value is not VBArray array || indexed.dictionaryCallStmt() is not null)
                return null;
            switch (ParenGroups(indexed))
            {
                case [null] when members.Length == 1 && state.IsDeclaredArray(slot):
                    break;
                // Only a Type's element has a field to alias, and the subscripts mustn't be evaluated for one that hasn't,
                // nor for an array in a Variant, whose fields are reached as copies.
                case [{ } subscripts] when members.Length == 1
                    || array.ElementType == Vb6Value.ValueType.UserDefinedType && !state.IsVariant(slot) && !held.HeldAsVariant:
                    (value, element) = await ReadArgElement(held, array, subscripts, call);
                    break;
                case { Count: > 1 } groups when members.Length == 1 && groups.All(group => group is not null):
                    var later = new LaterGroups(this, groups, call);
                    var (firstElement, _) = await ReadArgElement(held, array, await ResolveSubscripts(await EvaluateCallArgs(groups[0], later.Evaluate)), call);
                    (value, element) = await ReadArgElementWithin(firstElement, [array], await later.Values(), call);
                    if (element is null)
                        return new CallArg(value, null);
                    break;
                default:
                    return null;
            }
        }
        else if (first.iCS_S_VariableOrProcedureCall()?.dictionaryCallStmt() is not null)
            return null;

        if (members.Length == 1)
            return element is not null ? new CallArg(value, null, element) : new CallArg(value, slot);

        // `Module2.R.X`, `Module2.U(1).X`: a field of a Type the module holds. A Variant's Type is reached as a copy.
        if (value.Value is not VbUdt || state.IsVariant(slot) || value.HeldAsVariant)
            return null;
        IByRefTarget? target = null;
        value = await GetUdtField(value, members[1..], call, reference => target = reference,
            element is null ? null : [element.Array]);
        if (target is UdtFieldRef field && element is null && members.Length == 2 && !state.HasRefTarget(slot))
            field.PointerOwner = new SlotRef(state, slot);
        return new CallArg(value, null, target);
    }

    // A UDT field written as an argument (`u.l`, `u.inner.y`): the Type instance holding it and its name, so a ByRef
    // parameter can alias it (#1451). Not a field reached through an index, a With or anything but a variable.
    private UdtFieldRef? TryGetArgField(VB6Parser.ValueStmtContext valueStmt)
    {
        if (valueStmt is not VB6Parser.VsICSContext ics
            || ics.implicitCallStmt_InStmt()?.iCS_S_MembersCall() is not { } membersCall
            || membersCall.iCS_S_VariableOrProcedureCall() is not { } lead
            || lead.typeHint() != null || lead.dictionaryCallStmt() != null
            || membersCall.dictionaryCallStmt() != null
            || !env.TryGetVariableLocation(lead.ambiguousIdentifier().CachedText(), out var loc))
            return null;
        return TryGetUdtField(interpreter.ExecutionContext.State[loc], membersCall.iCS_S_MemberCall());
    }

    private static UdtFieldRef? TryGetUdtField(Vb6Value current, VB6Parser.ICS_S_MemberCallContext[] chain)
    {
        for (int i = 0; i < chain.Length; i++)
        {
            var member = chain[i];
            var part = member.iCS_S_VariableOrProcedureCall();
            if (current.Value is not VbUdt bag
                || (part is null && member.graphicsKeywordName() is null)
                || part?.typeHint() != null || part?.dictionaryCallStmt() != null)
                return null;
            var name = MemberName(member);
            if (i == chain.Length - 1)
                return bag.Has(name) ? new UdtFieldRef(bag, name) : null;
            if (!bag.TryGet(name, out current))
                return null;
        }
        return null;
    }

    // An array element written as an argument (`a(1)`, `m(i, j)`, `al(0 + 0)`), with its value, so a ByRef parameter can alias
    // it (#1455). The subscripts are evaluated here, once, which is when VB6 evaluates them (measured). Not an element reached
    // through a member or a With, nor a control array's.
    private async Task<(Vb6Value Value, ArrayElementRef? Ref)?> TryGetArgElement(VB6Parser.ValueStmtContext valueStmt)
    {
        if (valueStmt is not VB6Parser.VsICSContext ics
            || ics.implicitCallStmt_InStmt()?.iCS_S_ProcedureOrArrayCall() is not { } call
            || call.ambiguousIdentifier() is not { } id
            || call.baseType() != null || call.iCS_S_NestedProcedureCall() != null
            || call.dictionaryCallStmt() != null || call.dictionaryCallTail() != null
            || call.argsCall().Length == 0 || CallsItself(id.GetText())
            || await interpreter.ReadVariable(env, id.GetText()) is not (true, var holder)
            || !holder.Type.IsArray || holder.Value is not VBArray array)
            return null;
        // `Bump a%(1)` passes the element, its character checked against the array's element type (measured, #742).
        if (call.typeHint() is { } hint)
        {
            if (!env.TryGetVariableLocation(id.GetText(), out var arrayLocation))
                return null;
            RefuseMismatchedVariableCharacter(arrayLocation, holder, hint);
        }
        if (call.argsCall().Length == 1)
            return await ReadArgElement(holder, array, call.argsCall(0), call);

        var groups = ParenGroups(call);
        var later = new LaterGroups(this, groups, call);
        var first = await EvaluateCallOrElement(call, groups[0], later.Evaluate) as Vb6Value?
            ?? throw new NotImplementedException($"indexing {call.GetText()} is not implemented (#1476)");
        return await ReadArgElementWithin(first, [array], await later.Values(), call);
    }

    /// <summary>
    /// <c>Bump a(1)(0)</c>: an element of an array that sits in another array's element, or in a Type's Variant field, is passed
    /// by reference too, and while the call runs every array on the way to it is locked with its own (measured, #8197). The
    /// groups after the first are worked out before it, as a read of the same thing does (measured, #1476 and #8197).
    /// </summary>
    private async Task<(Vb6Value Value, ArrayElementRef? Ref)> ReadArgElementWithin(Vb6Value holder, List<VBArray> through,
        IReadOnlyList<List<Vb6Value>> groups, Antlr4.Runtime.ParserRuleContext context)
    {
        for (var g = 0; g < groups.Count - 1; g++)
        {
            if (holder.Value is VBArray outer)
                through.Add(outer);
            holder = await IndexResult(holder, groups[g], context);
        }
        if (holder.Value is not VBArray array)
            return (await IndexResult(holder, groups[^1], context), null);
        var (value, element) = await ReadArgElement(holder, array, await ResolveSubscripts(groups[^1]), context);
        return (value, element with { Through = through });
    }

    private async Task<(Vb6Value Value, ArrayElementRef Ref)> ReadArgElement(Vb6Value holder, VBArray array,
        VB6Parser.ArgsCallContext args, Antlr4.Runtime.ParserRuleContext context) =>
        await ReadArgElement(holder, array, await ResolveSubscripts(await EvaluateCallArgs(args)), context);

    private async Task<(Vb6Value Value, ArrayElementRef Ref)> ReadArgElement(Vb6Value holder, VBArray array,
        IReadOnlyList<int> index, Antlr4.Runtime.ParserRuleContext context)
    {
        try
        {
            return (ElementAsRead(holder, array, await ReadArrayElement(array, index)), new ArrayElementRef(array, index, holder.HeldAsVariant));
        }
        catch (IndexOutOfRangeException)
        {
            throw new VBRunTimeException(context, VBStandardError.SubscriptOutOfRange);
        }
    }

    public async Task<string> ExtractIdentifier(VB6Parser.ICS_S_VariableOrProcedureCallContext context)
    {
        if (context.typeHint() != null)
            throw new NotImplementedException("Type hint is not supported");
        if (context.dictionaryCallStmt() != null)
            throw new NotImplementedException("dictionaryCallStmt is not supported");
        var identifier = context.ambiguousIdentifier().CachedText();
        return identifier;
    }

    // EXPRESSION
    /// <summary>
    /// A literal carries a FIXED type, not a Variant subtype — measured: `Dim a As Integer` plus the literal
    /// 30000 raises Err 6 rather than widening, and `30000 * 3` written out raises Err 6 too. Treating
    /// literals as Variants would silently promote `i = i + 1` past a declared Integer's ceiling, which is
    /// the common shape rather than a rare one. (#122)
    /// </summary>
    public override Task<object?> VisitVsLiteral(VB6Parser.VsLiteralContext literalContext)
    {
        if (literalContext.GetText().EndsWith('^') && !interpreter.IsVba64)
            throw new VBCompileErrorException("Syntax error");
        try
        {
            return Task.FromResult<object?>(LiteralValue(literalContext.literal()).AsFixedType());
        }
        catch (Exception e) when (literalContext.GetText().EndsWith('^') && e is OverflowException or FormatException)
        {
            throw new NotImplementedException("This LongLong literal's range or form is unmeasured (#1548)");
        }
    }

    /// <summary>A literal's value, typed as VB6 types it. An <c>#If</c>'s expression reads its literals here too (#1112).</summary>
    internal static Vb6Value LiteralValue(VB6Parser.LiteralContext literal)
    {
        if (literal.STRINGLITERAL() is { } stringliteral)
        {
            // `""` inside a literal is VB6's escape for ONE quote, and it is the only escape the language
            // has. Stripping the delimiters without unescaping meant `"he said ""hi"""` evaluated to
            // `he said ""hi""` — a wrong value on ordinary code, everywhere a quoted quotation appears,
            // and there is exactly one place in the interpreter that reads a string literal so exactly one
            // place it was wrong.
            //
            // Order matters: strip the delimiters FIRST, then unescape. Unescaping the raw token text
            // would turn the empty literal `""` into a single quote — measured, `Len("")` is 0 while
            // `Len("""")` is 1, and those two are only distinguishable once the outer pair is gone.
            var text = SourceLiteralText.ExpandTabs(stringliteral.Symbol);
            var str = text.Substring(1, text.Length - 2).Replace("\"\"", "\"");
            return new Vb6Value(str);
        }
        if (literal.INTEGERLITERAL() is { } integerliteral)
            return ClassifyIntegerLiteral(integerliteral.GetText());
        if (literal.OCTALLITERAL() is { } octalliteral)
            return ClassifyRadixLiteral(octalliteral.GetText(), 8);
        if (literal.DOUBLELITERAL() is { } doubleliteral)
        {
            // Source numbers always use a point, whatever the host's culture (#781).
            var text = ExponentAsE(doubleliteral.GetText());
            char suffix = text[^1];
            // A literal with a point and an Integer or Long suffix does not compile: 2.5%, 5.& and 2.5E1& are each "Syntax
            // error" (measured, #1615). It was rounded to an Integer or a Long.
            if (suffix is '&' or '%')
                throw new VBCompileErrorException("Syntax error");
            if (suffix is '#' or '!' or '@')
            {
                var body = text[..^1];
                return InTypeRange(suffix switch
                {
                    '!' => new Vb6Value(float.Parse(body, NumberStyles.Float, CultureInfo.InvariantCulture)),
                    '@' => ParseCurrencyLiteral(body), // @ forces Currency
                    _ => new Vb6Value(double.Parse(body, NumberStyles.Float, CultureInfo.InvariantCulture)), // #
                });
            }
            // VB6: an unsuffixed floating-point literal (with a '.' or exponent) defaults to Double.
            return InTypeRange(new Vb6Value(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)));
        }
        if (literal.TRUE() is { })
        {
            Vb6Value val = new Vb6Value(true);
            return val;
        }
        if (literal.FALSE() is { })
        {
            Vb6Value val = new Vb6Value(false);
            return val;
        }
        if (literal.NULL() is { })
        {
            return Vb6Value.Null;
        }
        if (literal.NOTHING() is { })
        {
            return Vb6Value.Nothing;   // a null object reference
        }
        if (literal.EMPTY_() is { })
        {
            // The fourth of VB6's value keywords, and the one that was missing — `Empty` had no token at
            // all, so it lexed as an identifier and reported as "Variable not defined (Empty)", naming a
            // variable the author never wrote. It is a keyword, not a constant: `Dim Empty As Integer` is a
            // syntax error in vb6.exe (measured), which is why it belongs in the lexer beside NOTHING/NULL
            // rather than in the built-in constants table where a user variable could shadow it.
            //
            // The VALUE was always reachable — an un-assigned Variant is Empty, and every measured
            // behaviour (Empty = 0 and Empty = "" are both True, Empty = Null is Null, Empty + 1 is 1,
            // Empty & "x" is "x", IsEmpty is True, VarType is 0) already matched EmptyVariant. Only the
            // spelling was unavailable.
            return new Vb6Value(Vb6Value.ValueType.EmptyVariant);
        }
        if (literal.DATELITERAL() is { } dateliteral)
            return new Vb6Value(VbDate.FromDateTime(DateLiteralReader.Read(dateliteral.GetText().Trim('#'), DateTime.Today)));
        if (literal.HEXLITERAL() is { } hexliteral)
            return ClassifyRadixLiteral(hexliteral.GetText(), 16);   // VB6 &H is numeric, not a colour
        throw new NotImplementedException($"{literal.GetChild(0)} literal is not supported");
    }

    // VB6 whole-number literal typing: a type-char suffix wins (& Long, @ Currency, ! Single, # Double);
    // an exponent makes it Double; otherwise Integer if it fits Int16, else Long if it fits Int32, else Double.
    internal static Vb6Value ClassifyIntegerLiteral(string text)
    {
        text = ExponentAsE(text);
        char suffix = text[^1];
        if (suffix == '^')
            return Vb6Value.NewLongLong(long.Parse(text[..^1], CultureInfo.InvariantCulture));
        if (suffix is '&' or '@' or '!' or '#' or '%')
        {
            var body = text[..^1];
            // An exponent with an Integer or Long suffix does not compile: 1E3% and 1D3& are "Syntax error" (measured, #1611).
            if (suffix is '&' or '%' && body.Contains('E'))
                throw new VBCompileErrorException("Syntax error");
            return InTypeRange(suffix switch
            {
                '&' => new Vb6Value(long.TryParse(body, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lp) ? lp : (long)double.Parse(body, NumberStyles.Float, CultureInfo.InvariantCulture)),
                '@' => ParseCurrencyLiteral(body),
                '!' => new Vb6Value(float.Parse(body, NumberStyles.Float, CultureInfo.InvariantCulture)),
                '%' => new Vb6Value(int.Parse(body, NumberStyles.Integer, CultureInfo.InvariantCulture)),   // Integer (magnitude ctor keeps it Integer in Int16 range)
                _ => new Vb6Value(double.Parse(body, NumberStyles.Float, CultureInfo.InvariantCulture)),   // '#'
            });
        }
        if (text.IndexOf('E') >= 0)
            return InTypeRange(new Vb6Value(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)));   // exponent without a dot -> Double (e.g. 1e5)
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lv))
            return lv >= int.MinValue && lv <= int.MaxValue ? new Vb6Value((int)lv) : new Vb6Value((double)lv);
        return new Vb6Value(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture));
    }

    private static Vb6Value ParseCurrencyLiteral(string body)
    {
        decimal value;
        try
        {
            value = decimal.Parse(body, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
        catch (OverflowException)
        {
            // A literal too large for decimal is already beyond Currency's range (measured, #7914).
            throw new VBCompileErrorException("Syntax error");
        }
        return Vb6Value.NewCurrency(value);
    }

    /// <summary>
    /// A literal's text with its exponent marker as E. VB6 reads D as E, in either case: 2.5D2 is 250, 1d3 is 1000 and
    /// 1D3@ is a Currency, each as the E form is (measured, #1611). A literal token holds no other letter. The lexer takes
    /// a second exponent too, which does not compile: 1D2D2 is "Syntax error" (measured).
    /// </summary>
    internal static string ExponentAsE(string text)
    {
        var normalised = text.Replace('e', 'E').Replace('d', 'E').Replace('D', 'E');
        return normalised.IndexOf('E') == normalised.LastIndexOf('E') ? normalised : throw new VBCompileErrorException("Syntax error");
    }

    // A literal beyond its type's range does not compile: 1E400 and 1D400 (a Double), 1E39! (a Single) and 1E20@ (a
    // Currency) are each "Syntax error" (measured, #1611). .NET reads them as infinity, or as a Currency VB6 cannot hold.
    // Below the range is not refused: 1E-400 is 0.
    private static Vb6Value InTypeRange(Vb6Value literal) => literal.Value switch
    {
        double d when double.IsInfinity(d) => throw new VBCompileErrorException("Syntax error"),
        float f when float.IsInfinity(f) => throw new VBCompileErrorException("Syntax error"),
        decimal c when literal.Type == Vb6Value.ValueType.Currency && Math.Abs(c) > 922337203685477.5807m
            => throw new VBCompileErrorException("Syntax error"),
        _ => literal,
    };

    // VB6 &H hex / &O octal literals are unsigned bit-patterns (verified against vb6.exe): with no suffix,
    // a value that fits 16 bits is an Integer via 16-bit two's-complement (&HFFFF -> -1, &H8000 -> -32768),
    // else it fits 32 bits as a Long via 32-bit two's-complement (&HFFFFFFFF -> -1). A trailing & forces the
    // 32-bit/Long reading (&HFFFF& -> 65535); a trailing % forces the 16-bit/Integer reading (&HFFFF% -> -1).
    internal static Vb6Value ClassifyRadixLiteral(string text, int radix)
    {
        bool neg = text[0] == '-';
        if (neg || text[0] == '+') text = text[1..];
        char suffix = text[^1];
        if (suffix == '^')
            return Vb6Value.NewLongLong(unchecked((long)Convert.ToUInt64(text[2..^1], radix)));
        bool forceLong = suffix == '&', forceInt = suffix == '%';
        if (forceLong || forceInt) text = text[..^1];
        ulong u = Convert.ToUInt64(text[2..], radix);   // strip the "&H" / "&O" prefix

        if (forceInt || (!forceLong && u <= 0xFFFF))
        {
            int v = (short)(ushort)u;                   // 16-bit two's-complement -> Integer
            return new Vb6Value(neg ? -v : v);
        }
        if (u <= 0xFFFFFFFF)
        {
            long v = (int)(uint)u;                      // 32-bit two's-complement -> Long
            return new Vb6Value(neg ? -v : v);
        }
        return new Vb6Value(neg ? -(double)u : u);      // > 32 bits (rare) -> Double
    }

    /// <summary>
    /// In a form's code, the form's own property of this name, read, or null where the code isn't a form's or its Form has
    /// no such property to read without arguments.
    /// </summary>
    private async Task<Vb6Value?> BareFormMember(string name) =>
        FormMembers.TryBare(interpreter.ExecutionContext, env, name, out var form, out var member) && member.CanGet && member.RequiredArgs == 0
            ? (Vb6Value?)await interpreter.Loading((Form: form, Name: name), static s => ReadFormProperty(s.Form, s.Name))
            : null;

    private static Vb6Value ReadFormProperty(VbObject form, string name) =>
        FixedNumericMember(form, FormMembers.Read(form, name));

    private static Vb6Value ReadFormMethod(VbObject form, string name, IReadOnlyList<Vb6Value> args, bool lateBound = false)
    {
        var result = FormMembers.Call(form, name, args, lateBound);
        return RuntimeScale.IsConversion(name) || name.Equals("Point", StringComparison.OrdinalIgnoreCase)
            ? FixedNumericMember(form, result) : result;
    }

    // #8110, SP6 native and p-code: a read in the provider's object model supplies the declared type.
    // The caller can still turn it into a Variant when the route to the member is late-bound.
    internal static Vb6Value FixedNumericMember(object? owner, Vb6Value result)
    {
        var type = result.Type;
        if (result.HasFixedType || result.HeldAsVariant
            || type != Vb6Value.ValueType.Integer && type != Vb6Value.ValueType.Long
            && type != Vb6Value.ValueType.Single && type != Vb6Value.ValueType.Boolean)
            return result;
        return owner switch
        {
            VbObject { ClassDef.Kind: InterpreterModuleKind.Form, ClassDef.HostedControl: false }
                or VBCommonDialog or PendingControl or VbScreen or VbErr or VbApp or ControlArrayGroup
                or ControlFont { IsIntrinsicFont: true } => result.AsFixedType(),
            Control control when ControlObjectType.IsIntrinsic(VB6BuiltIns.ControlTypeName(control)) => result.AsFixedType(),
            _ => result,
        };
    }

    // Directly evaluating an implicitCallStmt_InStmt (e.g. a `With <target>`) must use the SAME full resolution
    // as an expression-position VsICS — not a bare-variable shortcut (which NRE'd on a member target like
    // `With p.Home`).
    public override async Task<object?> VisitImplicitCallStmt_InStmt(VB6Parser.ImplicitCallStmt_InStmtContext context)
        => await ResolveImplicitCall(context);

    /// <summary>
    /// What a For Each walks, and whether it walks a copy, as it does an array read through an object, `For Each x In h.V` (measured,
    /// #7998). A variable, a module's variable and a Type's field are walked themselves.
    /// </summary>
    internal async Task<(Vb6Value Value, bool IsCopy)> EvaluateWalked(VB6Parser.ImplicitCallStmt_InStmtContext context)
    {
        if (context.iCS_S_MembersCall() is not { } written)
            return (await EvaluateValueFast(context), false);
        IByRefTarget? field = null;
        var value = ValueOf(await ResolveImplicitCall(context, reference => field = reference), context);
        return (value, field is null && !NamesModuleStorage(written));
    }

    // `Module1.g`, `Module1.r.V` and `Module1.ra(0).V`: a module's variable, or a field of a Type it holds, also with the project's name in
    // front or in place of the module's. Anything past an object isn't.
    private bool NamesModuleStorage(VB6Parser.ICS_S_MembersCallContext written)
    {
        if (written.iCS_S_VariableOrProcedureCall() is not { } lead
            || interpreter.ExecutionContext.TryInspectVariable(env, lead.GetText(), out _)
            || !interpreter.TryResolveQualifier(lead.GetText(), currentModule, out var qualifier))
            return false;
        var members = written.iCS_S_MemberCall();
        var module = qualifier.Module;
        if (qualifier.Kind == BasicInterpreter.QualifierKind.Project)
        {
            if (members.Length > 1 && interpreter.TryResolveQualifier(MemberName(members[0]), currentModule, out var inner)
                && inner.Kind == BasicInterpreter.QualifierKind.Module)
                (module, members) = (inner.Module, members[1..]);
            else
                module = interpreter.ExporterOf(MemberName(members[0]));
        }
        if (module is null || !module.ModuleEnv.TryGetOwnVariableLocation(MemberName(members[0]), out var location)
            || !interpreter.ExecutionContext.State.TryRead(location, out var held))
            return false;
        for (var i = 1; i < members.Length; i++)
        {
            if (members[i - 1].iCS_S_ProcedureOrArrayCall() is not null)
                return i == members.Length - 1 && held.Value is VBArray array && array.ElementType == Vb6Value.ValueType.UserDefinedType;
            if (held.Value is not VbUdt record || !record.TryGet(MemberName(members[i]), out held))
                return false;
        }
        return true;
    }

    /// <summary>
    /// What a With is on, and the arrays it holds: those indexed on the way to a record or a Variant (measured, #7944). An array of
    /// objects isn't held, since the With has the object itself, and neither is one inside a Variant. For a Variant's own place the
    /// last says how to read it again.
    /// </summary>
    internal async Task<(Vb6Value Value, IReadOnlyList<VBArray> Held, Func<Vb6Value>? Variant)> EvaluateWithTarget(
        VB6Parser.ImplicitCallStmt_InStmtContext context)
    {
        IByRefTarget? place = null;
        if (context.iCS_S_ProcedureOrArrayCall() is { } indexed && (IsHeldArrayElement(indexed) || IsParamArrayElement(indexed)))
        {
            EnsureExpressionStack(context);
            var (element, arrays) = await ReadUdtArrayLead(indexed, reference => place = reference);
            return (element, arrays, Again(place, element));
        }
        if (context.iCS_S_MembersCall() is { } members)
        {
            EnsureExpressionStack(context);
            Vb6Value value;
            // `Module1.v`, and an element or a field of a module's variable.
            if (await TryGetQualifiedArg(context, members) is { } ofAModule)
            {
                value = ofAModule.Value;
                place = ofAModule.Ref ?? (ofAModule.Location is { } slot && interpreter.ExecutionContext.State.IsVariant(slot)
                    ? new SlotRef(interpreter.ExecutionContext.State, slot) : null);
            }
            else
                value = ValueOf(await ResolveImplicitCall(context, reference => place = reference), context);
            return (value, place switch
            {
                ArrayElementRef { HeldAsVariant: false } element when HoldsItsElements(element.Array) => [element.Array, .. element.Through],
                UdtFieldRef field when value.Value is VbUdt || field.IsVariant => field.Through,
                _ => [],
            }, Again(place, value));
        }
        var target = await EvaluateValueFast(context);
        return (target, [], context.iCS_S_VariableOrProcedureCall() is { } variable && variable.typeHint() is null && variable.dictionaryCallStmt() is null
            && target.Value is not (VbUdt or VBArray) && VariantNamed(variable.ambiguousIdentifier().CachedText()) is { } name
            ? () => interpreter.TryReadNow(env, name, out _, out var now, out _) ? now : target : null);
    }

    private string? VariantNamed(string name) => env.TryGetVariableLocation(name, out var slot) && !env.ObjectParameters.Contains(name)
        && (env.VariantParameters.Contains(name) || interpreter.ExecutionContext.State.IsVariant(slot)) ? name : null;

    // A record or an array in a Variant is read as it was: the arrays on the way are locked, so no other takes its place.
    private static Func<Vb6Value>? Again(IByRefTarget? place, Vb6Value value) =>
        place is { IsVariant: true } && value.HeldAsVariant && value.Value is not (VbUdt or VBArray) ? () => place.Read().AsVariant() : null;

    private static bool HoldsItsElements(VBArray array) =>
        array.ElementType == Vb6Value.ValueType.UserDefinedType || array.ElementType == Vb6Value.ValueType.EmptyVariant;

    private bool IsParamArrayElement(VB6Parser.ICS_S_ProcedureOrArrayCallContext call) =>
        IsSingleArrayIndex(call) && env.TryGetVariableLocation(call.ambiguousIdentifier().CachedText(), out var slot)
        && interpreter.ExecutionContext.State.IsParamArray(slot);

    private bool IsHeldArrayElement(VB6Parser.ICS_S_ProcedureOrArrayCallContext call) =>
        IsSingleArrayIndex(call)
        && TryGetMemberArgSlot(call.ambiguousIdentifier().CachedText(), out var slot)
        && interpreter.ExecutionContext.State.TryRead(slot, out var holder)
        && holder.Value is VBArray array && HoldsItsElements(array);

    public override async Task<object?> VisitICS_S_VariableOrProcedureCall(VB6Parser.ICS_S_VariableOrProcedureCallContext context)
    {
        // `c!key`, a Collection's item by key (#1471).
        if (context.typeHint() is null && context.dictionaryCallStmt() is { } bang)
        {
            var name = context.ambiguousIdentifier().CachedText();
            if (!interpreter.TryReadNow(env, name, out var bangFound, out var bangTarget, out var bangNeed))
                (bangFound, bangTarget) = await interpreter.ReadVariableAfter(env, name, bangNeed!);
            if (!bangFound && await BareFormMember(name) is { } bangMember)
                (bangFound, bangTarget) = (true, bangMember);
            // `Forms!Form1`, where nothing the program declares claims the name (#2496).
            if (!bangFound && interpreter.UnclaimedLibraryObject(name) is { Value: VbForms } forms)
                (bangFound, bangTarget) = (true, forms);
            // `Fm!Command1`, with `Fm` a Function or a Property Get that gives a form (measured, #8210).
            if (!bangFound && interpreter.TryResolveProcedure(name, currentModule, out var bangOwner, out var bangFunction)
                && bangFunction.IsFunction
                && await interpreter.RunNamed(bangOwner, bangFunction, [], env, stmtFrames) is { } bangResult)
                (bangFound, bangTarget) = (true, bangResult);
            if (!bangFound)
            {
                UnclaimedMemberReceiver(name);
                throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
            }
            return await ReadBangChain(bangTarget, bang, context.dictionaryCallTail());
        }
        var identifier = currentModule.PrePass.ResolveEnumMemberName(await ExtractIdentifier(context));
        RefuseAmbiguousEnumMember(identifier);
        // Through Loading: a form's name or control may need the form made or loaded first (#822).
        if (!interpreter.TryReadNow(env, identifier, out var found, out var var, out var foundNeed))
            (found, var) = await interpreter.ReadVariableAfter(env, identifier, foundNeed!);
        if (found)
            return var;
        // In a form's code, a member of the form heads the chain, `Controls.Count` (#1060), as it is read bare (#995).
        if (await BareFormMember(identifier) is { } formMember)
            return formMember;
        // A Property Get by its name: a standard module's, or the class's or form's own, which is implicit Me (#977).
        if (interpreter.TryResolveProcedure(identifier, currentModule, out var owner, out var function)
            && function.IsFunction
            && await interpreter.RunNamed(owner, function, [], env, stmtFrames) is { } functionResult)
            return functionResult;
        if (identifier.Equals("Clipboard", StringComparison.OrdinalIgnoreCase))
        {
            // A function named Clipboard can supply the member-chain's object too, not just a bare value.
            if (interpreter.TryResolveProcedure(identifier, currentModule, out _, out var proc) && proc.IsFunction
                && await interpreter.CallProcedure(identifier, [], currentModule, callerEnv: env, callerFrames: stmtFrames) is { } result)
                return result;
            return new Vb6Value(interpreter.Clipboard);
        }
        if (interpreter.UnclaimedLibraryObject(identifier) is { } libraryObject)
        {
            if (interpreter.TryResolveProcedure(identifier, currentModule, out _, out var objectProc) && objectProc.IsFunction
                && await interpreter.CallProcedure(identifier, [], currentModule, callerEnv: env, callerFrames: stmtFrames) is { } objectResult)
                return objectResult;
            return libraryObject;
        }
        return UnclaimedMemberReceiver(identifier);
    }

    private Vb6Value UnclaimedMemberReceiver(string identifier)
    {
        VbIntrinsicNames.RefuseMissingObject(identifier);
        if (currentModule.PrePass.RequireVariableDefinitions || interpreter.SuppressImplicitDeclaration)
            throw new VBVariableNotDefinedException(identifier);
        if (VbIntrinsicNames.IsIntrinsic(identifier))
            throw new NotImplementedException(
                identifier + " is a VB6 intrinsic that HexIDE does not implement yet");
        // As on a bare read, report the implicit value without allocating: watches must not create it (#3778).
        return currentModule.PrePass.DefaultTypeOf(identifier) is { } defaultType
            ? (VbNumeric.IsDeclarableScalar(defaultType) ? new Vb6Value(defaultType).AsFixedType() : new Vb6Value(defaultType))
            : Vb6Value.Variant;
    }

    /// <summary>
    /// A bare name that two of this module's Enums both declare is AMBIGUOUS, and VB6 says so at the USE:
    /// the declarations are accepted and reading the name is "Ambiguous name detected". Measured.
    ///
    /// <para>
    /// Checked here rather than at the hoist because both members really are declared — refusing the
    /// declaration would reject a legal module. Before this, the second member silently overwrote the
    /// first and a read handed back the wrong enum's value with nothing to show for it. The qualified
    /// forms (<c>EOne.shared_</c>, <c>Module2.shared_</c>) stay usable, which is why this only guards the
    /// bare path.
    /// </para>
    /// </summary>
    private void RefuseAmbiguousEnumMember(string identifier)
    {
        if (currentModule?.PrePass.AmbiguousEnumMembers.Contains(identifier) == true)
            throw new VBCompileErrorException("Ambiguous name detected: " + identifier);
    }

    public override async Task<object?> VisitVsICS(VB6Parser.VsICSContext icsContext)
        => await ResolveImplicitCall(icsContext.implicitCallStmt_InStmt());

    // The shared implicit-call resolver: a bare variable / zero-arg function, a namespace-qualified member
    // (`Module1.Foo`, `VBA.Abs`), a UDT field chain (`e.Address.City`), a `.Member` against a With target, or
    // `arr(i)`. Used by both VsICS (expression position) and a direct implicitCallStmt_InStmt (a With target).
    private async ValueTask<object?> ResolveImplicitCall(VB6Parser.ImplicitCallStmt_InStmtContext ctx,
        Action<IByRefTarget>? captureReference = null)
    {
        if (ctx.iCS_S_VariableOrProcedureCall() is { } varOrProcCall)
        {
            // `Command$` with no parentheses, the library's function with no arguments and its result a String (measured). The
            // program's own Function, and a variable, a constant or an Enum member, are read through their character (#740,
            // #742). Any other name with a type character is still refused.
            if (varOrProcCall.typeHint() is { } hint)
            {
                var hinted = varOrProcCall.ambiguousIdentifier().CachedText();
                if (hint.GetText() == "$" && BareDollarForms.Contains(hinted)
                    && !env.TryGetVariableLocation(hinted, out _)
                    && !interpreter.TryResolveProcedure(hinted, currentModule, out _, out _)
                    && await EvaluateFunction(hinted, []) is { } bareResult)
                    return DollarResult(bareResult, varOrProcCall);
                // `Timer!`, `Rnd!` and `FreeFile%` are the plain functions, each with its own type's character (measured).
                if (BareTypedForms.TryGetValue(hinted, out var ownCharacter) && ownCharacter == hint.GetText()
                    && !env.TryGetVariableLocation(hinted, out _)
                    && !interpreter.TryResolveProcedure(hinted, currentModule, out _, out _)
                    && await EvaluateFunction(hinted, []) is { } typedResult)
                    return typedResult;
                // The program's own Function read bare, `F% + 1` for `Function F%()`: the character must be its return type
                // (measured, #740).
                if (!env.TryGetVariableLocation(hinted, out _)
                    && interpreter.TryResolveProcedure(hinted, currentModule, out _, out var hintedProc) && hintedProc.IsFunction)
                {
                    RefuseMismatchedCharacter(hintedProc, hint);
                    if (await interpreter.CallProcedure(hinted, [], currentModule, callerEnv: env, callerFrames: stmtFrames) is { } hintedResult)
                        return hintedResult;
                }
                if (env.TryGetVariableLocation(hinted, out var hintedLocation))
                {
                    RefuseAmbiguousEnumMember(hinted);
                    if (!interpreter.TryReadNow(env, hinted, out _, out var hintedValue, out var hintedNeed))
                        (_, hintedValue) = await interpreter.ReadVariableAfter(env, hinted, hintedNeed!);
                    RefuseMismatchedVariableCharacter(hintedLocation, hintedValue, hint);
                    return hintedValue;
                }
                // A name nothing else claims is declared by the read, with the character's type ahead of a DefType: `u$` read
                // first is the String "", and a bare `u` after it reads the same variable (measured). The read allocates, as an
                // assignment does, so that the later bare read finds it typed.
                if (NothingClaims(hinted))
                {
                    VbIntrinsicNames.RefuseMissingObject(hinted);
                    if (currentModule.PrePass.RequireVariableDefinitions || interpreter.SuppressImplicitDeclaration)
                        throw new VBVariableNotDefinedException(hinted);
                    var declared = BaseTypeMapper.Map(hint);
                    interpreter.ExecutionContext.AllocUndeclared(env, hinted, new Vb6Value(declared), declared);
                    return (await interpreter.ReadVariable(env, hinted)).Value;
                }
                throw new NotImplementedException($"`{varOrProcCall.GetText()}` is not implemented: a type character on a name that is not a variable (#742)");
            }
            if (varOrProcCall.dictionaryCallStmt() != null)
                return await VisitICS_S_VariableOrProcedureCall(varOrProcCall);
            var identifier = currentModule.PrePass.ResolveEnumMemberName(varOrProcCall.ambiguousIdentifier().CachedText());
            RefuseAmbiguousEnumMember(identifier);

            if (!interpreter.TryReadNow(env, identifier, out var found, out var variable, out var foundNeed))
                (found, variable) = await interpreter.ReadVariableAfter(env, identifier, foundNeed!);
            if (interpreter.EnumIsQualifier(identifier, env, currentModule))
                throw new VBCompileErrorException("Expected variable or procedure, not enum type");
            if (!found)
            {
                // In a form's code, a member of the form: `Caption`, `Width`, `Left` (#995). After the procedure's locals and
                // the form's own variables and controls, which the lookup above found, and before the project's globals
                // and VBA, as VB6 resolves it (measured, #822). Its own procedures can't share a name with one.
                if (FormMembers.TryBare(interpreter.ExecutionContext, env, identifier, out var form, out var formMember))
                {
                    if (formMember.CanGet && formMember.RequiredArgs == 0)
                        return await interpreter.Loading((Form: form, Name: identifier), static s => ReadFormProperty(s.Form, s.Name));
                    if (formMember.IsMethod && formMember.RequiredArgs == 0)
                        return await interpreter.Loading((Form: form, Name: identifier), static s => FormMembers.Call(s.Form, s.Name, []));
                }
                var hasBuiltInConst = interpreter.BuiltIns.TryGetBuiltInConstant(identifier, out var builtInConst);
                // #7925: a callable project name wins. The declaration index keeps ordinary constant reads out of
                // the cross-module resolver, and declaration expressions keep their own constant-expression rules.
                if (hasBuiltInConst && (!interpreter.MayShadowLibraryConstant(identifier, currentModule)
                    || IsDeclarationExpression(ctx)))
                    return builtInConst;
                // A bare name in an expression may be a zero-argument (or all-optional) Function call — this
                // module's, or another module's Public Function (via the cross-module resolver).
                if (interpreter.TryResolveProcedure(identifier, currentModule, out var owner, out var proc)
                    && (hasBuiltInConst ? proc.CanShadowLibraryConstant : proc.IsFunction)
                    && await interpreter.RunNamed(owner, proc, [], env, stmtFrames) is { } fnResult)
                    return fnResult;
                if (hasBuiltInConst)
                    return builtInConst;
                if (interpreter.GlobalMember(identifier) is { } global)
                    return await interpreter.CallLibraryMember(global, identifier, [])
                        ?? throw new VBSubOrFunctionNotDefinedException(identifier);
                // ...or a zero-argument intrinsic (Now, Date, Time, Timer, Rnd, ...). Consulted last, so a
                // variable/constant/user Function of the same name still wins above.
                if (await EvaluateFunction(identifier, []) is { } builtInFn)
                    return builtInFn;
                if (identifier.Equals("Clipboard", StringComparison.OrdinalIgnoreCase))
                    return new Vb6Value(interpreter.Clipboard);
                if (interpreter.UnclaimedLibraryObject(identifier) is { } libraryObject)
                    return libraryObject;
                // Nothing else claims the name, so VB6 makes it a variable: reading an undeclared name is
                // legal and yields Empty (measured). LAST, after procedures and intrinsics — a mistyped
                // function call must not become a silent Empty. (#171)
                //
                // Returned WITHOUT allocating. Creating here would make evaluating an expression mutate
                // the environment, and the debugger evaluates watch expressions on its own schedule — a
                // watch on an undeclared name would create it and fire a change the program never made.
                // That is not hypothetical: it broke WatchBreakTests, which caught the observer changing
                // what it observed. The write path allocates; a read only reports.
                VbIntrinsicNames.RefuseMissingObject(identifier);
                if (currentModule.PrePass.RequireVariableDefinitions || interpreter.SuppressImplicitDeclaration)
                    throw new VBVariableNotDefinedException(identifier);
                // A name VB6 defines as an intrinsic is NOT an undeclared variable, and must not quietly
                // become one. `s = CurDir` used to reach here and evaluate to Empty, so the program carried
                // on with a wrong value and nothing said why — the worst failure this interpreter can
                // produce. The registry was consulted above, so arriving here means VB6 has it and we do
                // not. (#191)
                if (VbIntrinsicNames.IsIntrinsic(identifier))
                    throw new NotImplementedException(
                        identifier + " is a VB6 intrinsic that HexIDE does not implement yet");
                // Under a DefType it reads as that type's zero, typed as a Dim's would be (measured, #169: `i9` under DefInt
                // is an Integer 0, `z9` under DefStr "").
                unclaimedRead = varOrProcCall;
                return currentModule.PrePass.DefaultTypeOf(identifier) is { } defaultType
                    ? (VbNumeric.IsDeclarableScalar(defaultType) ? new Vb6Value(defaultType).AsFixedType() : new Vb6Value(defaultType))
                    : Vb6Value.Variant;
            }

            return variable;
        }
        else if (ctx.iCS_S_MembersCall() is { } membersCall)
        {
            // `k.Items!key`: the chain, then its default member given the name (#1471).
            if (membersCall.dictionaryCallStmt() is { } trailingBang)
            {
                var head = await ResolveImplicitCallWithoutBang(ctx, membersCall);
                return await Bang(head, trailingBang);
            }

            // A namespace qualifier (`Module1.Foo`, `VBA.Abs`, `VBA.Math.Abs`) — resolved before treating the
            // leading part as a value, but a same-named variable shadows it (VB6 precedence).
            if (membersCall.iCS_S_VariableOrProcedureCall() is { } leadPart
                // Only whether there is one, as a statement's qualifier asks: it must not make a form's instance (#822).
                && (interpreter.EnumIsQualifier(leadPart.GetText(), env, currentModule)
                    || !interpreter.ExecutionContext.TryInspectVariable(env, leadPart.GetText(), out _))
                && interpreter.TryResolveQualifier(leadPart.GetText(), currentModule, out var qualifier))
            {
                return await ResolveQualifiedMemberValue(qualifier, membersCall.iCS_S_MemberCall(), ctx);
            }

            // A leading dot (`.Member`) has no leading part — resolve against the innermost With target.
            Vb6Value variable;
            IReadOnlyList<VBArray>? through = null;
            if (membersCall.iCS_S_VariableOrProcedureCall() is { } varOrProCall)
            {
                if (captureReference is not null && (varOrProCall.typeHint() is not null
                    || varOrProCall.dictionaryCallStmt() is not null
                    || !TryGetMemberArgSlot(varOrProCall.ambiguousIdentifier().CachedText(), out _)))
                    captureReference = null;
                variable = await EvaluateValueFast(varOrProCall);
            }
            else if (membersCall.iCS_S_ProcedureOrArrayCall() is { } leadProcOrArray)
            {
                if (captureReference is not null && IsUdtArrayElement(leadProcOrArray))
                    (variable, through) = await ReadUdtArrayLead(leadProcOrArray);
                else
                {
                    captureReference = null;
                    // `Command1(i).Caption` — the lead is an indexed call (a control-array element or an array); resolve
                    // it to the element value, then read the member off it below.
                    variable = (Vb6Value)(await EvaluateProcedureOrArrayCall(leadProcOrArray))!;
                }
            }
            else if (membersCall.iCS_S_DictionaryCall() is { } withBangLead)
            {
                captureReference = null;
                variable = await ReadWithBang(withBangLead);
            }
            else
                variable = withTargets.Count > 0   // the With holds the arrays its own target is in
                    ? withTargets.Peek()
                    : throw new VBRunTimeException(ctx, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);

            // Every member in the chain, folded left to right. `a.b.c` is `a`, then `b` on that, then `c` on
            // that — each step a lookup on a value that exists by the time it is needed, which is execution
            // rather than analysis. Object chains used to stop at one dot. (#173)
            if (captureReference is not null && variable.Value is VbUdt)
                return await GetUdtField(variable, membersCall.iCS_S_MemberCall(), ctx, captureReference, through);
            return await ResolveMemberChain(variable, membersCall.iCS_S_MemberCall(), 0, ctx);
        }
        else if (ctx.iCS_S_ProcedureOrArrayCall() is { } procOrArrayCall)
        {
            if (procOrArrayCall.dictionaryCallTail() is { } tail)
            {
                var target = ValueOf(await EvaluateProcedureOrArrayCall(procOrArrayCall), procOrArrayCall);
                return await ReadBangChain(target, procOrArrayCall.dictionaryCallStmt(), tail);
            }
            return await EvaluateProcedureOrArrayCall(procOrArrayCall);
        }
        // `!key` alone, inside `With c` (measured, #1471).
        else if (ctx.iCS_S_DictionaryCall() is { } withBang)
        {
            return await ReadWithBang(withBang);
        }
        else
        {
            throw new NotImplementedException($"{ctx} is not supported");
        }
    }

    private static bool IsDeclarationExpression(IParseTree node)
    {
        for (var parent = node.Parent; parent is not null and not VB6Parser.BlockStmtContext; parent = parent.Parent)
        {
            if (parent is VB6Parser.ConstSubStmtContext or VB6Parser.EnumerationStmt_ConstantContext
                or VB6Parser.VariableSubStmtContext or VB6Parser.TypeStmt_ElementContext or VB6Parser.ArgDefaultValueContext)
                return true;
        }
        return false;
    }

    private bool TryGetMemberArgSlot(string name, out int slot)
    {
        var state = interpreter.ExecutionContext.State;
        return env.TryGetVariableLocation(name, out slot) && !env.ByValParameters.Contains(name)
            && !env.VariantParameters.Contains(name) && !state.IsParamArray(slot)
            && !state.IsVariant(slot) && !state.IsConstant(slot) && !state.IsReadOnly(slot);
    }

    private static bool IsSingleArrayIndex(VB6Parser.ICS_S_ProcedureOrArrayCallContext call) =>
        call.ambiguousIdentifier() is not null && call.dictionaryCallStmt() is null
        && ParenGroups(call) is [not null];

    private bool IsUdtArrayElement(VB6Parser.ICS_S_ProcedureOrArrayCallContext call) =>
        IsSingleArrayIndex(call)
        && TryGetMemberArgSlot(call.ambiguousIdentifier().CachedText(), out var slot)
        && interpreter.ExecutionContext.State.TryRead(slot, out var holder)
        && holder.Value is VBArray { ElementType: var type } && type == Vb6Value.ValueType.UserDefinedType;

    private async Task<(Vb6Value Value, IReadOnlyList<VBArray> Through)> ReadUdtArrayLead(
        VB6Parser.ICS_S_ProcedureOrArrayCallContext call, Action<IByRefTarget>? captureElement = null)
    {
        VBArray? array = null;
        var value = ValueOf(await EvaluateCallOrElement(call, call.argsCall(0), null, element =>
        {
            array = element.Array;
            captureElement?.Invoke(element);
        }), call);
        return (value, array is null ? [] : [array]);
    }

    private async Task<Vb6Value> ReadBangChain(Vb6Value target, VB6Parser.DictionaryCallStmtContext first,
        VB6Parser.DictionaryCallTailContext? tail)
    {
        var value = await Bang(target, first);
        if (tail is null)
            return value;
        foreach (var bang in tail.dictionaryCallStmt())
            value = await Bang(value, bang);
        if (tail.argsCall() is { } args)
            value = await IndexResult(value, await EvaluateDefaultMemberArgs(args), tail);
        return value;
    }

    // A members call's value, as ResolveImplicitCall gives it, for one that ends in `!name`.
    private async Task<Vb6Value> ResolveImplicitCallWithoutBang(VB6Parser.ImplicitCallStmt_InStmtContext ctx, VB6Parser.ICS_S_MembersCallContext membersCall)
    {
        if (membersCall.iCS_S_VariableOrProcedureCall() is { } leadPart
            && (interpreter.EnumIsQualifier(leadPart.GetText(), env, currentModule)
                    || !interpreter.ExecutionContext.TryInspectVariable(env, leadPart.GetText(), out _))
            && interpreter.TryResolveQualifier(leadPart.GetText(), currentModule, out _))
            throw new NotImplementedException($"`{ctx.GetText()}` is supported only on a Collection");
        return await ResolveMemberChain(await MembersLead(membersCall), membersCall.iCS_S_MemberCall(), 0, ctx);
    }

    // What a members call's first member is read on: its leading part's value, or the innermost With's object.
    private async Task<Vb6Value> MembersLead(VB6Parser.ICS_S_MembersCallContext membersCall)
    {
        if (membersCall.iCS_S_VariableOrProcedureCall() is { } varOrProCall)
            return await EvaluateValueFast(varOrProCall);
        if (membersCall.iCS_S_ProcedureOrArrayCall() is { } leadProcOrArray)
            return (Vb6Value)(await EvaluateProcedureOrArrayCall(leadProcOrArray))!;
        if (membersCall.iCS_S_DictionaryCall() is { } withBangLead)
            return await ReadWithBang(withBangLead);
        return withTargets.Count > 0
            ? withTargets.Peek()
            : throw new VBRunTimeException(membersCall, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
    }

    /// <summary>
    /// The object a members call's LAST member is read on, <c>Form2</c> in <c>Form2.Text1(1)</c>, which Load and Unload
    /// look for a control array on (#7852). Null when a module or library qualifies that member directly, so there is no object.
    /// </summary>
    internal async Task<Vb6Value?> HolderOfLastMember(VB6Parser.ICS_S_MembersCallContext membersCall)
    {
        var before = membersCall.iCS_S_MemberCall()[..^1];
        if (membersCall.iCS_S_VariableOrProcedureCall() is { } leadPart
            && (interpreter.EnumIsQualifier(leadPart.GetText(), env, currentModule)
                || !interpreter.ExecutionContext.TryInspectVariable(env, leadPart.GetText(), out _))
            && interpreter.TryResolveQualifier(leadPart.GetText(), currentModule, out var qualifier))
            return before.Length == 0 ? null : await ResolveQualifiedMemberValue(qualifier, before, membersCall) as Vb6Value?;
        return await ResolveMemberChain(await MembersLead(membersCall), before, 0, membersCall);
    }

    /// <summary>The control array a form or UserControl instance has under a name, without reading any of its elements: a
    /// Load's doesn't exist yet. Reading the array loads the form, as reading a control does.</summary>
    internal async Task<ControlArrayGroup?> ControlArrayOf(Vb6Value holder, string name, Antlr4.Runtime.ParserRuleContext ctx)
    {
        if (holder.Value is not VbObject instance
            || instance.ClassDef is not ({ Kind: InterpreterModuleKind.Form } or { HostedControl: true }))
            return null;
        PlacedUserControlMembers.RefuseUnexposedMember(holder, instance, currentModule, env.Instance, name,
            PlacedUserControlMembers.Access.Read, ctx);
        return (await interpreter.ReadVariable(instance.InstanceEnv, name)).Value.Value as ControlArrayGroup;
    }

    /// <summary>
    /// <c>x!name</c>: the default member of <c>x</c>, given the name as a String, which on a Collection is its item by key,
    /// <c>c!key</c> as <c>c("key")</c> and <c>c![key]</c> the same (measured, #1471). On a form it is Controls' Item
    /// (measured, #2066). Other objects are refused.
    /// </summary>
    internal async Task<Vb6Value> Bang(Vb6Value target, VB6Parser.DictionaryCallStmtContext bang)
    {
        var key = BangKey(bang);
        var value = target.Value switch
        {
            VbCollection items => items.Default([new Vb6Value(key)]),
            ImageListImages images => images.Item(new Vb6Value(key)),
            // A Controls collection's item is a Variant, as its default and Item reads are: late through it (#7539).
            FormControls controls => controls.ReadItem([new Vb6Value(key)]),
            VBUserControl.RootObject { Owner.Context.FormInstance: { } own } => FormMembers.ReadControlsItem(own, [new Vb6Value(key)]),
            // Forms has no keys, so `Forms!Form1` is 13 (measured, #2496).
            VbForms forms => forms.Item([new Vb6Value(key)]),
            VbObject { ClassDef.Kind: InterpreterModuleKind.Form } form =>
                await interpreter.Loading((Form: form, Key: key),
                    static s => FormMembers.ControlsItem(s.Form, [new Vb6Value(s.Key)])),
            null when target.Type == Vb6Value.ValueType.Object
                => throw new VBRunTimeException(bang, VBStandardError.ObjectVariableOrWithBlockVariableNotSet),
            _ when NoObjectHeld(target) is { } none => throw new VBRunTimeException(bang, none),
            _ => throw new NotImplementedException($"`!{key}` is supported only on a Collection and a form's Controls"),
        };
        if (target.Value is VbObject formObject)
        {
            if (IsLateBoundMemberRead(target) || string.Equals(target.DeclaredAs, "Form", StringComparison.OrdinalIgnoreCase))
                value = value.AsVariant();
            else if (formObject.InstanceEnv.TryGetVariableLocation(key, out var slot)
                && interpreter.ExecutionContext.State.HasSpecificReadView(slot))
                value = value.WithSpecificReadView();
        }
        if (bang.argsCall() is not { } args)
            return value;
        if (value.Value is not ControlArrayGroup group)
            return await IndexResult(value, await EvaluateCallArgs(args), bang);
        var indices = await EvaluateCallArgs(args);
        if (indices.Count != 1)
            throw new VBRunTimeException(bang, VBStandardError.SubscriptOutOfRange);
        var element = ReadControlArrayElement(group, indices[0], bang);
        return IsLateBoundMemberRead(value) ? element.AsVariant() : element;
    }

    // `!key` inside a With, which goes on like any other expression: `!key.Member`, `!key!other`, `!key(1)` (measured, #1471, #6604, #8821).
    internal Task<Vb6Value> ReadWithBang(VB6Parser.ICS_S_DictionaryCallContext bang) => ReadBangChain(withTargets.TryPeek(out var target) ? target
        : throw new VBRunTimeException(bang, VBStandardError.ObjectVariableOrWithBlockVariableNotSet), bang.dictionaryCallStmt(), bang.dictionaryCallTail());

    /// <summary>The name after <c>!</c>, as the String the default member is given: <c>![a key]</c> without its brackets.</summary>
    internal static string BangKey(VB6Parser.DictionaryCallStmtContext bang)
    {
        var raw = bang.BRACKETED_BANG_KEY();
        var identifier = bang.ambiguousIdentifier();
        var key = raw?.GetText()[1..] ?? identifier.CachedText();
        if (bang.typeHint() != null)
            throw new NotImplementedException($"A type character after `!{key}` is not implemented (#742)");
        if (key.Length < 2 || key[0] != '[' || key[^1] != ']')
            return key;
        var text = key[1..^1];
        if (text.Contains('['))
            throw new VBCompileErrorException("Syntax error");
        if (!text.Contains('\t'))
            return text;
        if (raw is not null)
            return SourceLiteralText.ExpandTabs(raw.Symbol)[2..^1];
        var expanded = new System.Text.StringBuilder(text.Length);
        for (var i = 1; i < identifier.ChildCount - 1; i++)
        {
            var child = identifier.GetChild(i);
            expanded.Append(child is ITerminalNode terminal ? SourceLiteralText.ExpandTabs(terminal.Symbol) : child.GetText());
        }
        return expanded.ToString();
    }

    internal const string TypeCharacterMismatch = "Type-declaration character does not match declared data type";

    // A character on a call to the program's own Function, `F&()` for `Function F%()`, must be the one its return type is
    // declared by: a mismatch, or one on a Variant Function, is VB6's compile error (measured, #740).
    internal static void RefuseMismatchedCharacter(ProcedureInfo procedure, VB6Parser.TypeHintContext hint)
    {
        if (hint.LONGLONGCHAR() != null && (procedure.ReturnsVariant || procedure.ReturnType != Vb6Value.ValueType.LongLong))
            throw new NotImplementedException("A LongLong character on a name of another type is unmeasured (#1548)");
        if (procedure.ReturnsVariant || procedure.ReturnType != BaseTypeMapper.Map(hint))
            throw new VBCompileErrorException(TypeCharacterMismatch);
    }

    // A variable, a constant or an Enum member read through a type character, `s$`, `i%`, `a%(1)` (#742): the character is a
    // check, not a conversion. The name is read as it would be without it, and its type must be the character's: the declared
    // one, a Const's value's, an Enum member's Long, a declared array's element type. A Variant, an object, a Byte, a Boolean
    // and a Date take no character, so a read of one through any character is VB6's compile error (measured,
    // docs/vb6-fidelity-oracle/a-name-read-with-a-type-character.md).
    internal void RefuseMismatchedVariableCharacter(int location, Vb6Value value, VB6Parser.TypeHintContext hint)
        => RefuseMismatchedStorageCharacter(CharacterTypeOf(location, value), hint);

    internal static void RefuseMismatchedStorageCharacter(Vb6Value.ValueType? type, VB6Parser.TypeHintContext hint)
    {
        if (hint.LONGLONGCHAR() != null && type != Vb6Value.ValueType.LongLong)
            throw new NotImplementedException("A LongLong character on a name of another type is unmeasured (#1548)");
        if (type != BaseTypeMapper.Map(hint))
            throw new VBCompileErrorException(TypeCharacterMismatch);
    }

    private void RefuseMismatchedVariableCharacter(int location, Vb6Value value, Vb6Value.ValueType characterType)
    {
        if (CharacterTypeOf(location, value) != characterType)
            throw new VBCompileErrorException(TypeCharacterMismatch);
    }

    private Vb6Value.ValueType? CharacterTypeOf(int location, Vb6Value value)
    {
        var state = interpreter.ExecutionContext.State;
        if (state.IsVariant(location))
            return null;
        if (state.IsConstant(location) || state.IsReadOnly(location))
            return value.Type;
        if (value.Type.IsArray && value.Value is VBArray array)
            return array.ElementType;
        return state.DeclaredTypeOf(location);
    }

    // No procedure, intrinsic, constant, member of the form or of the library has the name, so a read through a character
    // declares it, as an assignment through one would.
    private bool NothingClaims(string name)
        => !FormMembers.TryBare(interpreter.ExecutionContext, env, name, out _, out _)
           && !interpreter.BuiltIns.TryGetBuiltInConstant(name, out _)
           && !interpreter.TryResolveProcedure(name, currentModule, out _, out _)
           && interpreter.GlobalMember(name) is null
           && !interpreter.EnumIsQualifier(name, env, currentModule)
           && !interpreter.TryResolveQualifier(name, currentModule, out _)
           && !VbIntrinsicNames.IsIntrinsic(name)
           && !name.Equals("Clipboard", StringComparison.OrdinalIgnoreCase);

    // The running function's own name, where it's written with arguments.
    private bool CallsItself(string name) =>
        string.Equals(env.ReturnName, name, StringComparison.OrdinalIgnoreCase) && interpreter.TryResolveProcedure(name, currentModule, out _, out _);

    // The name is the program's own Function, and no variable in scope hides it but the Function's own return slot, so that
    // `RI%(n - 1)` inside `RI%` is a recursive call.
    private bool CallsOwnFunction(string name)
        => interpreter.TryResolveProcedure(name, currentModule, out _, out var procedure) && procedure.IsFunction
           && (!env.TryGetVariableLocation(name, out _) || string.Equals(env.ReturnName, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The library's functions that have a <c>$</c> form, every one measured to compile and answer a String.</summary>
    private static readonly HashSet<string> DollarForms = new(StringComparer.OrdinalIgnoreCase)
    {
        "Chr", "ChrB", "ChrW", "Command", "CurDir", "Date", "Dir", "Environ", "Error", "Format", "Hex", "Input", "InputB", "LCase", "Left", "LeftB", "LTrim", "Mid",
        "MidB", "Oct", "Right", "RightB", "RTrim", "Space", "Str", "String", "Time", "Trim", "UCase",
    };

    /// <summary>The <c>$</c> forms read with no parentheses, as a variable is: measured for each.</summary>
    private static readonly HashSet<string> BareDollarForms = new(StringComparer.OrdinalIgnoreCase) { "Command", "CurDir", "Date", "Dir", "Error", "Time" };

    /// <summary>The library functions read with no parentheses through their own type's character, measured for each.</summary>
    private static readonly Dictionary<string, string> BareTypedForms = new(StringComparer.OrdinalIgnoreCase)
    {
        ["FreeFile"] = "%", ["Rnd"] = "!", ["Timer"] = "!",
    };

    /// <summary>Library functions on which VB6 refuses a <c>$</c> at compile time (measured).</summary>
    private static readonly HashSet<string> DollarRefused = new(StringComparer.OrdinalIgnoreCase)
    {
        "Array", "Asc", "AscB", "AscW", "Choose", "DateAdd", "DatePart", "DateSerial", "EOF", "Filter", "FreeFile", "IIf", "InStrRev", "IsNumeric", "Now",
        "Partition", "RGB", "Rnd", "Round", "Shell", "Split", "Sqr", "Switch", "Timer", "Val", "VarType", "Year",
    };

    /// <summary>Library functions on which VB6 ignores a <c>$</c>, the result keeping its usual type (measured).</summary>
    private static readonly HashSet<string> DollarIgnored = new(StringComparer.OrdinalIgnoreCase)
    {
        "Abs", "CDate", "CDbl", "CInt", "CLng", "CVar", "Fix", "InStr", "InStrB", "Int", "Len", "LenB", "Sgn", "StrComp", "UBound",
        // These give a String without the character too.
        "CStr", "FormatCurrency", "FormatDateTime", "FormatNumber", "FormatPercent", "GetSetting", "InputBox", "Join", "MonthName", "Replace", "StrReverse",
        "TypeName", "WeekdayName",
    };

    /// <summary>Resolve a parenthesised call on an identifier — a control-array element (<c>Command1(i)</c>), a
    /// local array element (<c>arr(i)</c>), a user Function, or an intrinsic — as a VALUE. Shared by expression
    /// position and the leading part of a member chain (<c>Command1(i).Caption</c>).</summary>
    public async Task<object?> EvaluateProcedureOrArrayCall(VB6Parser.ICS_S_ProcedureOrArrayCallContext procOrArrayCall)
    {
        var groups = ParenGroups(procOrArrayCall);
        object? value;
        if (groups.Count <= 1)
            value = await EvaluateCallOrElement(procOrArrayCall, groups.Count == 1 ? groups[0] : null);
        else
        {
            var later = new LaterGroups(this, groups, procOrArrayCall);
            var whole = await EvaluateCallOrElement(procOrArrayCall, groups[0], later.Evaluate) as Vb6Value?
                ?? throw new NotImplementedException($"indexing {procOrArrayCall.GetText()} is not implemented (#1476)");
            value = await IndexAll(whole, await later.Values(), procOrArrayCall);
        }
        return procOrArrayCall.dictionaryCallTail() is null
            && procOrArrayCall.dictionaryCallStmt() is { } bang
            ? await Bang(ValueOf(value, procOrArrayCall), bang)
            : value;
    }

    /// <summary>
    /// Each parenthesised group of a call or index, in order, an empty <c>()</c> as null: <c>T3()(1)</c> is two groups, the
    /// first empty. The grammar gives an argsCall only to a group with something in it, so argsCall() alone cannot tell
    /// <c>T3()(1)</c>, the result of T3 indexed, from <c>T3(1)</c>.
    /// </summary>
    internal static List<VB6Parser.ArgsCallContext?> ParenGroups(VB6Parser.ICS_S_ProcedureOrArrayCallContext call)
    {
        var groups = new List<VB6Parser.ArgsCallContext?>();
        VB6Parser.ArgsCallContext? current = null;
        var open = false;
        foreach (var child in call.children ?? [])
        {
            if (child is ITerminalNode { Symbol.Type: VB6Parser.LPAREN })
            {
                open = true;
                current = null;
            }
            else if (open && child is VB6Parser.ArgsCallContext group)
                current = group;
            else if (open && child is ITerminalNode { Symbol.Type: VB6Parser.RPAREN })
            {
                groups.Add(current);
                open = false;
            }
        }
        return groups;
    }

    /// <summary>
    /// The index groups after the first, <c>Split(s)(0)</c> and <c>a(1)(0)</c> (#1476), evaluated once: the last group first,
    /// each group's subscripts left to right. VB6 evaluates them after all but the last of the first group's arguments or
    /// subscripts, then that last one (measured: <c>F2(a1, a2)(i1)(i2)</c> is a1, i2, i1, a2, and <c>a(i1)(i2)(i3)</c> is i3,
    /// i2, i1), which the argument loops do by calling <see cref="Evaluate"/> before their last.
    /// </summary>
    internal sealed class LaterGroups(ExpressionExecutor executor, IReadOnlyList<VB6Parser.ArgsCallContext?> groups,
        Antlr4.Runtime.ParserRuleContext ctx)
    {
        private List<Vb6Value>[]? values;

        public async Task Evaluate()
        {
            if (values is not null)
                return;
            var evaluated = new List<Vb6Value>[groups.Count - 1];
            for (var g = groups.Count - 1; g >= 1; g--)
                evaluated[g - 1] = groups[g] is { } group
                    ? await executor.EvaluateDefaultMemberArgs(group)
                    : throw new NotImplementedException($"an empty index group, as in {ctx.GetText()}, is not implemented (#1476)");
            values = evaluated;
        }

        public async Task<List<Vb6Value>[]> Values()
        {
            await Evaluate();
            return values!;
        }
    }

    internal ValueTask<Vb6Value> ReadArrayElement(VBArray array, IReadOnlyList<int> index) =>
        interpreter.Loading((Array: array, Index: index), static s => s.Array.ReadValue(s.Index));

    private async Task<Vb6Value> IndexAll(Vb6Value value, IEnumerable<List<Vb6Value>> groups, Antlr4.Runtime.ParserRuleContext ctx)
    {
        foreach (var group in groups)
            value = await IndexResult(value, group, ctx);
        return value;
    }

    /// <summary>
    /// A value indexed as VB6 indexes a call's result (measured, #1476):
    /// <list type="bullet">
    /// <item>An array gives its element, and 9 out of range or for the wrong number of subscripts.</item>
    /// <item>A Collection gives its Item.</item>
    /// <item>A typed scalar, such as a Function's <c>As Integer</c> result, does not compile: "Type mismatch". A Variant
    /// holding a scalar is 13 at run time.</item>
    /// </list>
    /// An object's own default member is #174's, and Nothing is unmeasured: both are refused.
    /// </summary>
    internal async Task<Vb6Value> IndexResult(Vb6Value value, IReadOnlyList<Vb6Value> indices, Antlr4.Runtime.ParserRuleContext ctx)
    {
        // Indexing a Controls lookup's result also keeps its late binding (#7539).
        if (IsLateBoundMemberRead(value) && value.Value is ControlArrayGroup group && indices.Count == 1)
            return ReadControlArrayElement(group, indices[0], ctx).AsVariant();
        if (value.Value is VBArray array)
        {
            try
            {
                return ElementAsRead(value, array, await ReadArrayElement(array, Subscripts(indices)));
            }
            catch (IndexOutOfRangeException)
            {
                throw new VBRunTimeException(ctx, VBStandardError.SubscriptOutOfRange);
            }
        }
        if (value.Value is IListViewCollection listItems)
            return listItems.Item(indices);
        if (value.Value is Components.InBox.TabStripTabs tabs)
        {
            if (indices.Count != 1)
                throw AvaloniaInterop.TabStripMembers.Refused("Tabs index arguments");
            return tabs.Item(indices[0]);
        }
        if (value.Value is ToolbarItems toolbarItems)
            return toolbarItems.Item(indices);
        if (value.Value is StatusBarPanels panels)
            return new Vb6Value(panels.Item(indices));
        if (value.Value is Components.InBox.TreeNodes nodes)
            return nodes.Default(indices);
        if (value.Value is VbCollection items)
            return items.Default(indices);
        if (value.Value is ImageListImages images)
            return images.Item(indices[0]);
        if (value.Value is ImageComboItems)
            return ImageComboItem(value, indices);
        if (value.Value is VbObject)
            return await interpreter.CallDefaultMember(value, CallArgumentValues.ToIndexArgs(indices), ctx, stmtFrames, this);
        if (IsNothing(value))   // measured, #8230
            throw new VBRunTimeException(ctx, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        if (value.Type == Vb6Value.ValueType.Object)
            throw new NotImplementedException(
                $"indexing an object, as in {ctx.GetText()}, reads its default member, which is not implemented (#174)");
        if (value.HasFixedType)
            throw new VBCompileErrorException("Type mismatch");
        throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch);
    }

    private static bool IsNothing(Vb6Value value) =>
        value.Type == Vb6Value.ValueType.Nothing || value.Type == Vb6Value.ValueType.Object && value.Value is null;

    /// <summary>
    /// An index given late-bound to a member that takes none goes to the object it gives, for that object's default member. Nothing is
    /// 438, and anything that isn't an object 451, an array included (measured, #8230).
    /// </summary>
    internal async Task<Vb6Value> IndexLateBound(Vb6Value held, List<Vb6Value> indexes, Antlr4.Runtime.ParserRuleContext ctx)
    {
        if (IsNothing(held))
            throw new VBRunTimeException(ctx, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        if (held.Value is VBArray || VbNumeric.IsDeclarableScalar(held.Type) || held.IsNull
            || held.Type == Vb6Value.ValueType.EmptyVariant || held.Type == Vb6Value.ValueType.Error || held.Type == Vb6Value.ValueType.Decimal)
            throw new VBRunTimeException(ctx, VBStandardError.ObjectNotACollection);
        try { return await IndexResult(held.AsVariant(), indexes, ctx); }
        catch (VBCompileErrorException refused) when (held.Value is VbCollection && VbCollection.LateBound(refused, "Item") is { } error)
        {
            throw error;
        }
    }

    // Reuse the argument awaiter and keep control-specific result locals off recursive frames (#2827).
    private static Vb6Value ImageComboItem(Vb6Value value, IReadOnlyList<Vb6Value> indices) =>
        new(((ImageComboItems)value.Value!).Item(indices[0]));

    private static Vb6Value ImageCollectionItem(Vb6Value value, IReadOnlyList<Vb6Value> indices) =>
        value.Value is ImageListImages images ? images.Item(indices[0]) : ImageComboItem(value, indices);

    private static Vb6Value MonthViewVisibleDay(Vb6Value value, IReadOnlyList<Vb6Value> indexes)
    {
        if (indexes.Count != 1) throw VBMonthView.Pending("VisibleDays argument count");
        return ((VBMonthView)value.Value!).VisibleDay(indexes[0]);
    }

    // A procedure with no parameters, given arguments, is called with none and its result indexed with them, where it
    // returns a Variant or an object: `F(1)` is `F()(1)`, including a project class (#4606) or Collection (#1476).
    // A typed scalar return given arguments does not compile (#741).
    // Late-bound, any Function or Property Get is run first, and 451 raised for a result that isn't an object (measured, #8230).
    private bool IndexesItsResult(ProcedureInfo procedure, VB6Parser.ArgsCallContext? args, bool lateBound = false) =>
        args is { } given && given.argCall().Length > 0 && procedure.Parameters.Count == 0
        && (lateBound ? procedure.IsFunction && !HasNamed(given)
            : procedure.ReturnsVariant || procedure.ReturnsObject
                || interpreter.ProjectClassFor(procedure.ReturnUdtTypeName ?? "") is not null);

    private static bool HasNamed(VB6Parser.ArgsCallContext args)
    {
        foreach (var arg in args.argCall())
            if (arg.valueStmt() is VB6Parser.VsAssignContext) return true;
        return false;
    }

    // TE_01, TE_02 and #7582: two positional arguments pass over a standard module's parameterless
    // Function Left() As String. Bare Left still calls the module's function. VB6 measured the other names separately.
    private static bool PassesOverProjectLeft(string name, ModuleInfo owner, ProcedureInfo procedure, VB6Parser.ArgsCallContext? args) =>
        name.Equals("Left", StringComparison.OrdinalIgnoreCase) && owner.Kind == InterpreterModuleKind.Standard
        && procedure is { Parameters.Count: 0, Declaration: VB6Parser.FunctionStmtContext declaration }
        && procedure.ReturnType == Vb6Value.ValueType.String && declaration.asTypeClause() is not null
        && ArgSlots(args) is [{ } first, { } second]
        && first.valueStmt() is not VB6Parser.VsAssignContext && second.valueStmt() is not VB6Parser.VsAssignContext;

    // An array indexed straight from a Function's result gives a Variant, whatever its elements are declared as (#7539's D19, and #8838: `G()(0)` with
    // `G() As String()` and `As Long()`).
    private static Vb6Value AsDirectFunctionIndex(ProcedureInfo procedure, Vb6Value result) =>
        procedure.Declaration is VB6Parser.FunctionStmtContext ? AsDirectlyIndexed(result) : result;

    // `Split(t)(0)`, `Filter(a, "x")(0)` and `Array(l)(0)`: an element read straight from the result is a Variant (measured, #8838).
    private static Vb6Value AsDirectlyIndexed(Vb6Value result) => result.Value is VBArray ? result.AsVariant() : result;

    /// <summary>
    /// What an index on a variable raises when it holds neither an array nor an object (measured, #8052): 91 for Nothing, and 13
    /// for Empty, Null, a missing argument, a number or a String. Null where it holds something with an answer of its own.
    /// </summary>
    internal static VBStandardError? IndexError(Vb6Value held)
    {
        if (held.Type == Vb6Value.ValueType.Nothing || held.Type == Vb6Value.ValueType.Object && held.Value is null)
            return VBStandardError.ObjectVariableOrWithBlockVariableNotSet;
        return held.Type.IsArray || held.Type == Vb6Value.ValueType.Object || held.Type == Vb6Value.ValueType.Control
            || held.Type == Vb6Value.ValueType.CSharpProxyObject || held.Type == Vb6Value.ValueType.UserDefinedType
            ? null : VBStandardError.TypeMismatch;
    }

    /// <summary>Whether a module's own name is a variable that isn't declared with a scalar type, so that an index goes to what it holds.</summary>
    internal bool TakesIndex(ExecutionEnvironment scope, string name) =>
        scope.TryGetOwnVariableLocation(name, out var slot) && interpreter.ExecutionContext.State is var state
        && !state.IsConstant(slot) && !state.IsReadOnly(slot)
        && !(state.DeclaredTypeOf(slot) is { } declared && VbNumeric.IsDeclarableScalar(declared));

    // The call or element of `name(first group)`, with no later index groups: EvaluateProcedureOrArrayCall's single group.
    internal Task<object?> EvaluateCallOrElement(VB6Parser.ICS_S_ProcedureOrArrayCallContext procOrArrayCall,
        VB6Parser.ArgsCallContext? argsCtx, Func<Task>? beforeLast = null) =>
        EvaluateCallOrElement(procOrArrayCall, argsCtx, beforeLast, null);

    private async Task<object?> EvaluateCallOrElement(VB6Parser.ICS_S_ProcedureOrArrayCallContext procOrArrayCall,
        VB6Parser.ArgsCallContext? argsCtx, Func<Task>? beforeLast, Action<ArrayElementRef>? captureElement)
    {
        if (procOrArrayCall.ambiguousIdentifier() == null)
            throw new NotImplementedException($"only proc call supportedhere");

        // A type-declaration character on the call (#742). `$` is the one a program reaches first, the library's string
        // functions written `Trim$` and `Left$` (#1071). The name is looked up without it by the ordinary search, and the
        // `$` is then checked against what was found (measured, docs/vb6-fidelity-oracle/a-type-character-on-a-name-the-program-also-declares-left-beside-a-user-left.md). The other characters
        // are checked against the program's own Function's return type (measured, #740), or an array's element type, `a%(1)`
        // (measured, #742), and still stop the run on anything else.
        var name = procOrArrayCall.ambiguousIdentifier().CachedText();
        var dollar = false;
        VB6Parser.TypeHintContext? ownHint = null, variableHint = null;
        if (procOrArrayCall.typeHint() is { } hint)
        {
            if (hint.GetText() == "$")
                dollar = true;
            else if (CallsOwnFunction(name))
                ownHint = hint;
            else if (env.TryGetVariableLocation(name, out _))
                variableHint = hint;
            else
                throw new NotImplementedException($"the type-declaration character {hint.GetText()} on a call is not implemented (#742)");
        }

        // A control array indexed by element (`Command1(i)`) — the shared name resolves to a ControlArrayGroup
        // value; return the element control. A missing element is Err 340 (oracle-verified against vb6.exe).
        // Inside a function its own name with arguments is a call, whatever its result already holds: only the bare name is the result (measured, #8453).
        // `F(2).l = 7` in a Function As T1() names its result's element, as `F(2) = 7` does. On the right, as in `r = F(2).l`, it calls.
        var callsItself = CallsItself(name)
            && procOrArrayCall.Parent is not VB6Parser.ICS_S_MembersCallContext { Parent.Parent: VB6Parser.LetStmtContext or VB6Parser.SetStmtContext };
        if (!interpreter.TryReadNow(env, name, out var named, out var maybeGroup, out var namedNeed))
            (named, maybeGroup) = await interpreter.ReadVariableAfter(env, name, namedNeed!);
        named &= !callsItself;
        if (named && argsCtx is null && ParenGroups(procOrArrayCall).Count > 0
            && !string.Equals(env.ReturnName, name, StringComparison.OrdinalIgnoreCase)
            && env.TryGetVariableLocation(name, out var wholeArrayLocation))
        {
            if (interpreter.ExecutionContext.State.IsDeclaredArray(wholeArrayLocation)
                && !env.VariantParameters.Contains(name))
            {
                // Empty parentheses name the declared array itself, retaining its caller slot for ByRef (#2474).
                if (procOrArrayCall.typeHint() is { } arrayHint)
                    RefuseMismatchedVariableCharacter(wholeArrayLocation, maybeGroup, arrayHint);
                return maybeGroup;
            }
            // A parameter that's a Variant: an element without an index, whatever it holds (measured, #8914).
            if (env.VariantParameters.Contains(name) && !env.ObjectParameters.Contains(name))
                throw new VBRunTimeException(VBStandardError.SubscriptOutOfRange);
            // In an Object they call the default member (measured, #8914).
            if (env.ObjectParameters.Contains(name) && maybeGroup.Type == Vb6Value.ValueType.Object && maybeGroup.Value is null)
                throw new VBRunTimeException(VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
            if (interpreter.ExecutionContext.State.IsVariant(wholeArrayLocation) && !env.VariantParameters.Contains(name))
                throw new VBCompileErrorException("Expected Sub, Function, or Property");
        }
        if (variableHint is not null && !maybeGroup.Type.IsArray)
            throw new NotImplementedException($"`{name}{variableHint.GetText()}(…)` is not implemented: {name} is not an array (#742)");
        if (named && maybeGroup.Value is Components.InBox.TabStripTabs tabs)
        {
            var indices = await EvaluateCallArgs(argsCtx);
            if (indices.Count != 1)
                throw AvaloniaInterop.TabStripMembers.Refused("Tabs index arguments");
            return tabs.Item(indices[0]);
        }
        // A Collection's default member, Item: `c(1)` and `c("key")` (#1471). `c(1)(2)` indexes the Item (#1476).
        if (named && maybeGroup.Value is IListViewCollection heldItems)
            return heldItems.Item(await EvaluateCallArgs(argsCtx));
        if (named && maybeGroup.Value is ToolbarItems toolbarItems)
            return toolbarItems.Item(await EvaluateCallArgs(argsCtx));
        if (named && maybeGroup.Value is Components.InBox.TreeNodes nodes)
        {
            if (dollar) throw new NotImplementedException();
            return nodes.Default(await EvaluateCallArgs(argsCtx));
        }
        if (named && maybeGroup.Value is VbCollection items)
        {
            if (dollar)
                throw new NotImplementedException($"{name}$ on a Collection is not implemented (#742)");
            return await AsBound(maybeGroup, "Item", async () => items.Default(await EvaluateMemberArgs(maybeGroup, "Item", argsCtx)));
        }
        if (named && maybeGroup.Value is StatusBarPanels panels)
            return new Vb6Value(panels.Item(await EvaluateCallArgs(argsCtx)));
        if (named && maybeGroup.Value is ImageListImages or ImageComboItems)
            return ImageCollectionItem(maybeGroup, await EvaluateCallArgs(argsCtx));
        // A form's Controls held in a variable, `o(1)` (#1060).
        if (named && maybeGroup.Value is FormControls heldControls)
        {
            if (dollar)
                throw new NotImplementedException($"{name}$ on a form's Controls is not implemented (#742)");
            return heldControls.ReadItem(await EvaluateCallArgs(argsCtx));
        }
        // Forms held in a variable, `o(0)` (#2496).
        if (named && maybeGroup.Value is VbForms heldForms)
        {
            if (dollar)
                throw new NotImplementedException($"{name}$ on Forms is not implemented (#742)");
            return heldForms.Item(await EvaluateCallArgs(argsCtx));
        }
        if (named && !dollar && maybeGroup.Value is VbPrinters heldPrinters)
            return heldPrinters.Item(await EvaluateCallArgs(argsCtx));
        // Indexing a variable declared As Collection that holds Nothing is 91 (measured, #1471).
        if (named && maybeGroup.Type == Vb6Value.ValueType.Object && maybeGroup.Value is null
            && maybeGroup.DeclaredAs is { } declaredAs && IsCollectionType(declaredAs))
        {
            await EvaluateCallArgs(argsCtx, beforeLast);   // the index first (measured, #8052)
            throw new VBRunTimeException(procOrArrayCall, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        }
        if (named && maybeGroup.Value is ControlArrayGroup group)
        {
            if (dollar)
                throw new NotImplementedException($"{name}$ on a control array is not implemented (#742)");
            var idxArgs = await EvaluateCallArgs(argsCtx);
            if (idxArgs.Count != 1)
                throw new VBRunTimeException(procOrArrayCall, VBStandardError.SubscriptOutOfRange);
            var element = ReadControlArrayElement(group, idxArgs[0], procOrArrayCall);
            return IsLateBoundMemberRead(maybeGroup) ? element.AsVariant() : element;
        }
        if (named && !string.Equals(env.ReturnName, name, StringComparison.OrdinalIgnoreCase)
            && (maybeGroup.Value is VbObject || maybeGroup.Value is null
                && interpreter.ProjectClassFor(maybeGroup.DeclaredAs ?? "") is not null
                || argsCtx is not null && !dollar && maybeGroup.Value is (Control or ICSharpProxy)
                && (!interpreter.IsProgramGlobal(env, name) || !interpreter.TryResolveProcedure(name, currentModule, out _, out _))))
            return await interpreter.CallDefaultMember(maybeGroup,
                await ResolveDefaultIndex(argsCtx, maybeGroup, let: false, beforeLast),
                procOrArrayCall, stmtFrames, this, fromVariable: argsCtx is not null && !dollar);

        // Resolution order (VB6): a local ARRAY variable → user procedure → intrinsic. A non-array
        // variable of the same name (e.g. a Function's own return slot) is not array-indexing — it falls
        // through so `Fact(n - 1)` inside `Fact` is a recursive call, and `Zero()` finds the Function.
        if (!callsItself && await interpreter.ReadVariable(env, name) is (true, var variable) && variable.Type.IsArray)
        {
            if (procOrArrayCall.typeHint() is { } elementHint)
            {
                if (!env.TryGetVariableLocation(name, out var arrayLocation))
                    throw new NotImplementedException($"{name}{elementHint.GetText()} on an array is not implemented (#742)");
                RefuseMismatchedVariableCharacter(arrayLocation, variable, elementHint);
            }
            if (variable.Value is not VBArray array)
                throw new VBCompileErrorException("Array expected");
            var indices = await EvaluateCallArgs(argsCtx, beforeLast);
            try
            {
                var subscripts = await ResolveSubscripts(indices);
                var element = ElementAsRead(variable, array, await ReadArrayElement(array, subscripts));
                captureElement?.Invoke(new(array, subscripts, variable.HeldAsVariant));
                return element;
            }
            catch (IndexOutOfRangeException)
            {
                throw new VBRunTimeException(procOrArrayCall, VBStandardError.SubscriptOutOfRange);
            }
        }
        // A declared scalar claims its name before the library does (#741). Variant and object slots keep
        // their indexing/default-member paths; the return slot must allow Fact(n - 1) inside Fact.
        if (argsCtx is not null && named && !string.Equals(env.ReturnName, name, StringComparison.OrdinalIgnoreCase)
            && !env.VariantParameters.Contains(name) && env.TryGetVariableLocation(name, out var scalarLocation)
            && interpreter.ExecutionContext.State.DeclaredTypeOf(scalarLocation) is { } scalarType
            && VbNumeric.IsDeclarableScalar(scalarType))
            throw new VBCompileErrorException("Expected array");
        // Any other variable claims its name too, once the index is worked out: a local `Hex` holding Nothing comes before
        // VBA's Hex (measured, #8052).
        if (argsCtx is not null && named && !string.Equals(env.ReturnName, name, StringComparison.OrdinalIgnoreCase)
            && env.TryGetVariableLocation(name, out _) && IndexError(maybeGroup) is { } indexError)
        {
            await EvaluateCallArgs(argsCtx, beforeLast);
            throw new VBRunTimeException(procOrArrayCall, indexError);
        }

        // In a form's own code, a member of the form (#995). A method is called: `TextWidth("abc")`. A property called with
        // arguments is VBA's function of the name only when the arguments fit it, `Left("abc", 1)`, and never a project
        // procedure's (measured). Any other is refused: VB6 gives "Wrong number of arguments" where the property's type
        // takes no index, and reaches a default member where it does (`Controls(0)`), which HexIDE has none of yet.
        if (FormMembers.TryBare(interpreter.ExecutionContext, env, name, out var form, out var formMember))
        {
            if (ownHint is not null)
                throw new NotImplementedException($"{name}{ownHint.GetText()} on a member of the form is not implemented (#742)");
            var formArgs = formMember.IsMethod
                ? await EvaluateMemberArgs(Vb6Value.NewObject(form), name, argsCtx)
                : await EvaluateCallArgs(argsCtx);
            // `Left$("abc", 1)` in a form's code is VBA's Left$, a String, as `Left("abc", 1)` is VBA's Left (measured).
            if (dollar && !FormMembers.CallIsVbas(name, formArgs.Count))
                throw new NotImplementedException($"{name}$ on a member of the form is not implemented (#742)");
            if (formMember.IsMethod)
                return await interpreter.Loading((Form: form, Name: name, Args: formArgs), static s => ReadFormMethod(s.Form, s.Name, s.Args));
            if (FormMembers.IsControls(name))
            {
                if (dollar)
                    throw new NotImplementedException($"{name}$ on a member of the form is not implemented (#742)");
                return await interpreter.Loading((Form: form, Args: formArgs), static s => FormMembers.ReadControlsItem(s.Form, s.Args));
            }
            if (form.UserControlHost is not null && name.Equals("ContainedControls", StringComparison.OrdinalIgnoreCase))
                return await IndexResult(FormMembers.Read(form, name), formArgs, procOrArrayCall);
            // `ActiveForm("Text1")` is one of that form's controls (measured, #9027).
            if (form.ClassDef.IsMdiForm && name.Equals("ActiveForm", StringComparison.OrdinalIgnoreCase))
                return await IndexResult(FormMembers.Read(form, name), formArgs, procOrArrayCall);
            if (FormMembers.CallIsVbas(name, formArgs.Count) && await EvaluateFunction(name, formArgs) is { } vbaResult)
                return dollar ? DollarResult(vbaResult, procOrArrayCall) : vbaResult;
            throw new NotImplementedException($"{form.ClassName}'s {name} with arguments is not implemented{FormMembers.TrackedBy(name)}");
        }
        if (interpreter.TryResolveProcedure(name, currentModule, out var owner, out var procedure)
            && (ownHint is not null || !PassesOverProjectLeft(name, owner, procedure, argsCtx)))
        {
            // The program's own Trim answers Trim$, and only a String Function matches the `$`: a Variant one, declared
            // with no As clause, is the mismatch (measured, TU_01 and TV_01).
            if (dollar && (procedure.ReturnType != Vb6Value.ValueType.String || procedure.ReturnsVariant))
                throw new VBCompileErrorException(TypeCharacterMismatch);
            if (ownHint is not null)
                RefuseMismatchedCharacter(procedure, ownHint);
            if (IndexesItsResult(procedure, argsCtx))
            {
                var index = await EvaluateDefaultMemberArgs(argsCtx, beforeLast);
                var whole = await interpreter.RunNamed(owner, procedure, [], env, stmtFrames)
                    ?? throw new VBSubOrFunctionNotDefinedException(name);
                return await IndexResult(AsDirectFunctionIndex(procedure, whole), index, procOrArrayCall);
            }
            var callArgs = await ResolveCallArgs(argsCtx, beforeLast, procedure.Parameters);
            if (await interpreter.RunNamed(owner, procedure, callArgs, env, stmtFrames) is { } fnResult)
                return beforeLast is not null ? AsDirectFunctionIndex(procedure, fnResult) : fnResult;
            throw new VBSubOrFunctionNotDefinedException(name); // a Sub used where a value is required
        }
        if (!dollar && interpreter.GlobalMember(name) is { } global)
            return await interpreter.CallLibraryMember(global, name, await EvaluateCallArgs(argsCtx))
                ?? throw new VBSubOrFunctionNotDefinedException(name);
        if (!dollar && name.Equals("CallByName", StringComparison.OrdinalIgnoreCase))
            return await interpreter.CallByName(await ResolveCallArgs(argsCtx), stmtFrames);
        // `Forms(i)`, where nothing the program declares claims the name: Forms' default member, Item (#2496).
        if (!dollar && interpreter.UnclaimedLibraryObject(name) is { Value: VbForms forms })
            return forms.Item(await EvaluateCallArgs(argsCtx));
        if (!dollar && interpreter.UnclaimedLibraryObject(name) is { Value: VbPrinters printers })
            return printers.Item(await EvaluateCallArgs(argsCtx));
        if (dollar && DollarRefused.Contains(name))
            throw new VBCompileErrorException(TypeCharacterMismatch);
        if (dollar && !DollarForms.Contains(name) && !DollarIgnored.Contains(name))
            throw new NotImplementedException($"{name}$ is not implemented: what VB6 does with a $ on {name} is not measured (#742)");
        // A library function's later index groups: before its one argument, `Split(t)(i)` being i then t, and after its two,
        // `Split(s, d)(i)` being s, d, i (measured, #1476). No rule fits both, so each count does as measured.
        if (beforeLast is not null && ArgSlots(argsCtx).Count <= 1)
            await beforeLast();
        var args = await EvaluateIntrinsicArgs(name, argsCtx);
        if (await EvaluateFunction(name, args) is { } builtInResult)
            return dollar && DollarForms.Contains(name) ? DollarResult(builtInResult, procOrArrayCall)
                : beforeLast is not null ? AsDirectlyIndexed(builtInResult) : builtInResult;

        throw interpreter.UnqualifiedProcedureNotFound(name);
    }

    // A `$` form is its plain form with the result made a String, so where the plain form passes a Null through, the `$`
    // form raises 94 (measured on all 23). The String is typed, where the plain form's is a Variant's: "9" from `Mid$` is
    // compared as text against `Case Is > 10` and takes the Case (measured for the fourteen that answer text, #1134).
    private static Vb6Value DollarResult(Vb6Value result, Antlr4.Runtime.ParserRuleContext ctx) =>
        result.IsNull
            ? throw new VBRunTimeException(ctx, VBStandardError.InvalidUseOfNull)
            : result.IsOddByteString ? result.AsFixedType()
            : new Vb6Value(result.Value is VbDate clock ? ClockText(clock) : VbDisplay.ToText(result)).AsFixedType();

    // `Date$` and `Time$`, the only `$` forms of a Date: always mm-dd-yyyy and a 24-hour hh:mm:ss, whatever the regional settings say (measured
    // under four of them, #8138). Time's Date is less than a day.
    private static string ClockText(VbDate clock) =>
        clock.Instant.ToString(clock.Serial < 1 ? "HH':'mm':'ss" : "MM'-'dd'-'yyyy", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// A field of an object, given an index: <c>Form1.Text1(0)</c>, a control array named through its form, picks its
    /// element as a bare <c>Text1(0)</c> does, and a missing one is 340, its message naming the index (measured, #1386).
    /// <para>
    /// A class's Variant holding an array, <c>k.V(1)</c>, is its element through its declared class and 451 through
    /// Object (measured, #1435). Other fields and bindings remain refused.
    /// </para>
    /// </summary>
    private async Task<Vb6Value> FieldElement(Vb6Value receiver, VbObject obj, string name, Vb6Value field, List<Vb6Value> indexes,
        Antlr4.Runtime.ParserRuleContext ctx)
    {
        // Early-bound, the index goes to what the variable holds, an object's default member included: `h.Children(1)` (#8369).
        if (field.Value is not ControlArrayGroup && obj.ClassDef.PrePass.PublicVariables.Contains(name) && !IsLateBoundMemberRead(receiver)
            && IsBoundToOwnClass(receiver, obj) && obj.InstanceEnv.TryGetVariableLocation(name, out var slot))
        {
            if (field.Value is null && field.Type is var type && (type == Vb6Value.ValueType.Object || type == Vb6Value.ValueType.Nothing))
                throw new VBRunTimeException(ctx, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
            if (!interpreter.ExecutionContext.State.IsVariant(slot) && VbNumeric.IsDeclarableScalar(field.Type))
                throw new VBCompileErrorException("Wrong number of arguments or invalid property assignment");
            return await IndexResult(field, indexes, ctx);
        }
        if (IsVariantArrayField(obj, name, field))
        {
            if (string.Equals(receiver.DeclaredAs, obj.ClassName, StringComparison.OrdinalIgnoreCase))
                return await IndexResult(field, indexes, ctx);
            if (string.Equals(receiver.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase))
                throw new VBRunTimeException(ctx, VBStandardError.ObjectNotACollection);
        }
        if (field.Value is not ControlArrayGroup
            && (obj.ClassDef.Kind == InterpreterModuleKind.Class || obj.ClassDef.PrePass.PublicVariables.Contains(name)))
        {
            if (BasicInterpreter.CallsLateBound(receiver))
                return await IndexLateBound(field, indexes, ctx);
            // Early-bound, an index for an object goes to its default member (measured, #8230).
            if (IsNothing(field) || field.Value is VbObject or VbCollection)
                return await IndexResult(field, indexes, ctx);
        }
        if (field.Value is not ControlArrayGroup group)
            throw new NotImplementedException(
                $"{obj.ClassName}.{name}(...) is not implemented: only a control array is indexed through its object (#8369)");
        if (indexes.Count != 1)
            throw new VBRunTimeException(ctx, VBStandardError.SubscriptOutOfRange);
        var element = ReadControlArrayElement(group, indexes[0], ctx);
        // Indexing a named control array through As Form is late-bound too (#7539).
        return obj.ClassDef.Kind == InterpreterModuleKind.Form
            && (IsLateBoundMemberRead(receiver) || string.Equals(receiver.DeclaredAs, "Form", StringComparison.OrdinalIgnoreCase))
            ? element.AsVariant() : element;
    }

    // Through As Form, a form's controls, and its public variables and getters holding one, read late (#7539, #7677).
    // Its members holding anything else are unmeasured and keep their binding.
    private static Vb6Value AsFormMember(Vb6Value receiver, VbObject form, Vb6Value member) =>
        form.ClassDef.Kind == InterpreterModuleKind.Form && member.Value is Control or ControlArrayGroup
        && string.Equals(receiver.DeclaredAs, "Form", StringComparison.OrdinalIgnoreCase)
            ? member.AsVariant() : member;

    internal static bool IsEarlyBoundTextBoxField(Vb6Value receiver, Vb6Value field) =>
        receiver.Value is VbObject { ClassDef.Kind: InterpreterModuleKind.Form, ClassDef.HostedControl: false }
        && !IsLateBoundMemberRead(receiver) && field.Value is VBTextBox textBox && VBProps.GetIndex(textBox) is null;

    internal static Vb6Value ReadControlArrayElement(ControlArrayGroup group, Vb6Value argument,
        Antlr4.Runtime.ParserRuleContext? ctx)
    {
        var index = ControlArrayIndex(argument);
        return group.TryGetElement(index, out var element)
            ? new Vb6Value(element).WithSpecificReadView()
            : throw new VBRunTimeException(ctx, VBStandardError.ControlArrayElementIsMissing(index));
    }

    internal bool IsVariantArrayField(VbObject obj, string name, Vb6Value field) =>
        field.Value is VBArray && obj.ClassDef.Kind == InterpreterModuleKind.Class
        && obj.InstanceEnv.TryGetVariableLocation(name, out var slot)
        && interpreter.ExecutionContext.State.IsVariant(slot);

    // Resolve a namespace-qualified member reference as a VALUE (expression context): `Module1.Foo(args)`,
    // `Module1.PublicConst`, `VBA.Abs(x)`, `VBA.Math.Abs(x)`, `VBA.vbCrLf`. Library-module segments
    // (`Math`/`Strings`/…) are transparent and skipped permissively; multi-level object-graph chains are not
    // supported here (that is the deferred general member-chain wall).

    internal static void RequireMemberReceiver(Vb6Value value, Antlr4.Runtime.ParserRuleContext context)
    {
        if (value.Value is VbCollectionEnumerator)
            throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
        value.RefuseOddBytes("Member access");
    }

    /// <summary>What any member of <paramref name="value"/> raises where that is a Variant that holds no object: 424, and 91 for Nothing. Null for
    /// an object. Measured for 15 kinds of value and 23 uses of the member (#8730, #257):
    /// docs/vb6-fidelity-oracle/a-member-of-a-variant-that-holds-no-object.md.</summary>
    internal static VBStandardError? NoObjectHeld(Vb6Value value)
    {
        var type = value.Type;
        if (type == Vb6Value.ValueType.EmptyVariant || type == Vb6Value.ValueType.Null)
            return VBStandardError.ObjectRequired;
        if (!value.HeldAsVariant)
            return null;
        if (type == Vb6Value.ValueType.Nothing || type == Vb6Value.ValueType.Object)
            return value.Value is null ? VBStandardError.ObjectVariableOrWithBlockVariableNotSet : null;
        return type.IsArray || !(type == Vb6Value.ValueType.Control || type == Vb6Value.ValueType.CSharpProxyObject
                || type == Vb6Value.ValueType.UserDefinedType || type == Vb6Value.ValueType.OddByteString)
            ? VBStandardError.ObjectRequired : null;
    }

    /// <summary>Raises <see cref="NoObjectHeld"/>'s error, if there is one, once what the member is given has run (measured).</summary>
    internal async ValueTask RequireObjectHeld(Vb6Value value, VB6Parser.ArgsCallContext? given, Antlr4.Runtime.ParserRuleContext context,
        Func<Task>? beforeLast = null)
    {
        if (NoObjectHeld(value) is not { } error)
            return;
        if (given is not null)
            await EvaluateCallArgs(given, beforeLast);
        throw new VBRunTimeException(context, error);
    }

    /// <summary>
    /// Resolve ONE member on a value: `.Name` applied to whatever the previous step produced.
    ///
    /// Extracted so a chain can fold it. It used to be inline and shaped for exactly one dot, which is the
    /// whole of why `obj.a.b` was refused — not anything the CST could not represent. (#173)
    /// </summary>
    private async Task<Vb6Value> ResolveOneMember(
        Vb6Value variable, VB6Parser.ICS_S_MemberCallContext member, Antlr4.Runtime.ParserRuleContext ctx,
        Func<Task>? beforeLast = null)
    {
        RequireMemberReceiver(variable, ctx);
        await RequireObjectHeld(variable, MemberArgs(member), ctx, beforeLast);
        if (variable.Value is VBUserControl.RootObject)
            variable = VBUserControl.RootObject.Holding(variable, MemberName(member));
        // VB6 crashed on this read (measured 2026-12-21, #7539). HexIDE raises 438.
        if (variable.ReadFromObjectArray && variable.Value is not (null or Control or VbObject { ClassDef.HostedControl: true })
            && !IsLateBoundMemberRead(variable) && variable.DeclaredAs is { } declaredClass
            && interpreter.ProjectClassFor(declaredClass) is null
            && ControlObjectType.IsControlClass(declaredClass))
            throw new VBRunTimeException(ctx, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        // `f!Text1.Text`, with Text1 a control array: the array has no Text (measured, #8210).
        if (IsLateBoundMemberRead(variable) && variable.Value is ControlArrayGroup
            && MemberName(member).ToLowerInvariant() is not ("item" or "count" or "lbound" or "ubound"))
            throw new VBRunTimeException(ctx, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        // #6815: .Item(i) and (i) pick the same control (VB6 SP6 native and p-code).
        if (variable.Value is ControlArrayGroup group && beforeLast is null
            && MemberName(member).Equals("Item", StringComparison.OrdinalIgnoreCase)
            && MemberArgs(member) is { children: [VB6Parser.ArgCallContext] } arrayItemArgs)
            return ReadControlArrayElement(group, (await EvaluateCallArgs(arrayItemArgs))[0], ctx);
        if (variable.Value is VBTabStrip strip && AvaloniaInterop.TabStripMembers.IsOwn(MemberName(member)))
            return AvaloniaInterop.TabStripMembers.Read(strip, MemberName(member), await EvaluateCallArgs(MemberArgs(member)));
        if (variable.Value is VBToolbar toolbar)
        {
            if (MemberArgs(member) is null && MemberName(member).ToLowerInvariant() is "hotimagelist" or "disabledimagelist"
                && toolbar.TryGetProperty(MemberName(member), out var imageList)) return imageList;
            VBToolbar.RefusePending(MemberName(member));
            if (MemberName(member).Equals("Buttons", StringComparison.OrdinalIgnoreCase) && MemberArgs(member) is { } indexes)
                return toolbar.Buttons.Item(await EvaluateCallArgs(indexes));
        }
        if (variable.Value is ToolbarItem button && MemberName(member).Equals("ButtonMenus", StringComparison.OrdinalIgnoreCase)
            && MemberArgs(member) is { } menuIndexes && button.TryGetProperty("ButtonMenus", out var menuCollection))
            return ((ToolbarItems)menuCollection.Value!).Item(await EvaluateCallArgs(menuIndexes));
        if (variable.Value is BasicInterpreter.LibraryObject managed && MemberArgs(member) is null
            && managed.TryGetProperty(MemberName(member), out var property))
            return property;
        if (variable.Value is VBListView listView)
        {
            var name = MemberName(member);
            if (name.Equals("ListItems", StringComparison.OrdinalIgnoreCase) || name.Equals("ColumnHeaders", StringComparison.OrdinalIgnoreCase))
                return MemberArgs(member) is { } itemArgs ? listView.CallMember(name, await EvaluateCallArgs(itemArgs))
                    : name.Equals("ListItems", StringComparison.OrdinalIgnoreCase) ? new Vb6Value(listView.Items) : new Vb6Value(listView.Columns);
            if (name.Equals("Refresh", StringComparison.OrdinalIgnoreCase))
                throw new NotImplementedException("ListView.Refresh as a value is unmeasured (#1085)");
            if (name.Equals("FindItem", StringComparison.OrdinalIgnoreCase))
                return await listView.FindItem(await EvaluateMemberArgs(variable, name, MemberArgs(member)), interpreter);
            if (Components.InBox.ListViewComponentClass.Instance.Member(name) is { Kind: Components.InBox.MemberKind.Method })
                return listView.CallMember(name, await EvaluateMemberArgs(variable, name, MemberArgs(member)));
        }
        if (variable.Value is BuiltinControls.VBStatusBar statusBar && MemberName(member).Equals("Panels", StringComparison.OrdinalIgnoreCase))
            return MemberArgs(member) is { } panelArgs
                ? new Vb6Value(statusBar.Panels.Item(await EvaluateCallArgs(panelArgs))) : new Vb6Value(statusBar.Panels);
        if (variable.Value is VBMonthView && MemberName(member).Equals("VisibleDays", StringComparison.OrdinalIgnoreCase)
            && MemberArgs(member) is not null)
            return MonthViewVisibleDay(variable, await EvaluateCallArgs(MemberArgs(member)));
        // #4741, 2026-11-30: early-bound Contents(n) subscripts the returned Byte array.
        if (variable.Value is VbPropertyBag bag && VbPropertyBag.IsEarlyBound(variable)
            && MemberName(member).Equals("Contents", StringComparison.OrdinalIgnoreCase)
            && MemberArgs(member) is { } contentsArgs && ArgSlots(contentsArgs).Count == 1)
        {
            var indices = await EvaluateCallArgs(contentsArgs);
            bag.TryGetProperty("Contents", out var contents);
            return await IndexResult(contents, indices, ctx);
        }
        if (variable.Value is VBImageList && MemberName(member).ToLowerInvariant() is "name" or "tag" or "parent" or "object")
        {
            // These four are the invisible control's extender, answered by the shared control bindings.
        }
        else if (variable.Value is ICSharpAsyncProxy proxy
            && !(variable.Value is Control tabControl && MemberArgs(member) is null
                && MemberName(member).Equals("TabIndex", StringComparison.OrdinalIgnoreCase)
                && TabOrder.HasTabIndex(tabControl)))
        {
            var name = MemberName(member);
            var result = await AsBound(variable, name, async () =>
                await interpreter.CallProxy(proxy, name, await EvaluateMemberArgs(variable, name, MemberArgs(member)))
                    ?? throw new VBSubOrFunctionNotDefinedException(name));
            return proxy is VbScreen ? FixedNumericMember(proxy, result) : result;
        }
        if (variable.Value is VBUserControl.Extender extender)
        {
            if (extender.ResolveOwnMember(MemberName(member), PlacedUserControlMembers.Access.Read) is { } instance)
                variable = instance;
            else if (MemberArgs(member) is not null)
                throw VBUserControl.Extender.Refused($"Extender.{MemberName(member)}");
        }
        if (variable.Value is VBUserControl)
            variable = PlacedUserControlMembers.Resolve(variable, MemberName(member), PlacedUserControlMembers.Access.Read);
        // A class instance member (`obj.Method(args)` or `obj.Field`) — method dispatch wins over a field of
        // the same name. Nothing.Member → Error 91.
        if (variable.Type == Vb6Value.ValueType.Object)
        {
            if (variable.Value is not VbObject vobj)
                throw new VBRunTimeException(ctx, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
            // Through an interface-typed name, `Draw` means `IFoo_Draw`, and nothing else the class declares
            // is reachable at all — so resolve what to look up before any of the three lookups below. (#186)
            //
            // Folding a chain gives the right scope for free: only the FIRST hop's value came from a slot
            // read, so only it carries a declared class. `x.A.B` views `A` through the interface and then
            // resolves `B` against whatever A returned, which is what VB6 does.
            var memberName = VbInterface.ResolveMember(variable, vobj, MemberName(member))
                ?? throw BasicInterpreter.NoSuchMember(variable, ctx, new VBMethodOrDataMemberNotFoundException(MemberName(member), variable.Type));
            PlacedUserControlMembers.RefuseUnexposedMember(variable, vobj, currentModule, env.Instance,
                memberName, PlacedUserControlMembers.Access.Read, ctx);
            var lateBound = BasicInterpreter.CallsLateBound(variable);
            if (vobj.ClassDef.PrePass.Procedures.TryGetValue(memberName, out var method))
            {
                if (IndexesItsResult(method, MemberArgs(member), lateBound))
                {
                    var index = await EvaluateDefaultMemberArgs(MemberArgs(member), beforeLast);
                    var whole = await interpreter.RunProcedure(vobj.ClassDef, method, [], vobj.InstanceEnv, variable, stmtFrames)
                        ?? throw new VBSubOrFunctionNotDefinedException(memberName);
                    return lateBound ? await IndexLateBound(whole, index, ctx) : await IndexResult(AsDirectFunctionIndex(method, whole), index, ctx);
                }
                var callArgs = await ResolveCallArgs(MemberArgs(member), beforeLast, method.Parameters, BasicInterpreter.IsLateBound(variable));
                var result = await interpreter.RunProcedure(vobj.ClassDef, method, callArgs, vobj.InstanceEnv, variable, stmtFrames)
                    // A Sub used as a value: Empty late-bound (#7910, and through As Form #8230, measured).
                    ?? (lateBound ? Vb6Value.Variant
                        : throw new VBSubOrFunctionNotDefinedException(memberName));
                return beforeLast is not null ? AsDirectFunctionIndex(method, result) : result;
            }
            // A read (`= x.P`) dispatches the Property Get accessor (Function-like: returns via its name).
            if (vobj.ClassDef.PrePass.Properties.TryGetValue(memberName, out var prop) && prop.Get is { } getter)
            {
                if (IndexesItsResult(getter, MemberArgs(member), lateBound))
                {
                    var index = await EvaluateDefaultMemberArgs(MemberArgs(member), beforeLast);
                    var whole = await interpreter.RunProcedure(vobj.ClassDef, getter, [], vobj.InstanceEnv, variable, stmtFrames)
                        ?? throw new VBSubOrFunctionNotDefinedException(memberName);
                    return lateBound ? await IndexLateBound(whole, index, ctx) : await IndexResult(whole, index, ctx);
                }
                var getArgs = await ResolveCallArgs(MemberArgs(member), beforeLast, getter.Parameters, BasicInterpreter.IsLateBound(variable));
                var got = await interpreter.RunProcedure(vobj.ClassDef, getter, getArgs, vobj.InstanceEnv, variable, stmtFrames)
                    ?? throw new VBSubOrFunctionNotDefinedException(memberName);
                return getter.Parameters.Count == 0 ? AsFormMember(variable, vobj, got) : got;
            }
            if (PlacedUserControlMembers.LacksOwnVariable(vobj, memberName))
                throw BasicInterpreter.NoSuchMember(variable, ctx, new VBMethodOrDataMemberNotFoundException(memberName, variable.Type));
            interpreter.NoteMemberAccess(vobj, memberName, currentModule.Name, ctx.Start.Line);
            if (!interpreter.TryReadNow(vobj.InstanceEnv, memberName, out var isField, out var fieldVal, out var isFieldNeed))
                (isField, fieldVal) = await interpreter.ReadVariableAfter(vobj.InstanceEnv, memberName, isFieldNeed!);
            if (isField)
            {
                if (MemberArgs(member) is not { } fieldArgs)
                    return AsFormMember(variable, vobj, fieldVal);
                if (IsEarlyBoundTextBoxField(variable, fieldVal))
                    throw new VBCompileErrorException("Wrong number of arguments or invalid property assignment");
                return await FieldElement(variable, vobj, memberName, fieldVal, await EvaluateDefaultMemberArgs(fieldArgs), ctx);
            }
            if (vobj.ClassDef.HostedControl && RuntimeScale.IsLateBound(variable) && FormMembers.IsCoordinateMember(memberName))
                throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            if (vobj.ClassDef.Kind == InterpreterModuleKind.Form
                && string.Equals(variable.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase)
                && !FormMembers.IsMember(vobj, memberName, out _))
                throw new VBRunTimeException(ctx, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
            FormMembers.RefuseEarlyBoundFormOnlyMember(vobj, memberName, variable);
            // A form's built-in members are its window's: `Me.Caption`, `Form1.Width` (#822). They come after the form's
            // own members, which VB6 refuses to let clash with them. Using one loads the form, as a control does.
            if (await interpreter.Loading((Form: vobj, Member: memberName), static s => s.Form.BuiltInMembersFor(s.Member)) is { } formWindow)
            {
                // A VB6 Form member HexIDE can't read is refused as not implemented: 438 is what VB6 says of a member the
                // Form doesn't have, which this one does (#995). A method is the window's to call.
                if (vobj.ClassDef.Kind == InterpreterModuleKind.Form && FormMembers.IsMember(vobj, memberName, out var formMember))
                {
                    if (formMember.IsMethod)
                        return ReadFormMethod(vobj, memberName, await EvaluateMemberArgs(variable, memberName, MemberArgs(member)), RuntimeScale.IsLateBound(variable));
                    if (MemberArgs(member) == null)
                        return ReadFormProperty(vobj, memberName);
                    if (FormMembers.IsControls(memberName))
                        return FormMembers.ReadControlsItem(vobj, await EvaluateCallArgs(MemberArgs(member)));
                }
                return await ResolveOneMember(new Vb6Value(formWindow), member, ctx);
            }
            throw BasicInterpreter.NoSuchMember(variable, ctx, new VBMethodOrDataMemberNotFoundException(memberName, variable.Type));
        }

        var controlMember = MemberName(member);
        var controlArgs = MemberArgs(member);
        // #7584: a late-bound control takes no names, whatever its method would refuse. PictureBox text metrics bind
        // names even though the read still refuses as not implemented.
        if (ControlMethodParameters.IsTarget(variable.Value)
            && ArgSlots(controlArgs).Any(arg => arg?.valueStmt() is VB6Parser.VsAssignContext)
            && (variable.Value is VBPictureBox && controlMember.ToUpperInvariant() is ("TEXTWIDTH" or "TEXTHEIGHT")
                || IsLateBoundMemberRead(variable)
                    && new ControlMethodParameters(variable.Value!).TryGetParameters(controlMember, out _, out _)))
            await EvaluateMemberArgs(variable, controlMember, controlArgs);
        // ScaleX and the other unit conversions bind named arguments, as #4750 measured. #7584 also binds Point.
        // Other members keep their positional evaluation.
        var value = await ControlMembers.Read(variable, controlMember, null, member.GetText().TrimStart('.'),
            controlArgs is not null ? () => EvaluateCallArgs(controlArgs) : null,
            () => EvaluateMemberArgs(variable, controlMember, controlArgs), classifyMissing: true);
        // Font.Size is Currency, the one measured member here outside the intrinsic control scalar types.
        if (variable.Value is ControlFont { IsIntrinsicFont: true } && value.Type == Vb6Value.ValueType.Currency
            && !value.HasFixedType && !value.HeldAsVariant)
            return value.AsFixedType();
        return FixedNumericMember(variable.Value, value);
    }

    /// <summary>
    /// Fold every remaining member onto a value, left to right.
    ///
    /// A UDT hands the rest of the chain to <see cref="GetUdtField"/> to walk its owned fields and indices.
    /// Other members resolve a step at a time — so a chain may change kind as it goes (an object field
    /// holding a UDT, a UDT field holding an object) without any step needing to know what follows it.
    /// </summary>
    internal async Task<Vb6Value> ResolveMemberChain(
        Vb6Value current, VB6Parser.ICS_S_MemberCallContext[] members, int from,
        Antlr4.Runtime.ParserRuleContext ctx)
    {
        for (var i = from; i < members.Length; i++)
        {
            if (current.Value is VbUdt)
                return await GetUdtField(current, members[i..], ctx);
            // #7699 (oracle PR #7721) measured hPal on a direct Ambient.Palette read. Let the Palette read
            // resolve first so an unsupported Ambient host still refuses. Ambient held in an Object or a Variant wasn't
            // measured, and nor was the Palette, so those reads keep their refusal.
            var readsPaletteHandle = current.Value is VBUserControl.Ambient && !IsLateBoundMemberRead(current) && i + 1 < members.Length
                && IsBareMember(members[i], "Palette") && IsBareMember(members[i + 1], "hPal");
            // A member reached through a Variant is late-bound, and its result is a Variant's whatever the member is
            // declared as (measured, #987: `vo.P * 7000` with `Property Get P() As Integer` returning 5 is 35000 through
            // `Dim vo`, and 6 through `Dim o As Foo`; `With vo: .P` is the same).
            // An As Object reference also gives a Variant (oracle PR #7561).
            // As Control variables and array elements have the same read semantics (#7539).
            var lateBound = IsLateBoundMemberRead(current);
            current = await ResolveMemberIndexed(current, members[i], ctx);
            if (readsPaletteHandle)
                throw new VBRunTimeException(ctx, new VBStandardError(-2147467259, "Method '~' of object '~' failed"));
            if (lateBound)
                current = current.FromVariant();
        }
        return current;

        static bool IsBareMember(VB6Parser.ICS_S_MemberCallContext member, string name) =>
            member.iCS_S_VariableOrProcedureCall() is { } call && call.typeHint() is null && call.dictionaryCallStmt() is null
            && call.ambiguousIdentifier().CachedText().Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsLateBoundMemberRead(Vb6Value receiver) => BasicInterpreter.IsLateBound(receiver)
        || string.Equals(receiver.DeclaredAs, "Control", StringComparison.OrdinalIgnoreCase)
            // An instance of a project class named Control reads as on main (#7539 round 11's review).
            && receiver.Value is not VbObject { ClassDef.Kind: InterpreterModuleKind.Class };

    internal async Task<object?> ResolveQualifiedMemberValue(
        BasicInterpreter.QualifierTarget qualifier,
        VB6Parser.ICS_S_MemberCallContext[] members,
        Antlr4.Runtime.ParserRuleContext ctx)
    {
        int idx = 0;
        if (qualifier.Kind == BasicInterpreter.QualifierKind.Library)
            while (idx < members.Length - 1 && BasicInterpreter.IsIntrinsicModuleSegment(MemberName(members[idx])))
                idx++;   // skip transparent VBA.<module>. segments

        // The qualifier is simply the FIRST step of an ordinary chain: `Module1.p.In1.Z` is Module1 -> p
        // -> In1 -> Z, and everything after the first resolves exactly as it would unqualified — measured,
        // to four levels. This used to refuse anything past one member while the very same chain worked
        // without the qualifier, because the two were treated as different problems when only the first
        // step differs in kind. (#173)
        async Task<object?> ThenTheRest(Vb6Value first)
        {
            // `Module1.GF!Command1` (measured, #8210).
            var head = await MemberBang(first, members[idx]);
            return idx + 1 < members.Length
                ? await ResolveMemberChain(head, members, idx + 1, ctx)
                : head;
        }

        var member = members[idx];
        var memberName = MemberName(member);
        var argsCtx = MemberArgs(member);

        // The PROJECT level is transparent: it names the one project in scope, so it changes nothing about
        // what is found and is simply stepped over. `Project1.Module1.MyEnum.Foo` is then resolved exactly
        // as `Module1.MyEnum.Foo` would be, and a bare `Project1.Foo` as `Foo`.
        if (qualifier.Kind == BasicInterpreter.QualifierKind.Project)
        {
            // The next segment may itself be a qualifier (a module, or an enum) — `Project1.Module1.…` and
            // `Project1.MyEnum.Foo` — so re-enter with it and the rest of the chain.
            if (idx + 1 < members.Length && interpreter.TryResolveQualifier(memberName, currentModule, out var inner))
                return await ResolveQualifiedMemberValue(inner, members[(idx + 1)..], ctx);
            // Otherwise it is a name that every module can see, and is read as `Module1.Foo` is, whatever the caller calls its own (measured, #9007).
            // Inside F its name is its result, but `Project1.F` calls it, with arguments or without (measured, #8453).
            var exporter = interpreter.ExporterOf(memberName);
            if (exporter?.Kind == InterpreterModuleKind.Standard)
                return await ResolveQualifiedMemberValue(new(BasicInterpreter.QualifierKind.Module, exporter, null), members[idx..], ctx);
            // A class's or a form's Public Enum has its members in the module's own scope, and a form's name is seen from everywhere.
            var scope = exporter?.ModuleEnv
                ?? (interpreter.Modules.TryGet(memberName, out var named) && named.Kind != InterpreterModuleKind.Standard ? currentModule.ModuleEnv : null);
            if (scope is not null && await interpreter.ReadVariable(scope, memberName) is (true, var held))
                return await ThenTheRest(held);
            throw new VBMethodOrDataMemberNotFoundException(memberName, Vb6Value.ValueType.EmptyVariant);
        }

        if (qualifier.Kind == BasicInterpreter.QualifierKind.Library)
        {
            // A library-qualified name is an intrinsic function, or a constant IN THAT LIBRARY.
            //
            // The library level SELECTS — it is not transparent. `VBRUN.vbCancel` is 0 and `VBA.vbCancel`
            // is 2, because vbCancel is declared by both VBRUN.DragConstants and VBA.VbMsgBoxResult with
            // different values. This branch used to resolve the bare name and step over the library, so
            // it answered 2 for both: a wrong value. The reason given at the time was that no table of
            // the libraries' enum names existed and inventing one would be pre-execution analysis —
            // correct, and the operative word was inventing. VB6InBoxLibraries is measured from the real
            // type libraries, so the level can now be honoured instead of skipped.
            var library = qualifier.Name!;
            while (true)
            {
                if (memberName.Equals("CallByName", StringComparison.OrdinalIgnoreCase))
                    return await ThenTheRest(await interpreter.CallByName(await ResolveCallArgs(argsCtx), stmtFrames));
                // `VBA.Split(t)(0)`: its later groups are evaluated when a bare Split's are.
                var later = members[idx].iCS_S_ProcedureOrArrayCall() is { } called && ParenGroups(called) is { Count: > 1 } groups
                    ? new LaterGroups(this, groups, ctx) : null;
                if (later is not null && ArgSlots(argsCtx).Count <= 1)
                    await later.Evaluate();
                var args = argsCtx != null ? await EvaluateIntrinsicArgs(memberName, argsCtx, libraryQualified: true) : new List<Vb6Value>();
                if ((memberName.Equals("Len", StringComparison.OrdinalIgnoreCase) ||
                     memberName.Equals("LenB", StringComparison.OrdinalIgnoreCase)) &&
                    args.Count == 1 && args[0].Value is VbUdt)
                    throw new VBCompileErrorException(VBCompileErrorException.UserDefinedTypeVariantCoercion);
                if (await EvaluateFunction(memberName, args, libraryQualified: true) is { } fn)
                {
                    // `VBA.Left$(Null, 1)` is 94, as `Left$(Null, 1)` is (measured, #8022).
                    var hint = members[idx].iCS_S_ProcedureOrArrayCall()?.typeHint() ?? members[idx].iCS_S_VariableOrProcedureCall()?.typeHint();
                    if (hint?.GetText() == "$" && DollarForms.Contains(memberName))
                        fn = DollarResult(fn, ctx);
                    return await ThenTheRest(later is null ? fn : await IndexAll(AsDirectlyIndexed(fn), await later.Values(), ctx));
                }
                if (args.Count == 0 && VB6InBoxLibraries.TryInLibrary(library, memberName, out var c))
                    return await ThenTheRest(c);

                // A middle segment is stepped over only if it genuinely belongs here: an intrinsic module
                // of the VBA library (`VBA.Math.Abs` is `VBA.Abs`), or a container this library declares
                // (`VBRUN.AlignConstants.vbAlignBottom`). Anything else is refused rather than skipped —
                // `VBRUN.VbMsgBoxResult.vbCancel` and `stdole.vbCancel` are both measured ILLEGAL, and
                // skipping is what used to make them quietly succeed.
                var isStepOver = idx + 1 < members.Length
                    && (BasicInterpreter.IsIntrinsicModuleSegment(memberName)
                        || VB6InBoxLibraries.ContainerBelongsTo(library, memberName));
                if (!isStepOver)
                    throw new VBMethodOrDataMemberNotFoundException(memberName, Vb6Value.ValueType.EmptyVariant);

                // Inside a named container the lookup is strict on both levels, so a member of a DIFFERENT
                // container of the same library is not found through this one.
                if (VB6InBoxLibraries.TryContainer(memberName, out var container))
                {
                    var inner = MemberName(members[idx + 1]);
                    if (MemberArgs(members[idx + 1]) == null
                        && VB6InBoxLibraries.TryInLibraryContainer(library, container.Name, inner, out var cv))
                    {
                        idx++;
                        return await ThenTheRest(cv);
                    }
                    throw new VBMethodOrDataMemberNotFoundException(inner, Vb6Value.ValueType.EmptyVariant);
                }

                idx++;
                memberName = MemberName(members[idx]);
                argsCtx = MemberArgs(members[idx]);
            }
        }

        if (qualifier.Kind == BasicInterpreter.QualifierKind.InBoxContainer)
        {
            // `DragConstants.vbCancel` -> 0, `VbMsgBoxResult.vbCancel` -> 2. The container selects on its
            // own; all 79 container names are unique across the four libraries. Strict: `DragConstants
            // .vbYes` is measured illegal, so a member of another container is refused here.
            if (argsCtx == null
                && VB6InBoxLibraries.TryInContainer(qualifier.Name!, memberName, out var cv))
                return await ThenTheRest(cv);
            throw new VBMethodOrDataMemberNotFoundException(memberName, Vb6Value.ValueType.EmptyVariant);
        }

        // A referenced control library (#1082): `MSComctlLib.ccOrientationVertical`, and through one of its enums,
        // `MSComctlLib.ScrollingConstants.ccScrollingSmooth`, which is strict as the in-box libraries' enums are.
        if (qualifier.Kind == BasicInterpreter.QualifierKind.RuntimeLibrary)
        {
            var library = qualifier.RuntimeLibrary!;
            if (interpreter.GlobalMember(memberName, library) is { } global)
                return await ThenTheRest(await interpreter.CallLibraryMember(global, memberName, await EvaluateCallArgs(argsCtx))
                    ?? throw new VBSubOrFunctionNotDefinedException(memberName));
            if (argsCtx == null && library.TryBare(memberName, out var c))
                return await ThenTheRest(c);
            if (argsCtx == null && idx + 1 < members.Length && library.ContainerName(memberName) is { } container)
            {
                var inner = MemberName(members[idx + 1]);
                if (MemberArgs(members[idx + 1]) == null && library.TryInContainer(container, inner, out var cv))
                {
                    idx++;
                    return await ThenTheRest(cv);
                }
                throw new VBMethodOrDataMemberNotFoundException(inner, Vb6Value.ValueType.EmptyVariant);
            }
            throw new VBMethodOrDataMemberNotFoundException(memberName, Vb6Value.ValueType.EmptyVariant);
        }

        // `ScrollingConstants.ccScrollingStandard`: one of a referenced control library's enums (#1082).
        if (qualifier.Kind == BasicInterpreter.QualifierKind.ControlLibraryContainer)
        {
            if (argsCtx == null && qualifier.RuntimeLibrary!.TryInContainer(qualifier.Name!, memberName, out var cv))
                return await ThenTheRest(cv);
            throw new VBMethodOrDataMemberNotFoundException(memberName, Vb6Value.ValueType.EmptyVariant);
        }

        if (qualifier.Kind == BasicInterpreter.QualifierKind.Enum)
        {
            // MyEnum.Member -> the member's Long value.
            if (qualifier.EnumMembers!.TryGetValue(PrePass.EnumMemberName(memberName), out var enumValue))
                return await ThenTheRest(new Vb6Value(enumValue));
            throw new VBMethodOrDataMemberNotFoundException(memberName, Vb6Value.ValueType.EmptyVariant);
        }

        // Module-qualified: a Public procedure (private is visible only when qualifying the current module),
        // else a module-level Public variable/const.
        // A character on the member, `Module2.pS$`, is checked as it is on the bare name (measured, #742).
        var module = qualifier.Module!;
        var memberHint = member.iCS_S_VariableOrProcedureCall()?.typeHint() ?? member.iCS_S_ProcedureOrArrayCall()?.typeHint();
        // `Module1.t(1)(0)` and `Module1.F()(1)`: each further index goes to what the one before it gave, as with the bare name (measured, #9007).
        var laterGroups = member.iCS_S_ProcedureOrArrayCall() is { } chained && ParenGroups(chained) is { Count: > 1 } groupsOf
            ? new LaterGroups(this, groupsOf, ctx) : null;
        Func<Task>? beforeLast = laterGroups is null ? null : laterGroups.Evaluate;
        async Task<object?> PastTheIndexes(Vb6Value first) =>
            await ThenTheRest(laterGroups is null ? first : await IndexAll(first, await laterGroups.Values(), ctx));
        if (BasicInterpreter.TryGetModuleProcedure(module, memberName, out var proc, own: false)
            && (!proc.IsPrivate || ReferenceEquals(module, currentModule)))
        {
            if (memberHint is not null)
                RefuseMismatchedCharacter(proc, memberHint);
            if (IndexesItsResult(proc, argsCtx))
            {
                var index = await EvaluateDefaultMemberArgs(argsCtx, beforeLast);
                var whole = await interpreter.RunProcedure(module, proc, [], callerFrames: stmtFrames) ?? throw new VBSubOrFunctionNotDefinedException(memberName);
                return await PastTheIndexes(await IndexResult(AsDirectFunctionIndex(proc, whole), index, ctx));
            }
            var callArgs = argsCtx != null ? await ResolveCallArgs(argsCtx, beforeLast, proc.Parameters) : new List<CallArg>();
            if (await interpreter.RunProcedure(module, proc, callArgs, callerFrames: stmtFrames) is { } result)
                return await PastTheIndexes(laterGroups is null ? result : AsDirectFunctionIndex(proc, result));
            throw new VBSubOrFunctionNotDefinedException(memberName);   // a Sub used where a value is required
        }
        // `Module1.MyEnum.Member` — the three-part form, measured legal. Unlike the library case this one
        // CAN be validated exactly, because the module's own enums are collected in its pre-pass: the
        // middle segment must name an enum this module declares, and the last must be one of its members.
        // `Module1.Member` already worked, because a member is hoisted as a module-level name.
        if (module.PrePass.Enums.TryGetValue(memberName, out var enumTable)
            && interpreter.EnumIsQualifier(memberName, module.ModuleEnv, module))
        {
            if (idx + 1 < members.Length && module.PrePass.PrivateEnums.Contains(memberName)
                && !ReferenceEquals(module, currentModule))
                throw new VBMethodOrDataMemberNotFoundException(memberName, Vb6Value.ValueType.EmptyVariant);
            if (idx + 1 == members.Length)
                throw new VBCompileErrorException("Expected variable or procedure, not enum type");
            var innerName = MemberName(members[idx + 1]);
            if (!enumTable.TryGetValue(PrePass.EnumMemberName(innerName), out var innerValue))
                throw new VBMethodOrDataMemberNotFoundException(innerName, Vb6Value.ValueType.EmptyVariant);
            var innerResult = new Vb6Value(innerValue);
            return idx + 2 < members.Length
                ? await ResolveMemberChain(innerResult, members, idx + 2, ctx)
                : innerResult;
        }

        memberName = module.PrePass.ResolveEnumMemberName(memberName);
        // Its own only: the module's environment also finds another module's Public name, which `Module1.G` doesn't mean. VB6
        // doesn't compile that (measured, #7920).
        if (module.ModuleEnv.TryGetOwnVariableLocation(memberName, out _)
            && await interpreter.ReadVariable(module.ModuleEnv, memberName) is (true, var v))
        {
            if (memberHint is not null && module.ModuleEnv.TryGetVariableLocation(memberName, out var memberLocation))
                RefuseMismatchedVariableCharacter(memberLocation, v, memberHint);
            // #965: the argument list indexes the module's array, as on an unqualified read. What a variable that isn't declared
            // with a scalar type holds takes it too: an object gives its item, and Nothing and any other value are 91 and 13, once
            // the index is worked out (measured, #8206). A Private array read from another module and an index on a scalar are
            // unmeasured here and retain their existing behaviour.
            if (argsCtx != null && (v.Value is VBArray ? module.PrePass.PublicVariables.Contains(memberName) || ReferenceEquals(module, currentModule)
                    : TakesIndex(module.ModuleEnv, memberName)))
            {
                // The object's default member can write to a variable that's its index, as behind the bare name (measured, #8357 and #9007).
                if (v.Value is VbObject)
                    return await PastTheIndexes(await interpreter.CallDefaultMember(v, await ResolveDefaultIndex(argsCtx, v, let: false, beforeLast),
                        ctx, stmtFrames, this, fromVariable: true));
                var indices = await EvaluateCallArgs(argsCtx, beforeLast);
                if (IndexError(v) is { } indexError)
                    throw new VBRunTimeException(ctx, indexError);
                v = await IndexResult(v, indices, ctx);
            }
            return await PastTheIndexes(v);
        }

        throw new VBMethodOrDataMemberNotFoundException(memberName, Vb6Value.ValueType.EmptyVariant);
    }

    /// <summary>
    /// An array element as it reads (#987, measured): a Variant's when the array holds Variants (`Dim v(1)`, Array()) or
    /// was reached through a Variant (`va(0)`, with `va = a` and `a` an Integer array), and typed when a declared
    /// scalar-element array is read through its own name. The element's stored flag does not decide it: a Variant
    /// element holding the literal 5 is a Variant (`w(0) * 7000` is 35000), and so is anything else a Variant array holds.
    /// An object element keeps its array's declaration, and a UDT element is left as it is.
    /// </summary>
    internal static Vb6Value ElementAsRead(Vb6Value holder, VBArray array, Vb6Value element) =>
        holder.HeldAsVariant || array.ElementType is not { } type || type == Vb6Value.ValueType.EmptyVariant ? element.AsVariant()
        : VbNumeric.IsDeclarableScalar(type) ? element.AsFixedType()
        : array.DeclaredControlView == "Form" ? element.ViewedAs("Form")
        : array.DeclaredControlView is { } controlClass ? element.ViewedFromObjectArray(controlClass)
        : type == Vb6Value.ValueType.Object && array.DeclaredClass is null ? element.ViewedAs("Object")
        : string.Equals(array.DeclaredClass, "Control", StringComparison.OrdinalIgnoreCase)
            || string.Equals(array.DeclaredClass, "VB.Control", StringComparison.OrdinalIgnoreCase) ? element.ViewedFromSlot("Control")
        : type == Vb6Value.ValueType.Object && array.DeclaredClass is { } declaredClass
            ? element.ViewedFromObjectArray(declaredClass)
        : element;

    // Read a UDT field chain (`e.City`, `e.Address.City`) — navigate owned bags, returning the final field's
    // value (a nested-UDT field returns the live reference; the immediate consumer, a Let/ByVal, deep-copies it).
    private async Task<Vb6Value> GetUdtField(Vb6Value root, VB6Parser.ICS_S_MemberCallContext[] members,
        Antlr4.Runtime.ParserRuleContext ctx, Action<IByRefTarget>? captureReference = null,
        IReadOnlyList<VBArray>? through = null)
    {
        var current = root;
        foreach (var m in members)
        {
            if (current.Value is not VbUdt && (current.Type == Vb6Value.ValueType.Object || current.Value is VbCollection or ControlFont or Control or PanelPicture or ICSharpProxy))
            {
                captureReference = null;
                var lateBound = IsLateBoundMemberRead(current);
                current = await ResolveMemberIndexed(current, m, ctx);
                if (lateBound)
                    current = current.AsVariant();
                continue;
            }
            if (current.Value is not VbUdt bag)
                throw new VBRunTimeException(ctx, VBStandardError.TypeMismatch, "Member access on a non-UDT value");
            if (current.HeldAsVariant)
                captureReference = null;
            var fieldName = MemberName(m);
            current = await interpreter.Loading((Bag: bag, Name: fieldName, Context: ctx),
                static s => s.Bag.TryGet(s.Name, out var value) ? value
                    : throw new VBRunTimeException(s.Context, VBStandardError.MethodOrDataMemberNotFound, s.Name));
            if (m.iCS_S_ProcedureOrArrayCall() is { } indexed)
            {
                var groups = ParenGroups(indexed);
                // #7037: capture the storage during the read so each subscript is evaluated only once. An array the field holds as a
                // Variant is written through to as well (measured, #8197).
                if (captureReference is not null
                    && current.Value is VBArray { IsParamArray: false } array
                    && indexed.ambiguousIdentifier() is not null && indexed.dictionaryCallStmt() is null
                    && groups.Count > 0 && groups.All(group => group is not null))
                {
                    if (indexed.typeHint() is { } hint)
                        RefuseMismatchedStorageCharacter(array.ElementType, hint);
                    var later = new LaterGroups(this, groups, ctx);
                    (current, ArrayElementRef? reference) = await ReadArgElement(current, array,
                        await ResolveSubscripts(await EvaluateCallArgs(groups[0], groups.Count > 1 ? later.Evaluate : null)), ctx);
                    if (groups.Count > 1)
                        (current, reference) = await ReadArgElementWithin(current, [array], await later.Values(), ctx);
                    if (reference is null)
                        captureReference = null;
                    else if (m == members[^1])
                        captureReference(through is { Count: > 0 }
                            ? reference with { Through = [.. through, .. reference.Through] }
                            : reference);
                    else
                        through = [.. through ?? [], .. reference.Through, reference.Array];
                    continue;
                }
                // `Grow R.D()` names the whole field, as `Grow R.D` does (measured, #8045 and #9014).
                if (captureReference is not null && m == members[^1] && !current.HeldAsVariant
                    && current.Value is VBArray && groups is [null] && indexed.ambiguousIdentifier() is not null
                    && indexed.typeHint() is null && indexed.dictionaryCallStmt() is null)
                    captureReference(new UdtFieldRef(bag, fieldName) { Through = through ?? [] });
                captureReference = null;
                if (MemberArgs(m) is { } first)
                {
                    var args = current.Value is VBArray ? await EvaluateIndexArgs(first) : await EvaluateDefaultMemberArgs(first);
                    if (bag.DeclaredTypeOf(fieldName) == Vb6Value.ValueType.Long)
                        throw new VBCompileErrorException("Expected array");
                    current = await IndexUdtField(current, args, ctx);
                }
                // Empty groups have no new measurement here; retain the existing first-group read for them.
                if (groups.All(group => group is not null))
                    foreach (var args in groups.Skip(1))
                        current = await IndexUdtField(current, await EvaluateDefaultMemberArgs(args), ctx);
            }
            if (BangOf(m) is not null)
            {
                captureReference = null;
                current = await MemberBang(current, m);
            }
            else if (m.iCS_S_ProcedureOrArrayCall() is null && m == members[^1] && captureReference is not null)
            {
                // `Bump R.X&` passes the field, its character checked against the field's type, as `Bump G&` is (#742).
                if (m.iCS_S_VariableOrProcedureCall()?.typeHint() is { } hint)
                    RefuseMismatchedStorageCharacter(bag.DeclaredTypeOf(fieldName), hint);
                captureReference(new UdtFieldRef(bag, fieldName) { Through = through ?? [] });
            }
        }
        return current;
    }

    // #4925: field arguments distinguish a typed scalar (Expected array), a Variant (13), and Nothing (91).
    internal Task<Vb6Value> IndexUdtField(Vb6Value value, IReadOnlyList<Vb6Value> args, Antlr4.Runtime.ParserRuleContext ctx)
    {
        if (value.Value is null && (value.Type == Vb6Value.ValueType.Object || value.Type == Vb6Value.ValueType.Nothing))
            throw new VBRunTimeException(ctx, VBStandardError.ObjectVariableOrWithBlockVariableNotSet);
        if (value.Value is not VBArray && value.HasFixedType
            && (value.Type == Vb6Value.ValueType.Integer || value.Type == Vb6Value.ValueType.String))
            throw new VBCompileErrorException("Expected array");
        return IndexResult(value, args, ctx);
    }

    // The identifier of a member-call segment (`.Foo` or `.Foo(args)`). A ProcedureOrArrayCall head can be a
    // baseType token (e.g. `.Currency`) rather than an ambiguousIdentifier, so the inner accessor needs its own
    // null-guard — otherwise it NREs instead of falling through to the clean "malformed" error.
    internal static string MemberName(VB6Parser.ICS_S_MemberCallContext m)
        => m.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier().CachedText()
           ?? m.iCS_S_ProcedureOrArrayCall()?.ambiguousIdentifier()?.GetText()
           ?? m.graphicsKeywordName()?.CachedText()
           ?? throw new VBCompileErrorException("Malformed or unsupported qualified member call");

    // The first argsCall of a `.Foo(args)` member segment, or null for a bare `.Foo`. A later one indexes the result, which
    // ResolveMemberIndexed applies (#1476): it used to be dropped, with the first, so `k.Echo("m n")(1)` called Echo with none.
    private static VB6Parser.ArgsCallContext? MemberArgs(VB6Parser.ICS_S_MemberCallContext m)
        => m.iCS_S_ProcedureOrArrayCall() is { } p && ParenGroups(p) is [var first, ..] ? first : null;

    // A member segment with index groups after its first, `k.Items()(1)` (#1476): the later groups first, the last of them
    // first, then the member with its first group, then its result indexed with each, as for a bare name.
    private async Task<Vb6Value> ResolveMemberIndexed(Vb6Value current, VB6Parser.ICS_S_MemberCallContext member,
        Antlr4.Runtime.ParserRuleContext ctx)
    {
        if (member.iCS_S_ProcedureOrArrayCall() is not { } call || ParenGroups(call) is not { Count: > 1 } groups)
            return await MemberBang(await ResolveOneMember(current, member, ctx), member);
        var later = new LaterGroups(this, groups, ctx);
        var whole = await ResolveOneMember(current, member, ctx, later.Evaluate);
        return await MemberBang(await IndexAll(whole, await later.Values(), ctx), member);
    }

    /// <summary>Whether a member is found through the object's own class or form, or one it implements, as VB6 compiles it.</summary>
    internal bool IsBoundToOwnClass(Vb6Value receiver, VbObject obj) => receiver.DeclaredAs is { } type
        && (type.Equals(obj.ClassName, StringComparison.OrdinalIgnoreCase) || interpreter.ProjectClassFor(type) is not null);

    /// <summary>Reads a member with all its index groups but the last, which the store being made goes through (#8369).</summary>
    internal async Task<Vb6Value> ReadButLastIndex(Vb6Value current, VB6Parser.ICS_S_MemberCallContext member,
        IReadOnlyList<VB6Parser.ArgsCallContext?> groups, Antlr4.Runtime.ParserRuleContext ctx)
    {
        var later = new LaterGroups(this, [.. groups.SkipLast(1)], ctx);
        return await IndexAll(await ResolveOneMember(current, member, ctx, later.Evaluate), await later.Values(), ctx);
    }

    /// <summary>The same for a bare name.</summary>
    internal async Task<Vb6Value> EvaluateButLastIndex(VB6Parser.ICS_S_ProcedureOrArrayCallContext call,
        IReadOnlyList<VB6Parser.ArgsCallContext?> groups)
    {
        var later = new LaterGroups(this, [.. groups.SkipLast(1)], call);
        var first = await EvaluateCallOrElement(call, groups[0], later.Evaluate) as Vb6Value?
            ?? throw new NotImplementedException($"storing into {call.GetText()} is not implemented (#1476)");
        return await IndexAll(first, await later.Values(), call);
    }

    // `.F!Command1`: the name is looked up in what the member gives, here as at the start of a chain (measured, #8210).
    internal async ValueTask<Vb6Value> MemberBang(Vb6Value value, VB6Parser.ICS_S_MemberCallContext member) => BangOf(member) is { } bang
        ? await ReadBangChain(value, bang, member.iCS_S_VariableOrProcedureCall()?.dictionaryCallTail()
            ?? member.iCS_S_ProcedureOrArrayCall()?.dictionaryCallTail())
        : value;

    internal static VB6Parser.DictionaryCallStmtContext? BangOf(VB6Parser.ICS_S_MemberCallContext member) =>
        member.iCS_S_VariableOrProcedureCall()?.dictionaryCallStmt() ?? member.iCS_S_ProcedureOrArrayCall()?.dictionaryCallStmt();

    public override async Task<object?> VisitVsAmp(VB6Parser.VsAmpContext context)
    {
        var leftRaw = await EvaluateValueFast(context.valueStmt(0));
        var left = ObjectAsValue.Operand(await OperandDefault(leftRaw, OperandOf.Arithmetic), context);
        var rightRaw = await EvaluateValueFast(context.valueStmt(1));
        if (left.IsOddByteString && !leftRaw.IsOddByteString)
            throw Vb6Value.OddBytesNotImplemented("Concatenation (&)");
        if (left.IsOddByteString || rightRaw.IsOddByteString)
        {
            // Nothing is no operand here either, and its 13 can be trapped, where the refusal below can't.
            OnlyOperand(left, context);
            OnlyOperand(rightRaw, context);
            return Concatenate(leftRaw, rightRaw);
        }
        var right = ObjectAsValue.IsNothingInAVariant(left) ? await OperandBesideNothing(rightRaw, context)
            : ObjectAsValue.Operand(await OperandDefault(rightRaw, OperandOf.Arithmetic), context);
        if (right.IsOddByteString) throw Vb6Value.OddBytesNotImplemented("Concatenation (&)");
        return Concatenate(OnlyOperand(left, context), OnlyOperand(right, context));
    }

    /// <summary><c>&amp;</c> on two values, as <see cref="VisitVsAmp"/> and an <c>#If</c>'s expression apply it.</summary>
    internal static Vb6Value Concatenate(Vb6Value leftValue, Vb6Value rightValue)
    {
        // A Variant holding a Byte array joins as the String of its bytes. The array's own name doesn't compile there (measured, #8828).
        if (leftValue is { HeldAsVariant: true, Type.IsArray: true })
            leftValue = Vb6Value.BytesAsText(leftValue).AsVariant();
        if (rightValue is { HeldAsVariant: true, Type.IsArray: true })
            rightValue = Vb6Value.BytesAsText(rightValue).AsVariant();
        if (leftValue.IsOddByteString || rightValue.IsOddByteString)
        {
            static byte[] Bytes(Vb6Value v) => v.IsNull || v.Type == Vb6Value.ValueType.EmptyVariant ? []
                : v.IsOddByteString || v.Type == Vb6Value.ValueType.String ? v.StringBytes()
                : v.Value is IConvertible ? new Vb6Value(AmpString(v)).StringBytes()   // a number or True as its text (measured, #8828)
                : throw Vb6Value.OddBytesNotImplemented("Concatenation (&)");
            var byteJoined = Vb6Value.FromStringBytes([.. Bytes(leftValue), .. Bytes(rightValue)]);
            if (leftValue.IsNull || rightValue.IsNull) return byteJoined.AsVariant();
            return Typed(leftValue, rightValue, byteJoined);
        }
        if (leftValue.IsNull && rightValue.IsNull)
            return Vb6Value.Null;
        // Null and Empty both concatenate as "" (Empty.Value is null, so the old code NPE'd on it).
        // Null is a Variant, the literal too, so the text is one (measured, #8838).
        if (leftValue.IsNull)
            return new Vb6Value(AmpString(rightValue)).AsVariant();
        if (rightValue.IsNull)
            return new Vb6Value(AmpString(leftValue)).AsVariant();
        // Typed when both sides are, as `"1" & "0"` is, and a Variant's when either is, as `Chr(49) & "0"` is (measured,
        // #987: a Select Case on each against `Case Is > 9`).
        var joined = new Vb6Value(AmpString(leftValue) + AmpString(rightValue));
        return Typed(leftValue, rightValue, joined);
    }

    private static string AmpString(Vb6Value v) => VbDisplay.ToText(v);

    private static bool IsErrorOrArray(Vb6Value v) => v.Type == Vb6Value.ValueType.Error || v.Value is VBArray;

    // An operand of Like as text: an array is 13 and Nothing 91, as a conversion's are (measured).
    private static string LikeOperand(Vb6Value v) => VbDisplay.ToText(VB6BuiltIns.RefuseNonScalar(v));

    /// <summary>An operator's result: a Variant's when either operand is, and typed when both are, for every operator (measured, #987 and
    /// #8838). Beside a value nobody has marked, it's as the operator produced it.</summary>
    private static Vb6Value Typed(Vb6Value left, Vb6Value right, Vb6Value result) =>
        left.HeldAsVariant || right.HeldAsVariant ? result.AsVariant()
        : left.HasFixedType && right.HasFixedType ? result.AsFixedType()
        : result;

    // `+` and `-`, one level of the grammar, so taken left to right (#1074).
    public override async Task<object?> VisitVsAdd(VB6Parser.VsAddContext context)
    {
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues(), nullAnswers: true);
        return AddOrSubtract(leftValue, rightValue, context.MINUS() != null, context);
    }

    /// <summary><c>+</c> or <c>-</c> on two values, as <see cref="VisitVsAdd"/> and an <c>#If</c>'s expression apply them.</summary>
    internal static Vb6Value AddOrSubtract(Vb6Value leftValue, Vb6Value rightValue, bool subtract, Antlr4.Runtime.ParserRuleContext context)
    {
        if (leftValue.IsOddByteString || rightValue.IsOddByteString)
        {
            // Text joins byte by byte, and beside Empty stays as it is. Beside anything else it's read as a number (measured).
            if (!subtract && (leftValue.IsText || leftValue.Type == Vb6Value.ValueType.EmptyVariant)
                && (rightValue.IsText || rightValue.Type == Vb6Value.ValueType.EmptyVariant))
                return Concatenate(leftValue, rightValue);
            (leftValue, rightValue) = (leftValue.AsNumberText(), rightValue.AsNumberText());
        }
        if (leftValue.Type == Vb6Value.ValueType.Null || rightValue.Type == Vb6Value.ValueType.Null)
        {
            VbNumeric.CheckBesideNull(leftValue.IsNull ? rightValue : leftValue, subtract ? '-' : '+', context);
            return Vb6Value.Null;
        }
        if (!subtract && (leftValue.Type == Vb6Value.ValueType.AutomationUnsignedLong || rightValue.Type == Vb6Value.ValueType.AutomationUnsignedLong))
            throw new VBRunTimeException(context, VBStandardError.VariableUsesATypeNotSupportedInVisualBasic);
        if (subtract)
            return Typed(leftValue, rightValue, VbNumeric.Sub(leftValue, rightValue, context));
        if (leftValue.Type == Vb6Value.ValueType.String && rightValue.Type == Vb6Value.ValueType.String)
        {
            var joined = new Vb6Value((string)leftValue.Value! + (string)rightValue.Value!);   // VB6: String + String concatenates
            return Typed(leftValue, rightValue, joined);
        }
        // A String beside Empty is the String, both ways round: `"6" + Empty` and `Empty + "6"` are the String "6"
        // (measured, #1047). Any other operand beside a String reads the String as a number.
        if (leftValue.Type == Vb6Value.ValueType.String && rightValue.Type == Vb6Value.ValueType.EmptyVariant)
            return new Vb6Value((string)leftValue.Value!);
        if (leftValue.Type == Vb6Value.ValueType.EmptyVariant && rightValue.Type == Vb6Value.ValueType.String)
            return new Vb6Value((string)rightValue.Value!);
        return Typed(leftValue, rightValue, VbNumeric.Add(leftValue, rightValue, context));
    }

    // `*` and `/`, one level of the grammar (#1074).
    public override async Task<object?> VisitVsMult(VB6Parser.VsMultContext context)
    {
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues(), nullAnswers: true);
        return MultiplyOrDivide(leftValue, rightValue, context.DIV() != null, context);
    }

    /// <summary><c>*</c> or <c>/</c> on two values, as <see cref="VisitVsMult"/> and an <c>#If</c>'s expression apply them.</summary>
    internal static Vb6Value MultiplyOrDivide(Vb6Value leftValue, Vb6Value rightValue, bool divide, Antlr4.Runtime.ParserRuleContext context)
    {
        (leftValue, rightValue) = (leftValue.AsNumberText(), rightValue.AsNumberText());
        if (leftValue.Type == Vb6Value.ValueType.Null || rightValue.Type == Vb6Value.ValueType.Null)
        {
            VbNumeric.CheckBesideNull(leftValue.IsNull ? rightValue : leftValue, '*', context);
            return Vb6Value.Null;
        }
        if (!divide && (leftValue.Type == Vb6Value.ValueType.AutomationUnsignedLong || rightValue.Type == Vb6Value.ValueType.AutomationUnsignedLong))
            throw new VBRunTimeException(context, VBStandardError.VariableUsesATypeNotSupportedInVisualBasic);
        return Typed(leftValue, rightValue, divide
            ? VbNumeric.RealDivide(leftValue, rightValue, context)
            : VbNumeric.Mul(leftValue, rightValue, context));
    }

    public override async Task<object?> VisitVsMod(VB6Parser.VsModContext context)
    {
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues());
        return Modulo(leftValue, rightValue, context);
    }

    internal static Vb6Value Modulo(Vb6Value leftValue, Vb6Value rightValue, Antlr4.Runtime.ParserRuleContext context)
    {
        (leftValue, rightValue) = (leftValue.AsNumberText(), rightValue.AsNumberText());
        if (leftValue.Type == Vb6Value.ValueType.Null || rightValue.Type == Vb6Value.ValueType.Null)
        {
            VbNumeric.CheckBesideNull(leftValue.IsNull ? rightValue : leftValue, '\\', context);
            return Vb6Value.Null;
        }
        return Typed(leftValue, rightValue, VbNumeric.Modulo(leftValue, rightValue, context));
    }

    public async override Task<object?> VisitVsDiv(VB6Parser.VsDivContext context)
    {
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues());
        return IntegerDivide(leftValue, rightValue, context);
    }

    internal static Vb6Value IntegerDivide(Vb6Value leftValue, Vb6Value rightValue, Antlr4.Runtime.ParserRuleContext context)
    {
        (leftValue, rightValue) = (leftValue.AsNumberText(), rightValue.AsNumberText());
        if (leftValue.Type == Vb6Value.ValueType.Null || rightValue.Type == Vb6Value.ValueType.Null)
        {
            VbNumeric.CheckBesideNull(leftValue.IsNull ? rightValue : leftValue, '\\', context);
            return Vb6Value.Null;
        }
        return Typed(leftValue, rightValue, VbNumeric.IntDivide(leftValue, rightValue, context));
    }

    public override async Task<object?> VisitVsPow(VB6Parser.VsPowContext context)
    {
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues());
        return Power(leftValue, rightValue, context);
    }

    internal static Vb6Value Power(Vb6Value leftValue, Vb6Value rightValue, Antlr4.Runtime.ParserRuleContext context)
    {
        (leftValue, rightValue) = (leftValue.AsNumberText(), rightValue.AsNumberText());
        if (leftValue.Type == Vb6Value.ValueType.Null || rightValue.Type == Vb6Value.ValueType.Null)
        {
            VbNumeric.CheckBesideNull(leftValue.IsNull ? rightValue : leftValue, '^', context);
            return Vb6Value.Null;
        }
        return Typed(leftValue, rightValue, VbNumeric.Power(leftValue, rightValue, context));
    }

    // Every comparison is one level of the grammar, Like and Is included, so `1 < 2 = True` is (1 < 2) = True and
    // `Nothing Is Nothing = True` is True (measured, #1074).
    public override async Task<object?> VisitVsCompare(VB6Parser.VsCompareContext context)
    {
        if (context.LIKE() != null)
        {
            // Null on either side is Null; anything else is taken as the text & would make of it (#1547).
            var (text, pattern) = await GetTwoValuesFast(context.CachedValues());
            (text, pattern) = (text.WholeCharacters(), pattern.WholeCharacters());
            // An Error value or an array is 13, even beside Null (measured, #8138).
            if (IsErrorOrArray(text) || IsErrorOrArray(pattern))
                throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
            if (text.IsNull || pattern.IsNull)
                return Vb6Value.Null;
            return Typed(text, pattern, new Vb6Value(VbLike.Matches(LikeOperand(text), LikeOperand(pattern),
                currentModule?.PrePass.OptionCompareText == true)));
        }
        if (context.IS() != null)
        {
            // Reference identity on the underlying object (Nothing = null). One line covers a Is b, x Is Nothing,
            // and Nothing Is Nothing — NOT Vb6Value equality (which would run numeric coercion).
            var leftObject = await EvaluateValueFast(context.valueStmt(0));
            var rightObject = await EvaluateValueFast(context.valueStmt(1));
            leftObject.RefuseOddBytes("Is");
            rightObject.RefuseOddBytes("Is");
            if (leftObject.Type == Vb6Value.ValueType.Error || rightObject.Type == Vb6Value.ValueType.Error)
                throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
            return new Vb6Value(ReferenceEquals(Held(leftObject), Held(rightObject))).AsFixedType();   // typed (measured, #8838)

            static object? Held(Vb6Value value) => value.IsNothingOrZero ? null : value.Value;
        }
        // Option Compare is the module's where the comparison is written: a Binary module's function called from a Text
        // module compares as Binary (measured, #1567).
        var compareText = currentModule?.PrePass.OptionCompareText == true;
        var (leftValue, rightValue, fixedType, heldAsVariant) = await GetComparisonValues(context.CachedValues());
        Vb6Value Result(bool value)
        {
            var result = new Vb6Value(value);
            return fixedType ? result.AsFixedType() : heldAsVariant ? result.AsVariant() : result;
        }
        if (context.EQ() != null || context.NEQ() != null)
        {
            if (leftValue.IsOddByteString || rightValue.IsOddByteString)
                return Result((Vb6Value.CompareHalves(leftValue, rightValue, compareText) == 0) == (context.EQ() != null));
            if (leftValue.IsNull || rightValue.IsNull)
                return Vb6Value.Null;
            var equal = StringCompare(leftValue, rightValue, compareText) is int same ? same == 0 : leftValue.Equals(rightValue);
            return Result(equal == (context.EQ() != null));
        }
        var order = context.LT() != null ? Order.Less
            : context.GT() != null ? Order.Greater
            : context.LEQ() != null ? Order.LessOrEqual
            : Order.GreaterOrEqual;
        if (leftValue.IsOddByteString || rightValue.IsOddByteString)
            return Result(Holds(order, Vb6Value.CompareHalves(leftValue, rightValue, compareText), 0));
        // Null on either side is Null, as it is for = and <>, and two Empty values are equal (#7912, measured). Both raised 13.
        if (leftValue.IsNull || rightValue.IsNull)
            return Vb6Value.Null;
        if (leftValue.Type == Vb6Value.ValueType.EmptyVariant && rightValue.Type == Vb6Value.ValueType.EmptyVariant)
            return Result(Holds(order, 0, 0));
        // Two strings compare ordinally under Option Compare Binary (oracle-verified: "B" < "a", "10" < "9"), and as text
        // under Option Compare Text. Mixed String/number operands were reconciled above (#211).
        if (StringCompare(leftValue, rightValue, compareText) is int sc)
            return Result(Holds(order, sc, 0));
        if (leftValue.Type == Vb6Value.ValueType.Boolean && rightValue.Type == Vb6Value.ValueType.Boolean)
            return Result(Holds(order, leftValue.Value is true ? -1 : 0, rightValue.Value is true ? -1 : 0));
        if (leftValue.Value is decimal leftDecimal && rightValue.Value is decimal rightDecimal)
            return Result(Holds(order, leftDecimal, rightDecimal));
        if (leftValue.Type == Vb6Value.ValueType.Error && rightValue.Type == Vb6Value.ValueType.Error)
            return Result(Holds(order, leftValue.ErrorOrder, rightValue.ErrorOrder));
        if (TryUnpack(leftValue, rightValue, out int leftInt, out int rightInt))
            return Result(Holds(order, leftInt, rightInt));
        if (TryUnpack(leftValue, rightValue, out float leftFloat, out float rightFloat))
            return Result(Holds(order, leftFloat, rightFloat));
        if (TryUnpack(leftValue, rightValue, out double leftDouble, out double rightDouble))
            return Result(Holds(order, leftDouble, rightDouble));
        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
    }

    private enum Order { Less, Greater, LessOrEqual, GreaterOrEqual }

    // The operator itself, on the operands' own type, as each comparison had it: a NaN compares false every way.
    private static bool Holds<T>(Order order, T left, T right) where T : System.Numerics.IComparisonOperators<T, T, bool> =>
        order switch
        {
            Order.Less => left < right,
            Order.Greater => left > right,
            Order.LessOrEqual => left <= right,
            _ => left >= right,
        };

    // The comparison operators' order when BOTH operands are String: ordinal under Option Compare Binary (verified against
    // vb6.exe), and vb6.exe's text compare under Option Compare Text (VbTextCompare). Returns null when the pair is not two
    // strings, so the caller falls through to the numeric path.
    private static int? StringCompare(Vb6Value left, Vb6Value right, bool text)
        => left.Type == Vb6Value.ValueType.String && right.Type == Vb6Value.ValueType.String
            ? left.TryCompareTo(right, text)
            : null;

    public override async Task<object?> VisitVsAnd(VB6Parser.VsAndContext context)
    {
        // The RAW pair, not the coerced one. GetTwoValuesSameTypes promotes both operands to a common
        // numeric type and throws on any mix it cannot unify — which loses the per-operand width the
        // result ladder is defined over (Byte with Integer is Integer; Byte with Byte stays Byte) and
        // rejects the ordinary `True And 2` and `"12" And 10` outright. Bitwise operators do not coerce
        // to a common type; they reduce each operand to bits independently. (#166)
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues());
        return And(leftValue, rightValue, context);
    }

    internal static Vb6Value And(Vb6Value leftValue, Vb6Value rightValue, Antlr4.Runtime.ParserRuleContext context)
    {
        if (UsesNullBitwiseRule(leftValue, rightValue))
            return BitwiseWithNull(leftValue, rightValue, static bits => bits == 0, context);
        if (TryBitwise(leftValue, rightValue, static (a, b) => a & b, out var and)) return and;
        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
    }

    public override async Task<object?> VisitVsOr(VB6Parser.VsOrContext context)
    {
        // The RAW pair, not the coerced one. GetTwoValuesSameTypes promotes both operands to a common
        // numeric type and throws on any mix it cannot unify — which loses the per-operand width the
        // result ladder is defined over (Byte with Integer is Integer; Byte with Byte stays Byte) and
        // rejects the ordinary `True And 2` and `"12" And 10` outright. Bitwise operators do not coerce
        // to a common type; they reduce each operand to bits independently. (#166)
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues());
        return Or(leftValue, rightValue, context);
    }

    internal static Vb6Value Or(Vb6Value leftValue, Vb6Value rightValue, Antlr4.Runtime.ParserRuleContext context)
    {
        if (UsesNullBitwiseRule(leftValue, rightValue))
            return BitwiseWithNull(leftValue, rightValue, static bits => bits != 0, context);
        if (TryBitwise(leftValue, rightValue, static (a, b) => a | b, out var or)) return or;
        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
    }

    public override async Task<object?> VisitVsXor(VB6Parser.VsXorContext context)
    {
        // The RAW pair, not the coerced one. GetTwoValuesSameTypes promotes both operands to a common
        // numeric type and throws on any mix it cannot unify — which loses the per-operand width the
        // result ladder is defined over (Byte with Integer is Integer; Byte with Byte stays Byte) and
        // rejects the ordinary `True And 2` and `"12" And 10` outright. Bitwise operators do not coerce
        // to a common type; they reduce each operand to bits independently. (#166)
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues());
        return Xor(leftValue, rightValue, context);
    }

    internal static Vb6Value Xor(Vb6Value leftValue, Vb6Value rightValue, Antlr4.Runtime.ParserRuleContext context)
    {
        if (UsesNullBitwiseRule(leftValue, rightValue))
            return BitwiseWithNull(leftValue, rightValue, static _ => false, context);
        if (TryBitwise(leftValue, rightValue, static (a, b) => a ^ b, out var xor)) return xor;
        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
    }

    public override async Task<object?> VisitVsNegation(VB6Parser.VsNegationContext context)
    {
        return Negation(OnlyOperand(await EvaluateOperandFast(context.valueStmt()), context), context);
    }

    internal static Vb6Value Negation(Vb6Value value, Antlr4.Runtime.ParserRuleContext context)
    {
        value = value.AsNumberText();
        if (value.Type == Vb6Value.ValueType.Null)
            return Vb6Value.Null;
        var negated = VbNumeric.Negate(value, context);
        return Typed(value, value, negated);
    }

    private const long AnAddress = 0x10000;

    public override async Task<object?> VisitVsNot(VB6Parser.VsNotContext context)
    {
        var operand = await EvaluateValueFast(context.valueStmt());
        // `If Not Not a Then` asks whether an array has elements: Not takes a declared array as a Long, 0 while it has none and some other number once it
        // has, which in VB6 is an address. No other operator takes one, and an array in a Variant, or from Array(), is 13 (measured, #8865).
        if (operand.Value is VBArray array && !operand.HeldAsVariant
            && TryGetArgLocation(context.valueStmt()) is { } slot && interpreter.ExecutionContext.State.IsDeclaredArray(slot))
            operand = new Vb6Value(array.IsDefined ? AnAddress : 0L).AsFixedType();
        var value = ObjectAsValue.Operand(await OperandDefault(operand, OperandOf.Arithmetic, "Not"), context);
        return Not(OnlyOperand(value, context), context);
    }

    internal static Vb6Value Not(Vb6Value value, Antlr4.Runtime.ParserRuleContext context)
    {
        value = value.AsNumberText();
        if (value.Type == Vb6Value.ValueType.Null)
            return Vb6Value.Null;
        // Not keeps its operand's OWN width rather than promoting: Not CByte(5) is 250, an eight-bit
        // complement, not -6. (#166)
        if (VbBitwise.TryUnpack(value, value.HeldAsVariant, out var bits, out var width))
            return Typed(value, value, VbBitwise.Not(bits, width));
        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
    }

    public override async Task<object?> VisitVsEqv(VB6Parser.VsEqvContext context)
    {
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues());   // raw — see VisitVsAnd
        return Eqv(leftValue, rightValue, context);
    }

    internal static Vb6Value Eqv(Vb6Value leftValue, Vb6Value rightValue, Antlr4.Runtime.ParserRuleContext context)
    {
        if (UsesNullBitwiseRule(leftValue, rightValue))
            return BitwiseWithNull(leftValue, rightValue, static _ => false, context);
        if (leftValue.IsNull || rightValue.IsNull)
            return Vb6Value.Null;
        if (TryBitwise(leftValue, rightValue, static (a, b) => ~(a ^ b), out var eqv)) return eqv;
        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
    }

    public override async Task<object?> VisitVsImp(VB6Parser.VsImpContext context)
    {
        var (leftValue, rightValue) = await GetOperandsFast(context.CachedValues());   // raw — see VisitVsAnd
        return Imp(leftValue, rightValue, context);
    }

    internal static Vb6Value Imp(Vb6Value leftValue, Vb6Value rightValue, Antlr4.Runtime.ParserRuleContext context)
    {
        if (UsesNullBitwiseRule(leftValue, rightValue))
        {
            if (!leftValue.IsNull)
            {
                var (bits, width) = UnpackNullBitwiseOperand(leftValue, context);
                leftValue = VbBitwise.Not(bits, width);
            }
            return Or(leftValue, rightValue, context);
        }
        if (TryBitwise(leftValue, rightValue, static (a, b) => ~a | b, out var imp)) return imp;
        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
    }

    public override Task<object?> VisitVsAddressOf(VB6Parser.VsAddressOfContext context) => throw new NotImplementedException("ADDRESSOF is not implemented");

    public override async Task<object?> VisitVsStruct(VB6Parser.VsStructContext context) => await ReadParentheses(context, takesObject: null);

    // `takesObject` null asks where the parentheses stand, and only once there's an object in them: `(a + b)` in a loop needn't.
    private async ValueTask<Vb6Value> ReadParentheses(VB6Parser.VsStructContext context, bool? takesObject)
    {
        if (context.CachedValues() is not [var operand])
            throw new NotImplementedException("Only single element supported");
        // `((c))` reads once, as `(c)` does.
        if (operand is VB6Parser.VsStructContext inner)
            return await ReadParentheses(inner, takesObject);

        // Only evaluating `x.y` tells whether it's a Type's field or a call, so it's evaluated as a ByRef argument is.
        CallArg? member = (operand as VB6Parser.VsICSContext)?.implicitCallStmt_InStmt()?.iCS_S_MembersCall() is null
            ? null : await ResolveArg(operand, byVal: false);
        var value = member?.Value ?? await EvaluateValueFast(operand);
        if (!value.IsObject)
            return value;
        // A parameter As Object, and a Function's own name inside one As Object, read as a Variant's does, and aren't one here.
        var handsOn = (takesObject ?? TakesObject(context))
            && ((operand as VB6Parser.VsICSContext)?.implicitCallStmt_InStmt()?.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier() is not { } bare
                || !env.ObjectParameters.Contains(bare.CachedText())
                    && !(env.ReturnsObject && string.Equals(bare.CachedText(), env.ReturnName, StringComparison.OrdinalIgnoreCase)));
        var isVariable = member is { } read ? read.Location is not null || read.Ref is UdtFieldRef or ArrayElementRef or SlotRef : NamesVariable(operand);
        var hasDefault = HasDefault(value);
        Vb6Value given;
        try
        {
            given = await ObjectInParentheses(context, value, handsOn, isVariable);
        }
        catch (VBRunTimeException) when (!hasDefault && IsGivenToArray(context))
        {
            // `Array((k))` is 13 where any other place has 438, 91 or 450 (measured, #8155).
            throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
        }
        // An object declared As Object whose default member gives a number: 13 from Set and 424 from Is (measured, #8885).
        if (hasDefault && !given.IsObject)
        {
            if (Outside(context) is VB6Parser.SetStmtContext)
                throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
            if (Outside(context) is VB6Parser.VsCompareContext compare && compare.IS() is not null)
                throw new VBRunTimeException(context, VBStandardError.ObjectRequired);
        }
        return given;
    }

    private bool IsGivenToArray(VB6Parser.VsStructContext context) =>
        Outside(context) is VB6Parser.ArgCallContext { Parent: VB6Parser.ArgsCallContext { Parent: VB6Parser.ICS_S_ProcedureOrArrayCallContext call } }
        && string.Equals(call.ambiguousIdentifier()?.CachedText(), "Array", StringComparison.OrdinalIgnoreCase)
        && !interpreter.TryResolveProcedure("Array", currentModule, out _, out _);

    /// <summary>
    /// An object in parentheses, anywhere: its default member's value, 438 when it has none and 91 when it's Nothing, and a form's
    /// <c>Controls</c> (measured, #8106, #8155). What a call, a late-bound member or a Collection hands back in a Variant goes on as
    /// it is. So does a Variant variable's, except as an argument that VB6 passes by reference: to a ByRef parameter, a <c>ParamArray</c>,
    /// <c>CallByName</c> or a function of the library (#8885).
    /// </summary>
    private async ValueTask<Vb6Value> ObjectInParentheses(VB6Parser.VsStructContext context, Vb6Value value, bool takesObject, bool isVariable)
    {
        if (value.HeldAsVariant && (isVariable ? takesObject : !string.Equals(value.DeclaredAs, "Object", StringComparison.OrdinalIgnoreCase)))
            return value;
        if (value.Value is VbObject obj)
        {
            if (obj.ClassDef.Kind == InterpreterModuleKind.Form && !BasicInterpreter.IsLateBound(value))
                return await interpreter.Loading(obj, static form => FormMembers.Controls(form));
            // Not measured for a UserControl, which is given as it is.
            if (obj.ClassDef.Kind != InterpreterModuleKind.Form && (obj.ClassDef.Kind != InterpreterModuleKind.Class || obj.ClassDef.HostedControl))
                return value;
            if (HasDefault(value))
                return await interpreter.ReadDefaultMemberInParentheses(value, stmtFrames);
            // Its class may have one that the interface it's declared as hasn't (measured, #7580).
            if (obj.ClassDef.Kind == InterpreterModuleKind.Class)
                throw new VBRunTimeException(context, VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        return ObjectAsValue.Scalar(value, context);
    }

    // Whatever takes the value itself reads the object's default member then, as it does without the parentheses: `r = (v)`, `(v) & "s"`.
    private static bool TakesObject(VB6Parser.VsStructContext group) => Outside(group) is not (VB6Parser.ArgCallContext or VB6Parser.VsAssignContext);

    // What the parentheses stand in, however many there are.
    private static Antlr4.Runtime.RuleContext Outside(Antlr4.Runtime.RuleContext group)
    {
        while (group.Parent is VB6Parser.VsStructContext outer)
            group = outer;
        return group.Parent;
    }

    // A variable or an array's element, and not a call. `x(1)(2)` reads as an element does, even a Collection's (measured).
    private bool NamesVariable(VB6Parser.ValueStmtContext operand)
    {
        if ((operand as VB6Parser.VsICSContext)?.implicitCallStmt_InStmt() is not { } call)
            return false;
        if (call.iCS_S_VariableOrProcedureCall() is { } name)
            return name.dictionaryCallStmt() is null && env.TryGetVariableLocation(name.ambiguousIdentifier().CachedText(), out _);
        return call.iCS_S_ProcedureOrArrayCall() is { } indexed && indexed.dictionaryCallStmt() is null
            && (ParenGroups(indexed).Count > 1
                || indexed.ambiguousIdentifier() is { } array && env.TryGetVariableLocation(array.GetText(), out var slot)
                    && interpreter.ExecutionContext.State[slot].Type.IsArray);
    }

    public override async Task<object?> VisitVsNew(VB6Parser.VsNewContext context) =>
        await CreateNewObject((context.valueStmt() as VB6Parser.VsICSContext)?.implicitCallStmt_InStmt(), context);

    internal async Task<Vb6Value> CreateNewObject(VB6Parser.ImplicitCallStmt_InStmtContext? call,
        Antlr4.Runtime.ParserRuleContext context)
    {
        // `New ClassName` — the class name is a nested bare identifier; extract it SYNTACTICALLY (evaluating it
        // would try to resolve a variable and throw). `Dim o As New C1` makes its object where it is read (#435).
        if (call is not null && interpreter.LibraryClassFor(call.GetText()) is { } libraryClass)
            return interpreter.AdoptNewTemp(interpreter.NewLibraryObject(libraryClass), stmtFrames);
        if (call is not null && interpreter.IsStandaloneFont(call.GetText()))
            return new Vb6Value(ControlFont.CreateStandalone());
        // `New Collection`, and `New VBA.Collection`, the library's own (#1471).
        if (call?.iCS_S_MembersCall() is { } qualified && IsCollectionType(qualified.GetText()))
            return interpreter.AdoptNewTemp(new Vb6Value(interpreter.NewCollection()), stmtFrames);
        var className = call?.iCS_S_VariableOrProcedureCall()?.ambiguousIdentifier()?.GetText()
            ?? ProjectQualifiedClassName(call?.iCS_S_MembersCall());
        if (className is null)
        {
            if (call?.iCS_S_MembersCall() is { } members
                && members.iCS_S_VariableOrProcedureCall()?.GetText() is { } library
                && members.dictionaryCallStmt() is null
                && members.iCS_S_MemberCall() is [{ } member]
                && member.iCS_S_VariableOrProcedureCall() is not null
                && !library.Equals(interpreter.ProjectName, StringComparison.OrdinalIgnoreCase)
                && interpreter.MayBeFromUnreadLibrary(library))
                throw BasicInterpreter.LibraryClassUnavailable(members.GetText(), library);

            var expression = call?.GetText() ?? (context as VB6Parser.VsNewContext)?.valueStmt().GetText();
            throw new NotImplementedException($"New {expression} is not implemented: VB6's message for this expression is unmeasured (#7120)");
        }
        if (IsCollectionType(className) && !interpreter.Modules.TryGet(className, out _))
            return interpreter.AdoptNewTemp(new Vb6Value(interpreter.NewCollection()), stmtFrames);
        if (className.Equals("PropertyBag", StringComparison.OrdinalIgnoreCase) && !interpreter.Modules.TryGet(className, out _))
            return new Vb6Value(new VbPropertyBag());
        // VB6 compiles New ErrObject but refuses its creation at run time (#2627).
        if (className.Equals("ErrObject", StringComparison.OrdinalIgnoreCase) && !interpreter.Modules.TryGet(className, out _))
            throw new VBRunTimeException(context, new VBStandardError(-2147221164, "Class not registered\r\n"));
        var created = Vb6Value.NewObject(await interpreter.NewObject(className)).ViewedAs(className);
        // Hold the transient in the current statement frame so a New that is never stored (consumed by a built-in
        // arg, a condition, a member read) still terminates at statement-end; a subsequent Set / ByVal-bind
        // AddRefs again so the destination out-lives the flush by exactly one net reference.
        return interpreter.AdoptNewTemp(created, stmtFrames);
    }

    private string? ProjectQualifiedClassName(VB6Parser.ICS_S_MembersCallContext? qualified)
    {
        if (qualified?.iCS_S_VariableOrProcedureCall() is not { } project
            || !project.GetText().Equals(interpreter.ProjectName, StringComparison.OrdinalIgnoreCase)
            || qualified.dictionaryCallStmt() is not null
            || qualified.iCS_S_MemberCall() is not [{ } member]
            || member.iCS_S_VariableOrProcedureCall() is not { } name)
            return null;
        return interpreter.ProjectClassFor(name.GetText())?.Name;
    }

    /// <summary>Whether a type name is VB6's Collection: <c>Collection</c> or <c>VBA.Collection</c>.</summary>
    internal static bool IsCollectionType(string name) =>
        name.Equals("Collection", StringComparison.OrdinalIgnoreCase) || name.Equals("VBA.Collection", StringComparison.OrdinalIgnoreCase);

    // Typed, whatever holds the object (measured, #8838).
    public override async Task<object?> VisitVsTypeOf(VB6Parser.VsTypeOfContext context) => (await TypeOfIs(context)).AsFixedType();

    private async Task<Vb6Value> TypeOfIs(VB6Parser.VsTypeOfContext context)
    {
        var operand = await EvaluateValueFast(context.typeOfStmt().valueStmt());
        var targetName = context.typeOfStmt().type().GetText();

        operand.RefuseOddBytes("TypeOf");
        if (operand.Value is PanelPicture { AmbientPalette: true })
            // Measured (#7699, oracle PR #7716): a Picture, a StdPicture, an IPictureDisp and an Object.
            return targetName.ToLowerInvariant() is "picture" or "stdpicture" or "ipicturedisp" or "object" ? new Vb6Value(true)
                : throw new NotImplementedException($"TypeOf Ambient.Palette Is {targetName} is not implemented (#7699)");
        // A live instance matches its own class (or the catch-all `Object`); Nothing / non-object → False.
        // (VB6 raises an error for TypeOf on a non-object — a documented simplification here.)
        // A Collection is a Collection, a VBA.Collection and an Object (measured, #1471).
        if (operand.Value is VbCollection)
            return new Vb6Value(IsCollectionType(targetName) || string.Equals(targetName, "Object", StringComparison.OrdinalIgnoreCase));
        if (interpreter.ControlClassFor(targetName) is { } controlClass)
            return new Vb6Value(controlClass.Equals(ControlObjectType.Of(operand.Value), StringComparison.OrdinalIgnoreCase));
        // A control is its class, with its library or without, a Control and an Object: a TextBox is TextBox, VB.TextBox,
        // Control and Object, and a CommonDialog MSComDlg.CommonDialog (measured, #1060). A control array and a form's
        // Controls are an Object, and Controls is not a Collection.
        if (operand.Value is Avalonia.Controls.Control control)
        {
            var className = VB6BuiltIns.ControlTypeName(control);
            // An in-box control's library is the one it was read under: MSComctlLib's ProgressBar or ComctlLib's (#1082).
            var library = control switch
            {
                VBCommonDialog => Components.InBox.CommonDialogComponentClass.Instance.Library.Name,
                VBProgressBar bar => bar.Library.Name,
                PendingControl pending => pending.Class.Library.Name,
                VBMSFlexGrid => "MSFlexGridLib",
                VBListView => "MSComctlLib",
                VBSlider => "MSComctlLib",
                VBToolbar => "MSComctlLib",
                VBMonthView => "MSComCtl2",
                VBStatusBar => "MSComctlLib",
                VBImageList => "MSComctlLib",
                VBUpDown or VBFlatScrollBar => "MSComCtl2",
                _ => "VB",
            };
            return new Vb6Value(string.Equals(targetName, "Object", StringComparison.OrdinalIgnoreCase)
                || string.Equals(targetName, "Control", StringComparison.OrdinalIgnoreCase)
                || string.Equals(targetName, className, StringComparison.OrdinalIgnoreCase)
                || string.Equals(targetName, $"{library}.{className}", StringComparison.OrdinalIgnoreCase));
        }
        if (operand.Value is ControlArrayGroup or FormControls or VbForms)
            return new Vb6Value(string.Equals(targetName, "Object", StringComparison.OrdinalIgnoreCase));
        if (operand.Value is VbObject vo)
            return new Vb6Value(string.Equals(vo.ClassName, targetName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(targetName, "Object", StringComparison.OrdinalIgnoreCase)
                // A form is a Form too, and not a Control (measured, #1060).
                || vo.ClassDef.Kind == InterpreterModuleKind.Form && string.Equals(targetName, "Form", StringComparison.OrdinalIgnoreCase)
                // …or an interface the class implements. A class that does NOT implement it is False, not an
                // error — measured, and the reason this stays a plain widening of the same expression.
                || VbInterface.Implements(vo.ClassDef, targetName));
        return new Vb6Value(false);
    }

    // `name:=value` is a named argument, which a call to a procedure or an intrinsic places (#1465). Reaching here, it was
    // given to something that does not place them yet: a control's or a form's method, or an object's (#1474).
    public override Task<object?> VisitVsAssign(VB6Parser.VsAssignContext context) =>
        throw new NotImplementedException("A named argument (" + context.implicitCallStmt_InStmt().GetText()
            + ":=) is not implemented here yet (#7723)");

    public override async Task<object?> VisitVsMid(VB6Parser.VsMidContext context)
    {
        var args = await EvaluateCallArgs(context.midStmt().argsCall());
        return await interpreter.BuiltIns.EvaluateBuiltInFunction("Mid", args);
    }

    // #5876 measures VB6 widths. A VBA7 LongLong beside Null stays on its existing path.
    private static bool UsesNullBitwiseRule(Vb6Value left, Vb6Value right) =>
        (left.IsNull || right.IsNull)
        && left.Type != Vb6Value.ValueType.LongLong && right.Type != Vb6Value.ValueType.LongLong;

    private static Vb6Value BitwiseWithNull(Vb6Value left, Vb6Value right, Func<long, bool> decidesResult,
        Antlr4.Runtime.ParserRuleContext context)
    {
        var operand = left.IsNull ? right : left;
        if (operand.IsNull)
            return Vb6Value.Null;
        var (bits, width) = UnpackNullBitwiseOperand(operand, context);
        return decidesResult(bits) ? VbBitwise.Pack(bits, width).AsVariant() : Vb6Value.Null;   // Null is a Variant, the literal too
    }

    private static (long Bits, VbBitwise.Width Width) UnpackNullBitwiseOperand(Vb6Value value,
        Antlr4.Runtime.ParserRuleContext context)
    {
        value = value.AsNumberText();
        if (VbBitwise.TryUnpack(value, besideVariant: true, out var bits, out var width))
            return (bits, width);
        throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
    }

    /// <summary>
    /// Apply a bitwise operator at VB6's widths or VBA7's LongLong width (#4302),
    /// the result reported at the width the ladder gives. False when either operand is not something
    /// VB6 accepts, which the caller turns into a type mismatch.
    ///
    /// This replaced a pair of rungs that unpacked to <c>int</c> or to <c>bool</c> and rejected
    /// everything else — so a Long or floating operand, which is to say any <c>&amp;H…&amp;</c> mask and
    /// therefore most code that touches the Windows API, was a spurious type mismatch. The ladder is
    /// measured against vb6.exe, not assumed; see <see cref="VbBitwise"/>. (#166)
    /// </summary>
    private static bool TryBitwise(Vb6Value left, Vb6Value right, Func<long, long, long> op, out Vb6Value result)
    {
        (left, right) = (left.AsNumberText(), right.AsNumberText());
        if (left.Type == Vb6Value.ValueType.LongLong || right.Type == Vb6Value.ValueType.LongLong)
        {
            if (left.Type == Vb6Value.ValueType.Date || right.Type == Vb6Value.ValueType.Date
                || left.Type == Vb6Value.ValueType.EmptyVariant || right.Type == Vb6Value.ValueType.EmptyVariant)
                throw new NotImplementedException("LongLong bitwise operations with Date or Empty are unmeasured (#1548)");
            result = Typed(left, right, Vb6Value.NewLongLong(op(VbBitwise.LongLongBits(left), VbBitwise.LongLongBits(right))));
            return true;
        }
        result = default;
        var variant = left.HeldAsVariant || right.HeldAsVariant;
        if (!VbBitwise.TryUnpack(left, variant, out var leftBits, out var leftWidth)) return false;
        if (!VbBitwise.TryUnpack(right, variant, out var rightBits, out var rightWidth)) return false;
        result = Typed(left, right, VbBitwise.Pack(op(leftBits, rightBits), VbBitwise.Combine(leftWidth, rightWidth)));
        return true;
    }

    public override async Task<object?> VisitBlockStmt(VB6Parser.BlockStmtContext context)
    {
        return await base.VisitBlockStmt(context);
    }
}
