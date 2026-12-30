using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Serialization;

public class FormDeserializer
{
    private readonly UserControlExpansion? projectControlExpansion;

    public FormDeserializer() { }

    internal FormDeserializer(UserControlExpansion projectControlExpansion) =>
        this.projectControlExpansion = projectControlExpansion;

    internal static readonly PropertyClass<VBFont?> InheritedFontProperty =
        new("(InheritedFont)", "The font copied from the form at load.", PropertyCategory.Internal);

    internal static readonly PropertyClass<IReadOnlyDictionary<PropertyClass, LoadedPosition>?> LoadedPositionsProperty =
        new("(LoadedPositions)", "Control position lines and their whole twips at load.", PropertyCategory.Internal);

    internal static readonly PropertyClass<bool> SavedOuterPositionProperty =
        new("(SavedOuterPosition)", "The form file had a Left or Top line.", PropertyCategory.Internal);

    private static string? WithoutComment(string? text) => text is null ? null
        : text.StartsWith('"') ? text[..(text.LastIndexOf('"') + 1)] : text.Split('\'')[0].TrimEnd();

    internal static readonly PropertyClass<string?> RefusedStartUpPositionProperty =
        new("(RefusedStartUpPosition)", "The text of the saved startup position refused at load.", PropertyCategory.Internal);

    internal static readonly PropertyClass<IReadOnlyDictionary<string, string>?> UnreadableCompanionPropertiesProperty =
        new("(UnreadableCompanionProperties)", "Properties whose companion record could not be read.", PropertyCategory.Internal);

    internal static readonly PropertyClass<IReadOnlyDictionary<string, string>?> CarriedUnreadableCompanionPropertiesProperty =
        new("(CarriedUnreadableCompanionProperties)", "Carried companion records that cannot be used at run time.", PropertyCategory.Internal);

    internal static IEnumerable<KeyValuePair<string, string>> UnreadableCompanionProperties(ComponentInstance instance)
    {
        if (instance.GetPropertyOrDefault(UnreadableCompanionPropertiesProperty) is { } unreadable)
            foreach (var property in unreadable)
                yield return property;
        if (instance.GetPropertyOrDefault(CarriedUnreadableCompanionPropertiesProperty) is { } carried)
            foreach (var property in carried)
                yield return property;
    }

    internal const string UnsupportedCompanionPropertyCause = "HexIDE doesn't read this property from a record (#6731)";

    internal static string UnreadableCompanionMessage(string? name, string property, string cause) =>
        $"HexIDE can't read {name}'s {property} from the form's .frx file: {cause}.";

    internal static readonly PropertyClass<(double? Width, double? Height)> LoadedClientSizeProperty =
        new("(LoadedClientSize)", "A User form's client dimensions in twips at load.", PropertyCategory.Internal);

    internal static readonly PropertyClass<bool> SavedMouseIconLineProperty =
        new("(SavedMouseIconLine)", "The form's file declares MouseIcon.", PropertyCategory.Internal);

    internal static readonly PropertyClass<bool> SavedDragIconLineProperty =
        new("(SavedDragIconLine)", "The control's block declares DragIcon.", PropertyCategory.Internal);

    internal static readonly PropertyClass<bool> OmitEmptyOuterFrameCaptionProperty =
        new("(OmitEmptyOuterFrameCaption)", "The outer-line form loaded a measured frame with an empty caption.", PropertyCategory.Internal);

    internal static readonly PropertyClass<Dictionary<int, UserControlExpansion.Limit>?> OverLimitUserControlBlocksProperty =
        new("(OverLimitUserControlBlocks)", "The document order of placements carried for exceeding an expansion limit.", PropertyCategory.Internal);

    internal static readonly PropertyClass<bool> UserControlExpansionBlockedOnRereadProperty =
        new("(UserControlExpansionBlockedOnReread)", "The definition's own controls exceed the budget for its existing placements.", PropertyCategory.Internal);

    internal static readonly PropertyClass<IReadOnlyDictionary<string, ModuleDefinition>?> ProjectControlsAtReadProperty =
        new("(ProjectControlsAtRead)", "The project's UserControls by the type names the form's carried text calls them.", PropertyCategory.Internal);

    internal static readonly PropertyClass<int> CarriedRuntimeControlCountProperty =
        new("(CarriedRuntimeControlCount)", "The number of carried children that create controls at run time.", PropertyCategory.Internal);

    internal readonly record struct LoadedPosition(double Twips, string Line, ComponentInstance Container);

    internal static readonly PropertyClass<IReadOnlyDictionary<string, LoadedPropertyComment>?> LoadedPropertyCommentsProperty =
        new("(LoadedPropertyComments)", "Comments and preserved coordinate lines at load.", PropertyCategory.Internal);

    internal readonly record struct LoadedPropertyComment(object? Value, string? Text, string? VerbatimLine = null);

    internal const double TwipsToPixels = 1.0 / VBScaleModeExtensions.PixelToTwips;

    private static ComponentBaseClass[] AllSupportedComponents =
    [
        CheckBoxComponentClass.Instance,
        ComboBoxComponentClass.Instance,
        CommandButtonComponentClass.Instance,
        FormComponentClass.Instance,
        FrameComponentClass.Instance,
        HScrollBarComponentClass.Instance,
        LabelComponentClass.Instance,
        LineComponentClass.Instance,
        ListBoxComponentClass.Instance,
        MenuComponentClass.Instance,
        OleComponentClass.Instance,
        OptionButtonComponentClass.Instance,
        PictureBoxComponentClass.Instance,
        ShapeComponentClass.Instance,
        ImageComponentClass.Instance,
        TextBoxComponentClass.Instance,
        TimerComponentClass.Instance,
        DriveListBoxComponentClass.Instance,
        DirListBoxComponentClass.Instance,
        FileListBoxComponentClass.Instance,
        VScrollBarComponentClass.Instance,
        Components.InBox.TreeViewComponentClass.Instance,
    ];

    private static Dictionary<string, ComponentBaseClass> componentsByTypeNames;

    /// <summary>Every type a form's file can name that HexIDE has a class for, a library's control under each library's name.</summary>
    internal static IReadOnlyCollection<string> TypeNames => componentsByTypeNames.Keys;

    private static readonly HashSet<string> VisualRootTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "VB.Form", "VB.UserControl", "VB.PropertyPage", "VB.MDIForm"
    };

    // The designer root's client rectangle, as the model keeps it.
    private static readonly Dictionary<string, PropertyClass> RootClientAxes = new()
    {
        ["Left"] = VBProperties.LeftProperty, ["Top"] = VBProperties.TopProperty,
        ["Width"] = VBProperties.WidthProperty, ["Height"] = VBProperties.HeightProperty,
    };

    // Property names that are handled specially (aliases, skipped, or form-level metadata).
    // These are considered "known" so they are not preserved as unknowns.
    private static readonly HashSet<string> SpecialCasedPropertyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "ClientTop", "ClientLeft", "ClientWidth", "ClientHeight",
        "ScaleHeight", "ScaleWidth", "LockControls"
    };

    static FormDeserializer()
    {
        componentsByTypeNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (var component in AllSupportedComponents)
        {
            componentsByTypeNames[component.VBTypeName] = component;
        }
        // Each its own list, which VB6's Properties window gives it (#1585).
        componentsByTypeNames["VB.UserControl"]  = UserControlRootClass.Instance;
        componentsByTypeNames["VB.PropertyPage"] = PropertyPageRootClass.Instance;
        componentsByTypeNames["VB.MDIForm"] = MDIFormRootClass.Instance;
        // An in-box control under each library that declares it: MSComctlLib.ProgressBar and ComctlLib.ProgressBar (#1082).
        foreach (var inBox in InBoxComponents)
            foreach (var library in inBox.Libraries)
                componentsByTypeNames[library.TypeName(inBox.ControlClassName)] = inBox;
    }

    /// <summary>
    /// The class a ProgID names, in any case, as <c>Controls.Add</c> takes one: <c>"vb.commandbutton"</c> is a CommandButton
    /// (measured, #1556).
    /// </summary>
    internal static bool TryGetComponentClass(string progId, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ComponentBaseClass? componentClass)
    {
        foreach (var (typeName, component) in componentsByTypeNames)
            if (string.Equals(typeName, progId, StringComparison.OrdinalIgnoreCase))
            {
                componentClass = component;
                return true;
            }
        componentClass = null;
        return false;
    }

    /// <summary>The in-box ActiveX controls HexIDE implements (#1082).</summary>
    internal static readonly Components.InBox.InBoxComponentClass[] InBoxComponents =
    [
        Components.InBox.ProgressBarComponentClass.Instance,
        Components.InBox.FlexGridComponentClass.Instance,
        Components.InBox.ListViewComponentClass.Instance,
        Components.InBox.SliderComponentClass.Instance,
        Components.InBox.TabStripComponentClass.Instance,
        Components.InBox.StatusBarComponentClass.Instance,
        Components.InBox.ImageListComponentClass.Instance,
        Components.InBox.ToolbarComponentClass.Instance,
        Components.InBox.MonthViewComponentClass.Instance,
        Components.InBox.SSTabComponentClass.Instance,
        Components.InBox.CommonDialogComponentClass.Instance,
        Components.InBox.MaskedEdBoxComponentClass.Instance,
        RichTextBoxComponentClass.Instance,
        Components.InBox.FlatScrollBarComponentClass.Instance,
        .. Components.InBox.PendingComponentClass.All,
    ];

    /// <summary>
    /// Whether a control the designer carries as a block is one HexIDE runs (#2327): a Toolbar
    /// (#1088), an UpDown (#1093), a DTPicker (#1094), a MonthView (#1095), an Animation (#1096) or a FlatScrollBar (#1097).
    /// The designer's box says it is view-only. An array element is refused, and only the Toolbar can hold controls.
    /// A top Toolbar that holds windowed controls runs (#7309). The Boolean cannot tell which held controls refuse.
    /// F5 names the control when it refuses.
    /// </summary>
    public static bool RunsWhenCarried(string type, bool holdsControls, bool inArray) =>
        !inArray
            && (componentsByTypeNames.TryGetValue(type, out var known) && known is ToolbarComponentClass
                || !holdsControls && (known is MonthViewComponentClass
                    || type.Equals("MSComCtl2.UpDown", StringComparison.OrdinalIgnoreCase)
                    || type.Equals("MSComCtl2.Animation", StringComparison.OrdinalIgnoreCase)
                    || type.Equals("MSComCtl2.FlatScrollBar", StringComparison.OrdinalIgnoreCase)
                    || type.Equals("MSComCtl2.DTPicker", StringComparison.OrdinalIgnoreCase)));

    public FormDefinition? Deserialize(ProjectDefinition owner, string source, IDeserializeErrorSink errorSink,
        IReadOnlyDictionary<int, byte[]>? frxBlobs = null,
        IReadOnlyDictionary<string, ComponentBaseClass>? extraComponents = null) =>
        Deserialize(owner, source, errorSink, frxBlobs, extraComponents, normalizeTabIndexes: true);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FormDefinition, Vb6TextEncoding> CompanionPages = new();

    /// <summary>The code page of the texts in the companion that <paramref name="form"/> was read with, for a control that was kept unread and is read as the form is made.</summary>
    internal static Vb6TextEncoding CompanionPageOf(FormDefinition form) => CompanionPages.TryGetValue(form, out var page) ? page : form.TextEncoding;

    internal static Vb6TextEncoding? CompanionTextEncoding(Vb6TextEncoding encoding, bool byteForByte) =>
        byteForByte || encoding.CodePage == 65001 ? null : encoding;

    // An isolated carried block's runtime reader must retain its enclosing form's index (#4843).
    internal FormDefinition? Deserialize(ProjectDefinition owner, string source, IDeserializeErrorSink errorSink,
        IReadOnlyDictionary<int, byte[]>? frxBlobs,
        IReadOnlyDictionary<string, ComponentBaseClass>? extraComponents, bool normalizeTabIndexes,
        Vb6TextEncoding? companionEncoding = null)
        => Parse(source, errorSink) is { } parsed
            ? Deserialize(owner, parsed, source, errorSink, frxBlobs, extraComponents, normalizeTabIndexes,
                companionEncoding: companionEncoding)
            : null;

    internal sealed record ParsedForm(VBSerializedComponent Root, string RootType, string Code, List<string> HeaderLines, string DesignerText,
        bool LostText);

    internal static ParsedForm? Parse(string source, IDeserializeErrorSink errorSink)
    {
        VBSerializedComponent rootComponent;
        string code;
        List<string> headerLines;
        string designerText;
        var vb = new VbFrmFormatDeserializer();
        try
        {
            (rootComponent, code) = vb.Deserialize(source);
            headerLines = vb.HeaderLines;
            designerText = vb.DesignerText;
            if (vb.UnclosedAtLine is { } unclosed)
            {
                Serilog.Log.Warning("A designer file isn't read: at line {Line} a Begin still has no End, or there's a git conflict mark", unclosed);
                errorSink.LogError("Str.ProjectLoad.InvalidForm", "This is not a valid form file");
                return null;
            }
            // The parser no longer reports a raw Begin depth. It counted every Begin without knowing what
            // any of them were, which stopped being a usable gate signal once menu nesting became
            // reproducible — only the component walk below can tell menu nesting from container nesting.
        }
        catch (Exception ex)
        {
            errorSink.LogError("Str.ProjectLoad.ParseFailed", "Failed to parse form file: {0}", ex.Message);
            return null;
        }

        if (!VisualRootTypes.TryGetValue(rootComponent.Type, out var rootType))
        {
            errorSink.LogError("Str.ProjectLoad.InvalidForm", "This is not a valid form file");
            return null;
        }
        foreach (var (property, block) in vb.RecoveredBagTexts)
            errorSink.LogError("Str.ProjectLoad.InvalidValue", "Property {0} in {1} had an invalid value.", property, block);
        return new ParsedForm(rootComponent, rootType, code, headerLines, designerText, vb.RecoveredBagTexts.Count > 0);
    }

    internal FormDefinition? Deserialize(ProjectDefinition owner, ParsedForm parsed, string source, IDeserializeErrorSink errorSink,
        IReadOnlyDictionary<int, byte[]>? frxBlobs, IReadOnlyDictionary<string, ComponentBaseClass>? extraComponents,
        bool normalizeTabIndexes = true, UserControlExpansion.Limits? expansionLimits = null,
        Vb6TextEncoding? companionEncoding = null)
    {
        var (rootComponent, rootType, code, headerLines, designerText, lostText) = parsed;

        // VB6's 4.00 form upgrade preserves UseZOrder (#5274; file-format fidelity oracle, Q11).
        using var sourceLines = new System.IO.StringReader(source);
        if (sourceLines.ReadLine() == "VERSION 4.00" && rootComponent.Type == "VB.Form"
            && !rootComponent.OrderedRawProperties.Any(p => p.Name.Equals("PaletteMode", StringComparison.OrdinalIgnoreCase)))
            rootComponent.OrderedRawProperties.Add(("PaletteMode", ["   PaletteMode     =   1  'UseZOrder"]));

        rootComponent.Type = rootType;
        var repeatedNames = rootType == "VB.Form" ? RepeatedControlNames.InFile(rootComponent) : [];
        var runtimeOmissions = repeatedNames.Length == 0 ? null : repeatedNames.Where(clash => clash.OmitAtRuntime)
            .Select(clash => clash.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var useMissingSizes = UsesMeasuredMissingSizes(rootComponent);
        var usePixelControlMissingSizes = false;
        var useOuterControlMissingSizes = false;
        var useUserControlMissingSizes = false;
        var useSingleFilesystemListMissingSize = false;
        var refusedClientRectangle = false;

        // VB6 drops a control more than 24 levels below every visual root (#5942, #5948, #6004, #6016).
        // Count the root as 1, as LoadRecur does below, so level 25 is depth 26.

        // Nor is a form that holds another form, or a UserControl or PropertyPage block, which read as one. Loading it
        // put two forms in one model, and saving that threw (#1222). A stack rather than recursion: the nesting is the
        // file's to choose.
        var dropped = new List<VBSerializedComponent>();
        var hasMenu = false;
        var below = new Stack<(VBSerializedComponent Component, VBSerializedComponent Parent, int Depth)>();
        foreach (var child in rootComponent.SubComponents)
            below.Push((child, rootComponent, 2));
        while (below.Count > 0)
        {
            var (child, parent, depth) = below.Pop();
            hasMenu |= child.Type.Equals("VB.Menu", StringComparison.OrdinalIgnoreCase);
            if (depth > FormNesting.MaxControlLevel + 1)
            {
                parent.SubComponents.Remove(child);
                dropped.Add(child);
                continue;
            }
            if ((componentsByTypeNames.TryGetValue(child.Type, out var childClass)
                    || extraComponents != null && extraComponents.TryGetValue(child.Type, out childClass))
                && childClass is FormComponentClass)
            {
                errorSink.LogError("Str.ProjectLoad.InvalidForm", "This is not a valid form file");
                return null;
            }
            foreach (var grandchild in child.SubComponents)
                below.Push((grandchild, child, depth + 1));
        }

        try
        {
            TabStripPersistence.Validate(rootComponent);
        }
        catch (Exception ex)
        {
            errorSink.LogError("Str.ProjectLoad.ParseFailed", "Failed to parse form file: {0}", ex.Message);
            return null;
        }

        dropped.Sort((left, right) => left.BeginLine.CompareTo(right.BeginLine));
        var form = new FormDefinition(owner, Array.Empty<ComponentInstance>(), "") { LoadedWithErrors = dropped.Count > 0 || lostText };
        if (companionEncoding is not null)
            CompanionPages.Add(form, companionEncoding);
        foreach (var control in dropped)
            errorSink.LogError("Str.ProjectLoad.NestingLimit", "Line {0}: Maximum nesting level for controls exceeded with {1}.",
                control.PropertiesEndLine, control.Name);
        foreach (var clash in repeatedNames)
        {
            const string repeated = "Line {0}: more than one control is named {1}, and they have no Index.";
            if (clash.OmitAtRuntime)
                errorSink.LogError(RepeatedControlNames.OmittedDiagnostic,
                    repeated + " As in VB6, a running program has none of them. Rename them to use them.", clash.Line, clash.Name);
            else
                errorSink.LogError(RepeatedControlNames.RetainedDiagnostic, repeated, clash.Line, clash.Name);
        }
        form.HeaderLines.AddRange(headerLines);
        // The designer half verbatim, beside the components parsed out of it (#273 task 3.1). Set here
        // rather than at the fidelity block below because `vb` is scoped to the try above, and this is
        // where the other verbatim carry-over from the same read already lands.
        form.RecordDesignerText(designerText);
        form.RecordLoadedCompanionBlobCount(frxBlobs?.Count ?? 0);
        var components = new List<ComponentInstance>();
        var maxUnreproducibleDepth = 0;
        // Blobs that actually reached the model, by reference — the dictionary hands out the same array
        // instance each time, and two properties may legitimately cite one offset, so counting references
        // rather than assignments is what makes "fewer out than in" mean what it says.
        var capturedBlobs = new HashSet<byte[]>(ReferenceEqualityComparer.Instance);
        // Exclude only dropped source ranges: kept controls sharing an offset still cite it (#6004).
        // EndLine also covers a carried block's descendants without recursively walking the discarded tree.
        var citingSource = source;
        if (dropped.Count > 0)
        {
            var lines = SourceLines.Split(source);
            foreach (var control in dropped)
            {
                var end = control.EndLine == 0 ? lines.Length : control.EndLine;
                Array.Fill(lines, "", control.BeginLine - 1, end - control.BeginLine + 1);
            }
            citingSource = string.Join("\n", lines);
        }
        var citedOffsets = FrxDeserializer.CitedOffsets(citingSource).Distinct().ToArray();
        // Use the source offsets, since the blob reader drops citations beyond the file's end.
        byte[]? lastRecord = null;
        if (rootComponent.Type == "VB.Form" && frxBlobs is not null && citedOffsets.Length > 0)
            frxBlobs.TryGetValue(citedOffsets.Max(), out lastRecord);
        // Preserved blocks are recorded on the container they came from, so reading them back per container
        // walks containers in turn rather than walking the file. This counter is what restores the file's
        // own order for the flat view.
        var preservedSubtreesSeen = 0;
        var tabIndexes = new List<(int Saved, Action<int>? Write)>();
        var mdiChildLines = rootComponent.OrderedRawProperties.Find(p => p.Name.Equals("MDIChild", StringComparison.OrdinalIgnoreCase)).RawLines;
        var isMdiChild = mdiChildLines is { Count: > 0 } && MenuMembers.IsMdiChildLine(mdiChildLines[0]);
        var aligned = new AlignedControls(rootComponent, extraComponents, () => AlignedControlSearches++);
        var expansion = projectControlExpansion;
        var limits = expansionLimits ?? UserControlExpansion.DefaultLimits(rootType);
        var remainingControls = limits.Controls;
        var expandedCopyBlocked = false;
        if (limits.RereadCopyControls is { } copyBudget)
        {
            var ownControls = CountLocalControls(rootComponent, extraComponents, isMdiChild, aligned);
            expandedCopyBlocked = ownControls > copyBudget;
            remainingControls = Math.Min(remainingControls, copyBudget - ownControls);
        }

        // A control array can have several Begin blocks with the same name.
        var mdiPropertyDiagnostics = rootType == "VB.MDIForm" ? new Dictionary<int, HashSet<string>>() : null;
        bool RecordPropertyDiagnostic(int beginLine, string property)
        {
            if (mdiPropertyDiagnostics is null)
                return true;
            if (!mdiPropertyDiagnostics.TryGetValue(beginLine, out var properties))
                mdiPropertyDiagnostics.Add(beginLine, properties = new(StringComparer.OrdinalIgnoreCase));
            return properties.Add(property);
        }

        void LogMissingRecord(int beginLine, string property, string control)
        {
            if (RecordPropertyDiagnostic(beginLine, property))
                errorSink.LogError("Str.ProjectLoad.MissingRecord", "Property '{0}' in '{1}' cites a record its companion does not hold, so the form cannot be saved.", property, control);
        }

        // The scale each component's ScaleMode lines give its controls, left out where VB6 wasn't measured on them (#7707, #7773).
        var declaredScales = new Dictionary<ComponentInstance, VBScaleMode>();

        // depth: the form itself is 1, its direct children 2, and so on — the same counting the
        // unfaithful-save gate uses. parent is null only for the form.
        // ordinal: this component's index among its parent's children, modelled and unmodelled alike. It is
        // what lets the writer put a preserved block back between the right two siblings.
        void LoadRecur(VBSerializedComponent serializedComponent, ComponentInstance? parent, int depth, int ordinal)
        {
            void LogPropertyNotSet(string propertyName)
            {
                form.LoadedWithErrors = true;
                RecordPropertyDiagnostic(serializedComponent.BeginLine, propertyName);
                errorSink.LogError("Str.ProjectLoad.PropertyNotSet", "Line {0}: Property {1} in {2} could not be set.",
                    serializedComponent.BeginLine, propertyName, serializedComponent.Name);
            }

            var componentClass = ModelledClass(serializedComponent, extraComponents);
            UserControlExpansion.Limit? exceededLimit = null;
            if (componentClass is UserControlComponentClass userControl)
            {
                var size = (expansion ??= new UserControlExpansion()).Measure(userControl);
                if (size.Height > limits.PlacedHeight)
                    exceededLimit = UserControlExpansion.Limit.Nesting;
                else if (size.Controls > remainingControls)
                    exceededLimit = UserControlExpansion.Limit.Expansion;
                else
                    remainingControls -= size.Controls;
            }
            if (componentClass is null || exceededLimit is not null)
            {
                // Unknown component type — reconstruct raw text and preserve for round-trip.
                //
                // The indent is the component's real place in the file, not a fixed level: the property
                // lines inside the block are replayed exactly as they were read, so a Begin/End pair
                // generated at some other level would sit at odds with its own contents. A component at
                // depth d was written at indent (d-1)*3, which is the step VB6 uses.
                // The records its lines cite go with it, so a save puts them back and rewrites those citations to
                // wherever they land (#60). Web Browser.frm's ImageList holds six pictures this way. They used to be
                // dropped with the lines citing them, which held the form read-only.
                var subtreeRecords = new Dictionary<int, byte[]>();
                var everyCitationResolved = true;
                var subtreeLines = ReconstructRawSubtree(
                    serializedComponent, depth - 1, frxBlobs, subtreeRecords, ref everyCitationResolved);
                capturedBlobs.UnionWith(subtreeRecords.Values);
                // A record it cites is not in the companion, so a save could not put it back.
                if (!everyCitationResolved)
                    form.MarkUnmodelledBinaryProperty();
                var documentOrder = preservedSubtreesSeen++;
                // Recorded on the component it was read from, so the writer can put it back inside that
                // container rather than just inside the root's closing End. The root is always a modelled
                // class — VisualRootTypes is checked above and every member of it maps to
                // FormComponentClass — so parent is never null here.
                parent!.AddPreservedChildSubtree(ordinal, documentOrder, string.Join("\r\n", subtreeLines),
                    subtreeRecords.Count > 0 ? subtreeRecords : null);
                if (exceededLimit is { } reason)
                {
                    var blocked = parent.GetPropertyOrDefault(OverLimitUserControlBlocksProperty);
                    if (blocked is null)
                    {
                        blocked = [];
                        parent.SetProperty(OverLimitUserControlBlocksProperty, blocked);
                    }
                    blocked.Add(documentOrder, reason);
                }
                // Each TabIndex line in the block takes its number by the load's rule, as any control's does, and only
                // that number is rewritten (#4884). VB6 saves an OCX's control with its new number too (the SSTab page).
                var carriedParent = parent;
                var blockIndex = carriedParent.PreservedChildSubtrees.Count - 1;
                var carriedIndices = PreservedControlText.TabIndexes(carriedParent.PreservedChildSubtrees[blockIndex].Text).ToArray();
                for (var i = 0; i < carriedIndices.Length; i++)
                {
                    var numberIndex = i;
                    tabIndexes.Add((carriedIndices[i], value => carriedParent.SetPreservedChildText(blockIndex,
                        PreservedControlText.WithTabIndex(carriedParent.PreservedChildSubtrees[blockIndex].Text, numberIndex, value))));
                }

                // A control HexIDE runs is kept the same way and saves byte for byte, so there is nothing to warn of: the
                // warning used to tell the user, as the project opened, that a control which works did not (#1084, #2327).
                if (exceededLimit is { } limit)
                    new UserControlExpansion.Refusal(serializedComponent.Name, serializedComponent.Type, limit).Log(errorSink);
                else if (RunsWhenCarried(serializedComponent, rootType, extraComponents,
                    parent.BaseClass is FormComponentClass, isMdiChild, aligned))
                    parent.SetProperty(CarriedRuntimeControlCountProperty,
                        UserControlExpansion.AddControls(parent.GetPropertyOrDefault(CarriedRuntimeControlCountProperty), 1));
                else if (runtimeOmissions?.Contains(serializedComponent.Name) != true)
                    errorSink.LogError("Str.ProjectLoad.UnknownControl", "Class {0} of control {1} is not a supported control class — preserved as unknown.", serializedComponent.Type, serializedComponent.Name, rootComponent.Name);

                // No depth contribution. The block is recorded on the component it was read from, indented
                // to its real load depth, and re-emitted at the ordinal it held among that component's
                // children — so it comes back exactly where it was, at any depth, under any parent class.
                //
                // This used to count, and correctly: while modelled siblings were still being flattened to
                // form level, a form holding both was not reproducible even though the preserved half was.
                // That is what Splash Screen.frm is — an unmodelled VB.Image beside eight modelled Labels
                // inside a Frame — and it is why this line existed until the writer learned to nest.
                //
                // Any blob the block references is a separate matter, flagged just above: the text survives
                // but the .frx-referencing property lines are dropped, which is the binary cause, not this
                // one.
                return;
            }

            var instance = new ComponentInstance(componentClass, serializedComponent.Name);
            var (declaredScale, refusedScale) = DeclaredScale(serializedComponent);
            if (declaredScale is { } controlsScale)
                declaredScales[instance] = controlsScale;
            // Measured on a form, and a number VB6 has no scale for on a PictureBox too (#7791). One it can't read there is
            // reasoned from the form's. A Frame has no scale of its own, and the other roots weren't measured.
            if (!(parent is null && rootType == "VB.Form" || componentClass is PictureBoxComponentClass))
                refusedScale = ScaleRefusal.None;
            // A missing companion record drops the raw property below. The runtime still has to refuse a read of it, on a
            // Form or an MDIForm (#6401, #6489).
            if (parent is null
                && serializedComponent.OrderedRawProperties.Any(p => p.Name.Equals("MouseIcon", StringComparison.OrdinalIgnoreCase)))
                instance.SetProperty(SavedMouseIconLineProperty, true);
            // A missing companion record must still leave the runtime refusal in place (#6531).
            if (parent is not null && HasPropertyLine(serializedComponent, "DragIcon"))
                instance.SetProperty(SavedDragIconLineProperty, true);
            if (componentClass is Components.InBox.StatusBarComponentClass)
            {
                instance.SetProperty(Components.InBox.StatusBarComponentClass.SavedPanelsProperty, serializedComponent);
                instance.SetProperty(Components.InBox.StatusBarComponentClass.PanelPicturesProperty, frxBlobs);
            }
            // Every component stays in the flat list, menus included. The tree below is additive, so
            // nothing that reads FormDefinition.Components needs to know it exists.
            components.Add(instance);

            if (componentClass is Components.InBox.FlatScrollBarComponentClass)
                instance.SetProperty(Components.InBox.FlatScrollBarComponentClass.SavedProperty, serializedComponent);

            var isMenu = componentClass is MenuComponentClass;
            var parentIsMenu = parent?.BaseClass is MenuComponentClass;

            // A .frm nests a menu tree as nested Begin VB.Menu blocks. Record the link on the parent,
            // which is where the designer already keeps it, so the save path can walk the same tree.
            if (isMenu && parentIsMenu)
            {
                var subItems = parent!.GetPropertyOrDefault(MenuComponentClass.SubItemsProperty)
                               ?? new List<ComponentInstance>();
                subItems.Add(instance);
                parent.SetProperty(MenuComponentClass.SubItemsProperty, subItems);
            }

            // The containment link, recorded where the parent is already in hand. Two exclusions, both
            // deliberate:
            //
            // A menu is never contained. It is not drawn inside anything, and its own tree is the SubItems
            // list above; putting a top-level menu into the form's ContainedControls would make every later
            // walk — the writer's, the runtime's canvas placement, the designer's origin walk — have to
            // special-case it back out again.
            //
            // A parent that is not one of the three container classes gets no link either. The .frm format
            // permits writing a control nested under a ListBox and VB6 loads it without complaint, so that
            // is corrupt input rather than an exotic container: leaving the link unrecorded is what keeps
            // the depth counter below seeing the nesting, so the refusal gate still fires on it.
            if (!isMenu && parent is not null && parent.BaseClass.IsContainer)
                instance.SetContainer(parent);

            // Depth HexIDE cannot reproduce. Two kinds of nesting are now excluded, and both are excluded
            // for the same reason: something records the parent and something walks it back out.
            //
            // A menu under a menu, or under the form, rides on the parent's SubItems.
            //
            // A control under a container rides on the containment link recorded just above — and that link
            // is only recorded when the parent is genuinely a Form, PictureBox or Frame. So the condition is
            // simply "was a link recorded": a control nested under a ListBox gets none, still contributes its
            // depth, and still holds the form read-only, which is the right answer for input the format
            // permits and VB6 accepts silently. A component nested under an add-in-registered class is the
            // same case.
            //
            // The old arm for a null parent is gone. LoadRecur is called with null exactly once, for the
            // root, and a root that is not a visual root type has already been rejected — so `parent is
            // null` could only ever describe the form itself, which contributes nothing anyway.
            var ridesOnARecordedTree = isMenu ? parentIsMenu || parent is null : instance.Container is not null;
            if (!ridesOnARecordedTree)
                maxUnreproducibleDepth = Math.Max(maxUnreproducibleDepth, depth);

            // The root's two rectangles, gathered as the properties go past so the offset between them can
            // be worked out once the whole block has been read. Both stay in twips, exactly as the file
            // wrote them: the model's own copy goes through a divide-by-15 into pixels, and taking the
            // difference on that side would fold two roundings into a number whose entire job is to be
            // added back on save. Empty for every component that is not the root.
            var rootClientRect = new Dictionary<string, double>(StringComparer.Ordinal);
            var rootOuterRect = new Dictionary<string, double>(StringComparer.Ordinal);
            Dictionary<string, string>? rootMeasurementLines = null;
            var readableClientLines = 0;
            var savedOuterPosition = false;

            // The root's declared scale, likewise gathered as the properties go past. ScaleMode defaults to
            // Twip when the file omits it, which is what VB6 omitting a default-valued property means.
            int? rootScaleMode = null;
            double? rootScaleWidth = null;
            double? rootScaleHeight = null;

            // The parent has already loaded its scale and raw lines by the time we reach its children.
            var containerScale = VBScaleMode.Twip;
            var measuredScale = parent is null || declaredScales.TryGetValue(parent, out containerScale);
            VBScaleMode? positionScale = parent?.BaseClass switch
            {
                // A Frame's controls are in twips whatever the form's scale (#7771, oracle PR #7779).
                FrameComponentClass => VBScaleMode.Twip,
                PictureBoxComponentClass when measuredScale => containerScale,
                FormComponentClass when rootComponent.Type == "VB.Form" && measuredScale => containerScale,
                FormComponentClass when rootComponent.Type == "VB.Form" => (VBScaleMode)(form.Scale?.Mode ?? (int)VBScaleMode.Twip),
                PictureBoxComponentClass => (VBScaleMode)(VBLoader.SavedScaleMode(parent) ?? (int)VBScaleMode.Twip),
                _ => null,
            };
            Dictionary<PropertyClass, LoadedPosition>? loadedPositions = null;
            double? savedListHeight = null;
            double? savedComboWidth = null;
            Dictionary<string, LoadedPropertyComment>? loadedComments = null;
            Dictionary<string, string>? unreadableCompanionProperties = null;
            Dictionary<string, string>? carriedUnreadableCompanionProperties = null;

            void RememberComment(string name, object? value, string? line)
            {
                // A later readable assignment owns the comment, even if it has none (#6385).
                if (VbFrmFormatDeserializer.ReadPropertyComment(line) is { } comment)
                    (loadedComments ??= [])[name] = new(value, comment);
                else
                    loadedComments?.Remove(name);
            }

            // Known properties whose value could not be read, kept as raw lines below.
            var unparsedKnownNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var readableNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string>? pendingDuplicateRecovery = null;
            var recoveredTabIndex = false;

            void KeepUnreadableProperty(string name, bool isDuplicate)
            {
                // Kept as written, so a save puts it back rather than losing it: for example,
                // an invalid system colour outside &H80000000 to &H80000018.
                unparsedKnownNames.Add(name);
                if (isDuplicate)
                    form.MarkUnfaithfulToSave(UnfaithfulSaveCause.UnreadableDuplicateProperty,
                        $"Property {name} in {serializedComponent.Name} has an unreadable duplicate value.");
            }

            var assignments = serializedComponent.PropertyAssignments.Count > 0
                ? serializedComponent.PropertyAssignments
                : serializedComponent.Properties.ToList();
            var duplicatedNames = assignments.GroupBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
                .Where(group => group.Count() > 1).Select(group => group.Key)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (var assignmentIndex = 0; assignmentIndex < assignments.Count; assignmentIndex++)
            {
                var serializedProperty = assignments[assignmentIndex];
                var (rawText, sourceLine) = assignmentIndex < serializedComponent.PropertyValueTexts.Count
                    ? serializedComponent.PropertyValueTexts[assignmentIndex] : default;
                // One spelling, before anything compares it. VB6 reads a property name in any case: measured,
                // `caption`, `TEXT` and `backcolor` on controls, and on a form's own root `clientwidth`,
                // `scalewidth` and a Font block's `name` and `size`, all load. The special cases below compare
                // exact spellings, so a lowercase `width` on the root used to miss the outer-rectangle branch and
                // bind as the client width once property lookup ignored case (#819).
                var propertyName = CanonicalPropertyName(serializedProperty.Key, componentClass);
                if (parent is null && propertyName is "Left" or "Top")
                    savedOuterPosition = true;

                // The last line decides, so it's the one VB6 names. The load goes on, as VB6's IDE does, with what
                // DeclaredScale answered.
                if (refusedScale != ScaleRefusal.None && IsScaleMode(serializedProperty.Key)
                    && !assignments.Skip(assignmentIndex + 1).Any(p => IsScaleMode(p.Key)))
                {
                    if (refusedScale == ScaleRefusal.NotSet)
                        LogPropertyNotSet("ScaleMode");
                    else
                    {
                        form.LoadedWithErrors = true;
                        errorSink.LogError("Str.ProjectLoad.InvalidValue", "Property {0} in {1} had an invalid value.",
                            "ScaleMode", serializedComponent.Name);
                    }
                }

                // Before the size limits below, which need the number. Only a control's Left was measured (#4988), so the other
                // three, whose type is the same, still refuse such a text.
                if (parent is not null && propertyName == "Left"
                    && serializedComponent.Type.StartsWith("VB.", StringComparison.OrdinalIgnoreCase))
                    serializedProperty = new(serializedProperty.Key,
                        ReadLeft(serializedProperty.Value, rawText, positionScale, measuredScale));

                // VB6 reads measurements as Single and refuses >= 2^31; only Height's negative
                // refusal is measured (#4096, issuecomment-6915523429). Leave refused lines unset.
                if (propertyName is "Left" or "Top" or "Width" or "Height"
                        or "ClientLeft" or "ClientTop" or "ClientWidth" or "ClientHeight"
                    && (parent is null || componentClass.PropertiesByName.ContainsKey(propertyName))
                    && TryReadNumber(serializedProperty.Value, out var measurement)
                    && ((float)measurement >= 2147483648f || propertyName == "Height" && (float)measurement < 0)
                    // Refused Height on a form's control recovers as zero with Save As (#4179, #4422).
                    && !(propertyName == "Height" && rootComponent.Type == "VB.Form" && parent is not null))
                {
                    form.MarkUnfaithfulToSave(UnfaithfulSaveCause.RefusedMeasurement,
                        FormattableString.Invariant($"Property {serializedProperty.Key} in {serializedComponent.Name} could not be set to {serializedProperty.Value}."));
                    continue;
                }

                // The two rectangles. A designer root records its CLIENT rectangle as Client*, and may
                // record its OUTER window rectangle beside it as the plain four — Dialog.frm is the file
                // in VB6's Template tree that does, and its two rectangles differ by the window frame.
                //
                // The model keeps the CLIENT rectangle, which is what the controls on the form are
                // positioned inside. The outer four are captured and then dropped rather than applied:
                // letting them through set the same four properties a second time, so the model ended up
                // holding whichever rectangle the file happened to write last — the client one for
                // twenty-one files and the outer one for Dialog.frm. See FormDefinition.OuterRect.
                var clientAxis = propertyName switch
                {
                    "ClientLeft" => "Left",
                    "ClientTop" => "Top",
                    "ClientWidth" => "Width",
                    "ClientHeight" => "Height",
                    _ => null,
                };
                if (clientAxis is not null)
                    propertyName = clientAxis;
                else if (parent is null && propertyName is "Left" or "Top" or "Width" or "Height")
                {
                    if (TryReadNumber(serializedProperty.Value, out var outerTwips))
                    {
                        rootOuterRect[propertyName] = outerTwips;
                        if (sourceLine is not null)
                            (rootMeasurementLines ??= [])[propertyName] = sourceLine;
                    }
                    continue;
                }
                // ScaleMode is captured but NOT consumed: it falls through to be preserved as a raw line,
                // comment and all, exactly as before. Capturing it here is only so the writer can tell
                // what units the Scale* pair beside it is in.
                if (propertyName == "ScaleMode" && parent is null && TryReadNumber(serializedProperty.Value, out var mode))
                    rootScaleMode = (int)mode;

                // Scale* is taken off the ROOT only. On a container it is content: ScaleMode is preserved
                // verbatim (it is not in SpecialCasedPropertyNames), so dropping Scale* wrote back a
                // container declaring a user-defined scale with no scale — and a container's scale is
                // exactly what gives its VB.Line children their units. Falling through preserves those.
                //
                // On the root the pair is recorded rather than dropped. The writer used to regenerate it
                // from the form's own width and height in twips regardless of the declared ScaleMode,
                // which is right only when that mode IS twips; and it cannot be derived at all under a
                // user scale, where the numbers are a coordinate system the developer chose.
                if ((propertyName == "ScaleHeight" || propertyName == "ScaleWidth") && parent is null)
                {
                    if (TryReadNumber(serializedProperty.Value, out var scale))
                    {
                        if (propertyName == "ScaleWidth") rootScaleWidth = scale;
                        else rootScaleHeight = scale;
                        if (sourceLine is not null)
                            (rootMeasurementLines ??= [])[propertyName] = sourceLine;
                    }
                    continue;
                }

                // LockControls is a form-level metadata flag, not a component property.
                if (propertyName == "LockControls" && componentClass is FormComponentClass)
                {
                    var lv = serializedProperty.Value;
                    if (lv is int li) form.LockControls = li != 0;
                    else if (lv is double ld) form.LockControls = (int)ld != 0;
                    if (lv is int or double)
                        RememberComment(propertyName, form.LockControls, sourceLine);
                    continue;
                }

                // A UserControl's or PropertyPage's root lists no Left or Top, as VB6's Properties window gives it none
                // (#1585), but its file's ClientLeft and ClientTop are its geometry all the same, as a form's are.
                if (!componentClass.PropertiesByName.TryGetValue(propertyName, out var propertyClass)
                    && !(parent is null && componentClass is MDIFormRootClass
                        && MDIFormRootClass.RuntimeProperties.TryGetValue(propertyName, out propertyClass))
                    && !(clientAxis is not null && parent is null && RootClientAxes.TryGetValue(propertyName, out propertyClass)))
                    continue; // unknown property — preserved verbatim by OrderedRawProperties loop below

                var val = serializedProperty.Value;
                var isDuplicate = duplicatedNames.Contains(serializedProperty.Key);
                var propertyType = propertyClass.PropertyType;
                var refusedWord = isDuplicate && propertyType != typeof(string) && propertyType != typeof(bool)
                    && IsRefusedDuplicateWord(rawText);
                var readSuccessfully = true;
                void InvalidValue(string? member = null, string? block = null)
                {
                    readSuccessfully = false;
                    RecordPropertyDiagnostic(serializedComponent.BeginLine, serializedProperty.Key);
                    errorSink.LogError("Str.ProjectLoad.InvalidValue", "Property {0} in {1} had an invalid value.",
                        member ?? serializedProperty.Key, block ?? serializedComponent.Name);
                    // #4317 / oracle PR #4987 scopes the refused texts. Oracle PRs #6135 and #6145
                    // cover failed lines in either order, duplicates with no readable line, and the four words.
                    if (isDuplicate && !string.IsNullOrEmpty(rawText) && propertyType != typeof(string)
                        && (propertyType != typeof(bool) || readableNames.Contains(serializedProperty.Key))
                        && (refusedWord || rawText[0] == '"'
                            || char.IsLetter(rawText[0]) && val is string text && !IsNonFiniteNumber(text)
                            || rawText[0] == '&' && (propertyType == typeof(float) || propertyType == typeof(double))))
                    {
                        (pendingDuplicateRecovery ??= []).Add(serializedProperty.Key);
                        recoveredTabIndex |= propertyClass == VBProperties.TabIndexProperty;
                        return;
                    }
                    KeepUnreadableProperty(serializedProperty.Key, isDuplicate);
                }
                // ParseValue reads True and False as integers, which could reach geometry or an enum.
                if (refusedWord)
                {
                    InvalidValue();
                    continue;
                }
                if (clientAxis is not null && parent is null && TryReadNumber(val, out var clientTwips))
                {
                    rootClientRect[clientAxis] = clientTwips;
                    readableClientLines++;
                    if (clientAxis is "Width" or "Height" && clientTwips < 0 && sourceLine is not null)
                        (rootMeasurementLines ??= [])["Client" + clientAxis] = sourceLine;
                }

                // Outside the measured six form styles, keep the raw line and its existing reader (#1596).
                if (propertyClass == FormProperties.FormBorderStyleProperty && val is not (int and >= 0 and <= 5))
                {
                    unparsedKnownNames.Add(propertyName);
                    continue;
                }

                // A TextBox's MultiLine is modelled only from a single line whose number is a whole one, as VB6's -1 is,
                // where the Boolean reading below and the raw reading that came before it agree (#6775). Any other
                // spelling, such as 0.5, 1&, True or NaN, which the two read differently, keeps its line and the raw
                // reading (TextBoxComponentClass.IsMultiLine), so no file changes meaning.
                if (propertyClass == VBProperties.MultiLineProperty
                    && (isDuplicate || val is not int whole || VBLoader.ParseRawDouble(rawText ?? "") != whole))
                {
                    unparsedKnownNames.Add(propertyName);
                    continue;
                }

                // VB6 IDE load errors recover the size as zero, requiring Save As (#4179, PR #4350; #4422).
                var recoveredSize = rootComponent.Type == "VB.Form" && parent is not null && TryReadNumber(val, out var size)
                    && (DesignerSizeValidation.Refuses(propertyClass, size)
                        || propertyClass == VBProperties.HeightProperty && (float)size >= 2147483648f);
                if (recoveredSize)
                {
                    val = 0;
                    LogPropertyNotSet(propertyName);
                }
                if (componentClass is MenuComponentClass
                    && (propertyClass == VBProperties.HelpContextIDProperty || propertyClass == MenuComponentClass.NegotiatePositionProperty))
                {
                    // Keep other spellings raw; NegotiatePosition's trailing enum comment is measured (#4141).
                    var lines = serializedComponent.OrderedRawProperties
                        .Where(p => p.Name.Equals(serializedProperty.Key, StringComparison.OrdinalIgnoreCase))
                        .SelectMany(p => p.RawLines).ToArray();
                    var numberText = lines.Length == 1 ? lines[0][(lines[0].IndexOf('=') + 1)..].Trim() : "";
                    var comment = propertyClass == MenuComponentClass.NegotiatePositionProperty ? numberText.IndexOf('\'') : -1;
                    if (comment >= 0)
                        numberText = numberText[..comment].TrimEnd();
                    if (lines.Length == 1 && int.TryParse(numberText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                    {
                        instance.SetUntypedProperty(propertyClass, number);
                        if (propertyClass == MenuComponentClass.NegotiatePositionProperty)
                            RememberComment(propertyClass.Name, number, lines[0]);
                        readableNames.Add(serializedProperty.Key);
                    }
                    else
                        InvalidValue();
                    continue;
                }
                var isTextBoxText = componentClass is TextBoxComponentClass && propertyClass == VBProperties.TextProperty;
                var companionCitation = propertyType == typeof(string) || propertyType == typeof(object)
                    ? WholeCompanionCitation(rawText) : null;
                string? companionRefusal = null;
                // A Label's $ caption follows the single-line TextBox rule (oracle PR #6699).
                // Oracle PR #6747 measured the same rule for other captions, tooltips, tags and ComboBox text.
                // Oracle PR #6794 added menu captions and measured the ANSI record encoding (#6771).
                if (companionCitation is { } citation)
                {
                    if (!isTextBoxText && (citation.Start != 1 || !IsSingleLineCompanionText(componentClass, propertyClass)
                        || componentClass is ComboBoxComponentClass && propertyClass == VBProperties.TextProperty
                            && HasSavedDropdownListStyle(serializedComponent, assignments, duplicatedNames.Contains("Style"))))
                        companionRefusal = UnsupportedCompanionPropertyCause;
                    else if (frxBlobs is null || !frxBlobs.TryGetValue(citation.Offset, out var record))
                        companionRefusal = "the .frx file has no record there (#6731)";
                    else if (TextBoxTextPersistence.Decode(record, citation.Start == 1, companionEncoding, out companionRefusal) is { } decoded)
                    {
                        if (isMenu && decoded.Contains('\0'))
                            companionRefusal = UnsupportedCompanionPropertyCause;
                        else if (!TextBoxTextPersistence.CanSaveDecodedText(decoded,
                            isTextBoxText && HasSavedMultiLine(serializedComponent), companionEncoding))
                            companionRefusal = "its text holds a NUL HexIDE can't save (#6731)";
                        else
                        {
                            if (isMenu && propertyClass == VBProperties.CaptionProperty)
                                decoded = LimitMenuCaption(decoded, companionEncoding);
                            instance.SetUntypedProperty(propertyClass, decoded);
                            capturedBlobs.Add(record);
                            readableNames.Add(serializedProperty.Key);
                            continue;
                        }
                    }
                }
                if (propertyClass.PropertyType == typeof(string))
                {
                    if (val is not string || propertyClass == VBProperties.CaptionProperty
                        && (string.IsNullOrEmpty(rawText) || rawText[0] != '"'))
                    {
                        InvalidValue();
                        if (companionRefusal is not null && propertyClass == VBProperties.CaptionProperty)
                            (carriedUnreadableCompanionProperties ??= [])[propertyClass.Name] = companionRefusal;
                        continue;
                    }
                    else if (companionRefusal is not null)
                    {
                        // Marked here, not left to the citation count: a record another line also cites counts
                        // as captured, and the save would then drop this property's line (#6731).
                        form.MarkUnmodelledBinaryProperty();
                        (unreadableCompanionProperties ??= [])[propertyClass.Name] = companionRefusal;
                        continue;
                    }
                    instance.SetUntypedProperty(propertyClass, propertyClass == MenuComponentClass.ShortcutProperty
                        ? VBMenuShortcut.Canonicalize((string)val) : val);
                }
                else if (propertyClass.PropertyType == typeof(bool))
                {
                    if (val is int i)
                        instance.SetUntypedProperty(propertyClass, i != 0);
                    else if (val is double d)
                        instance.SetUntypedProperty(propertyClass, (int)d != 0);
                    else
                    {
                        InvalidValue();
                        continue;
                    }
                }
                else if (propertyClass.PropertyType == typeof(int))
                {
                    // #4988: Integer properties refuse decimal points. Exponents are unmeasured and refused here too.
                    if (val is not int i)
                    {
                        if (propertyClass != VBProperties.TabIndexProperty || val is not string
                            || !TryReadShortRadixLiteral(rawText, allowOctal: true, out i))
                        {
                            InvalidValue();
                            continue;
                        }
                        // The final-value bag shares the parsed assignment's value. Tab-order normalization
                        // counts saved integers from that bag, so record the radix value there if it is final.
                        if (ReferenceEquals(serializedComponent.Properties.GetValueOrDefault(serializedProperty.Key), val))
                            serializedComponent.Properties[serializedProperty.Key] = i;
                    }
                    instance.SetUntypedProperty(propertyClass, i);
                }
                else if (propertyClass.PropertyType == typeof(float))
                {
                    if (val is int i)
                        instance.SetUntypedProperty(propertyClass, (float)i);
                    else if (val is float f)
                        instance.SetUntypedProperty(propertyClass, f);
                    else if (val is double d)
                        instance.SetUntypedProperty(propertyClass, (float)d);
                    else
                        InvalidValue();
                }
                else if (propertyClass.PropertyType == typeof(double))
                {
                    if (!TryReadNumber(val, out var number))
                        InvalidValue();
                    else if (ControlPositions.IsPosition(propertyClass))
                    {
                        // #6665: keep the last readable size's eligibility alongside the rounded model value.
                        if (propertyClass == VBProperties.HeightProperty && componentClass is ListBoxComponentClass)
                            savedListHeight = recoveredSize ? null : number;
                        else if (propertyClass == VBProperties.WidthProperty && componentClass is ComboBoxComponentClass)
                            savedComboWidth = recoveredSize ? null : number;

                        if (WholePositionTwips(number, positionScale, measuredScale) is { } twips)
                        {
                            number = twips;
                            if (!recoveredSize && sourceLine is not null)
                                (loadedPositions ??= [])[propertyClass] = new(twips, sourceLine, parent!);
                            else
                                loadedPositions?.Remove(propertyClass);
                        }
                        else
                            loadedPositions?.Remove(propertyClass);
                        instance.SetUntypedProperty(propertyClass, number * TwipsToPixels);
                    }
                    else
                    {
                        instance.SetUntypedProperty(propertyClass, number);
                        if (FrmNumber.IsLineCoordinate(serializedComponent.Type, propertyName) && sourceLine is not null)
                        {
                            var invariantLine = FrmNumber.InvariantMeasurementLine(sourceLine);
                            if (invariantLine != sourceLine)
                                (loadedComments ??= [])[propertyName] = new(number, null, invariantLine);
                            else
                                loadedComments?.Remove(propertyName);
                        }
                    }
                }
                else if (propertyClass.PropertyType.IsEnum)
                {
                    if (TryReadEnumValue(val, rawText, out var i))
                    {
                        if (propertyClass == VBProperties.StartUpPositionProperty && !Enum.IsDefined((VBStartupPosition)i))
                        {
                            // #7622 and #7645: VB6 reports a setter error within Byte range and a value error outside it.
                            if (i is >= byte.MinValue and <= byte.MaxValue)
                            {
                                LogPropertyNotSet(propertyName);
                                KeepUnreadableProperty(serializedProperty.Key, isDuplicate);
                            }
                            else
                                InvalidValue();
                            instance.SetProperty(RefusedStartUpPositionProperty, i.ToString(CultureInfo.InvariantCulture));
                            continue;
                        }
                        instance.SetUntypedProperty(propertyClass, Enum.ToObject(propertyClass.PropertyType, i));
                        // The last line wins, as it did when both kept one value.
                        if (propertyClass == VBProperties.StartUpPositionProperty)
                            instance.SetProperty(RefusedStartUpPositionProperty, null);
                    }
                    else
                    {
                        InvalidValue();
                        // #7645: 99.0 and 2.0 aren't whole numbers to VB6 either, which refuses the file.
                        if (propertyClass == VBProperties.StartUpPositionProperty)
                            instance.SetProperty(RefusedStartUpPositionProperty, WithoutComment(rawText));
                        continue;
                    }
                }
                else if (propertyClass.PropertyType == typeof(VBColor))
                {
                    if (val is VBColor color)
                        instance.SetUntypedProperty(propertyClass, color);
                    else if (val is string && TryReadShortRadixLiteral(rawText, allowOctal: false, out var hex))
                        instance.SetUntypedProperty(propertyClass, VBColor.FromOle(hex));
                    else if (val is int i && i is >= 0 and <= 0xFFFFFF && rawText is { Length: >= 1 and <= 8 }
                             && rawText.AsSpan().IndexOfAnyExceptInRange('0', '9') == -1)
                        instance.SetUntypedProperty(propertyClass, VBColor.FromOle(i));
                    else
                    {
                        InvalidValue();
                        continue;
                    }
                }
                else if (propertyClass.PropertyType == typeof(byte[]))
                {
                    if (val is string frxRef && FrxDeserializer.IsFrxReference(frxRef))
                    {
                        if (frxBlobs != null)
                        {
                            var blob = FrxDeserializer.TryExtractBlob(frxRef, frxBlobs);
                            if (blob != null)
                            {
                                instance.SetUntypedProperty(propertyClass, blob);
                                capturedBlobs.Add(blob);
                            }
                            else if (RecordPropertyDiagnostic(serializedComponent.BeginLine, serializedProperty.Key))
                                errorSink.LogError("Str.ProjectLoad.MissingOffset", "Property {0} in {1}: .frx offset not found.", serializedProperty.Key, serializedComponent.Name);
                        }
                        // No companion at all: skip, leaving the blob null. Silent HERE by design — this
                        // arm cannot tell a missing file from a form that never had one, and refusing to
                        // load is worse than opening read-only. The citation is counted regardless, by
                        // the gate below, so the form is held unsaveable rather than quietly stripped on
                        // the next Ctrl+S. That count is what makes this skip safe (#146); before it, this
                        // line was the whole of the loss.
                    }
                    else
                    {
                        // Not a .frx reference — ignore (binary properties must come from .frx)
                    }
                }
                else if (propertyClass.PropertyType == typeof(object))
                {
                    if (propertyClass == VBProperties.TagProperty && (string.IsNullOrEmpty(rawText) || rawText[0] != '"'))
                    {
                        InvalidValue();
                        if (companionRefusal is not null)
                            (carriedUnreadableCompanionProperties ??= [])[propertyClass.Name] = companionRefusal;
                        continue;
                    }
                    if (companionRefusal is not null)
                    {
                        form.MarkUnmodelledBinaryProperty();
                        (unreadableCompanionProperties ??= [])[propertyClass.Name] = companionRefusal;
                        continue;
                    }
                    // A Variant-typed property — Tag, which ComponentBaseClass puts on EVERY component.
                    // There was no branch for it here, so the value fell through every arm of this switch
                    // and was silently discarded: `Tag = "2407"` in VB6's own Mover ListBox.frm went in and
                    // never came out. Stored exactly as parsed; the writer re-dispatches on the runtime
                    // type, so a string comes back quoted and a number bare.
                    instance.SetUntypedProperty(propertyClass, val);
                }
                else if (propertyClass.PropertyType == typeof(VBFont))
                {
                    if (val is not Dictionary<string, object> fontProps ||
                        !fontProps.TryGetValue("Name", out var fontName) ||
                        !fontProps.TryGetValue("Size", out var fontSize) ||
                        !fontProps.TryGetValue("Weight", out var fontWeight) ||
                        !fontProps.TryGetValue("Italic", out var italic))
                    {
                        InvalidValue();
                        continue;
                    }

                    // A non-numeric BeginProperty Font metric (e.g. `Weight = Bold`) is malformed input — fall back to
                    // the VB6 default rather than letting Convert.ToInt32 throw a FormatException that fails the whole
                    // form load (and crashed `Standalone --check` instead of reporting the form as FAIL).
                    static int MetricOr(object? v, int fallback)
                    {
                        if (v is string text)
                            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : fallback;
                        try { return Convert.ToInt32(v, CultureInfo.InvariantCulture); }
                        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException) { return fallback; }
                    }
                    // Size is fractional and the others were never read at all. VB6 writes Size = 9.6 and
                    // Charset = 0 in its own templates; rounding the first and inventing the second is how a
                    // save changed the font of a form nobody had edited.
                    static bool TryReadFontSize(object? value, out double size)
                    {
                        return value is string text ? FrmNumber.TryRead(text, out size) : TryReadNumber(value, out size);
                    }
                    if (!TryReadFontSize(fontSize, out var sizeInPoints))
                    {
                        InvalidValue("Size", propertyName);
                        continue;
                    }
                    var fontNameStr = fontName as string ?? "MS Sans Serif";
                    var font = new VBFont(
                        fontNameStr,
                        sizeInPoints,
                        italic: MetricOr(italic, 0) != 0,
                        // Absent keys keep VB6's own defaults rather than a HexIDE invention: Charset 0 is
                        // ANSI, and a font VB6 did not mark is neither underlined nor struck through.
                        charset: fontProps.TryGetValue("Charset", out var cs) ? MetricOr(cs, 0) : 0,
                        underline: fontProps.TryGetValue("Underline", out var ul) && MetricOr(ul, 0) != 0,
                        strikethrough: fontProps.TryGetValue("Strikethrough", out var st) && MetricOr(st, 0) != 0,
                        weight: MetricOr(fontWeight, VBFont.NormalWeight));
                    instance.SetUntypedProperty(propertyClass, font);
                }
                if (readSuccessfully)
                {
                    readableNames.Add(serializedProperty.Key);
                    if (propertyType.IsEnum || propertyType == typeof(bool) || propertyClass == VBProperties.DrawModeProperty)
                        RememberComment(propertyClass.Name, instance.GetBoxedPropertyOrDefault(propertyClass), sourceLine);
                }
            }

            bool ReadableOrMissing(string name) => readableNames.Contains(name) || !HasPropertyLine(serializedComponent, name);
            var mayDefaultClientRectangle = useMissingSizes && parent is null && ReadableOrMissing("ClientWidth")
                && ReadableOrMissing("ClientLeft") && ReadableOrMissing("ClientTop")
                && ReadableOrMissing("BorderStyle") && HasMeasuredDefaultFrame(instance, serializedComponent);
            var defaultHeightName = mayDefaultClientRectangle ? "ClientHeight"
                : useMissingSizes && instance.Container is not null && componentClass is CommandButtonComponentClass ? "Height" : null;
            var recoveredDefaultHeight = defaultHeightName is not null && pendingDuplicateRecovery is not null
                && !readableNames.Contains(defaultHeightName)
                && pendingDuplicateRecovery.Count(name => name.Equals(defaultHeightName, StringComparison.OrdinalIgnoreCase)) == 2
                && serializedComponent.OrderedRawProperties.Count(p => p.Name.Equals(defaultHeightName, StringComparison.OrdinalIgnoreCase)) == 2;

            // A later line can supply the value. Two unreadable ClientHeight or CommandButton Height lines
            // can also recover with VB6's load defaults (#6147, #6152, oracle PR #6145). Other shapes keep the hold (#4317).
            if (pendingDuplicateRecovery is not null)
            {
                foreach (var name in pendingDuplicateRecovery)
                {
                    if (readableNames.Contains(name) || recoveredDefaultHeight && name.Equals(defaultHeightName, StringComparison.OrdinalIgnoreCase))
                        form.LoadedWithErrors = true;
                    else
                        KeepUnreadableProperty(name, isDuplicate: true);
                }
            }

            // #7675: the measured undersized client dimensions reset both axes and positions like a missing size line.
            var savedClientWidth = rootClientRect.GetValueOrDefault("Width", double.PositiveInfinity);
            var savedClientHeight = rootClientRect.GetValueOrDefault("Height", double.PositiveInfinity);
            if (mayDefaultClientRectangle && (recoveredDefaultHeight || ReadableOrMissing("ClientHeight")
                && (!HasPropertyLine(serializedComponent, "ClientWidth") || !HasPropertyLine(serializedComponent, "ClientHeight")
                    || savedClientWidth <= 1 || savedClientHeight <= 0)))
                NewFormClientRectangle.Apply(instance);

            string? outerSizeReason = null;
            if (parent is null)
            {
                useUserControlMissingSizes = HasScaleWithoutOuterGeometry(rootComponent, VBScaleMode.Twip, "VB.UserControl")
                    && ReadableOrMissing("Font") && UsesMeasuredDefaultControlFont(instance);
                var hasCompleteClientRect = rootClientRect.Count == RootClientAxes.Count;
                if (hasCompleteClientRect)
                {
                    usePixelControlMissingSizes = UsesMeasuredPixelControlSizes(rootComponent, readableClientLines);
                    // Oracle PR #6698 measured a single omitted file-system dimension on a twips form with all four Client lines.
                    useSingleFilesystemListMissingSize = useMissingSizes && readableClientLines == RootClientAxes.Count
                        && AllClientLinesReadable(rootComponent, readableClientLines);
                }
                useOuterControlMissingSizes = rootOuterRect.Count == RootClientAxes.Count
                    && UsesMeasuredOuterControlSizes(rootComponent, hasCompleteClientRect, readableClientLines);
                if (rootType == "VB.Form" && rootOuterRect.Count > 0)
                {
                    outerSizeReason = ApplyMeasuredOuterClientRectangle(instance, rootComponent, rootOuterRect, readableClientLines,
                        ReadableOrMissing("BorderStyle"), ReadableOrMissing("Caption") && !unparsedKnownNames.Contains("Caption"), hasMenu);
                    form.HasOuterRectangleOnDisk = outerSizeReason is null;
                }

                // Neither the default nor an outer rectangle replaced a negative size, which no window can take (#7675).
                if (rootType == "VB.Form" && (savedClientWidth < 0 && instance.GetPropertyOrDefault(VBProperties.WidthProperty) < 0
                        || savedClientHeight < 0 && instance.GetPropertyOrDefault(VBProperties.HeightProperty) < 0))
                {
                    var axis = savedClientWidth < 0 && instance.GetPropertyOrDefault(VBProperties.WidthProperty) < 0 ? "Width" : "Height";
                    var property = "Client" + axis;
                    var line = rootMeasurementLines?.GetValueOrDefault(property)?.Trim()
                        ?? FormattableString.Invariant($"{property} = {rootClientRect[axis]}");
                    errorSink.LogError("Str.ProjectLoad.FormFailedWithReason", "Failed to load form {0}: {1}",
                        serializedComponent.Name, $"{line} (#6229)");
                    refusedClientRectangle = true;
                    return;
                }
            }

            // Style is known now even when it follows the record citations in the file.
            if (lastRecord is not null
                && (componentClass is ListBoxComponentClass
                    || componentClass is ComboBoxComponentClass && ComboBoxComponentClass.IsDropdownList(instance))
                && ListItemState.RecoverSavedRecords(instance, lastRecord) is { } recovered)
                LogPropertyNotSet(recovered.Name);

            // The offset between the root's two rectangles, once both have been read. Recorded only when
            // the file declared an outer rectangle at all — nineteen of VB6's twenty-two designer files
            // declare none, and a save must not invent one for them. An axis the file left out of either
            // rectangle offsets by zero, which reproduces the outer number it did write.
            if (parent is null && rootOuterRect.Count > 0 && !form.HasOuterRectangleOnDisk)
            {
                double Offset(string axis) =>
                    rootOuterRect.TryGetValue(axis, out var outer)
                        ? outer - (rootClientRect.TryGetValue(axis, out var client) ? client : outer)
                        : 0;

                form.OuterRect = new RootOuterRect(
                    Offset("Left"), Offset("Top"), Offset("Width"), Offset("Height"));

                if (rootType == "VB.Form" && rootMeasurementLines is not null)
                {
                    string? Hold(string axis) => HasPropertyLine(rootComponent, "Client" + axis)
                        ? null : rootMeasurementLines.GetValueOrDefault(axis);

                    var left = Hold("Left");
                    var top = Hold("Top");
                    var width = Hold("Width");
                    var height = Hold("Height");
                    form.HeldOuterLines = (left, top, width, height,
                        width is null ? null : rootMeasurementLines.GetValueOrDefault("ScaleWidth"),
                        height is null ? null : rootMeasurementLines.GetValueOrDefault("ScaleHeight"));
                    if (left is not null || top is not null || width is not null || height is not null)
                        form.OuterSizeUnmeasuredReason = outerSizeReason;
                }
            }

            if (loadedPositions is { Count: > 0 })
                instance.SetProperty(LoadedPositionsProperty, loadedPositions);
            if (unreadableCompanionProperties is not null)
                instance.SetProperty(UnreadableCompanionPropertiesProperty, unreadableCompanionProperties);
            if (carriedUnreadableCompanionProperties is not null)
                instance.SetProperty(CarriedUnreadableCompanionPropertiesProperty, carriedUnreadableCompanionProperties);
            if (loadedComments is { Count: > 0 })
                instance.SetProperty(LoadedPropertyCommentsProperty, loadedComments);
            if (companionEncoding is not null && companionEncoding != Vb6TextEncoding.Source && instance.GetPropertyOrDefault(VBProperties.ListProperty) is not null)
                instance.SetProperty(ListItemState.CodePageProperty, companionEncoding);

            if (parent is null && (rootScaleMode is not null || rootScaleWidth is not null || rootScaleHeight is not null))
            {
                form.Scale = new RootScale(
                    rootScaleMode ?? (int)VBScaleMode.Twip, rootScaleWidth, rootScaleHeight);
                if (rootComponent.Type == "VB.Form" && rootScaleMode == (int)VBScaleMode.User || rootScaleMode == (int)VBScaleMode.Pixel)
                    instance.SetProperty(LoadedClientSizeProperty,
                        (rootClientRect.TryGetValue("Width", out var clientWidth) ? clientWidth : null,
                         rootClientRect.TryGetValue("Height", out var clientHeight) ? clientHeight : null));
            }

            // Collect unknown raw property lines for round-trip preservation, and the lines of known properties whose
            // value could not be read. Dropping those lost them on the next save: a palette colour on a TextBox, the
            // moment TextBox modelled BackColor (#795).
            var knownNames = BuildKnownPropertyNames(componentClass, includeFormLevelNames: parent is null);
            foreach (var (name, rawLines) in serializedComponent.OrderedRawProperties)
            {
                if (knownNames.Contains(name) && !unparsedKnownNames.Contains(name))
                    continue;
                // VB6 saves no line for one it couldn't read, and keeps a number it has no scale for (#7791).
                if (refusedScale == ScaleRefusal.Unreadable && IsScaleMode(name))
                    continue;
                // Carried with the records it cites, so a save puts them back and rewrites its citations to wherever
                // they land (#60).
                var records = new Dictionary<int, byte[]>();
                if (!AddCitedRecords(rawLines, frxBlobs, records))
                {
                    // A record it cites is not in the companion, so a save could not put it back. The property is
                    // dropped, and the form records it: the save path then leaves the companion untouched rather
                    // than truncating or deleting the user's images.
                    form.MarkUnmodelledBinaryProperty();
                    LogMissingRecord(serializedComponent.BeginLine, name, serializedComponent.Name);
                    continue;
                }
                capturedBlobs.UnionWith(records.Values);
                instance.UnknownRawProperties.Add(
                    new ComponentInstance.UnknownRawProperty(name, rawLines, records.Count > 0 ? records : null));
            }
            if (rootType == "VB.Form" && savedOuterPosition && MenuMembers.IsMdiChild(instance))
                instance.SetProperty(SavedOuterPositionProperty, true);
            if (componentClass is Components.InBox.MaskedEdBoxComponentClass)
            {
                MaskedEdBoxPersistence.Loaded(instance, serializedComponent);
                if (!MaskedEdBoxPersistence.CanWrite(serializedComponent))
                    form.MarkUnfaithfulToSave(UnfaithfulSaveCause.UnimplementedControlPersistence,
                        "MaskEdBox persistence is not implemented (#1098).");
            }
            if (componentClass is RichTextBoxComponentClass)
            {
                RichTextBoxPersistence.MarkLoaded(instance, HasPropertyLine(serializedComponent, "Enabled"));
                try { _ = RichTextBoxPersistence.RtfToWrite(instance); }
                catch (NotImplementedException ex)
                {
                    form.MarkUnfaithfulToSave(UnfaithfulSaveCause.UnreproducibleBinaryContent, ex.Message);
                }
            }
            if (componentClass is Components.InBox.TabStripComponentClass)
            {
                instance.SetProperty(TabStripPersistence.SavedProperty, serializedComponent);
                if (!TabStripPersistence.CanWrite(serializedComponent)
                    || serializedComponent.Properties.GetValueOrDefault("_ExtentX") is not (int or null)
                    || serializedComponent.Properties.GetValueOrDefault("_ExtentY") is not (int or null))
                    form.MarkUnfaithfulToSave(UnfaithfulSaveCause.UnimplementedControlPersistence,
                        "TabStrip persistence is not implemented (#1089).");
            }
            // An in-box control is written back under the type name it was read under, and with the extents it was read with
            // until it is sized (#1082).
            if (componentClass is Components.InBox.InBoxComponentClass inBox)
            {
                inBox.Loaded(instance, serializedComponent.Type);
                if (inBox is Components.InBox.ListViewComponentClass)
                    instance.SetProperty(Components.InBox.ListViewComponentClass.FilePropertiesProperty, serializedComponent);
            }
            else if (componentClass is Components.InBox.TreeViewComponentClass)
            {
                instance.SetProperty(Components.InBox.InBoxComponentClass.LoadedTypeNameProperty, serializedComponent.Type);
                instance.SetProperty(Components.InBox.InBoxComponentClass.ExtentBasisProperty,
                    new Components.InBox.InBoxComponentClass.ExtentBasis(
                        instance.GetPropertyOrDefault(VBProperties.WidthProperty), instance.GetPropertyOrDefault(VBProperties.HeightProperty)));
            }
            if (componentClass is Components.InBox.ImageListComponentClass
                && serializedComponent.Properties.TryGetValue("Images", out var imagesValue)
                && imagesValue is Dictionary<string, object> imageProperties)
            {
                var pictures = new List<Components.InBox.ImageListPicture>();
                foreach (var entry in imageProperties)
                    if (entry.Value is Dictionary<string, object> image
                        && image.TryGetValue("Picture", out var citation) && citation is string reference
                        && frxBlobs is not null && FrxDeserializer.TryExtractBlob(reference, frxBlobs) is { } record)
                    {
                        pictures.Add(new Components.InBox.ImageListPicture(record,
                            image.GetValueOrDefault("Key") as string ?? "",
                            image.GetValueOrDefault("Object.Tag") as string ?? ""));
                    }
                // Unknown group members stay in the carried block, rather than disappearing on the next save.
                var knownImages = imageProperties.Keys.All(k => k == "NumListImages" || k.StartsWith("ListImage", StringComparison.Ordinal))
                    && imageProperties.Values.OfType<Dictionary<string, object>>()
                        .All(image => image.Keys.All(k => k is "Picture" or "Key" or "Object.Tag")
                            && (!image.TryGetValue("Key", out var key) || key is string)
                            && (!image.TryGetValue("Object.Tag", out var tag) || tag is string));
                if (knownImages && imageProperties.GetValueOrDefault("NumListImages") is int count && pictures.Count == count)
                    instance.SetProperty(Components.InBox.ImageListComponentClass.PicturesProperty, pictures);
            }
            LostTexts.Loaded(instance, serializedComponent);
            // An MDI form's designer half is written back as it was read (#5313), so nothing of it is lost.
            if (rootType != "VB.MDIForm" && LostTexts.WhyNotWritten(instance) is { } lost)
                form.MarkUnfaithfulToSave(UnfaithfulSaveCause.UnimplementedControlPersistence, lost);

            if (componentClass is Components.InBox.SSTabComponentClass)
            {
                instance.SetProperty(Components.InBox.SSTabSavedState.Property,
                    new Components.InBox.SSTabSavedState(serializedComponent.Properties));
            }

            // A missing Font block takes a value copy of the form's font, never the container's (#2062).
            if (parent is not null && rootComponent.Type == "VB.Form" &&
                componentClass.Properties.Contains(VBProperties.FontProperty) &&
                !serializedComponent.Properties.Keys.Any(k => k.Equals("Font", StringComparison.OrdinalIgnoreCase)) &&
                components[0].TryGetProperty(VBProperties.FontProperty, out var formFont))
            {
                instance.SetProperty(VBProperties.FontProperty, formFont);
                if (componentClass is Components.InBox.StatusBarComponentClass
                    || componentClass is not (Components.InBox.InBoxComponentClass or UserControlComponentClass))
                    instance.SetProperty(InheritedFontProperty, formFont);
            }

            var useUserControlChildSize = depth == 2 && useUserControlMissingSizes
                && ReadableOrMissing("Font") && UsesMeasuredDefaultControlFont(instance)
                && HasMeasuredUserControlOmission(instance, serializedComponent, readableNames.Contains("Width"));
            if (instance.Container is not null && (useMissingSizes
                || depth == 2 && (usePixelControlMissingSizes || useOuterControlMissingSizes || useUserControlChildSize)))
                ApplyMissingControlSize(instance, serializedComponent, recoveredDefaultHeight,
                    useSingleFilesystemListMissingSize && depth == 2, useUserControlChildSize, directlyOnTwipsForm: useMissingSizes && depth == 2);

            // Fit the form-level PictureBox shapes measured in oracle PR #6663 (#922).
            if (componentClass is PictureBoxComponentClass && rootComponent.Type == "VB.Form" && ReferenceEquals(parent, components[0])
                && instance.GetPropertyOrDefault(VBProperties.AutoSizeProperty)
                && ReadableOrMissing("Align") && instance.GetPropertyOrDefault(VBProperties.AlignProperty) == VBAlign.vbNone
                && ReadableOrMissing("BorderStyle") && instance.GetPropertyOrDefault(VBProperties.BorderStyleProperty) is (VBBorder.None or VBBorder.FixedSingle) and var border
                && ReadableOrMissing("Appearance") && instance.GetPropertyOrDefault(VBProperties.AppearanceProperty) is (VBAppearance.Flat or VBAppearance._3D) and var appearance
                && PictureBoxComponentClass.AutoSizePixels(instance.GetPropertyOrDefault(VBProperties.PictureProperty),
                    PictureBoxComponentClass.ClientBorder(border, appearance).Style, PictureBoxComponentClass.AutoSizeContext.Load) is { } fitted)
            {
                instance.SetProperty(VBProperties.WidthProperty, fitted.Width);
                instance.SetProperty(VBProperties.HeightProperty, fitted.Height);
            }

            // The designer and runtime load the control's whole rows, and the next save writes that Height (#1655).
            if (componentClass is ComboBoxComponentClass
                && instance.GetPropertyOrDefault(VBProperties.ComboStyleProperty) == VBComboStyle.SimpleCombo
                && SimpleComboHeights.Find(instance.GetPropertyOrDefault(VBProperties.FontProperty)) is { } comboMetrics)
                instance.SetProperty(VBProperties.HeightProperty,
                    SimpleComboHeights.Snap(instance.GetPropertyOrDefault(VBProperties.HeightProperty), comboMetrics));

            bool ZeroOrMissing(string name) => VBLoader.RawDouble(instance, name) == 0 || !HasPropertyLine(serializedComponent, name);

            // Snap the ListBox shapes measured in #6227 and #6493 on a form, and in #7772 (oracle PR #7779) in a Frame or a
            // PictureBox, down to a height of two pixels.
            if (componentClass is ListBoxComponentClass && rootComponent.Type == "VB.Form"
                && (ReferenceEquals(parent, components[0])
                    || parent?.BaseClass is FrameComponentClass or PictureBoxComponentClass && measuredScale)
                && savedListHeight is { } savedHeight
                && instance.GetPropertyOrDefault(VBProperties.HeightProperty) is var listHeight && listHeight >= (measuredScale ? 2 : 8)
                && (HasPropertyLine(serializedComponent, "Style") ? VBLoader.RawDouble(instance, "Style") : 0) is (0 or 1) and var listStyle
                && (!HasPropertyLine(serializedComponent, "IntegralHeight")
                    || VBLoader.RawDouble(instance, "IntegralHeight") is { } integralHeight && double.IsFinite(integralHeight) && integralHeight != 0)
                && ReadableOrMissing("Appearance") && instance.GetPropertyOrDefault(VBProperties.AppearanceProperty) == VBAppearance._3D
                && ReadableOrMissing("MultiSelect") && instance.GetPropertyOrDefault(VBProperties.MultiSelectProperty) is var multiSelect
                && ReadableOrMissing("Font") && instance.GetPropertyOrDefault(VBProperties.FontProperty) is { Weight: VBFont.NormalWeight, Italic: false } listFont
                // #6665 and oracle PR #6664 extend the snap only to Columns = 2 in the default font with a 3-D border.
                && (ZeroOrMissing("Columns") || VBLoader.RawDouble(instance, "Columns") == 2 && UsesMeasuredDefaultControlFont(instance))
                // #6665 and oracle PR #7663 measured MultiSelect 1 and 2 on a plain default-font list on a twips form.
                // A fractional line snaps from its whole twips: oracle PR #7682 measured it for that same shape with
                // MultiSelect 0, 1 or 2, and oracle PR #7749 for the others, on a form declaring one known scale (#7707).
                && (multiSelect == VBMultiSelect.None
                    && (savedHeight == Math.Truncate(savedHeight)
                        || measuredScale && WholePositionTwips(savedHeight, positionScale, measuredScale) is not null)
                    || multiSelect is (VBMultiSelect.None or VBMultiSelect.Simple or VBMultiSelect.Extended)
                    && listStyle == 0 && ZeroOrMissing("Columns") && listFont.IsPlainDefault()
                    && measuredScale && (positionScale == VBScaleMode.Twip || parent?.BaseClass is PictureBoxComponentClass))
                && ListBoxRowHeights.Find(listFont) is { } row)
                instance.SetProperty(VBProperties.HeightProperty, ListBoxRowHeights.SnapHeight(listHeight, row, listStyle == 1));

            // Snap the form-level FileListBox in its own pixels (#6700, oracle PR #6698).
            if (componentClass is FileListBoxComponentClass && rootComponent.Type == "VB.Form" && ReferenceEquals(parent, components[0])
                && readableNames.Contains("Height")
                && TryReadNumber(serializedComponent.PropertyAssignments.FindLast(p => p.Key.Equals("Height", StringComparison.OrdinalIgnoreCase)).Value, out var fileSavedHeight)
                && double.IsFinite(fileSavedHeight) && fileSavedHeight == Math.Truncate(fileSavedHeight)
                && ReadableOrMissing("Appearance") && instance.GetPropertyOrDefault(VBProperties.AppearanceProperty) == VBAppearance._3D
                && ReadableOrMissing("Font") && UsesMeasuredDefaultControlFont(instance))
                instance.SetProperty(VBProperties.HeightProperty,
                    ListBoxRowHeights.SnapLoadedFileListBoxHeight(instance.GetPropertyOrDefault(VBProperties.HeightProperty)));

            // VB6 compares whole pixels but keeps the saved twips when the rounded width reaches the minimum (#6649, oracle PR #6664).
            if (componentClass is ListBoxComponentClass && rootComponent.Type == "VB.Form" && ReferenceEquals(parent, components[0])
                && readableNames.Contains("Width")
                && TryReadNumber(serializedComponent.PropertyAssignments.FindLast(p => p.Key.Equals("Width", StringComparison.OrdinalIgnoreCase)).Value, out var savedWidth)
                && double.IsFinite(savedWidth) && savedWidth >= 0 && savedWidth == Math.Truncate(savedWidth)
                && (!HasPropertyLine(serializedComponent, "IntegralHeight")
                    || VBLoader.RawDouble(instance, "IntegralHeight") is { } widthIntegralHeight && double.IsFinite(widthIntegralHeight) && widthIntegralHeight != 0)
                && ReadableOrMissing("Appearance")
                && ReadableOrMissing("Font") && instance.GetPropertyOrDefault(VBProperties.FontProperty) is { Weight: VBFont.NormalWeight, Italic: false } widthFont
                && (HasPropertyLine(serializedComponent, "Style") ? VBLoader.RawDouble(instance, "Style") : 0) is (0 or 1) and var widthStyle
                // Style, Columns, MultiSelect and Sorted were measured with the default font's 3-D border only.
                && (widthFont.Size == VBFont.Default.Size && string.Equals(widthFont.FontFamilyName, VBFont.Default.FontFamilyName, StringComparison.OrdinalIgnoreCase)
                        && instance.GetPropertyOrDefault(VBProperties.AppearanceProperty) == VBAppearance._3D
                    || widthStyle == 0 && ZeroOrMissing("Columns") && ZeroOrMissing("Sorted")
                        && ReadableOrMissing("MultiSelect") && instance.GetPropertyOrDefault(VBProperties.MultiSelectProperty) == VBMultiSelect.None)
                && ListBoxRowHeights.FindNarrowestWidth(widthFont, instance.GetPropertyOrDefault(VBProperties.AppearanceProperty)) is { } narrowestWidth
                && Math.Round(instance.GetPropertyOrDefault(VBProperties.WidthProperty)) < narrowestWidth)
                instance.SetProperty(VBProperties.WidthProperty, narrowestWidth);

            // Oracle PR #7663 measured the 26-pixel minimum for #6665. A width of 383 twips already rounds to 26 pixels.
            if (componentClass is ComboBoxComponentClass && ReferenceEquals(parent, components[0])
                && instance.GetPropertyOrDefault(VBProperties.ComboStyleProperty) == VBComboStyle.SimpleCombo
                && savedComboWidth is { } comboWidth && double.IsFinite(comboWidth) && comboWidth >= 0
                && ReadableOrMissing("Appearance") && instance.GetPropertyOrDefault(VBProperties.AppearanceProperty) == VBAppearance._3D
                && ReadableOrMissing("Font") && instance.GetPropertyOrDefault(VBProperties.FontProperty).IsPlainDefault()
                && Math.Round(instance.GetPropertyOrDefault(VBProperties.WidthProperty)) < VBComboBox.SimpleMinimumWidthPixels
                && HasScale(rootComponent, VBScaleMode.Twip))
                instance.SetProperty(VBProperties.WidthProperty, VBComboBox.SimpleMinimumWidthPixels);

            // Only saved lines participate: an absent TabIndex retains its class default (#4843).
            // The parser's final entry can be a refused duplicate. The model then holds the last
            // readable index, if the file had one.
            if (parent is not null
                && (componentClass is not UserControlComponentClass userClass
                    || !userClass.Setting("InvisibleAtRuntime")
                    && (userClass.Setting("CanGetFocus", true) || userClass.Setting("ForwardFocus")))
                && (recoveredTabIndex
                    ? instance.TryGetProperty(VBProperties.TabIndexProperty, out _)
                    : serializedComponent.Properties.Any(p =>
                        p.Key.Equals("TabIndex", StringComparison.OrdinalIgnoreCase) && p.Value is int)))
            {
                if (componentClass.Properties.Contains(VBProperties.TabIndexProperty))
                    tabIndexes.Add((instance.GetPropertyOrDefault(VBProperties.TabIndexProperty),
                        value =>
                        {
                            instance.SetProperty(VBProperties.TabIndexProperty, value);
                            serializedComponent.Properties[serializedComponent.Properties.Keys.First(k =>
                                k.Equals("TabIndex", StringComparison.OrdinalIgnoreCase))] = value;
                        }));
                // An intrinsic class models TabIndex wherever VB6 gives it one, so a raw line on VB.Shape, Image, Line,
                // Timer or Menu belongs to a class with none (#1974). It stays carried and takes no number. What VB6
                // itself does with such a line at load isn't measured.
                else if (!componentClass.VBTypeName.StartsWith("VB.", StringComparison.OrdinalIgnoreCase))
                {
                    var rawIndex = instance.UnknownRawProperties.FindIndex(p =>
                        p.Name.Equals("TabIndex", StringComparison.OrdinalIgnoreCase));
                    if (rawIndex >= 0 && VBLoader.RawNumber(instance, "TabIndex") is { } savedIndex)
                    {
                        instance.SetProperty(VBProperties.TabIndexProperty, savedIndex);
                        tabIndexes.Add((savedIndex, value =>
                        {
                            instance.SetProperty(VBProperties.TabIndexProperty, value);
                            instance.UnknownRawProperties[rawIndex] = instance.UnknownRawProperties[rawIndex] with
                            { EditedValue = value.ToString(CultureInfo.InvariantCulture) };
                            serializedComponent.Properties[serializedComponent.Properties.Keys.First(k =>
                                k.Equals("TabIndex", StringComparison.OrdinalIgnoreCase))] = value;
                        }));
                    }
                }
            }

            for (var i = 0; i < serializedComponent.SubComponents.Count; i++)
                LoadRecur(serializedComponent.SubComponents[i], instance, depth + 1, i);

            if (instance.GetPropertyOrDefault(Components.InBox.SSTabSavedState.Property) is { } pages
                && !pages.CanDesign(instance))
                form.MarkUnfaithfulToSave(UnfaithfulSaveCause.SSTabPageMetadata,
                    "SSTab page metadata cannot yet be regenerated after designer edits (#1090)");
        }

        LoadRecur(rootComponent, null, 1, 0);
        if (refusedClientRectangle)
            return null;
        if (expandedCopyBlocked)
            components[0].SetProperty(UserControlExpansionBlockedOnRereadProperty, true);
        Components.InBox.SSTabSavedState.DropUnresolvedControlNames(components);
        if (PlacedControlNames.AtRead(owner, extraComponents, componentsByTypeNames.ContainsKey) is { } projectControls)
            components[0].SetProperty(ProjectControlsAtReadProperty, projectControls);
        if (rootComponent.Type == "VB.MDIForm")
        {
            var renderHeader = FilterMdiHeader(designerText, frxBlobs, rootComponent.Name, LogMissingRecord);
            components[0].SetProperty(MDIFormRootClass.Source,
                new MDIFormRootClass.SourceText(rootComponent.Name, renderHeader, frxBlobs));
            var autoShowChildren = rootComponent.PropertyAssignments.FindLastIndex(property =>
                property.Key.Equals("AutoShowChildren", StringComparison.OrdinalIgnoreCase));
            if (autoShowChildren >= 0 && rootComponent.PropertyAssignments[autoShowChildren].Value is 0)
                components[0].SetProperty(MDIFormRootClass.AutoShowChildren, false);
        }
        if (normalizeTabIndexes)
        {
            var normalized = SavedTabIndexes.Normalize(tabIndexes.Select(entry => entry.Saved).ToArray());
            for (var i = 0; i < tabIndexes.Count; i++)
                if (tabIndexes[i].Saved != normalized[i])
                    tabIndexes[i].Write?.Invoke(normalized[i]);
        }
        form.RecordUnreproducibleNestingDepth(maxUnreproducibleDepth);

        // The refusal gate, decided here rather than from the parser's raw Begin depth, because only the walk
        // above knows which nesting rides on a tree something walks back out.
        //
        // What is left after #84 is nesting under a class that is NOT a container: the format permits writing
        // a control inside a ListBox, and VB6 loads such a file without complaint, so it is corrupt input
        // rather than an exotic container. HexIDE has nowhere to host it and no link recorded for it, so a
        // save would re-parent it onto the form with its container-relative coordinates intact. A component
        // nested under a class an add-in registered is the same case, for the same reason: HexIDE cannot host
        // arbitrary children inside a control it did not build.
        //
        // Menus and real containers no longer reach here at all.
        if (maxUnreproducibleDepth > 2)
            form.MarkUnfaithfulToSave(UnfaithfulSaveCause.NestedContainers,
                "it nests a control inside a class that is not a container, which HexIDE would re-parent onto the form on save");

        // Binary content the writer cannot re-emit. A record HexIDE does not model is carried now, with the
        // property or preserved block citing it (#60), so what is left is a citation the companion cannot honour,
        // and a property that IS named on a modelled control but whose CLR type is not byte[]. The first is
        // flagged during the walk. The second is dropped with no diagnostic at all, as ODBC Log In's ComboBox List
        // was until List was modelled as its record. The count comparison is the safety net for that silent case,
        // and it is why this is not simply "did anything set the flag".
        //
        // The bytes themselves are never lost: WriteCompanionBinary leaves the companion alone. What is
        // lost is the reference, so the picture disappears from the control while the file that holds it
        // stays on disk. That is a save which looks like it worked.
        // Counted against what the SOURCE cites, not against what the companion happened to yield.
        //
        // This used to be `frxBlobs?.Count ?? 0`, which asks the companion how much it holds — so with no
        // companion at all the test became `capturedBlobs.Count < 0`, always false, and a form separated
        // from its .frx was never flagged. A plain Ctrl+S then rewrote it with every citation dropped, and
        // the result reopened as faithful because the citations were the only thing that would have flagged
        // it. That is #146, and it hit the ORIGINAL file rather than a copy.
        //
        // The citations are in the .frm, so they are always available — the check no longer depends on the
        // file that may be the missing one. It also closes a case nobody had noticed: a TRUNCATED companion,
        // where an out-of-range offset is filtered out of the blob dictionary AND fails to extract, so the
        // two counts used to agree at a number lower than the form actually cites.
        var citedBlobCount = citedOffsets.Length;
        // MDI forms write the original designer header, so their dropped controls still cite records (#5313).
        if (rootComponent.Type == "VB.MDIForm" && dropped.Count > 0)
            foreach (var offset in FrxDeserializer.CitedOffsets(designerText).Except(citedOffsets))
            {
                citedBlobCount++;
                if (frxBlobs?.TryGetValue(offset, out var blob) == true)
                    capturedBlobs.Add(blob);
            }
        // Kept on the model as well: the save path needs it to tell a companion this form referenced from
        // one it never did, and only the latter must survive a save that produces no blobs (#148).
        form.RecordCitedCompanionBlobCount(citedBlobCount);
        if (form.HasUnmodelledBinaryProperties || capturedBlobs.Count < citedBlobCount)
            form.MarkUnfaithfulToSave(UnfaithfulSaveCause.UnreproducibleBinaryContent,
                $"it references companion binary content HexIDE cannot re-emit "
                + $"({capturedBlobs.Count} of {citedBlobCount} blob(s) reached the model)");

        // A NUL in the designer text is damage: VB6 doesn't write one there, and the writer marks its companion citations
        // with NULs, so a save with a citation to place refused it, after the user had edited (#4096). Said at open instead.
        if (designerText.Contains('\0'))
            form.MarkUnfaithfulToSave(UnfaithfulSaveCause.NulInDesignerText,
                "its designer text holds a NUL character, which a save can't write back beside its companion citations");

        // Rendering also serves dirty checks; only the save path may refuse missing extents (#1631).
        if (components.Any(c => c.BaseClass is UserControlComponentClass uc && uc.Setting("InvisibleAtRuntime")
            && (!c.UnknownRawProperties.Any(p => p.Name.Equals("_ExtentX", StringComparison.OrdinalIgnoreCase))
                || !c.UnknownRawProperties.Any(p => p.Name.Equals("_ExtentY", StringComparison.OrdinalIgnoreCase)))))
            form.MarkUnfaithfulToSave(UnfaithfulSaveCause.MissingUserControlExtents,
                "it contains an invisible UserControl without both recorded extents; saving its size is not implemented");

        form.UpdateCode(Vb6LineEndings.ToCrLf(code));
        if (runtimeOmissions is not null)
            components[0].SetProperty(RepeatedControlNames.LoadedOmissions, runtimeOmissions);
        form.UpdateComponents(components);
        if (rootComponent.Type != "VB.Form")
            form.UpdateRootTypeName(rootComponent.Type);
        return form;
    }

    // Remove complete source lines for rendering, keeping the original header for the save gate (#7122).
    private static string FilterMdiHeader(string header, IReadOnlyDictionary<int, byte[]>? frxBlobs,
        string rootName, Action<int, string, string> logMissingRecord)
    {
        var controls = new Stack<(int BeginLine, string Name)>();
        var propertyDepth = 0;
        StringBuilder? filtered = null;
        var retainedStart = 0;
        for (int start = 0, lineNumber = 1; start < header.Length; lineNumber++)
        {
            var (end, next) = SourceLines.LineAt(header, start);
            var raw = header[start..end];
            var line = raw.Trim();
            if (line.StartsWith("BeginProperty", StringComparison.Ordinal))
                propertyDepth++;
            else if (line.StartsWith("EndProperty", StringComparison.Ordinal))
                propertyDepth = Math.Max(0, propertyDepth - 1);
            else if (propertyDepth == 0 && line.StartsWith("Begin ", StringComparison.Ordinal)
                && line.Split(' ', 3) is [_, _, var name])
                controls.Push((lineNumber, name));
            else if (propertyDepth == 0 && line.StartsWith("End", StringComparison.Ordinal) && controls.Count > 0)
                controls.Pop();

            if (FrxDeserializer.CitationInDesignerLine(raw) is { } citation && frxBlobs?.ContainsKey(citation.Offset) != true)
            {
                filtered ??= new StringBuilder(header.Length);
                filtered.Append(header, retainedStart, start - retainedStart);
                retainedStart = next;

                var equals = line.IndexOf('=');
                if (equals > 0)
                {
                    var (beginLine, control) = controls.TryPeek(out var owner) ? owner : (0, rootName);
                    logMissingRecord(beginLine, line[..equals].TrimEnd(), control);
                }
            }
            start = next;
        }
        return filtered?.Append(header, retainedStart, header.Length - retainedStart).ToString() ?? header;
    }

    internal static (int Start, int Length, int Offset)? WholeCompanionCitation(string? text) =>
        text is not null && FrxDeserializer.Citation(text) is { } citation
        && citation.Start == (text.StartsWith('$') ? 1 : 0)
        && citation.Start + citation.Length == text.Length ? citation : null;

    // VB6 SP6 keeps the longest whole-character prefix that fits in 235 ANSI bytes (#7021, oracle PR #7018).
    internal static string LimitMenuCaption(string caption, Vb6TextEncoding? encoding)
    {
        const int byteLimit = 235;
        var length = Math.Min(caption.Length, byteLimit);
        if (encoding is null)
            return caption[..length];

        var codec = encoding.GetEncoding();
        while (length > 0 && (char.IsHighSurrogate(caption[length - 1])
            || codec.GetByteCount(caption.AsSpan(0, length)) > byteLimit))
            length--;

        return caption[..length];
    }

    internal static bool IsSingleLineCompanionText(IComponentClass component, PropertyClass property) =>
        component is MenuComponentClass ? property == VBProperties.CaptionProperty
        : property == VBProperties.TagProperty || property == VBProperties.ToolTipTextProperty
            || property == VBProperties.TextProperty && component is ComboBoxComponentClass
            || property == VBProperties.CaptionProperty
                && component is (FormComponentClass { VBTypeName: "VB.Form" } or LabelComponentClass
                    or CommandButtonComponentClass or FrameComponentClass or CheckBoxComponentClass or OptionButtonComponentClass);

    // MultiLine's property and raw lines are set after the Text line may be read. Use the number the file holds: it is
    // what TextBoxComponentClass.IsMultiLine reads, from the property the reader models from it or from its raw line.
    private static bool HasSavedMultiLine(VBSerializedComponent component)
    {
        foreach (var (name, lines) in component.OrderedRawProperties)
        {
            if (name.Equals("MultiLine", StringComparison.OrdinalIgnoreCase) && lines.Count > 0
                && VBLoader.ParseRawDouble(lines[0]) is { } mode)
                return mode != 0;
        }
        return false;
    }

    // Style can follow Text. Use the last readable assignment, as the property loop does for an enum.
    private static bool HasSavedDropdownListStyle(VBSerializedComponent component,
        IReadOnlyList<KeyValuePair<string, object>> assignments, bool hasDuplicateStyle)
    {
        for (var index = assignments.Count - 1; index >= 0; index--)
        {
            var (name, value) = assignments[index];
            if (!name.Equals("Style", StringComparison.OrdinalIgnoreCase))
                continue;
            var rawText = index < component.PropertyValueTexts.Count ? component.PropertyValueTexts[index].Value : null;
            if (!(hasDuplicateStyle && IsRefusedDuplicateWord(rawText)) && TryReadEnumValue(value, rawText, out var style))
                return style == (int)VBComboStyle.DropdownList;
        }
        return false;
    }

    private static bool TryReadEnumValue(object value, string? rawText, out int number)
    {
        if (value is int integer)
        {
            number = integer;
            return true;
        }
        number = 0;
        return value is string && TryReadShortRadixLiteral(rawText, allowOctal: true, out number);
    }

    // VB6 SP6 IDE load and save measurements, oracle PRs #6226, #6236 and #6244 (#6152, #6147).
    private static bool UsesMeasuredMissingSizes(VBSerializedComponent root) =>
        HasScaleWithoutOuterGeometry(root, VBScaleMode.Twip);

    // Oracle PR #6648 measured controls directly on a pixel form with a complete client rectangle.
    private static bool UsesMeasuredPixelControlSizes(VBSerializedComponent root, int readableClientLines) =>
        HasScaleWithoutOuterGeometry(root, VBScaleMode.Pixel)
        && AllClientLinesReadable(root, readableClientLines);

    private static bool AllClientLinesReadable(VBSerializedComponent root, int readableClientLines) =>
        root.OrderedRawProperties.Count(p => CanonicalPropertyName(p.Name, FormComponentClass.Instance)
            is "ClientLeft" or "ClientTop" or "ClientWidth" or "ClientHeight") == readableClientLines;

    // Oracle PRs #6648 and #6698 measured the control defaults with and without the client rectangle alongside the outer lines.
    private static bool UsesMeasuredOuterControlSizes(VBSerializedComponent root, bool hasCompleteClientRect, int readableClientLines)
    {
        if (!HasScale(root, VBScaleMode.Twip))
            return false;

        var outerLines = 0;
        var clientLines = 0;
        var clientSizeLines = 0;
        foreach (var (name, _) in root.OrderedRawProperties)
        {
            switch (CanonicalPropertyName(name, FormComponentClass.Instance))
            {
                case "Left" or "Top" or "Width" or "Height":
                    outerLines++;
                    break;
                case "ClientWidth" or "ClientHeight":
                    clientSizeLines++;
                    clientLines++;
                    break;
                case "ClientLeft" or "ClientTop":
                    clientLines++;
                    break;
            }
        }
        return outerLines == RootClientAxes.Count && clientLines == readableClientLines
            && (clientSizeLines == 0 || hasCompleteClientRect && clientLines == RootClientAxes.Count);
    }

    private static bool HasScaleWithoutOuterGeometry(VBSerializedComponent root, VBScaleMode scale, string rootType = "VB.Form") =>
        root.Type == rootType && HasScaleLines(root, scale)
        && !root.OrderedRawProperties.Any(p => CanonicalPropertyName(p.Name, FormComponentClass.Instance)
            is "Left" or "Top" or "Width" or "Height");

    // The scale VB6's IDE gives a container's controls (#7773, oracle PR #7779): twips with no ScaleMode line, or where the
    // only one can't be read, which a negative or fractional number and True can't; otherwise the last line's, a number
    // above VB6's own scales counting as a user scale. Null for what wasn't measured: a line it can't read beside others,
    // and a number above 100. With it, whether VB6 refuses the line that decides, though its IDE loads the form (#7791).
    private static (VBScaleMode? Scale, ScaleRefusal Refusal) DeclaredScale(VBSerializedComponent component)
    {
        var lines = component.OrderedRawProperties.Count(p => IsScaleMode(p.Name));
        VBScaleMode? last = VBScaleMode.Twip;
        var refusal = ScaleRefusal.None;
        var read = 0;
        foreach (var (key, value) in component.PropertyAssignments)
        {
            if (!IsScaleMode(key))
                continue;
            var isNumber = TryReadNumber(value, out var mode);
            if (!isNumber || mode < 0 || mode != Math.Truncate(mode))
                // Other texts, such as 3,5, weren't measured, so nothing is said of them and their line is kept (#7644).
                return lines == 1
                    ? (VBScaleMode.Twip, isNumber || value is string { Length: > 0 } text && char.IsLetter(text[0])
                        ? ScaleRefusal.Unreadable : ScaleRefusal.None)
                    : (null, ScaleRefusal.None);
            if (mode > 100)
                return (null, ScaleRefusal.None);
            refusal = mode > (int)VBScaleMode.Centimiter ? ScaleRefusal.NotSet : ScaleRefusal.None;
            last = refusal == ScaleRefusal.NotSet ? VBScaleMode.User : (VBScaleMode)(int)mode;
            read++;
        }
        return read == lines ? (last, refusal) : (lines == 1 ? VBScaleMode.Twip : null, ScaleRefusal.None);
    }

    private static bool IsScaleMode(string name) => name.Equals("ScaleMode", StringComparison.OrdinalIgnoreCase);

    // What VB6 logs of a ScaleMode it refuses: "could not be set" for a number it has no scale for, which it keeps, and "had
    // an invalid value" for one it can't read, whose line it drops (oracle PR #7779).
    private enum ScaleRefusal { None, NotSet, Unreadable }

    private static bool HasScale(VBSerializedComponent root, VBScaleMode scale) =>
        root.Type == "VB.Form" && HasScaleLines(root, scale);

    private static bool HasScaleLines(VBSerializedComponent root, VBScaleMode scale)
    {
        var scaleLines = root.OrderedRawProperties.Count(p => p.Name.Equals("ScaleMode", StringComparison.OrdinalIgnoreCase));
        return (scale == VBScaleMode.Twip || scaleLines > 0)
            && root.PropertyAssignments.Count(p => p.Key.Equals("ScaleMode", StringComparison.OrdinalIgnoreCase)
                && TryReadNumber(p.Value, out var mode) && mode == (int)scale) == scaleLines;
    }

    // Oracle PRs #6648, #6698 and #6712 measured this sizable, captioned frame at 96 DPI on a 1920 x 1200 screen.
    // Oracle PR #6748 measured the additional frames at two windows. The return value explains why a frame was not applied.
    private static string? ApplyMeasuredOuterClientRectangle(ComponentInstance instance, VBSerializedComponent root,
        Dictionary<string, double> outer, int readableClientLines, bool readableOrMissingBorderStyle,
        bool readableOrMissingCaption, bool hasMenu)
    {
        const string sizeLines = "these window size lines";
        if (hasMenu)
            return "a menu";
        if (root.PropertyAssignments.Any(p => p.Key.Equals("MDIChild", StringComparison.OrdinalIgnoreCase)
            && TryReadNumber(p.Value, out var child) && child != 0))
            return "an MDIChild line set to true";

        var clientWidthLines = root.OrderedRawProperties.Count(p => p.Name.Equals("ClientWidth", StringComparison.OrdinalIgnoreCase));
        var hasClientHeight = HasPropertyLine(root, "ClientHeight");
        if (hasClientHeight && clientWidthLines == 0)
            return "ClientHeight without ClientWidth";

        var style = instance.GetPropertyOrDefault(FormProperties.FormBorderStyleProperty);
        var titled = !string.IsNullOrEmpty(instance.GetPropertyOrDefault(VBProperties.CaptionProperty));
        var readableStyle = readableOrMissingBorderStyle
            && root.OrderedRawProperties.Count(p => p.Name.Equals("BorderStyle", StringComparison.OrdinalIgnoreCase)) <= 1;
        var controlBoxLines = root.OrderedRawProperties.Count(p => p.Name.Equals("ControlBox", StringComparison.OrdinalIgnoreCase));
        double controlBox = -1;
        var readableControlBox = controlBoxLines == 0 || controlBoxLines == 1
            && root.PropertyAssignments.Any(p => p.Key.Equals("ControlBox", StringComparison.OrdinalIgnoreCase)
                && TryReadNumber(p.Value, out controlBox));
        // #6229's captioned sizable frame is the same at any ControlBox (cb0), so only the other frames read it.
        var readableFrame = readableStyle && readableOrMissingCaption
            && (readableControlBox || titled && style == VBFormBorderStyle.Sizable);
        if (!hasClientHeight && clientWidthLines > 0 && !(readableFrame && titled && style == VBFormBorderStyle.Sizable))
            return "ClientWidth without ClientHeight in this frame";
        if (readableStyle && style != VBFormBorderStyle.Sizable)
        {
            if (readableOrMissingCaption && !titled)
                return $"BorderStyle = {(int)style} with no Caption";
            if (readableControlBox && controlBox == 0)
                return $"ControlBox = 0 with BorderStyle = {(int)style}";
        }
        var twips = HasScale(root, VBScaleMode.Twip);
        if (!twips && root.PropertyAssignments.Any(p =>
            p.Key.Equals("ScaleMode", StringComparison.OrdinalIgnoreCase) && TryReadNumber(p.Value, out var mode)
            && mode != (int)VBScaleMode.Twip))
            return "a ScaleMode other than twips";

        if (outer.Count != RootClientAxes.Count
            || root.OrderedRawProperties.Count(p => CanonicalPropertyName(p.Name, FormComponentClass.Instance)
                is "Left" or "Top" or "Width" or "Height") != RootClientAxes.Count
            || hasClientHeight || clientWidthLines > 1
            || !AllClientLinesReadable(root, readableClientLines)
            || !readableFrame || !twips)
            return sizeLines;

        (int Left, int Top, int Width, int Height)? frame = style switch
        {
            VBFormBorderStyle.Sizable when !titled && controlBox == 0 => (120, 120, 240, 240),
            VBFormBorderStyle.Sizable or VBFormBorderStyle.SizableToolWindow => (120, 465, 240, 585),
            VBFormBorderStyle.FixedSingle or VBFormBorderStyle.FixedDialog or VBFormBorderStyle.FixedToolWindow => (45, 390, 90, 435),
            VBFormBorderStyle.None => (0, 0, 0, 0),
            _ => null,
        };
        if (frame is not { } insets)
            return sizeLines;

        var left = outer["Left"];
        var top = outer["Top"];
        var width = outer["Width"];
        var height = outer["Height"];
        if (left < 0 || top < 0 || width is < 1800 or > 28800 || height is < 1200 or > 18000
            || outer.Values.Any(value => value != Math.Truncate(value)))
            return sizeLines;

        const int twipsPerPixel = 15;
        var leftEdge = Math.Round(left / twipsPerPixel);
        var topEdge = Math.Round(top / twipsPerPixel);
        var rightEdge = Math.Round((left + width) / twipsPerPixel);
        var bottomEdge = Math.Round((top + height) / twipsPerPixel);
        var clientLeft = leftEdge * twipsPerPixel + insets.Left;
        var clientTop = topEdge * twipsPerPixel + insets.Top;
        var clientWidth = (rightEdge - leftEdge) * twipsPerPixel - insets.Width;
        var clientHeight = (bottomEdge - topEdge) * twipsPerPixel - insets.Height;

        // Keep the source handling if the derived position would write a line the reader refuses.
        if ((float)clientLeft >= 2147483648f || (float)clientTop >= 2147483648f)
            return sizeLines;

        instance.SetProperty(VBProperties.LeftProperty, clientLeft / twipsPerPixel);
        instance.SetProperty(VBProperties.TopProperty, clientTop / twipsPerPixel);
        instance.SetProperty(VBProperties.WidthProperty, clientWidth / twipsPerPixel);
        instance.SetProperty(VBProperties.HeightProperty, clientHeight / twipsPerPixel);
        if (!titled)
            instance.SetProperty(OmitEmptyOuterFrameCaptionProperty, true);
        return null;
    }

    // VB6's 120, 465, 4560 and 3015 are a sizable frame's, with a title bar and no menu. Its other frames, a menu, and no
    // title bar (no caption and no control box) gave other values (oracle PR #6247), which keep the existing handling (#6229).
    private static bool HasMeasuredDefaultFrame(ComponentInstance root, VBSerializedComponent source) =>
        root.GetPropertyOrDefault(FormProperties.FormBorderStyleProperty) is VBFormBorderStyle.Sizable or VBFormBorderStyle.SizableToolWindow
        && !(string.IsNullOrEmpty(root.GetPropertyOrDefault(VBProperties.CaptionProperty))
            && source.PropertyAssignments.Any(p => p.Key.Equals("ControlBox", StringComparison.OrdinalIgnoreCase)
                && TryReadNumber(p.Value, out var controlBox) && controlBox == 0))
        && !source.SubComponents.Any(child => child.Type.Equals("VB.Menu", StringComparison.OrdinalIgnoreCase));

    private static ComponentBaseClass? ModelledClass(VBSerializedComponent serializedComponent,
        IReadOnlyDictionary<string, ComponentBaseClass>? extraComponents)
    {
        var known = componentsByTypeNames.TryGetValue(serializedComponent.Type, out var componentClass)
            || extraComponents != null && extraComponents.TryGetValue(serializedComponent.Type, out componentClass);
        // The designer carries Toolbar and MonthView blocks verbatim; the runtime reads their property bags.
        if (!known || componentClass is null || componentClass is Components.InBox.FlatScrollBarComponentClass && !Components.InBox.FlatScrollBarComponentClass.CanModel(serializedComponent)
            || componentClass is (Components.InBox.ToolbarComponentClass or Components.InBox.MonthViewComponentClass)
            && (extraComponents is null || !extraComponents.ContainsKey(serializedComponent.Type)
                || componentClass is Components.InBox.MonthViewComponentClass && serializedComponent.SubComponents.Count != 0
                || serializedComponent.Properties.Keys.Any(name => name.Equals("Index", StringComparison.OrdinalIgnoreCase))
                && (componentClass is not ToolbarComponentClass || !CanRunToolbarArrayElement(serializedComponent))))
            return null;
        return componentClass;
    }

    private static bool CanRunToolbarArrayElement(VBSerializedComponent component) =>
        component.SubComponents.Count == 0
        && component.PropertyAssignments.FindLast(p => p.Key.Equals("Align", StringComparison.OrdinalIgnoreCase)).Value is 1 or 2
        && component.PropertyAssignments.FindLast(p => p.Key.Equals("Index", StringComparison.OrdinalIgnoreCase)).Value is int;

    private static bool RunsWhenCarried(VBSerializedComponent component, string rootType,
        IReadOnlyDictionary<string, ComponentBaseClass>? extraComponents, bool directlyOnRoot, bool isMdiChild, AlignedControls aligned)
    {
        var holdsControls = component.SubComponents.Count != 0;
        var inArray = component.Properties.Keys.Any(name => name.Equals("Index", StringComparison.OrdinalIgnoreCase));
        if (inArray && component.Type.Equals(ToolbarComponentClass.Instance.VBTypeName, StringComparison.OrdinalIgnoreCase))
            return directlyOnRoot && rootType is ("VB.Form" or "VB.MDIForm") && CanRunToolbarArrayElement(component);
        if (!RunsWhenCarried(component.Type, holdsControls, inArray))
            return false;
        if (!holdsControls)
            return true;

        // F5 runs a held bar only when it's directly on the form or MDI form (VBLoader reads only the root's carried blocks).
        if (!directlyOnRoot)
            return false;

        var align = component.PropertyAssignments.Find(p => p.Key.Equals("Align", StringComparison.OrdinalIgnoreCase)).Value;
        // Align 2 is refused below. #7378's measured Align 0, 3 and 4 shapes run on ordinary forms.
        // Check the saved #7432 restrictions here (#7467). Buttons needing a second row or an Align 0 bar
        // shorter than its laid-out row still get their named refusal at F5.
        var canRunAtAlignment = align switch
        {
            null or 1 or 2 => true,
            int edge and (0 or 3 or 4) => rootType == "VB.Form" && !isMdiChild
                && CanRunSavedHeldToolbar(component, edge, aligned),
            _ => false,
        };
        return canRunAtAlignment
            && ToolbarComponentClass.CanHostControls(align as int?, rootType, holdsControls,
                Children(component, ToolbarComponentClass.Instance));

        IEnumerable<(IComponentClass? Class, IComponentClass? Container)> Children(
            VBSerializedComponent parent, ComponentBaseClass parentClass)
        {
            foreach (var child in parent.SubComponents)
            {
                var childClass = ModelledClass(child, extraComponents);
                if (childClass is null && RunsWhenCarried(child.Type, child.SubComponents.Count != 0, HasPropertyLine(child, "Index")))
                {
                    if (componentsByTypeNames.TryGetValue(child.Type, out var known) && known is ToolbarComponentClass or MonthViewComponentClass)
                        childClass = known;
                    else if (!child.PropertyAssignments.Any(p => p.Value is Dictionary<string, object>))
                        continue; // The carried readers create these controls from scalar property lines.
                }

                yield return (childClass, parentClass.IsContainer && childClass is not MenuComponentClass ? parentClass : null);
                if (childClass is not null)
                    foreach (var descendant in Children(child, childClass))
                        yield return descendant;
            }
        }
    }

    private static bool CanRunSavedHeldToolbar(VBSerializedComponent toolbar, int align, AlignedControls aligned)
    {
        object? Saved(string name) => toolbar.PropertyAssignments.FindLast(p => p.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value;
        if (Saved("Visible") is 0
            || Saved("Buttons") is not Dictionary<string, object> buttons
            || buttons.GetValueOrDefault("NumButtons") is not int count || count <= 0)
            return false;
        if (align == 0)
            return true;
        if (Saved("Style") is 1 || Saved("Wrappable") is 0 || aligned.AnyBut(toolbar))
            return false;

        for (var index = 1; index <= count; index++)
            if (buttons.GetValueOrDefault("Button" + index) is not Dictionary<string, object> button
                || button.GetValueOrDefault("Caption") is not (null or ""))
                return false;
        return true;
    }

    /// <summary>How often a form's aligned controls were looked for, for a test: once at most for each form read (#7932).</summary>
    internal int AlignedControlSearches { get; private set; }

    /// <summary>
    /// Whether a form holds a control aligned to an edge, beside the one that asks. Looked for once, when first asked: every
    /// held side Toolbar asks, and a form can hold thousands (#7932). The first two are enough to answer for any of them.
    /// </summary>
    private sealed class AlignedControls(VBSerializedComponent root, IReadOnlyDictionary<string, ComponentBaseClass>? extraComponents,
        Action searching)
    {
        private VBSerializedComponent[]? firstTwo;

        internal bool AnyBut(VBSerializedComponent asking)
        {
            if (firstTwo is null)
            {
                searching();
                firstTwo = [.. root.SubComponents.SelectMany(AndBelow).Where(HasAlignment).Take(2)];
            }
            return firstTwo.Any(control => control != asking);
        }

        // As deep as a form nests, which is cut to VB6's limit before this is asked.
        private static IEnumerable<VBSerializedComponent> AndBelow(VBSerializedComponent control) =>
            control.SubComponents.SelectMany(AndBelow).Prepend(control);

        private bool HasAlignment(VBSerializedComponent other)
        {
            if (other.Type.Equals(ToolbarComponentClass.Instance.VBTypeName, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var (name, lines) in other.OrderedRawProperties)
                    if (name.Equals("Align", StringComparison.OrdinalIgnoreCase) && lines.Count > 0
                        && VBLoader.RawNumberFromLine(lines[0]) is { } saved)
                        return saved != 0;
                return true; // The runtime reads an omitted Toolbar Align as 1.
            }
            if (ModelledClass(other, extraComponents) is { } known && known.Properties.Contains(VBProperties.AlignProperty))
            {
                var index = other.PropertyAssignments.FindLastIndex(p => p.Key.Equals("Align", StringComparison.OrdinalIgnoreCase));
                if (index < 0)
                    return VBProperties.AlignProperty.DefaultValue(known) != VBAlign.vbNone;
                if (TryReadEnumValue(other.PropertyAssignments[index].Value, other.PropertyValueTexts[index].Value, out var saved))
                    return saved != 0;
            }
            return other.OrderedRawProperties.Any(p => p.RawLines.Any(FormPictureBoxLayout.HasSavedAlignment));
        }
    }

    private static int CountLocalControls(VBSerializedComponent root,
        IReadOnlyDictionary<string, ComponentBaseClass>? extraComponents, bool isMdiChild, AlignedControls aligned)
    {
        // Reserve space for the reread definition's own controls before spending any ancestor's budget on placements.
        var count = 0;
        var pending = new Stack<(VBSerializedComponent Component, bool DirectlyOnRoot)>();
        pending.Push((root, false));
        while (pending.TryPop(out var item))
        {
            var (component, directlyOnRoot) = item;
            var componentClass = ModelledClass(component, extraComponents);
            if (componentClass is null)
            {
                if (RunsWhenCarried(component, root.Type, extraComponents, directlyOnRoot, isMdiChild, aligned))
                    count = UserControlExpansion.AddControls(count, 1);
                continue;
            }
            if (componentClass is not UserControlComponentClass)
                count = UserControlExpansion.AddControls(count, 1);
            foreach (var child in component.SubComponents)
                pending.Push((child, component == root));
        }
        return count;
    }

    internal static IEnumerable<string> PlacedProjectControlTypes(ParsedForm form, Func<string, bool> isProjectControl)
    {
        // Children of a carried block are carried with it. They do not make the file depend on another .ctl.
        var pending = new Stack<(VBSerializedComponent Control, int Level)>();
        PushChildren(form.Root, 1);
        while (pending.TryPop(out var item))
        {
            var (control, level) = item;
            if (componentsByTypeNames.ContainsKey(control.Type))
            {
                if (ModelledClass(control, null) is null or FormComponentClass)
                    continue;
            }
            else if (isProjectControl(control.Type))
            {
                yield return control.Type;
            }
            else
            {
                continue;
            }

            if (level < FormNesting.MaxControlLevel)
                PushChildren(control, level + 1);
        }

        void PushChildren(VBSerializedComponent parent, int level)
        {
            for (var i = parent.SubComponents.Count - 1; i >= 0; i--)
                pending.Push((parent.SubComponents[i], level));
        }
    }

    private static bool HasPropertyLine(VBSerializedComponent source, string name) =>
        source.OrderedRawProperties.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    // Oracle PR #7663 measured a ListBox with a saved Width and four controls with both size lines omitted (#6229).
    // The ListBox was plain: the loaded-height oracle leaves a flat or multi-select one unmeasured.
    private static bool HasMeasuredUserControlOmission(ComponentInstance instance, VBSerializedComponent source, bool readableWidth) =>
        !HasPropertyLine(source, "Height") && instance.BaseClass switch
        {
            ListBoxComponentClass => readableWidth && !HasPropertyLine(source, "Style")
                && !HasPropertyLine(source, "IntegralHeight") && !HasPropertyLine(source, "Columns")
                && !HasPropertyLine(source, "Appearance") && !HasPropertyLine(source, "MultiSelect"),
            ComboBoxComponentClass => ComboBoxComponentClass.IsDropdownList(instance) && !HasPropertyLine(source, "Width"),
            CommandButtonComponentClass or TextBoxComponentClass or LabelComponentClass => !HasPropertyLine(source, "Width"),
            _ => false,
        };

    private static void ApplyMissingControlSize(ComponentInstance instance, VBSerializedComponent source, bool recoveredHeight,
        bool useSingleFilesystemListMissingSize, bool onUserControl, bool directlyOnTwipsForm)
    {
        // Sizes in a loaded .frm are twips even inside a pixel PictureBox (#6226).
        (double? Width, double? Height)? defaults = instance.BaseClass switch
        {
            CommandButtonComponentClass or TextBoxComponentClass or FrameComponentClass or LabelComponentClass
                or CheckBoxComponentClass or OptionButtonComponentClass or PictureBoxComponentClass
                or ImageComponentClass or ShapeComponentClass => (1200, 480),
            // A checkbox ListBox (Style 1) held other heights (oracle PR #6247); it keeps the existing handling (#6229).
            ListBoxComponentClass when (VBLoader.RawNumber(instance, "Style") ?? 0) == 0 => (1200,
                VBLoader.RawDouble(instance, "IntegralHeight") == 0 ? 480
                    : ListBoxRowHeights.DefaultHeightTwips(instance.GetPropertyOrDefault(VBProperties.FontProperty), forControlsAdd: false)),
            ComboBoxComponentClass when instance.GetPropertyOrDefault(VBProperties.ComboStyleProperty) == VBComboStyle.DropdownCombo => (1200, 315),
            ComboBoxComponentClass when instance.GetPropertyOrDefault(VBProperties.ComboStyleProperty) == VBComboStyle.SimpleCombo => (1200, null),
            // Oracle PR #6628 (corrected in #6644) measured an omitted Dropdown List Height and both file-system dimensions omitted.
            ComboBoxComponentClass when ComboBoxComponentClass.IsDropdownList(instance) && UsesMeasuredDefaultControlFont(instance) => (onUserControl ? 1200 : null, 315),
            DriveListBoxComponentClass or DirListBoxComponentClass or FileListBoxComponentClass
                when UsesMeasuredDefaultControlFont(instance)
                && (useSingleFilesystemListMissingSize || !HasPropertyLine(source, "Width") && !HasPropertyLine(source, "Height")) => (1200, 480),
            HScrollBarComponentClass => (1275, 255),
            VScrollBarComponentClass => (255, 1275),
            // In oracle PR #7663 the placement's extents and the .ctl's client size did not supply either dimension.
            UserControlComponentClass userControl when directlyOnTwipsForm && !userControl.Setting("InvisibleAtRuntime")
                && !HasPropertyLine(source, "Width") && !HasPropertyLine(source, "Height") => (3000, 1125),
            _ => null,
        };
        if (defaults is not { } size)
            return;
        if (size.Width is { } width && !HasPropertyLine(source, "Width"))
            instance.SetProperty(VBProperties.WidthProperty, width * TwipsToPixels);
        if (size.Height is { } height && (recoveredHeight || !HasPropertyLine(source, "Height")))
            instance.SetProperty(VBProperties.HeightProperty, height * TwipsToPixels);
    }

    private static bool UsesMeasuredDefaultControlFont(ComponentInstance instance) =>
        instance.GetPropertyOrDefault(VBProperties.FontProperty) is { Weight: VBFont.NormalWeight, Italic: false } font
        && string.Equals(font.FontFamilyName, VBFont.Default.FontFamilyName, StringComparison.OrdinalIgnoreCase)
        && font.Size == VBFont.Default.Size;

    /// <summary>
    /// Property names this component does not need preserving verbatim, because the model already carries
    /// them. <paramref name="includeFormLevelNames"/> adds <see cref="SpecialCasedPropertyNames"/>, every
    /// member of which is meaningful only on the designer root: the Client* aliases, LockControls, and the
    /// Scale* pair the writer regenerates from the form's own size. On a container those same names are
    /// content, and claiming to know them is what silently dropped them.
    /// </summary>
    private static HashSet<string> BuildKnownPropertyNames(ComponentBaseClass componentClass, bool includeFormLevelNames)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in componentClass.Properties)
            names.Add(prop.Name);
        if (includeFormLevelNames)
            names.UnionWith(SpecialCasedPropertyNames);
        return names;
    }

    /// <summary>The names the loop special-cases, each in the spelling it compares against.</summary>
    private static readonly string[] SpecialCaseSpellings =
    [
        "ClientLeft", "ClientTop", "ClientWidth", "ClientHeight", "Left", "Top", "Width", "Height",
        "ScaleMode", "ScaleHeight", "ScaleWidth", "LockControls",
    ];

    /// <summary>
    /// A property name as the model spells it: a special-cased name first, then one of this component's
    /// properties, and otherwise as written, so an unknown name is preserved exactly.
    /// </summary>
    private static string CanonicalPropertyName(string name, ComponentBaseClass componentClass)
    {
        foreach (var spelling in SpecialCaseSpellings)
        {
            if (string.Equals(name, spelling, StringComparison.OrdinalIgnoreCase))
                return spelling;
        }
        return componentClass.PropertiesByName.TryGetValue(name, out var property) ? property.Name : name;
    }

    private static bool IsRefusedDuplicateWord(string? rawText)
    {
        var word = rawText.AsSpan();
        var comment = word.IndexOf('\'');
        if (comment >= 0)
            word = word[..comment].TrimEnd();
        return word.Equals("True", StringComparison.OrdinalIgnoreCase)
            || word.Equals("False", StringComparison.OrdinalIgnoreCase)
            || word.Equals("NaN", StringComparison.OrdinalIgnoreCase)
            || word.Equals("Infinity", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsNonFiniteNumber(string text)
    {
        var number = text.AsSpan();
        if (number.EndsWith("&"))
            number = number[..^1];
        return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            && !double.IsFinite(value);
    }

    private static bool TryReadShortRadixLiteral(string? text, bool allowOctal, out int value)
    {
        value = 0;
        var literal = text.AsSpan();
        var isHex = literal.StartsWith("&H", StringComparison.OrdinalIgnoreCase);
        if (!isHex && !(allowOctal && literal.StartsWith("&O", StringComparison.OrdinalIgnoreCase)))
            return false;

        var digits = literal[2..];
        if (digits.EndsWith("&"))
            digits = digits[..^1];
        if (digits.IsEmpty || digits.Length > (isHex ? 4 : 6))
            return false;

        foreach (var digit in digits)
        {
            if (isHex ? !char.IsAsciiHexDigit(digit) : digit is < '0' or > '7')
                return false;
            value = value * (isHex ? 16 : 8) +
                (char.IsAsciiDigit(digit) ? digit - '0' : char.ToUpperInvariant(digit) - 'A' + 10);
        }
        // #4988: the sign above this range depends on the VB6 property type and is unmeasured here.
        return value <= short.MaxValue;
    }

    // What a control's Left holds, once VB6's reading of its text is known: a number for a text that only starts with one, and the
    // text itself for a number too big for a Single, which is refused as unreadable. Where the container's whole twips aren't
    // measured the text stays too, since a save would then write the number in its place.
    private static object ReadLeft(object value, string? rawText, VBScaleMode? scale, bool measuredScale) => value switch
    {
        double number when float.IsInfinity((float)number) => rawText ?? value,
        string text when rawText is [not '"', ..] && FrmNumber.TryReadStart(text, out var start)
            && WholePositionTwips(start, scale, measuredScale) is not null => start,
        _ => value,
    };

    // The container's scale decides how a fractional .frm position becomes whole twips: a twips one rounds, and any other
    // truncates toward zero (#4988, oracle PR #5161; #7707, oracle PRs #7749 and #7755 for every scale).
    // A container whose ScaleMode lines weren't measured (DeclaredScale) keeps what was done before.
    private static double? WholePositionTwips(double twips, VBScaleMode? scale, bool measuredScale)
    {
        var truncated = Math.Truncate(twips);
        if (scale == VBScaleMode.Twip)
            return twips == truncated ? twips : Math.Round((float)twips, MidpointRounding.ToEven);

        // The value becomes a Single first, so 652.99999 is 653 and 121.99999 is 121 (#7773, oracle PR #7779).
        if (measuredScale && scale is not null)
            return twips == truncated ? twips : Math.Truncate((float)twips);

        if (scale is VBScaleMode.Pixel or VBScaleMode.User
            && (twips == truncated || Math.Truncate((float)twips) == truncated))
            return truncated;

        return null;
    }

    /// <summary>
    /// A .frm's numeric property values arrive as <c>int</c> or <c>double</c> depending on whether the
    /// literal had a decimal point — <c>ClientWidth = 6030</c> against <c>ScaleWidth = 5380.766</c> — so
    /// anything reading one before it knows the target property's CLR type has to accept both.
    /// </summary>
    private static bool TryReadNumber(object? value, out double number)
    {
        switch (value)
        {
            case int i: number = i; return true;
            case float f: number = f; return true;
            case double d: number = d; return true;
            default: number = 0; return false;
        }
    }

    /// <summary>
    /// Adds the companion records <paramref name="lines"/> cite to <paramref name="records"/>, keyed by the offset
    /// each cites. False when one of them is not in the companion, or there is no companion.
    /// </summary>
    private static bool AddCitedRecords(
        IEnumerable<string> lines, IReadOnlyDictionary<int, byte[]>? frxBlobs, Dictionary<int, byte[]> records)
    {
        var resolved = true;
        foreach (var line in lines)
        {
            if (FrxDeserializer.CitationInDesignerLine(line) is not { } citation)
                continue;
            if (frxBlobs is not null && frxBlobs.TryGetValue(citation.Offset, out var record))
                records[citation.Offset] = record;
            else
                resolved = false;
        }
        return resolved;
    }

    /// <summary>
    /// The block an unmodelled control was read from, with the records its lines cite added to
    /// <paramref name="records"/>. When one of them is not in the companion, the property citing it is left out and
    /// <paramref name="resolved"/> is cleared.
    /// </summary>
    private static List<string> ReconstructRawSubtree(VBSerializedComponent component, int indentLevel,
        IReadOnlyDictionary<int, byte[]>? frxBlobs, Dictionary<int, byte[]> records, ref bool resolved)
    {
        var indent = new string(' ', indentLevel * 3);
        var lines = new List<string>();
        // Trailing space, as VB6 writes it. This line is REGENERATED rather than preserved — the block's
        // property lines are replayed verbatim but its Begin and End are rebuilt at the right indent — so
        // it is the one part of an unmodelled subtree that has to reproduce VB6's formatting itself.
        lines.Add($"{indent}Begin {component.Type} {component.Name} ");

        foreach (var (_, rawLines) in component.OrderedRawProperties)
        {
            // A record it cites is not in the companion. Dropped, as a carried property is, so nothing in the model
            // cites a record it does not hold; the form is held read-only.
            if (!AddCitedRecords(rawLines, frxBlobs, records))
            {
                resolved = false;
                continue;
            }
            lines.AddRange(rawLines);
        }

        foreach (var sub in component.SubComponents)
            lines.AddRange(ReconstructRawSubtree(sub, indentLevel + 1, frxBlobs, records, ref resolved));

        lines.Add($"{indent}End");
        return lines;
    }
}
