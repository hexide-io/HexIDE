using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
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

    // Written by VB6 SP6 to VB_MemberFlags and VB_VarMemberFlags (#6274, #6305, #6309).
    private const int DontShowFlag = 0x400;
    private const int DataBoundFlag = 0x4;
    private const int DataFieldFlag = 0x20;
    private const int DataBindingsFlag = 0x10;
    private const int CallCanPropertyChangeFlag = 0x8;
    private const int UpdateImmediatelyFlag = 0x1000;
    private const int BindingMask = DataBoundFlag | DataFieldFlag | DataBindingsFlag
        | CallCanPropertyChangeFlag | UpdateImmediatelyFlag;

    // VB6 SP6's list order and the DISPIDs read from the saved file (oracle PR #6274).
    private static readonly (string Name, int Id)[] StandardProcedureIds =
    [
        ("Appearance", -520), ("AutoSize", -500), ("BackColor", -501), ("BackStyle", -502),
        ("BorderColor", -503), ("BorderStyle", -504), ("BorderWidth", -505), ("Caption", -518),
        ("DrawMode", -507), ("DrawStyle", -508), ("DrawWidth", -509), ("Enabled", -514),
        ("FillColor", -510), ("FillStyle", -511), ("Font", -512), ("ForeColor", -513),
        ("hWnd", -515), ("TabStop", -516), ("Text", -517), ("RightToLeft", -611)
    ];
    private static readonly string[] StandardPages = ["StandardColor", "StandardDataFormat", "StandardFont", "StandardPicture"];
    private static readonly string[] StandardCategories =
        ["Appearance", "Behavior", "Data", "DDE", "Font", "List", "Misc", "Position", "Scale", "Text"];
    private static readonly string[] MemberValueKeys = ["Description", "HelpID", "UserMemId", "MemberFlags", "ProcData"];
    private static readonly Encoding CodePage932 = CodePagesEncodingProvider.Instance.GetEncoding(932,
        EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback)!;

    private sealed record RefusedValue(string Key, string Message);
    private sealed record ProcedureIdAssignment(MemberRun Run, AttributeLine Line, string Name);
    private sealed record DataFieldAssignment(MemberRun Run, AttributeLine Line, string Name, string? Replacement);

    private readonly int prefixLength;
    private readonly Func<string, IReadOnlyList<TextChange>, bool> write;
    private readonly Func<string, Task<bool>> confirmMove;
    private readonly ILocalizationService localization;
    private readonly Vb6TextEncoding encoding;
    private readonly bool measuredDescriptionCodePage;
    private string text;
    private string? selectedName;
    private readonly IReadOnlyList<MemberDeclaration> declarations;
    private IReadOnlyList<MemberRun> runs;
    private (string Description, decimal Help, string Id, bool Hide, bool Ui, bool DontShow, int BindingFlags) loaded;
    private (string Page, string Category) loadedPropertyData;
    private bool hasUnknownDescriptionEscape;
    private bool hasOpaquePropertyData;
    private bool isVariable;
    private bool confirmingMove;
    private DataFieldAssignment? confirmedDataFieldMove;

    public string Title => localization.GetString("Str.Dialog.ProcedureAttributes.Title");
    public bool CanResize => false;
    public event Action<bool>? CloseRequested;
    public IReadOnlyList<string> Members { get; }
    public IReadOnlyList<string> ProcedureIds { get; }
    public IReadOnlyList<string> PropertyPages { get; }
    public IReadOnlyList<string> PropertyCategories { get; }
    public string None => localization.GetString("Str.Dialog.ProcedureAttributes.None");
    public string Default => localization.GetString("Str.Dialog.ProcedureAttributes.Default");
    public bool CanEditUiDefault { get; private set; }
    public bool CanEditFlags { get; private set; }
    public bool CanEditPropertyData { get; private set; }
    public bool CanEditDontShow => CanEditDataBound && !Hide;
    public bool CanEditDataBound => CanEditFlags && CanEditPropertyData;
    public bool CanEditBindingOptions => CanEditDataBound && DataBound;
    public bool CanApply => UnmeasuredReason() is null;
    public DelegateCommand OkCommand { get; }
    public DelegateCommand ApplyCommand { get; }
    public string Refusal
    {
        get
        {
            if (UnmeasuredReason() is not { } reason)
                return CanEditFlags ? "" : localization.GetString(FlagsRefusalKey);
            return localization.GetString(reason.Key);
        }
    }

    [Notify] private string description = "";
    [Notify] private decimal helpContextId;
    [Notify] private string procedureId = "";
    [Notify] private string propertyPage = "";
    [Notify] private string propertyCategory = "";
    [Notify] private bool hide;
    [Notify] private bool uiDefault;
    [Notify] private bool dontShow;
    [Notify] private bool dataBound;
    [Notify] private bool dataField;
    [Notify] private bool dataBindings;
    [Notify] private bool callCanPropertyChange;
    [Notify] private bool updateImmediately;
    [Notify] private bool advanced;

    public string? SelectedName
    {
        get => selectedName;
        set
        {
            if (value == selectedName || value is null || !Members.Contains(value)) return;
            if (selectedName is not null && (confirmingMove || !CanApply
                || PendingProcedureIdAssignment() is not null || !WriteEdits(BuildEdits()))) return;
            selectedName = value;
            Load();
            OnPropertyChanged(nameof(SelectedName));
        }
    }

    public ProcedureAttributesViewModel(string text, int prefixLength, int caret,
        Func<string, IReadOnlyList<TextChange>, bool> write, ILocalizationService localization,
        IEnumerable<string> projectPropertyPages, Func<string, Task<bool>> confirmMove, Vb6TextEncoding? encoding = null)
    {
        this.text = text;
        this.prefixLength = prefixLength;
        this.write = write;
        this.confirmMove = confirmMove;
        this.localization = localization;
        this.encoding = encoding ?? Vb6TextEncoding.Source;
        measuredDescriptionCodePage = this.encoding.CodePage == 932 || this.encoding.GetEncoding().IsSingleByte;
        OkCommand = new DelegateCommand(Ok);
        ApplyCommand = new DelegateCommand(ApplyChanges);
        ProcedureIds = [None, Default, .. StandardProcedureIds.Select(entry => entry.Name)];
        PropertyPages = [None, .. StandardPages.Concat(projectPropertyPages)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)];
        PropertyCategories = [None, .. StandardCategories];
        var snapshot = new TextDocument(text);
        declarations = ReadOnlyRegions.MemberDeclarations(text, prefixLength).Where(d => IsPublic(text, d, snapshot)).ToArray();
        runs = ReadOnlyRegions.MemberRuns(text, prefixLength);
        Members = declarations.Select(d => d.Name.Name).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray();
        var atCaret = declarations.FirstOrDefault(d => ContainsCaret(text, d, caret, snapshot));
        selectedName = atCaret.Name.Name ?? Members.FirstOrDefault();
        Load();
    }

    public async Task Ok()
    {
        if (await Apply()) CloseRequested?.Invoke(true);
    }

    public void Cancel() => CloseRequested?.Invoke(false);
    public Task ApplyChanges() => Apply();

    private MemberDeclaration[] Declarations(string source) => ReadOnlyRegions.MemberDeclarations(source, prefixLength)
        .Where(d => string.Equals(d.Name.Name, selectedName, StringComparison.OrdinalIgnoreCase)).ToArray();

    private MemberRun? Run(MemberDeclaration[] members) =>
        runs.FirstOrDefault(r => r.DescribesMember
            && r.Declared.Any(n => members.Any(d => d.Name.Offset == n.Offset)));

    private void Load()
    {
        confirmedDataFieldMove = null;
        var members = Declarations(text);
        var run = Run(members);
        var kind = members.FirstOrDefault().Name.Kind;
        isVariable = kind == DeclarationKind.Variable;
        var values = Values(text, run, selectedName, kind);
        Description = ReadDescription(values.GetValueOrDefault("Description"), out hasUnknownDescriptionEscape);
        decimal.TryParse(values.GetValueOrDefault("HelpID"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var help);
        HelpContextId = help is >= int.MinValue and < 0 ? help + 4294967296m : help;
        ProcedureId = ProcedureIdDisplay(values.GetValueOrDefault("UserMemId"));
        CanEditPropertyData = members.Length > 0
            && !HasProcedureKeyword(text, members[0], @"\b(Sub|Function|Event)\s*$");
        LoadPropertyData(values.GetValueOrDefault("ProcData"));
        var flagsValue = values.GetValueOrDefault("MemberFlags");
        CanEditFlags = flagsValue is null || TryReadFlags(flagsValue, out _);
        var flags = ReadFlags(flagsValue);
        Hide = (flags & 0x40) != 0;
        UiDefault = (flags & 0x200) != 0;
        var bindingFlags = (int)(flags & BindingMask);
        loaded = (Description, HelpContextId, ProcedureId, Hide, UiDefault, (flags & DontShowFlag) != 0, bindingFlags);
        DontShow = loaded.DontShow;
        DataBound = (bindingFlags & DataBoundFlag) != 0;
        SetBindingOptions(bindingFlags);
        CanEditUiDefault = CanEditFlags && members.Length > 0 && !IsSubOrFunction(text, members[0]);
        OnPropertyChanged(nameof(CanEditUiDefault));
        OnPropertyChanged(nameof(CanEditFlags));
        OnPropertyChanged(nameof(CanEditPropertyData));
        OnPropertyChanged(nameof(CanEditDontShow));
        OnPropertyChanged(nameof(CanEditDataBound));
        OnPropertyChanged(nameof(CanEditBindingOptions));
        RefreshValidation();
    }

    private void SetBindingOptions(int flags)
    {
        DataField = (flags & DataFieldFlag) != 0;
        DataBindings = (flags & DataBindingsFlag) != 0;
        CallCanPropertyChange = (flags & CallCanPropertyChangeFlag) != 0;
        UpdateImmediately = (flags & UpdateImmediatelyFlag) != 0;
    }

    private string ProcedureIdDisplay(string? value)
    {
        if (value is null) return None;
        if (!TryParseProcedureId(value, out var id)) return value;
        if (id == 0) return Default;
        return StandardProcedureIds.FirstOrDefault(entry => entry.Id == id).Name ?? value;
    }

    private bool TryGetProcedureId(out string? value)
    {
        var input = ProcedureId ?? "";
        value = null;
        if (string.Equals(input, None, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(input, Default, StringComparison.OrdinalIgnoreCase))
        {
            value = "0";
            return true;
        }
        var entry = StandardProcedureIds.FirstOrDefault(entry =>
            string.Equals(entry.Name, input, StringComparison.OrdinalIgnoreCase));
        if (entry.Name is not null)
        {
            value = entry.Id.ToString(CultureInfo.InvariantCulture);
            return true;
        }
        if (!Regex.IsMatch(input, @"\A-?[0-9]+\z") || !TryParseProcedureId(input, out var id) || id > 0)
            return false;
        value = id == 0 ? "0" : input;
        return true;
    }

    private static bool TryParseProcedureId(string value, out int id) =>
        int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out id);

    private ProcedureIdAssignment? PendingProcedureIdAssignment() =>
        ProcedureId != loaded.Id && TryGetProcedureId(out var value)
        && value is not null && TryParseProcedureId(value, out var id) ? ProcedureIdOwner(id) : null;

    private ProcedureIdAssignment? ProcedureIdOwner(int id)
    {
        foreach (var (run, member) in OtherMembersWithRuns())
        {
            var variable = member.Kind == DeclarationKind.Variable;
            foreach (var line in run.Lines)
            {
                if (!IsMemberLine(run, line, member.Name, variable)) continue;
                var (attribute, value) = Parse(text, line);
                if (!string.Equals(attribute, AttributeName("UserMemId", variable), StringComparison.OrdinalIgnoreCase))
                    continue;
                if (TryParseProcedureId(value, out var assignedId) && assignedId == id)
                    return new ProcedureIdAssignment(run, line, member.Name);
                break;
            }
        }
        return null;
    }

    private DataFieldAssignment? DataFieldOwner()
    {
        foreach (var (run, member) in OtherMembersWithRuns())
        {
            var variable = member.Kind == DeclarationKind.Variable;
            foreach (var line in run.Lines)
            {
                if (!IsMemberLine(run, line, member.Name, variable)) continue;
                var (attribute, value) = Parse(text, line);
                if (!string.Equals(attribute, AttributeName("MemberFlags", variable), StringComparison.OrdinalIgnoreCase))
                    continue;
                var flags = ReadFlags(value);
                if ((flags & DataFieldFlag) == 0) break;
                var remaining = FormatFlags(flags & ~new BigInteger(DataFieldFlag));
                var raw = text[line.Start..line.End];
                var valueEnd = raw.TrimEnd().Length;
                var replacement = remaining is null ? null : raw[..(valueEnd - value.Length)] + remaining + raw[valueEnd..];
                return new DataFieldAssignment(run, line, member.Name, replacement);
            }
        }
        return null;
    }

    private IEnumerable<(MemberRun Run, DeclaredName Member)> OtherMembersWithRuns()
    {
        foreach (var run in runs.Where(r => r.DescribesMember))
            foreach (var member in run.Declared)
                if (member.Kind != DeclarationKind.Constant
                    && (run.Kind != MemberRunKind.Procedure || member == run.Member)
                    && !string.Equals(member.Name, selectedName, StringComparison.OrdinalIgnoreCase))
                    yield return (run, member);
    }

    private void LoadPropertyData(string? stored)
    {
        var value = ReadString(stored);
        var separator = value.IndexOf(';');
        var page = separator < 0 ? value : value[..separator];
        var category = separator < 0 ? "" : value[(separator + 1)..];
        PropertyPage = PropertyPages.Contains(page) ? page : None;
        PropertyCategory = category.Length == 0 ? None : category;
        hasOpaquePropertyData = InvalidPropertyDataPart(category)
            || (stored is not null && !(stored.Length >= 2 && stored[0] == '"' && stored[^1] == '"'));
        loadedPropertyData = (PropertyPage, PropertyCategory);
    }

    private static bool InvalidPropertyDataPart(string? value) =>
        value?.Any(c => c is ';' or '"' || char.IsControl(c)) == true;

    private bool PropertyDataChanged => CanEditPropertyData && loadedPropertyData != (PropertyPage, PropertyCategory);
    private int BindingFlags => (DataBound ? DataBoundFlag : 0) | (DataField ? DataFieldFlag : 0)
        | (DataBindings ? DataBindingsFlag : 0) | (CallCanPropertyChange ? CallCanPropertyChangeFlag : 0)
        | (UpdateImmediately ? UpdateImmediatelyFlag : 0);
    private bool HasUnmeasuredBindingFlags => loaded.BindingFlags != 0 && (loaded.BindingFlags & DataBoundFlag) == 0;
    private bool HasChanges => loaded != (Description, HelpContextId, ProcedureId, Hide, UiDefault, DontShow, BindingFlags)
        || PropertyDataChanged;

    private void OnDescriptionChanged() => RefreshValidation();
    private void OnHelpContextIdChanged() => RefreshValidation();
    private void OnProcedureIdChanged() => RefreshValidation();
    private void OnPropertyPageChanged() => RefreshValidation();
    private void OnPropertyCategoryChanged() => RefreshValidation();
    private void OnHideChanged()
    {
        OnPropertyChanged(nameof(CanEditDontShow));
        RefreshValidation();
    }

    private void OnUiDefaultChanged() => RefreshValidation();
    private void OnDontShowChanged() => RefreshValidation();
    private void OnDataFieldChanged()
    {
        if (!DataField)
            confirmedDataFieldMove = null;
        else if (!confirmingMove && CanEditDataBound && !HasUnmeasuredBindingFlags
            && (loaded.BindingFlags & DataFieldFlag) == 0 && DataFieldOwner() is { } owner)
            ConfirmDataFieldMove(owner).ListenErrors();
        RefreshValidation();
    }

    private async Task ConfirmDataFieldMove(DataFieldAssignment owner)
    {
        confirmingMove = true;
        try
        {
            var question = string.Format(localization.GetString("Str.Dialog.ProcedureAttributes.DataFieldAssigned"), owner.Name);
            if (await confirmMove(question) && DataField)
                confirmedDataFieldMove = owner;
        }
        finally
        {
            if (confirmedDataFieldMove is null) DataField = false;
            confirmingMove = false;
            RefreshValidation();
        }
    }

    private void OnDataBindingsChanged() => RefreshValidation();
    private void OnCallCanPropertyChangeChanged() => RefreshValidation();
    private void OnUpdateImmediatelyChanged() => RefreshValidation();

    private void OnDataBoundChanged()
    {
        if (!DataBound)
            SetBindingOptions(HasUnmeasuredBindingFlags ? loaded.BindingFlags : 0);
        OnPropertyChanged(nameof(CanEditBindingOptions));
        RefreshValidation();
    }

    private void RefreshValidation()
    {
        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(Refusal));
    }

    private RefusedValue? UnmeasuredReason()
    {
        if (selectedName is null || !HasChanges) return null;
        if (!(char.IsLetter(selectedName[0]) || selectedName[0] == '_')
            || selectedName.Any(c => !(char.IsLetterOrDigit(c) || c == '_')))
            return new("Str.Dialog.ProcedureAttributes.Refused.Name",
                "This declaration's attribute qualifier encoding is not implemented.");
        // #6196 measured raw controls and other escapes on 1252 and 932, and the byte cut on 932.
        // The remaining controls, and other multibyte code pages, await #6506.
        if (Description != loaded.Description)
        {
            if (Description.Any(c => c is '\0' or (>= '\u0080' and <= '\u009f')
                || (!measuredDescriptionCodePage && char.IsControl(c) && c is not ('\t' or '\r' or '\n'))))
                return new("Str.Dialog.ProcedureAttributes.Refused.DescriptionControl",
                    "This control character in a Procedure Attributes description is not implemented (#6506).");
            if (!measuredDescriptionCodePage && Description.Length > 127 && Description.Any(c => c > 127))
                return new("Str.Dialog.ProcedureAttributes.Refused.DescriptionDoubleByte",
                    "Procedure Attributes descriptions longer than 127 characters containing non-ASCII characters are not implemented (#6506).");
            if (!measuredDescriptionCodePage && hasUnknownDescriptionEscape)
                return new("Str.Dialog.ProcedureAttributes.Refused.DescriptionEscape",
                    "Editing a Procedure Attributes description with an unmeasured escape is not implemented (#6506).");
        }
        if (ProcedureId != loaded.Id)
        {
            if (!TryGetProcedureId(out _))
            {
                if (ProcedureId is { Length: > 0 } input
                    && ((Regex.IsMatch(input, @"\A[0-9]+\z") && input.Any(c => c != '0')) || input.All(char.IsLetter)))
                    return new("Str.Dialog.ProcedureAttributes.Refused.ProcedureIdNegativeOrZero",
                        "Procedure ID must be a negative number or zero.");
                return new("Str.Dialog.ProcedureAttributes.Refused.ProcedureId",
                    "This Procedure ID format or range is not implemented.");
            }
        }
        if (PropertyDataChanged)
        {
            // A variable's page is written as a property's in every module kind, a .pag included (#6344, #6346, #6375).
            if (hasOpaquePropertyData || !PropertyPages.Contains(PropertyPage)
                || (PropertyPage != None && InvalidPropertyDataPart(PropertyPage)))
                return new("Str.Dialog.ProcedureAttributes.Refused.PropertyData",
                    "Editing this Procedure Attributes page or stored property data is not implemented.");
            if (PropertyCategory != None && InvalidPropertyDataPart(PropertyCategory))
                return new("Str.Dialog.ProcedureAttributes.Refused.PropertyCategory",
                    "Procedure Attributes categories containing semicolons, quotation marks or control characters are not implemented.");
        }
        if (HelpContextId != loaded.Help && (HelpContextId is < 0 or > uint.MaxValue || decimal.Truncate(HelpContextId) != HelpContextId))
            return new("Str.Dialog.ProcedureAttributes.Refused.HelpContextId", "Help Context ID must be a nonnegative number.");
        if (!CanEditFlags && (Hide != loaded.Hide || UiDefault != loaded.Ui
            || DontShow != loaded.DontShow || BindingFlags != loaded.BindingFlags))
            return new(FlagsRefusalKey,
                "Editing opaque Procedure Attributes flags is not implemented: their conversion has not been measured.");
        if (BindingFlags != loaded.BindingFlags && HasUnmeasuredBindingFlags)
            return new("Str.Dialog.ProcedureAttributes.Refused.DataBindingFlags",
                "Editing Data Binding options stored without the data bound flag is not implemented.");
        return null;
    }

    private async Task<bool> Apply()
    {
        if (confirmingMove || !CanApply) return false;
        var assignment = PendingProcedureIdAssignment();
        var edits = BuildEdits(assignment);
        if (assignment is null) return WriteEdits(edits);
        var question = string.Format(localization.GetString("Str.Dialog.ProcedureAttributes.ProcedureIdAssigned"),
            assignment.Name);
        confirmingMove = true;
        try
        {
            return await confirmMove(question) && WriteEdits(edits);
        }
        finally
        {
            confirmingMove = false;
        }
    }

    private bool WriteEdits(IReadOnlyList<TextChange> edits)
    {
        if (edits.Count == 0) return true;
        if (!write(text, edits)) return false;
        foreach (var edit in edits.OrderByDescending(e => e.Offset))
            text = text.Remove(edit.Offset, edit.Length).Insert(edit.Offset, edit.Text);
        runs = ReadOnlyRegions.MemberRuns(text, prefixLength);
        Load();
        return true;
    }

    // VB6 6.00.8176's dialog output and accessor placement: #273's oracle, "What the IDE writes".
    // docs/vb6-fidelity-oracle/member-attributes-where-vb6-attaches-them-and-what-its-ide-writes.md
    private IReadOnlyList<TextChange> BuildEdits(ProcedureIdAssignment? assignment = null)
    {
        if (UnmeasuredReason() is { } reason) throw new NotImplementedException(reason.Message);
        if (selectedName is null || !HasChanges) return [];
        var members = Declarations(text);
        var run = Run(members);
        // A fresh property's run goes under its first accessor, always. VB6's dialog puts Description and (Default)
        // set together on a fresh Let-then-Get property under the Get (TarDD, oracle :394-397), p14d's shape, whose
        // compiled type library lost the description (:254, :424-428); TarDD itself wasn't compiled. The first
        // accessor gives p14a's shape, which VB6's dialog also writes (TarVD, :429-431) and which keeps it (:252).
        // A chosen divergence, under the Fidelity Principle (supervisor's ruling on #62).
        // VB6 also puts (Default), Hide and User Interface Default set alone under the Get on a Let- or Set-first
        // property. Either placement gives the same type library for those fields (#6195). Keeping the first
        // accessor lets the compiler read a description added later, which it cannot do in p14d's shape.
        var member = members[0];
        if (run is not null)
            member = members.First(d => run.Declared.Any(n => n.Offset == d.Name.Offset));
        var variable = member.Name.Kind == DeclarationKind.Variable;
        var values = Values(text, run, selectedName, member.Name.Kind);
        var flags = ReadFlags(values.GetValueOrDefault("MemberFlags"));
        flags = Hide ? flags | 0x40 : flags & ~new BigInteger(0x40);
        if (CanEditUiDefault) flags = UiDefault ? flags | 0x200 : flags & ~new BigInteger(0x200);
        if (CanEditPropertyData)
        {
            flags = DontShow ? flags | DontShowFlag : flags & ~new BigInteger(DontShowFlag);
            flags = (flags & ~new BigInteger(BindingMask)) | BindingFlags;
        }
        var changed = new Dictionary<string, string?>
        {
            ["Description"] = Description.Length == 0 ? null : QuoteDescription(CutDescription(Description)),
            ["MemberFlags"] = FormatFlags(flags)
        };
        if (Description == loaded.Description) changed.Remove("Description");
        if (HelpContextId != loaded.Help)
            changed["HelpID"] = HelpContextId == 0 ? null : unchecked((int)(uint)HelpContextId).ToString(CultureInfo.InvariantCulture);
        if (ProcedureId != loaded.Id && TryGetProcedureId(out var id))
            changed["UserMemId"] = id;
        if (PropertyDataChanged)
        {
            var page = PropertyPage == None ? "" : PropertyPage;
            var category = PropertyCategory == None ? "" : PropertyCategory ?? "";
            var data = category.Length == 0 ? page : page + ";" + category;
            changed["ProcData"] = data.Length == 0 ? null : Quote(data);
        }
        if (Hide == loaded.Hide && (UiDefault == loaded.Ui || !CanEditUiDefault)
            && (!CanEditPropertyData || (DontShow == loaded.DontShow && BindingFlags == loaded.BindingFlags)))
            changed.Remove("MemberFlags");
        var lines = new List<(string Name, string Attribute, string Text)>();
        var holderEdits = new List<(MemberRun Run, AttributeLine Line, string? Replacement)>(2);
        if (assignment is not null)
            holderEdits.Add((assignment.Run, assignment.Line, null));
        if (confirmedDataFieldMove is { } dataFieldMove)
            holderEdits.Add((dataFieldMove.Run, dataFieldMove.Line, dataFieldMove.Replacement));
        var editsInSelectedRun = holderEdits.Where(edit => edit.Run == run)
            .ToDictionary(edit => edit.Line, edit => edit.Replacement);
        if (run is not null)
        {
            foreach (var line in run.Lines)
            {
                if (editsInSelectedRun.TryGetValue(line, out var holderReplacement) && holderReplacement is null)
                    continue;
                var parsed = Parse(text, line);
                var mine = IsMemberLine(run, line, selectedName, variable);
                if (mine && changed.Keys.Any(k => string.Equals(AttributeName(k, variable), parsed.Attribute, StringComparison.OrdinalIgnoreCase)))
                    continue;
                var kept = holderReplacement ?? (mine && line.Qualifier is { } qualifier
                    ? text[line.Start..line.QualifierOffset] + member.Name.Name + text[(line.QualifierOffset + qualifier.Length)..line.End]
                    : text[line.Start..line.End]);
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
            .ThenBy(l =>
            {
                if (editsInSelectedRun.Count != 0 && !string.Equals(l.Name, selectedName, StringComparison.OrdinalIgnoreCase))
                    return int.MaxValue;
                var i = Array.FindIndex(order, a => string.Equals(a, l.Attribute, StringComparison.OrdinalIgnoreCase));
                return i < 0 ? int.MaxValue : i;
            });
        var document = new TextDocument(text);
        var anchor = run?.Anchor ?? DeclarationEnd(document, member.Name.Offset);
        var end = run?.LastContentEnd ?? anchor;
        var newline = DocumentNewLines.Of(text);
        var replacement = string.Concat(sorted.Select(l => newline + l.Text));
        List<TextChange> edits = text[anchor..end] == replacement ? [] : [new TextChange(anchor, end - anchor, replacement)];
        foreach (var group in holderEdits.Where(edit => edit.Run != run).GroupBy(edit => edit.Run))
        {
            var holder = group.Key;
            var holderText = text[holder.Anchor..holder.LastContentEnd];
            foreach (var (_, line, holderReplacement) in group.OrderByDescending(edit => edit.Line.Start))
            {
                var start = holderReplacement is null ? document.GetLineByOffset(line.Start).PreviousLine!.EndOffset : line.Start;
                holderText = holderText[..(start - holder.Anchor)] + holderReplacement + holderText[(line.End - holder.Anchor)..];
            }
            edits.Add(new TextChange(holder.Anchor, holder.LastContentEnd - holder.Anchor, holderText));
        }
        return edits;
    }

    private static string? FormatFlags(BigInteger flags) =>
        flags == 0 ? null : Quote(flags.ToString("x", CultureInfo.InvariantCulture).TrimStart('0'));

    private static string AttributeName(string key, bool variable) =>
        !variable && key == "ProcData" ? "VB_ProcData.VB_Invoke_Property" : (variable ? "VB_Var" : "VB_") + key;

    private string CutDescription(string value)
    {
        const int limit = 254;
        if (encoding.CodePage != 932) return value[..Math.Min(limit, value.Length)];

        // Count before escaping. The 932 cut replaces a split character with 81 45 (・), making 255 bytes
        // in that case (oracle PRs #6505 and #6507). Unencodable text counts with replacement here and
        // remains subject to the strict file encoding on save.
        var bytes = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var characterBytes = CodePage932.GetByteCount(value.AsSpan(i, 1));
            if (bytes + characterBytes > limit)
                return bytes == limit - 1 && characterBytes == 2 ? value[..i] + '\u30fb' : value[..i];
            bytes += characterBytes;
        }
        return value;
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
    private static string QuoteDescription(string value) => Quote(value.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n"));
    private static string ReadString(string? value) => value is { Length: >= 2 } && value[0] == '"' && value[^1] == '"'
        ? value[1..^1].Replace("\"\"", "\"") : "";

    private string ReadDescription(string? value, out bool unknownEscape)
    {
        unknownEscape = false;
        if (value is not { Length: >= 2 } || value[0] != '"' || value[^1] != '"') return "";
        var description = new StringBuilder(value.Length - 2);
        var end = value.Length - 1;
        for (var i = 1; i < end; i++)
        {
            var current = value[i];
            if (current == '\\')
            {
                // A backslash last in the string escapes nothing, which VB6 never writes either.
                char? decoded = i + 1 == end ? null : value[i + 1] switch { '\\' => '\\', 'r' => '\r', 'n' => '\n', _ => null };
                if (decoded is { } character)
                {
                    description.Append(character);
                    i++;
                    continue;
                }
                if (measuredDescriptionCodePage) continue;
                unknownEscape = true;
            }
            else if (current == '"' && i + 1 < end && value[i + 1] == '"')
                i++;
            description.Append(current);
        }
        return description.ToString();
    }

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
        var variable = kind == DeclarationKind.Variable;
        foreach (var line in run.Lines)
        {
            if (!IsMemberLine(run, line, name, variable)) continue;
            var parsed = Parse(source, line);
            foreach (var key in MemberValueKeys)
                if (string.Equals(parsed.Attribute, AttributeName(key, variable), StringComparison.OrdinalIgnoreCase))
                    values.TryAdd(key, parsed.Value);
        }
        return values;
    }

    private static bool IsMemberLine(MemberRun run, AttributeLine line, string? name, bool variable) =>
        !variable || run.Kind == MemberRunKind.RenamedVariable || string.Equals(line.Qualifier, name, StringComparison.OrdinalIgnoreCase);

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

    private static bool IsSubOrFunction(string source, MemberDeclaration member) =>
        HasProcedureKeyword(source, member, @"\b(Sub|Function)\s*$");

    private static bool HasProcedureKeyword(string source, MemberDeclaration member, string pattern)
    {
        // A continuation between the keyword and the name is whitespace.
        var prefix = Regex.Replace(DeclarationPrefix(source, member), @"[^\S\r\n]+_[^\S\r\n]*(?:\r\n?|\n)", " ");
        return Regex.IsMatch(prefix, pattern, KeywordOptions);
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
