using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using AvaloniaEdit.Document;
using CommunityToolkit.Mvvm.ComponentModel;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Localization;
using HexIDE.Utils;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Forms.ViewModels;

internal partial class ProcedureAttributesViewModel : ObservableObject, IDialog
{
    private const string FlagsRefusalKey = "Str.Dialog.ProcedureAttributes.Refused.Flags";
    private const RegexOptions KeywordOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private readonly int prefixLength;
    private readonly Func<string, IReadOnlyList<TextChange>, bool> write;
    private readonly ILocalizationService localization;
    private string text;
    private string? selectedName;
    private readonly IReadOnlyList<MemberDeclaration> declarations;
    private (string Description, decimal Help, string Id, bool Hide, bool Ui) loaded;

    public string Title => localization.GetString("Str.Dialog.ProcedureAttributes.Title");
    public bool CanResize => false;
    public event Action<bool>? CloseRequested;
    public IReadOnlyList<string> Members { get; }
    public IReadOnlyList<string> ProcedureIds { get; private set; } = [];
    public string None => localization.GetString("Str.Dialog.ProcedureAttributes.None");
    public string Default => localization.GetString("Str.Dialog.ProcedureAttributes.Default");
    public bool CanEditUiDefault { get; private set; }
    public bool CanEditFlags { get; private set; }
    public bool CanApply => UnmeasuredReason() is null;
    public string Refusal => UnmeasuredReason() is { } reason ? localization.GetString(reason.Key)
        : CanEditFlags ? "" : localization.GetString(FlagsRefusalKey);

    [Notify] private string description = "";
    [Notify] private decimal helpContextId;
    [Notify] private string procedureId = "";
    [Notify] private bool hide;
    [Notify] private bool uiDefault;
    [Notify] private bool advanced;

    public string? SelectedName
    {
        get => selectedName;
        set
        {
            if (value == selectedName || value is null || !Members.Contains(value)) return;
            if (selectedName is not null && !Apply()) return;
            selectedName = value;
            Load();
            OnPropertyChanged(nameof(SelectedName));
        }
    }

    public ProcedureAttributesViewModel(string text, int prefixLength, int caret,
        Func<string, IReadOnlyList<TextChange>, bool> write, ILocalizationService localization)
    {
        this.text = text;
        this.prefixLength = prefixLength;
        this.write = write;
        this.localization = localization;
        var snapshot = new TextDocument(text);
        declarations = ReadOnlyRegions.MemberDeclarations(text, prefixLength).Where(d => IsPublic(text, d, snapshot)).ToArray();
        Members = declarations.Select(d => d.Name.Name).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
        var atCaret = declarations.FirstOrDefault(d => ContainsCaret(text, d, caret, snapshot));
        selectedName = atCaret.Name.Name ?? Members.FirstOrDefault();
        Load();
    }

    public void Ok()
    {
        if (Apply()) CloseRequested?.Invoke(true);
    }

    public void Cancel() => CloseRequested?.Invoke(false);
    public void ApplyChanges() => Apply();

    private MemberDeclaration[] Declarations(string source) => ReadOnlyRegions.MemberDeclarations(source, prefixLength)
        .Where(d => string.Equals(d.Name.Name, selectedName, StringComparison.OrdinalIgnoreCase)).ToArray();

    private MemberRun? Run(string source, MemberDeclaration[] members) =>
        ReadOnlyRegions.MemberRuns(source, prefixLength).FirstOrDefault(r => r.DescribesMember
            && r.Declared.Any(n => members.Any(d => d.Name.Offset == n.Offset)));

    private void Load()
    {
        var members = Declarations(text);
        var run = Run(text, members);
        var values = Values(text, run, selectedName, members.FirstOrDefault().Name.Kind);
        Description = ReadString(values.GetValueOrDefault("Description"));
        HelpContextId = decimal.TryParse(values.GetValueOrDefault("HelpID"), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out var help) ? help : 0;
        var id = values.GetValueOrDefault("UserMemId");
        ProcedureIds = id is null or "0" ? [None, Default] : [None, Default, id];
        OnPropertyChanged(nameof(ProcedureIds));
        ProcedureId = id is null ? None : id == "0" ? Default : id;
        var flagsValue = values.GetValueOrDefault("MemberFlags");
        CanEditFlags = flagsValue is null || TryReadFlags(flagsValue, out _);
        var flags = ReadFlags(flagsValue);
        Hide = (flags & 0x40) != 0;
        UiDefault = (flags & 0x200) != 0;
        CanEditUiDefault = CanEditFlags && members.Length > 0 && !IsSubOrFunction(text, members[0]);
        OnPropertyChanged(nameof(CanEditUiDefault));
        OnPropertyChanged(nameof(CanEditFlags));
        loaded = (Description, HelpContextId, ProcedureId, Hide, UiDefault);
        RefreshValidation();
    }

    private void OnDescriptionChanged() => RefreshValidation();
    private void OnHelpContextIdChanged() => RefreshValidation();
    private void OnProcedureIdChanged() => RefreshValidation();
    private void OnHideChanged() => RefreshValidation();
    private void OnUiDefaultChanged() => RefreshValidation();

    private void RefreshValidation()
    {
        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(Refusal));
    }

    private (string Key, string Message)? UnmeasuredReason()
    {
        if (selectedName is null || loaded == (Description, HelpContextId, ProcedureId, Hide, UiDefault)) return null;
        if (!(char.IsLetter(selectedName[0]) || selectedName[0] == '_')
            || selectedName.Any(c => !(char.IsLetterOrDigit(c) || c == '_')))
            return ("Str.Dialog.ProcedureAttributes.Refused.Name",
                "This declaration's attribute qualifier encoding is not implemented.");
        // The refusals of unmeasured values are lifted by #6077's measurements.
        if (Description != loaded.Description && Description.Any(c => c > 127 || char.IsControl(c)))
            return ("Str.Dialog.ProcedureAttributes.Refused.Description",
                "Procedure Attributes descriptions containing control or non-ASCII characters are not implemented: VB6's output has not been measured (#6077).");
        if (!ProcedureIds.Contains(ProcedureId))
            return ("Str.Dialog.ProcedureAttributes.Refused.ProcedureId",
                "This Procedure ID is not implemented: only the offered choices can be written.");
        if (decimal.Truncate(HelpContextId) != HelpContextId)
            return ("Str.Dialog.ProcedureAttributes.Refused.HelpFraction",
                "Fractional Procedure Attributes help context IDs are not implemented: VB6's conversion has not been measured (#6077).");
        if (HelpContextId != loaded.Help && HelpContextId is < int.MinValue or > int.MaxValue)
            return ("Str.Dialog.ProcedureAttributes.Refused.HelpRange",
                "A help context ID beyond a Long is not implemented: VB6's handling has not been measured (#6077).");
        if (!CanEditFlags && (Hide != loaded.Hide || UiDefault != loaded.Ui))
            return (FlagsRefusalKey,
                "Editing opaque Procedure Attributes flags is not implemented: their conversion has not been measured.");
        var members = Declarations(text);
        if (Run(text, members) is null && members.Length > 1 && members[0].Accessor != PropertyAccessor.Get
            && members.Any(d => d.Accessor == PropertyAccessor.Get) && Description.Length == 0
            && (HelpContextId != 0 || ProcedureId != None || Hide || UiDefault))
            return ("Str.Dialog.ProcedureAttributes.Refused.FreshProperty",
                "Attribute-only edits to a fresh property whose Get is not first are not implemented: VB6's placement has not been measured (#6076).");
        return null;
    }

    private bool Apply()
    {
        if (selectedName is null) return true;
        if (!CanApply) return false;
        var edits = BuildEdits();
        if (edits.Count == 0) return true;
        if (!write(text, edits)) return false;
        foreach (var edit in edits.OrderByDescending(e => e.Offset))
            text = text.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Text);
        Load();
        return true;
    }

    // VB6 6.00.8176's dialog output and accessor placement: #273's oracle, "What the IDE writes".
    // docs/vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md
    internal IReadOnlyList<TextChange> BuildEdits()
    {
        if (UnmeasuredReason() is { } reason) throw new NotImplementedException(reason.Message);
        if (selectedName is null) return [];
        if (loaded == (Description, HelpContextId, ProcedureId, Hide, UiDefault)) return [];
        var members = Declarations(text);
        var run = Run(text, members);
        // A fresh property's run goes under its first accessor, always. VB6's dialog puts Description and (Default)
        // set together on a fresh Let-then-Get property under the Get (TarDD, oracle :394-397), p14d's shape, whose
        // compiled type library lost the description (:254, :424-428); TarDD itself wasn't compiled. The first
        // accessor gives p14a's shape, which VB6's dialog also writes (TarVD, :429-431) and which keeps it (:252).
        // A chosen divergence, under the Fidelity Principle (supervisor's ruling on #62).
        var member = members[0];
        if (run is not null)
            member = members.First(d => run.Declared.Any(n => n.Offset == d.Name.Offset));
        var variable = member.Name.Kind == DeclarationKind.Variable;
        var values = Values(text, run, selectedName, member.Name.Kind);
        var flags = ReadFlags(values.GetValueOrDefault("MemberFlags"));
        flags = Hide ? flags | 0x40 : flags & ~new BigInteger(0x40);
        if (CanEditUiDefault) flags = UiDefault ? flags | 0x200 : flags & ~new BigInteger(0x200);
        var changed = new Dictionary<string, string?>
        {
            ["Description"] = Description.Length == 0 ? null : Quote(Description[..Math.Min(254, Description.Length)]),
            ["HelpID"] = HelpContextId == 0 ? null : HelpContextId.ToString("0", CultureInfo.InvariantCulture),
            ["UserMemId"] = ProcedureId == None ? null : ProcedureId == Default ? "0" : ProcedureId,
            ["MemberFlags"] = flags == 0 ? null : Quote(flags.ToString("x", CultureInfo.InvariantCulture).TrimStart('0'))
        };
        if (Description == loaded.Description) changed.Remove("Description");
        if (HelpContextId == loaded.Help) changed.Remove("HelpID");
        if (ProcedureId == loaded.Id) changed.Remove("UserMemId");
        if (Hide == loaded.Hide && (UiDefault == loaded.Ui || !CanEditUiDefault)) changed.Remove("MemberFlags");
        var lines = new List<(string Name, string Attribute, string Text)>();
        if (run is not null)
        {
            foreach (var line in run.Lines)
            {
                var parsed = Parse(text, line);
                var mine = !variable || run.Kind == MemberRunKind.RenamedVariable
                    || string.Equals(line.Qualifier, selectedName, StringComparison.OrdinalIgnoreCase);
                if (mine && changed.Keys.Any(k => string.Equals(AttributeName(k, variable), parsed.Attribute, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var kept = mine && line.Qualifier is { } qualifier
                    ? text[line.Start..line.QualifierOffset] + member.Name.Name + text[(line.QualifierOffset + qualifier.Length)..line.End]
                    : text[line.Start..line.End];
                lines.Add((mine ? selectedName : line.Qualifier!, parsed.Attribute, kept));
            }
        }
        foreach (var (key, value) in changed)
            if (value is not null)
            {
                var attribute = AttributeName(key, variable);
                lines.Add((selectedName, attribute, $"Attribute {member.Name.Name}.{attribute} = {value}"));
            }
        var order = variable
            ? new[] { "VB_VarMemberFlags", "VB_VarUserMemId", "VB_VarProcData", "VB_VarHelpID", "VB_VarDescription" }
            : new[] { "VB_Description", "VB_HelpID", "VB_ProcData.VB_Invoke_Property", "VB_UserMemId", "VB_MemberFlags" };
        var declared = run?.Declared.Select(n => n.Name).ToList() ?? [member.Name.Name];
        var sorted = lines.OrderBy(l => declared.FindIndex(n => string.Equals(n, l.Name, StringComparison.OrdinalIgnoreCase)))
            .ThenBy(l => { var i = Array.FindIndex(order, a => string.Equals(a, l.Attribute, StringComparison.OrdinalIgnoreCase)); return i < 0 ? int.MaxValue : i; });
        var document = new TextDocument(text);
        var anchor = run?.Anchor ?? DeclarationEnd(document, member.Name.Offset);
        var end = run?.LastContentEnd ?? anchor;
        var newline = DocumentNewLines.Of(text);
        var replacement = string.Concat(sorted.Select(l => newline + l.Text));
        return text[anchor..end] == replacement ? [] : [new TextChange(anchor, end - anchor, replacement)];
    }

    private static string AttributeName(string key, bool variable) => (variable ? "VB_Var" : "VB_") + key;
    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
    private static string ReadString(string? value) => value is { Length: >= 2 } && value[0] == '"' && value[^1] == '"'
        ? value[1..^1].Replace("\"\"", "\"") : "";
    private static BigInteger ReadFlags(string? value) => TryReadFlags(value, out var flags) ? flags : 0;

    private static bool TryReadFlags(string? value, out BigInteger flags)
    {
        var hex = ReadString(value);
        flags = 0;
        return hex.Length > 0 && hex.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F')
            && BigInteger.TryParse("0" + hex, NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out flags);
    }

    private static (string Attribute, string Value) Parse(string source, AttributeLine line)
    {
        var raw = source[line.Start..line.End];
        var dot = raw.IndexOf('.', line.QualifierOffset - line.Start + (line.Qualifier?.Length ?? 0));
        var equals = raw.IndexOf('=', dot + 1);
        return equals < 0 ? ("", "") : (raw[(dot + 1)..equals].Trim(), raw[(equals + 1)..].Trim());
    }

    private static Dictionary<string, string> Values(string source, MemberRun? run, string? name, DeclarationKind kind)
    {
        var values = new Dictionary<string, string>();
        if (run is null) return values;
        foreach (var line in run.Lines)
        {
            if (kind == DeclarationKind.Variable && run.Kind != MemberRunKind.RenamedVariable
                && !string.Equals(line.Qualifier, name, StringComparison.OrdinalIgnoreCase)) continue;
            var parsed = Parse(source, line);
            foreach (var key in new[] { "Description", "HelpID", "UserMemId", "MemberFlags" })
                if (string.Equals(parsed.Attribute, AttributeName(key, kind == DeclarationKind.Variable), StringComparison.OrdinalIgnoreCase))
                    values.TryAdd(key, parsed.Value);
        }
        return values;
    }

    private static string DeclarationPrefix(string source, MemberDeclaration member, TextDocument? document = null)
    {
        document ??= new TextDocument(source);
        var line = document.GetLineByOffset(member.Name.Offset);
        while (line.PreviousLine is { } previous && Continues(document, previous))
            line = previous;
        var prefix = source[line.Offset..member.Name.Offset];
        return prefix[(prefix.LastIndexOf(':') + 1)..];
    }

    private static bool IsPublic(string source, MemberDeclaration member, TextDocument document)
    {
        if (member.Name.Kind == DeclarationKind.Constant) return false;
        var prefix = DeclarationPrefix(source, member, document);
        if (Regex.IsMatch(prefix, @"^\s*(?:Static\s+)*(Private|Friend|Dim)\b", KeywordOptions)) return false;
        return member.Name.Kind == DeclarationKind.Procedure
            || Regex.IsMatch(prefix, @"^\s*(Public|Global)\b", KeywordOptions);
    }

    private static bool IsSubOrFunction(string source, MemberDeclaration member)
    {
        // A continuation between the keyword and the name is whitespace.
        var prefix = Regex.Replace(DeclarationPrefix(source, member), @"[^\S\r\n]+_[^\S\r\n]*(?:\r\n?|\n)", " ");
        return Regex.IsMatch(prefix, @"\b(Sub|Function)\s*$", KeywordOptions);
    }

    internal static int DeclarationEnd(TextDocument document, int nameOffset)
    {
        var line = document.GetLineByOffset(nameOffset);
        while (line.NextLine is { } next && Continues(document, line)) line = next;
        return line.EndOffset;
    }

    private static bool Continues(TextDocument document, DocumentLine line)
        => ReadOnlyRegions.EndsWithContinuation(document.GetText(line));

    private static bool ContainsCaret(string source, MemberDeclaration member, int caret, TextDocument document)
    {
        var line = document.GetLineByOffset(member.Name.Offset);
        while (line.PreviousLine is { } previous && Continues(document, previous)) line = previous;
        var start = line.Offset;
        if (caret < start) return false;
        var end = DeclarationEnd(document, member.Name.Offset);
        var boundary = ReadOnlyRegions.ProcedureBoundary(source, start, end);
        if (member.Name.Kind == DeclarationKind.Procedure && boundary.Opens && !boundary.Closes)
        {
            var body = document.GetLineByOffset(end).NextLine;
            while (body is not null)
            {
                var from = body.Offset;
                while (body.NextLine is { } continuation && Continues(document, body)) body = continuation;
                if (ReadOnlyRegions.ProcedureBoundary(source, from, body.EndOffset).Closes)
                {
                    end = body.EndOffset;
                    break;
                }
                body = body.NextLine;
            }
        }
        var colon = source.LastIndexOf(':', Math.Max(start, member.Name.Offset - 1), member.Name.Offset - start);
        if (colon >= start) start = colon + 1;
        if (member.Name.Kind == DeclarationKind.Variable && source.IndexOf(':', member.Name.Offset) is var next && next >= 0 && next < end)
            end = next;
        return caret >= start && caret <= end;
    }
}
