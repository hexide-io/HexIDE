using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using HexIDE.IDE;

namespace HexIDE.Runtime.Interpreter;

// Phase 3 — String intrinsics. 1-based indexing throughout; a Null string argument propagates to Null.
// Split/Join live in the Array group (they involve VBArray). The `$`-typed twins (Left$, Mid$, …) are these
// functions with the result made a String, which ExpressionExecutor applies at the call (#1071).
public partial class VB6BuiltIns
{
    private static void RegisterStrings(Dictionary<string, BuiltinFn> d)
    {
        // The count is a Long, converted before the text is looked at: Left(Null, "b") is 13, not Null (measured, #8138).
        d["Left"]       = (_, a, _) => { var n = AsInt(a[1]); return Cut(a[0], s => Left(s, n), o => LeftB(BytesOf(o), Pairs(n))); };
        d["Right"]      = (_, a, _) => { var n = AsInt(a[1]); return Cut(a[0], s => Right(s, n), o => RightB(BytesOf(o), Pairs(n))); };
        // Mid's length is a Variant, so it's converted after the text: Mid(Null, 1, "b") is Null and Mid(Null, "b") is 13.
        d["Mid"]        = (_, a, _) =>
        {
            var from = AsInt(a[1]);
            return Cut(a[0], s => Mid(s, from, Supplied(a, 2) ? AsInt(a[2]) : (int?)null),
                o => MidB(BytesOf(o), Pairs(from - 1) + 1, Supplied(a, 2) ? Pairs(AsInt(a[2])) : null));
        };
        d["Len"]        = (_, a, _) => a[0].IsOddByteString ? new Vb6Value((long)a[0].StringBytes().Length / 2) : a[0].IsNull ? Vb6Value.Null : a is IntrinsicArgumentValues { LenVariableSize: { } size } ? (size <= short.MaxValue ? new Vb6Value((int)size) : new Vb6Value(size)) : new Vb6Value((long)AsStr(a[0]).Length);
        d["InStr"]      = (_, a, text) => InStr(a, text);
        d["LenB"]       = (_, a, _) => LenB(a);
        d["AscB"]       = (_, a, _) => AscB(a[0]);
        d["InStrB"]     = (_, a, _) => InStrB(a);
        d["MidB"]       = (_, a, _) => { var from = AsInt(a[1]); return a[0].IsNull ? Vb6Value.Null : MidB(BytesOf(Vb6Value.BytesAsText(a[0])), from, Supplied(a, 2) ? AsInt(a[2]) : null); };
        d["LeftB"]      = (_, a, _) => { var n = AsInt(a[1]); return a[0].IsNull ? Vb6Value.Null : LeftB(BytesOf(Vb6Value.BytesAsText(a[0])), n); };
        d["RightB"]     = (_, a, _) => { var n = AsInt(a[1]); return a[0].IsNull ? Vb6Value.Null : RightB(BytesOf(Vb6Value.BytesAsText(a[0])), n); };
        d["ChrB"]       = (_, a, _) => ChrB(a[0]);
        d["InStrRev"]   = (_, a, text) => InStrRev(a, text);
        d["Replace"]    = (_, a, text) => new Vb6Value(Replace(a, text));
        d["Trim"]       = (_, a, _) => NullOrStr(a[0], s => s.Trim(' '));
        d["LTrim"]      = (_, a, _) => NullOrStr(a[0], s => s.TrimStart(' '));
        d["RTrim"]      = (_, a, _) => NullOrStr(a[0], s => s.TrimEnd(' '));
        d["UCase"]      = (_, a, _) => NullOrStr(a[0], VbCase.Upper);
        d["LCase"]      = (_, a, _) => NullOrStr(a[0], VbCase.Lower);
        d["StrReverse"] = (_, a, _) => { var c = TextArgument(a[0]).ToCharArray(); Array.Reverse(c); return new Vb6Value(new string(c)); };
        d["Space"]      = (_, a, _) => new Vb6Value(new string(' ', CountArg(a[0])));
        d["String"]     = (_, a, _) => { var n = CountArg(a[0]); return a[1].IsNull ? Vb6Value.Null : new Vb6Value(new string(CharArg(a[1]), n)); };
        d["Chr"]        = (_, a, _) => new Vb6Value(ChrInCodePage(CharCode(a[0]), AnsiText()));
        d["Asc"]        = (_, a, _) => new Vb6Value(AscInCodePage(FirstCharacterOf(a[0]), AnsiText()));
        d["ChrW"]       = (_, a, _) => ChrW(a[0]);
        d["AscW"]       = (_, a, _) => new Vb6Value((int)(short)FirstCharacterOf(a[0]));
        d["Str"]        = (_, a, _) => a[0].IsNull ? Vb6Value.Null : new Vb6Value(StrFn(a[0], a is IntrinsicArgumentValues { IsTypedVariable: true }));
        d["Val"]        = (_, a, _) => new Vb6Value(Val(StringArgument(a[0])));
        d["StrComp"]    = (_, a, text) => StrComp(a, text);
        d["StrConv"]    = (_, a, _) => StrConv(a);
    }

    // StrComp(string1, string2[, compare]): -1, 0 or 1 as an Integer, or Null where either string is Null. Measured (#1560):
    // the compare is read first, as CLng reads it (0.5 is 0 and 1.5 is 2), so a Null one is 94 whatever the strings are; 0
    // is binary and 1 text (VbTextCompare). Validation follows the Null/empty paths below (#881). An array is 13 even beside a Null,
    // and anything else read as & reads it, so StrComp(5, "5") is 0. Given no compare, vb6.exe takes the calling module's
    // Option Compare (measured, #1572).
    private static Vb6Value StrComp(IReadOnlyList<Vb6Value> a, bool compareText)
    {
        var compare = Supplied(a, 2) ? CompareArgument(a[2]) : (compareText ? 1 : 0);
        if (a[0].IsText && a[1].IsText && (a[0].IsOddByteString || a[1].IsOddByteString))
            return compare is 0 or 1 ? new Vb6Value(Math.Sign(Vb6Value.CompareHalves(a[0], a[1], compare == 1)))
                : throw Vb6Value.OddBytesNotImplemented("StrComp with this Compare argument");
        var first = StrCompOperand(a[0]);
        var second = StrCompOperand(a[1]);
        if (first is null || second is null)
            return Vb6Value.Null;
        // 2 is refused even for empty strings; other modes need two non-empty strings (#881).
        if (compare == 2) throw InvalidCall();
        if (first.Length > 0 && second.Length > 0 && compare >= 3)
        {
            if (!OperatingSystem.IsWindows())
                throw new NotImplementedException("StrComp with a locale ID requires Windows collation (#4151).");
            return new Vb6Value(WindowsLocaleCompare.Compare(first, second, compare));
        }
        var text = first.Length > 0 && second.Length > 0 && IsTextCompare(compare);
        return new Vb6Value(text ? VbTextCompare.Compare(first, second) : Math.Sign(string.CompareOrdinal(first, second)));
    }

    private static string? StrCompOperand(Vb6Value v) =>
        v.IsNull ? null : AsStr(v);

    /// <summary>
    /// StrConv(string, conversion[, LCID]). Measured (#1560), native and p-code alike:
    /// <list type="bullet">
    /// <item>The conversion is read first, as CLng reads it (1.5 is 2), a Null one being 94, and checked before the string:
    /// 1 is upper case, 2 lower and 3 proper, and 0 leaves the string alone. 4 to 32 (wide, narrow, katakana, hiragana)
    /// are 5 on a Western system, and so are 256, 512, and 64 or 128 with anything else.</item>
    /// <item>128 (vbFromUnicode) is a String of the text's bytes in the ANSI code page, which can be an odd number of them, and 64
    /// (vbUnicode) the text that a String's bytes are there (#8828).</item>
    /// <item>An LCID Windows does not know is 5, and a Null one 94. A known one, even Turkish, changes no case, and gives 64 and 128 its
    /// own code page.</item>
    /// <item>A Null string is Null. A Byte array is the String of its bytes, and any other array 13; anything else is read as &amp; reads
    /// it, so True is "TRUE" in upper case.</item>
    /// <item>The case goes through the ANSI code page: a character it lacks becomes its best fit, or "?" (ı is "I" in upper
    /// case, and 一 is "?"), and a case it lacks is not taken (ƒ stays ƒ, Ƒ not being in 1252). 0 does neither.</item>
    /// <item>Proper case starts a word after Chr(0), a tab, LF, VT, FF, CR or a space, and after nothing else, so
    /// "o'neil's" is "O'neil's" and "jean-luc" "Jean-luc".</item>
    /// </list>
    /// </summary>
    private static Vb6Value StrConv(IReadOnlyList<Vb6Value> a)
    {
        var conversion = CompareArgument(a[1]);
        long cases = conversion & 3, rest = conversion & ~3L;
        const long eastAsian = 4 | 8 | 16 | 32;   // vbWide, vbNarrow, vbKatakana and vbHiragana
        if (conversion < 0 || (rest & ~(eastAsian | 64 | 128)) != 0 || (rest & (64 | 128)) == (64 | 128)
            || (rest & (64 | 128)) != 0 && (cases != 0 || (rest & eastAsian) != 0))
            throw InvalidCall();
        if (Supplied(a, 2))
            CheckLocaleIdentifier(a[2]);
        var text = Vb6Value.BytesAsText(a[0]);
        if (text.Value is VBArray)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (text.IsNull)
            return Vb6Value.Null;
        // These are 5 outside an East Asian locale, but only once there is a string: StrConv(Null, 4) is Null (measured, #8138).
        if ((rest & eastAsian) != 0)
            throw InvalidCall();
        if (rest == 64)
            return new Vb6Value(CodePageOf(a).GetString(BytesOf(text)));
        if (rest == 128)
            return Vb6Value.FromStringBytes(InCodePage(AsStr(text.WholeCharacters()), CodePageOf(a)));
        var s = AsStr(text.WholeCharacters());
        return new Vb6Value(cases == 0 ? s : CaseThroughCodePage(s, (int)cases));
    }

    // The locale's own code page where one is given, and the system's otherwise.
    private static Encoding CodePageOf(IReadOnlyList<Vb6Value> strConvArguments)
    {
        if (!Supplied(strConvArguments, 2) || CompareArgument(strConvArguments[2]) is not (var id and not 0))
            return AnsiText();
        var codePage = System.Globalization.CultureInfo.GetCultureInfo((int)id).TextInfo.ANSICodePage;
        return codePage == 0
            ? throw new NotImplementedException($"StrConv to bytes by locale {id}, which has no ANSI code page, is not implemented (#1510).")
            : CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);
    }

    // Each half of a surrogate pair is a character to VB6, and a "?" of its own.
    private static byte[] InCodePage(string text, Encoding codePage) =>
        text.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF')
            ? [.. text.SelectMany(c => char.IsSurrogate(c) ? "?"u8.ToArray() : codePage.GetBytes([c]))]
            : codePage.GetBytes(text);

    // In place: a loop of `MidB(s, i, 1)` over a long String mustn't copy it at each turn.
    private static ReadOnlySpan<byte> BytesOf(Vb6Value text) =>
        text.IsOddByteString ? text.StringBytes() : MemoryMarshal.AsBytes(AsStr(text).AsSpan());

    private static void CheckLocaleIdentifier(Vb6Value lcid)
    {
        var id = CompareArgument(lcid);
        if (id == 0)
            return;
        try
        {
            _ = System.Globalization.CultureInfo.GetCultureInfo((int)id);
        }
        catch (Exception e) when (e is System.Globalization.CultureNotFoundException or ArgumentOutOfRangeException)
        {
            throw InvalidCall();
        }
    }

    // StrConv's upper (1), lower (2) or proper (3) case, made through the ANSI code page (see StrConv).
    private static string CaseThroughCodePage(string s, int cases)
    {
        var ansi = AnsiText();
        var sb = new StringBuilder(s.Length);
        var wordStart = true;
        foreach (var c in ansi.GetString(ansi.GetBytes(s)))
        {
            var mapped = cases == 1 || cases == 3 && wordStart ? VbCase.Upper(c) : VbCase.Lower(c);
            sb.Append(mapped != c && ansi.GetString(ansi.GetBytes(mapped.ToString())) != mapped.ToString() ? c : mapped);
            wordStart = c is '\0' or '\t' or '\n' or '\v' or '\f' or '\r' or ' ';
        }
        return sb.ToString();
    }

    // These take a Byte array as the String of its bytes, where InStr, Asc, Val and StrComp raise 13 for one. All but Left, Right and Mid drop
    // a last byte that's half a character (measured, #8828).
    private static Vb6Value NullOrStr(Vb6Value v, Func<string, string> fn) => v.IsNull ? Vb6Value.Null : new Vb6Value(fn(WholeText(v)));

    private static string WholeText(Vb6Value v) => AsStr(Vb6Value.BytesAsText(v).WholeCharacters());

    // Left, Right and Mid of a String with an odd number of bytes count its pairs, and Right counts them from its last byte (measured, #8828).
    private static Vb6Value Cut(Vb6Value v, Func<string, string> characters, Func<Vb6Value, Vb6Value> pairs) =>
        v.IsNull ? Vb6Value.Null : Vb6Value.BytesAsText(v) is { IsOddByteString: true } odd ? pairs(odd) : new Vb6Value(characters(WholeText(v)));

    private static int Pairs(int count) => count > int.MaxValue / 2 - 1 ? int.MaxValue - 1 : 2 * count;

    // An argument VB6 declares As String: Null is 94, and an Error value or an array 13 (measured, #8138).
    private static string StringArgument(Vb6Value v) => v.IsNull ? throw InvalidUseOfNull() : AsStr(v);

    // The same where a Byte array is the String of its bytes, as for the text of Replace, Split and StrReverse (measured, #8828).
    private static string TextArgument(Vb6Value v) => v.IsNull ? throw InvalidUseOfNull() : WholeText(v);

    private static Vb6Value ChrB(Vb6Value value)
    {
        return Vb6Value.FromStringBytes([(byte)NumericArgument(value, Vb6Value.ValueType.Byte).Value!]);
    }

    private static VBRunTimeException InvalidCall() => new(VBStandardError.InvalidProcedureCall);

    // The byte-string functions (#1510), measured on vb6.exe, native and p-code alike. A String is a run of bytes, two to a
    // character with the low byte first, and each of these counts bytes where its plain form counts characters: LenB("abc")
    // is 6, LeftB("abc", 4) is "ab", and InStrB("abc", "b") is 3.

    // LenB: a declared scalar's size, as Len gives it, and otherwise twice the length of the text, a Variant's included
    // (LenB of a Variant holding 12345 is 10). A Type's size in memory is padded, LenB of an Integer and a Long being 8
    // where Len is 6, and isn't built.
    private static Vb6Value LenB(IReadOnlyList<Vb6Value> a)
    {
        if (a[0].IsNull) return Vb6Value.Null;
        if (a[0].IsOddByteString) return new Vb6Value((long)a[0].StringBytes().Length);
        if (a is IntrinsicArgumentValues { FixedStringByteLength: { } bytes }) return new Vb6Value(bytes);
        if (a is IntrinsicArgumentValues { LenVariableSize: { } size }) return new Vb6Value((int)size);   // an Integer (measured, #8138)
        if (a[0].Value is VbUdt udt && udt.ScalarAliasByteLength() is { } aliasSize) return new Vb6Value(aliasSize);
        if (a[0].Type == Vb6Value.ValueType.UserDefinedType)
            throw new NotImplementedException("LenB of a user-defined type is not implemented: it is the Type's size in memory, "
                + "padded, which HexIDE does not lay out (#1510).");
        return new Vb6Value(2L * AsStr(a[0]).Length);
    }

    // AscB: the string's first byte, a Byte. An empty string is 5, and Null 94.
    private static Vb6Value AscB(Vb6Value v)
    {
        if (v.IsNull) throw InvalidUseOfNull();
        var bytes = BytesOf(v);
        return bytes.Length > 0 ? new Vb6Value(bytes[0]) : throw InvalidCall();
    }

    // InStrB([start,] string1, string2[, compare]): the byte at which string2 first starts, at or after the byte start, or 0. A
    // match may start inside a character. The compare is read and ignored: the search is always by byte, so "b" is not in
    // "ABC" even with vbTextCompare. Unlike InStr, an empty string2 is found at start only within string1.
    private static Vb6Value InStrB(IReadOnlyList<Vb6Value> a)
    {
        int start = 1, i = 0;
        if (a.Count >= 3) { start = AsInt(a[0]); i = 1; }
        if (Supplied(a, 3)) AsInt(a[3]);
        if (a[i].IsNull || a[i + 1].IsNull) return Vb6Value.Null;
        if (start < 1) throw InvalidCall();
        var s1 = BytesOf(a[i]);
        var s2 = BytesOf(a[i + 1]);
        if (s1.Length == 0 || start > s1.Length) return new Vb6Value(0L);
        return new Vb6Value(s1[(start - 1)..].IndexOf(s2) is var at and >= 0 ? (long)at + start : 0L);
    }

    // MidB, LeftB and RightB: a start below 1 or a negative length is 5, and a length past the end takes what there is.
    // An even number of bytes makes an ordinary String, and an odd one keeps its last (#4576).
    private static Vb6Value MidB(ReadOnlySpan<byte> bytes, int start, int? length)
    {
        if (start < 1 || length < 0) throw InvalidCall();
        if (start > bytes.Length) return "";
        return Vb6Value.FromStringBytes(bytes.Slice(start - 1, Math.Min(length ?? bytes.Length, bytes.Length - (start - 1))));
    }

    private static Vb6Value LeftB(ReadOnlySpan<byte> bytes, int length) =>
        length < 0 ? throw InvalidCall() : Vb6Value.FromStringBytes(bytes[..Math.Min(length, bytes.Length)]);

    private static Vb6Value RightB(ReadOnlySpan<byte> bytes, int length) =>
        length < 0 ? throw InvalidCall() : Vb6Value.FromStringBytes(bytes[^Math.Min(length, bytes.Length)..]);

    // How many characters Space and String make: a negative count is 5, and so is 2147483647 (measured, #7874). The most a
    // .NET String holds is 0x3FFFFFDF.
    private static int CountArg(Vb6Value v) => AsInt(v) is var n and >= 0 and <= 0x3FFFFFDF ? n : throw InvalidCall();

    private static string Left(string s, int n)
    {
        if (n < 0) throw InvalidCall();
        return n >= s.Length ? s : s.Substring(0, n);
    }

    private static string Right(string s, int n)
    {
        if (n < 0) throw InvalidCall();
        return n >= s.Length ? s : s.Substring(s.Length - n);
    }

    private static string Mid(string s, int start, int? len)
    {
        if (start < 1 || len < 0) throw InvalidCall();      // a negative length is 5 too (measured, #7874)
        if (start > s.Length) return "";                    // fixed: was `>=`, so Mid("Test",4) now returns "t"
        int from = start - 1;
        int count = len is { } l ? Math.Min(l, s.Length - from) : s.Length - from;
        return s.Substring(from, count);
    }

    /// <summary>The Mid STATEMENT `Mid(target, start[, length]) = replacement`: overwrite characters of
    /// <paramref name="target"/> IN PLACE from 1-based <paramref name="start"/>, replacing at most
    /// <paramref name="length"/> chars and at most <c>replacement.Length</c> chars — the total length never changes.
    /// <paramref name="start"/> outside [1, Len(target)] raises Err 5 (oracle-verified vs vb6.exe). Returns the new
    /// string (the caller writes it back to the target slot). With <paramref name="bytes"/>, positions and lengths
    /// count UTF-16 bytes instead of characters (#2623).</summary>
    public static Vb6Value MidStatementReplace(Vb6Value target, Vb6Value start, Vb6Value? length, Vb6Value replacement, bool bytes = false)
    {
        target.RefuseOddBytes(bytes ? "MidB statement" : "Mid statement");
        replacement.RefuseOddBytes(bytes ? "MidB statement" : "Mid statement");
        if (target.IsNull || replacement.IsNull) throw InvalidUseOfNull();
        string s = AsStr(target);
        string repl = AsStr(replacement);
        int st = AsInt(start);
        int units = bytes ? 2 : 1;
        if (st < 1 || st > s.Length * units) throw InvalidCall();
        int from = st - 1;
        int count = Math.Min(repl.Length * units, s.Length * units - from);
        if (length is { } lv) count = Math.Min(count, AsInt(lv) is var asked and >= 0 ? asked : throw InvalidCall());   // measured, #7874
        if (count <= 0) return new Vb6Value(s);
        var chars = s.ToCharArray();
        if (bytes)
            MemoryMarshal.AsBytes(repl.AsSpan())[..count].CopyTo(MemoryMarshal.AsBytes(chars.AsSpan())[from..]);
        else
            repl.AsSpan(0, count).CopyTo(chars.AsSpan(from));
        return new Vb6Value(new string(chars));
    }

    // Long, NOT the magnitude rule. These have a FIXED declared return type in VB6 — measured:
    // Len, InStr, InStrRev, LBound, UBound, DateDiff and VarType are Long however small the answer
    // is, while Asc, Sgn, DatePart and the date parts really are Integer. Building the result from an
    // `int` runs it through Vb6Value(int)'s magnitude rule, which reports anything fitting Int16 as an
    // Integer — right for an arithmetic literal, wrong for a function with a declared return type. (#193)
    private static Vb6Value InStr(IReadOnlyList<Vb6Value> a, bool compareText)
    {
        // InStr([start,] string1, string2[, compare]). A leading numeric start is present only with 3+ args.
        int start = 1, i = 0;
        long compare = compareText ? 1 : 0;
        if (a.Count >= 3) { start = AsInt(a[0]); i = 1; }
        if (Supplied(a, 3)) compare = CompareArgument(a[3]);
        if (a[i].IsNull || a[i + 1].IsNull) return Vb6Value.Null;
        string s1 = AsStr(a[i]), s2 = AsStr(a[i + 1]);
        // An empty string1 holds nothing, and an empty string2 is found at start, however far past the end (measured, #1567).
        if (s1.Length == 0) return new Vb6Value(0L);
        if (s2.Length == 0) return new Vb6Value((long)start);
        // Only then is the start checked: InStr(-1, "b", "") is -1 (measured, #8138).
        if (start < 1) throw InvalidCall();
        // #4151: only the measured locale columns; no inferred rule for their expansions.
        if (compare >= 3)
        {
            if (compare is 3000 or 4095 or 32767 or 65536 or 65535 or 999999)
                throw InvalidCall();
            if (compare is not (3 or 1027 or 4 or 2052 or 5 or 1029 or 7 or 1031 or 9 or 1033 or 2057 or 100 or 1024 or 2048))
                throw new NotImplementedException($"InStr with locale ID {compare} has not been measured (#4151).");
            var search = new VbTextCompare.Searchable(s1,
                expandSharpS: compare is 1029 or 1031 or 1033 or 2057,
                expandLigature: compare is 1031 or 1033 or 2057);
            return new Vb6Value(start > s1.Length ? 0L : (long)search.IndexOf(s2, start - 1, false, out _) + 1);
        }
        var text = IsTextCompare(compare);
        if (start > s1.Length) return new Vb6Value(0L);
        // As text a match may start or end inside an expansion: "s" is in "ß" (measured, #1567).
        return new Vb6Value((long)Find(s1, s2, start - 1, text, wholeCharacters: false, out _) + 1);   // 0 when not found
    }

    /// <summary>Where <paramref name="find"/> is next in <paramref name="s"/> from the 0-based <paramref name="start"/>, or -1,
    /// as a compare of 0 (binary) or 1 (text) searches, and how many characters of <paramref name="s"/> the match spans: as
    /// text "ss" spans the one character ß. <paramref name="wholeCharacters"/> is how Replace and Split search, which take
    /// only a match that starts and ends on whole characters (see <see cref="VbTextCompare.IndexOf"/>).</summary>
    internal static int Find(string s, string find, int start, bool text, bool wholeCharacters, out int length) =>
        Find(s, find, start, text ? new VbTextCompare.Searchable(s) : null, wholeCharacters, out length);

    // The same, for a caller that searches one string many times, as Replace and Split do, with the string folded for a text
    // search once (text) or not at all (null, a binary search).
    internal static int Find(string s, string find, int start, VbTextCompare.Searchable? text, bool wholeCharacters, out int length)
    {
        if (text != null)
            return text.IndexOf(find, start, wholeCharacters, out length);
        length = find.Length;
        return s.IndexOf(find, start, StringComparison.Ordinal);
    }

    private static Vb6Value InStrRev(IReadOnlyList<Vb6Value> a, bool compareText)
    {
        // InStrRev(string1, string2[, start[, compare]]) — start defaults to -1 (from the end).
        var text = Supplied(a, 3) ? IsTextCompare(CompareArgument(a[3]), databaseAsText: true) : compareText;
        // Its strings are Strings, unlike InStr's, so a Null one is 94 (measured, #8138).
        int start = Supplied(a, 2) ? AsInt(a[2]) : -1;
        string s2 = StringArgument(a[1]), s1 = StringArgument(a[0]);
        if (start is 0 or < -1) throw InvalidCall();
        // A start past the end is 0, even where the text is there to find (measured, #1567).
        if (start > s1.Length) return new Vb6Value(0L);
        int from = start < 0 ? s1.Length - 1 : start - 1;
        if (from < 0 || s1.Length == 0) return new Vb6Value(0L);
        // An empty string2 is found at start: .NET's LastIndexOf would say one past it.
        if (s2.Length == 0) return new Vb6Value((long)from + 1);
        return new Vb6Value((long)(text
            ? VbTextCompare.LastIndexOf(s1, s2, from)
            : s1.LastIndexOf(s2, from, StringComparison.Ordinal)) + 1);
    }

    private static string Replace(IReadOnlyList<Vb6Value> a, bool compareText)
    {
        // Replace(expression, find, replace[, start[, count[, compare]]]) — returns from `start` onward.
        var compare = Supplied(a, 5) ? IsTextCompare(CompareArgument(a[5]), databaseAsText: true) : compareText;
        // Converted last to first, as VB6 converts every typed argument (measured, #8138).
        int count = Supplied(a, 4) ? AsInt(a[4]) : -1;
        int start = Supplied(a, 3) ? AsInt(a[3]) : 1;
        string repl = StringArgument(a[2]), find = StringArgument(a[1]), s = TextArgument(a[0]);
        if (start < 1 || count < -1) throw InvalidCall();
        string sub = start <= s.Length ? s.Substring(start - 1) : "";
        if (find.Length == 0 || count == 0) return sub;
        var sb = new StringBuilder();
        var text = compare ? new VbTextCompare.Searchable(sub) : null;
        int i = 0, done = 0;
        while (count < 0 || done < count)
        {
            // As text a match is whole characters, and need not be find's length: "ss" replaces the one character ß.
            var at = Find(sub, find, i, text, wholeCharacters: true, out var length);
            if (at < 0)
                break;
            sb.Append(sub, i, at - i).Append(repl);
            i = at + length;
            done++;
        }
        sb.Append(sub, i, sub.Length - i);
        return sb.ToString();
    }

    private static char CharArg(Vb6Value v) =>
        v.Type == Vb6Value.ValueType.String
            ? (AsStr(v).Length > 0 ? AsStr(v)[0] : throw InvalidCall())
            : ChrInCodePage((int)NumericArgument(v, Vb6Value.ValueType.Integer).Value! & 0xFF, AnsiText())[0];   // String(2, 300) is ",," (measured, #7874), and String(3, 149) three bullets, as Chr gives them

    private static Encoding? ansiText;

    // The ANSI code page's table with Windows' own fallbacks, best fit among them, as Chr and Asc read it (#1134).
    internal static Encoding AnsiText()
    {
        var codePage = Vb6TextEncoding.Ansi.CodePage;
        if (ansiText?.CodePage != codePage)
            ansiText = CodePagesEncodingProvider.Instance.GetEncoding(codePage) ?? Encoding.GetEncoding(codePage);
        return ansiText;
    }

    /// <summary>A text's bytes in the ANSI code page, "?" for a character it hasn't (measured on a Winsock, #6394).</summary>
    internal static byte[] BytesInCodePage(string text, string function)
    {
        var ansi = AnsiText();
        if (!Ascii.IsValid(text))
            RefuseDoubleByte(ansi, function);
        return ansi.GetBytes(text);
    }

    /// <summary>The text that bytes are in the ANSI code page (measured on a Winsock, #6394).</summary>
    internal static string TextInCodePage(byte[] bytes, string function)
    {
        var ansi = AnsiText();
        if (!Ascii.IsValid(bytes))
            RefuseDoubleByte(ansi, function);
        return ansi.GetString(bytes);
    }

    /// <summary>What a String property is given. Null is 94.</summary>
    internal static string TextOf(Vb6Value value) => TextArgument(RefuseError(value));

    // A character code, as Chr and ChrW take it: rounded half to even (65.5 and 66.5 are both 66), True is -1, Empty 0, a
    // numeric string is read as a number, Null is 94, and past a Long is 6 (all measured, #1134).
    private static int CharCode(Vb6Value v)
    {
        if (v.IsNull) throw InvalidUseOfNull();
        if (v.Type == Vb6Value.ValueType.EmptyVariant) return 0;
        var code = Math.Round(AsDouble(v), MidpointRounding.ToEven);
        return code is >= int.MinValue and <= int.MaxValue ? (int)code : throw new VBRunTimeException(VBStandardError.Overflow);
    }

    // The first UTF-16 unit of the text, as Asc and AscW read it: anything else is made text first (Asc(True) is "T"'s), an
    // empty string or Empty is 5, and Null 94 (measured, #1134).
    private static char FirstCharacterOf(Vb6Value v)
    {
        if (v.IsNull) throw InvalidUseOfNull();
        var s = AsStr(v);
        return s.Length > 0 ? s[0] : throw InvalidCall();
    }

    /// <summary>
    /// Chr: the character a byte of the ANSI code page stands for, read with that code page's table. On 1252, &amp;H80 is
    /// "€", and the five bytes 1252 leaves undefined are their own code points, &amp;H81 U+0081. Outside 0 to 255 it is 5
    /// (all measured, #1134). A double-byte code page, such as 932, has not been measured, so a code beyond ASCII is refused
    /// there rather than guessed.
    /// </summary>
    internal static string ChrInCodePage(int code, Encoding ansi)
    {
        if (code is >= 0 and < 128)
            return ((char)code).ToString();
        RefuseDoubleByte(ansi, "Chr");
        return code is >= 0 and <= 255 ? ansi.GetString([(byte)code]) : throw InvalidCall();
    }

    /// <summary>
    /// Asc: the character's byte in the ANSI code page, found as Windows finds it, best fit first, so Ā is 65, "A", and "?"
    /// (63) for a character with none, such as Ж (measured, #1134). A double-byte code page is refused beyond ASCII, as
    /// <see cref="ChrInCodePage"/> is.
    /// </summary>
    internal static int AscInCodePage(char c, Encoding ansi)
    {
        if (c < 128)
            return c;
        RefuseDoubleByte(ansi, "Asc");
        return ansi.GetBytes(c.ToString())[0];
    }

    private static void RefuseDoubleByte(Encoding ansi, string function)
    {
        if (!ansi.IsSingleByte)
            throw new NotImplementedException(
                $"{function} beyond ASCII under the double-byte ANSI code page {ansi.CodePage} has not been measured against VB6 yet (#1509)");
    }

    // ChrW: a UTF-16 unit, -32768 to 65535, a negative code being its unsigned unit, so ChrW(&HF050), an Integer -4016, is
    // U+F050. Outside that it is 5 (measured, #1134).
    private static Vb6Value ChrW(Vb6Value v)
    {
        var code = CharCode(v);
        return code is >= short.MinValue and <= ushort.MaxValue ? new Vb6Value(((char)(code & 0xFFFF)).ToString()) : throw InvalidCall();
    }

    private static string StrFn(Vb6Value v, bool typedVariable)
    {
        // Str returns the number as text with a leading space for non-negatives (CStr has none). The digits are
        // CStr's, without the zero before the point: Str(0.5) is " .5" and Str(-0.5) is "-.5" (measured). The point
        // is always a period, which is documented rather than measured: the oracle's locale already uses one.
        // A Date and a Boolean are their CStr text, after a space where they come from a typed variable, and with none from a Variant,
        // a function or an expression: Str(CDate(0.1)) is "02:24:00". A String is read as a number first (measured, #8138).
        if (v.Value is VbDate or bool) return typedVariable ? " " + AsStr(v) : AsStr(v);
        double d = AsDouble(v);
        string s = VbDisplay.ToText(v.Value is null or string ? new Vb6Value(d) : v, CultureInfo.InvariantCulture);
        if (s.StartsWith("0.", StringComparison.Ordinal))
            s = s.Substring(1);
        else if (s.StartsWith("-0.", StringComparison.Ordinal))
            s = "-" + s.Substring(2);
        return s[0] == '-' ? s : " " + s;
    }

    // `&HFF`, `&O17` and `&17`, which is octal too, up to the first other character. Up to four hexadecimal digits are an Integer, so &HFFFF is -1,
    // unless one of & # ! @ follows, which makes them a Long: `Val("&H" & s & "&")` is how a program gets 65535. Past eight only the last eight count.
    // With % the number has to fit an Integer (measured for 68 texts, #788 and #8866).
    private static double RadixVal(string s)
    {
        var hexadecimal = s.Length > 1 && s[1] is 'H' or 'h';
        var at = hexadecimal || s.Length > 1 && s[1] is 'O' or 'o' ? 2 : 1;
        uint low = 0;
        var small = true;
        for (; at < s.Length && (hexadecimal ? char.IsAsciiHexDigit(s[at]) : s[at] is >= '0' and <= '7'); at++)
        {
            low = unchecked(low * (hexadecimal ? 16u : 8u) + (uint)Convert.ToInt32(s[at].ToString(), 16));
            small &= low <= ushort.MaxValue;
        }
        var type = at < s.Length ? s[at] : ' ';
        var number = small && type is not ('&' or '#' or '!' or '@') ? unchecked((short)low) : unchecked((int)low);
        return type != '%' || number is >= short.MinValue and <= short.MaxValue ? number : throw new VBRunTimeException(VBStandardError.Overflow);
    }

    private static double Val(string s)
    {
        // Leading-numeric parse: ignores embedded whitespace, honours &H/&O, stops at the first non-numeric char, another script's digit among them (measured).
        s = s.Replace(" ", "").Replace("\t", "").Replace("\n", "").Replace("\r", "");
        if (s.Length == 0) return 0;
        if (s[0] == '&')
            return RadixVal(s);
        int i = 0;
        if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        if (i < s.Length && s[i] == '.') { i++; while (i < s.Length && char.IsAsciiDigit(s[i])) i++; }
        // D is an exponent too, as older programs wrote a Double (measured, #8766).
        if (i < s.Length && s[i] is 'e' or 'E' or 'd' or 'D')
        {
            int e = i + 1;
            if (e < s.Length && (s[e] == '+' || s[e] == '-')) e++;
            if (e < s.Length && char.IsAsciiDigit(s[e])) { i = e; while (i < s.Length && char.IsAsciiDigit(s[i])) i++; }
        }
        if (!double.TryParse(s.Substring(0, i).Replace('d', 'e').Replace('D', 'E'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
            return 0;
        if (!double.IsFinite(d))
            throw new VBRunTimeException(VBStandardError.Overflow);
        return d;
    }
}
