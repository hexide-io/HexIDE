using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using HexIDE.IDE;
using HexIDE.Language;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.ProjectElements;

namespace HexIDE.Runtime.Serialization;

public class FormSerializer
{
    // Half of the third decimal, the last VB6 writes, and room for the division's own error.
    private const double ScaleTolerance = 0.0005 + 1e-9;

    private sealed record RepeatedNameSource(string Designer, string RenderedDesigner,
        byte[]? RenderedCompanion, string? CompanionName, IReadOnlyList<byte[]>? CompanionRecords);

    private static readonly PropertyClass<RepeatedNameSource?> RepeatedNameSourceProperty =
        new("(RepeatedNameSource)", "The unchanged source of a form that loaded with repeated control names.", PropertyCategory.Internal);

    internal bool RememberRepeatedNameSource(FormDefinition form, string designer,
        IReadOnlyDictionary<int, byte[]>? records)
    {
        var fileName = form.Name + ".frm";
        string? companionName = null;
        var offsets = FrxDeserializer.CitedOffsets(designer).Distinct().Order().ToArray();
        List<byte[]>? companion = null;
        if (offsets.Length > 0)
        {
            // Only carry the original citations if the retained records reproduce the whole companion.
            if (records is null)
                return false;
            companion = [];
            var end = 0L;
            foreach (var offset in offsets)
            {
                if (offset != end || !records.TryGetValue(offset, out var record))
                    return false;
                companion.Add(record);
                end += record.Length;
            }
            foreach (var line in SourceLines.Split(designer))
                if (FrxDeserializer.Citation(line) is { } citation)
                {
                    var name = line[(citation.Start + 1)..line.IndexOf('"', citation.Start + 1)];
                    if (companionName is not null && !name.Equals(companionName, StringComparison.OrdinalIgnoreCase))
                        return false;
                    companionName = name;
                }
            if (companionName is null || !companionName.EndsWith(".frx", StringComparison.OrdinalIgnoreCase)
                || companionName.AsSpan().ContainsAny('/', '\\', ':'))
                return false;
            fileName = companionName[..^4] + ".frm";
        }
        // Compare future renders with the loaded model so a repair uses the normal writer (#8003).
        var (rendered, renderedCompanion) = SerializeCore(form, "", fileName);
        form.Components[0].SetProperty(RepeatedNameSourceProperty,
            new RepeatedNameSource(designer, rendered, renderedCompanion, companionName, companion));
        return true;
    }

    private (string frmText, byte[]? frxContent) SerializeWithLoadedSource(FormDefinition form, string code, string fileName)
    {
        var (text, companion) = SerializeCore(form, code, fileName);
        if (form.Components[0].GetPropertyOrDefault(RepeatedNameSourceProperty) is not { } source
            || (code.Length > 0 || form.Code.Length > 0) && !source.Designer.EndsWith('\r') && !source.Designer.EndsWith('\n')
            || source.CompanionName is not null && !source.CompanionName.Equals(
                System.IO.Path.ChangeExtension(fileName, ".frx"), StringComparison.OrdinalIgnoreCase)
            || !text.AsSpan(0, text.Length - code.Length).SequenceEqual(source.RenderedDesigner)
            || (companion is null) != (source.RenderedCompanion is null)
            || !companion.AsSpan().SequenceEqual(source.RenderedCompanion))
            return (text, companion);

        return (source.Designer + code, source.CompanionRecords?.SelectMany(record => record).ToArray());
    }

    /// <summary>
    /// Serializes a form to .frm text and optional .frx binary content.
    /// <paramref name="formFileName"/> is the base file name (e.g. "Form1.frm") used to build .frx references.
    /// </summary>
    public (string frmText, byte[]? frxContent) Serialize(FormDefinition element, string formFileName)
        => SerializeWithLoadedSource(element, element.Code, formFileName);

    /// <summary>
    /// Serializes a UserControl FormPart with explicit code (e.g. module.Code) to .ctl text.
    /// Use this overload when the code lives in a ModuleDefinition rather than the FormDefinition.
    /// </summary>
    public (string frmText, byte[]? frxContent) Serialize(FormDefinition element, string code, string formFileName)
        => SerializeWithLoadedSource(element, code, formFileName);

    /// <summary>
    /// The designer half alone: the first line through the root <c>End</c> inclusive, and nothing after it.
    /// </summary>
    /// <remarks>
    /// <b>The same render the save makes, stopped before the code.</b> The code body is the serializer's
    /// last write and goes out verbatim with no separator in front of it, so a render given no code IS the
    /// designer half — which is also exactly the span <c>FormDeserializer</c> hands to
    /// <c>FormDefinition.DesignerText</c> when it reads a file. <c>DesignerHalfIsTheRenderMinusTheCode</c>
    /// pins that, because a separator added here later would silently move the split everywhere.
    ///
    /// <para>
    /// Used to refresh the header the code window shows in front of a form's code after a committed
    /// designer change (hexide-io/HexIDE#273 task 3.3). It carries no fidelity check of its own — neither
    /// does <see cref="Serialize(FormDefinition, string)"/>, which is why <c>SerializeFormToFile</c> gates
    /// on <c>CanSaveFaithfully</c> before calling it, and why the refresh gates on the same thing.
    /// </para>
    /// </remarks>
    public string SerializeDesignerText(FormDefinition element, string formFileName)
        => SerializeWithLoadedSource(element, "", formFileName).frmText;

    internal IReadOnlyList<string> UnwritableQuotedProperties(FormDefinition element, string formFileName)
    {
        var places = new List<string>();
        SerializeCore(element, "", formFileName, places);
        return places;
    }

    private (string frmText, byte[]? frxContent) SerializeCore(FormDefinition element, string code, string formFileName,
        List<string>? unwritableQuotedProperties = null)
    {
        // Every citation goes out as a placeholder, and the companion is laid out from the finished text, in the
        // order it cites its records (#60). Collecting the records up front instead had to repeat the order the
        // text is written in, and once got two of them the wrong way round: see CompanionCitations.
        var citations = new CompanionCitations();

        var sourceExt = System.IO.Path.GetExtension(formFileName).ToLowerInvariant();
        var companionExt = sourceExt switch { ".ctl" => ".ctx", ".pag" => ".pgx", _ => ".frx" };
        var frxName = System.IO.Path.ChangeExtension(formFileName, companionExt);
        // No MDI designer edits in this slice: preserve its header, including unmodelled properties (#5313).
        if (element.RootVBTypeName == "VB.MDIForm"
            && element.Components[0].GetPropertyOrDefault(MDIFormRootClass.Source) is { } mdiSource)
        {
            // The code window adopts each save's header; the read's header must keep the read's record map.
            var mdiHeader = mdiSource.Header;
            if (element.Name != mdiSource.Name)
                mdiHeader = System.Text.RegularExpressions.Regex.Replace(mdiHeader,
                    @"(?im)^([ \t]*Begin[ \t]+VB\.MDIForm[ \t]+)\S+",
                    line => line.Groups[1].Value + element.Name);
            var citedHeader = System.Text.RegularExpressions.Regex.Replace(mdiHeader, @"[^\r\n]+",
                line => citations.Cite(line.Value, mdiSource.Records));
            var (header, companion) = citations.Resolve(citedHeader, frxName);
            return (header + code, companion);
        }

        VbFrmFormatSerializer vb = new VbFrmFormatSerializer { UnwritableQuotedProperties = unwritableQuotedProperties };

        var textEncoding = element.TextEncoding;
        // Latin-1 is the byte-for-byte fallback. On reopen the reader has no ANSI code page for its records.
        var companionEncoding = textEncoding.CodePage == Vb6TextEncoding.Latin1.CodePage ? null : textEncoding;
        byte[]? EncodeTextRecord(string text, bool multiLine)
        {
            try
            {
                return TextBoxTextPersistence.Encode(text, multiLine, companionEncoding);
            }
            catch (EncoderFallbackException cause)
            {
                // A preview or dirty check still needs a render. Ordinary quoted text is checked when the
                // form text is encoded for save. A line break would hit the quoted-text guard first.
                if (unwritableQuotedProperties is not null && text.AsSpan().ContainsAny('\r', '\n'))
                    throw new SourceEncodingRefusal(element.Name, textEncoding, cause, text);
                return null;
            }
        }

        var form = element.Components.Single(x => x.BaseClass is FormComponentClass);
        var isForm = element.RootVBTypeName == "VB.Form";
        VBFont? formFont = isForm ? form.GetPropertyOrDefault(VBProperties.FontProperty) : null;

        // OCX declarations sit between VERSION and the root Begin. Re-emitted verbatim so a project
        // depending on a control HexIDE cannot host is not corrupted by a save.
        foreach (var headerLine in element.HeaderLines)
            vb.WriteVerbatimLine(headerLine);

        vb.Begin(element.RootVBTypeName, form.GetPropertyOrDefault(VBProperties.NameProperty)!);

        // One sorted block for the root, spanning all three sources of its properties. They used to be
        // written in the order they appear here, which is the order of three unrelated lists rather than
        // any order VB6 has ever produced.
        vb.BeginSortedProperties();
        WriteAllProperties(vb, form, citations, EncodeTextRecord, isFormRoot: isForm);
        if (element.LockControls)
            vb.WriteProperty("LockControls", typeof(bool), true, LoadedComment(form, "LockControls", true));
        WriteFormMeasurements(vb, form, element.OuterRect, element, isForm);
        vb.EndSortedProperties();

        // Its lines as they were read, but for any citation of the companion, which follows its record.
        void WriteVerbatimBlock(ComponentInstance.PreservedSubtree block)
        {
            foreach (var line in block.Text.Split(["\r\n", "\n"], StringSplitOptions.None))
                vb.WriteVerbatimLine(citations.Cite(line, block.Records));
        }

        // Modelled children and preserved verbatim blocks, interleaved at the position each block holds:
        // where it was read, or where the designer has since moved a control past it (#1498). Position among
        // siblings is z-order, so writing every preserved block at the end reorders the form even when it
        // reproduces the block itself byte for byte.
        void WriteChildren(ComponentInstance container, IReadOnlyList<ComponentInstance> children)
        {
            // #1631: VB6 saves windowless siblings last, keeping their relative order.
            if (children.Any(c => c.BaseClass is UserControlComponentClass))
                children = OrderControlsAroundMenus(children, c => c.BaseClass is UserControlComponentClass uc
                    ? uc.Setting("Windowless") : c.BaseClass is ComponentBaseClass { IsWindowless: true });
            else if (container.PreservedChildSubtrees.Count == 0)
            {
                // #1517 / oracle PR #4518. Rendering uses the saved plane order even before a designer opens,
                // so the load-time render baseline stays clean when that designer later flushes its order.
                // Nonvisual controls count as windowed (#6536, oracle PR #6538), as in FormEditViewModel.DrawOrder.
                // Menus keep their slots. Carried blocks retain their ordinal-based placement.
                children = OrderControlsAroundMenus(children, c => c.BaseClass is IDesignerComponent { IsWindowless: true });
            }
            var preserved = container.PreservedChildSubtrees;
            var before = CarriedOrder.ChildrenBefore(children.Count, preserved);
            var preservedIndex = 0;
            for (var childIndex = 0; childIndex <= children.Count; childIndex++)
            {
                while (preservedIndex < preserved.Count && before[preservedIndex] <= childIndex)
                    WriteVerbatimBlock(preserved[preservedIndex++]);
                if (childIndex < children.Count)
                    WriteComponentTree(children[childIndex], container.BaseClass is MenuComponentClass);
            }
        }

        // Nothing in the model may be written twice, and nothing may be walked twice. The containment
        // mutator refuses a cycle, so reaching one here means the model was corrupted some other way — and
        // the two ways this recursion fails without the check are both bad: a cycle every member of which
        // is claimed by a parent silently vanishes from the output, producing a plausible-looking .frm with
        // controls missing, and a cycle below an unclaimed root recurses until the stack ends, which is a
        // StackOverflowException .NET cannot catch — the process dies mid-save.
        var written = new HashSet<ComponentInstance>();

        // Begin/End maintain the indent level themselves, so recursing here is all the nesting needs:
        // VB6's three-space step per level falls out of it.
        void WriteComponentTree(ComponentInstance component, bool isSubMenu)
        {
            if (!written.Add(component))
                throw new InvalidOperationException(
                    $"Component '{component.GetPropertyOrDefault(VBProperties.NameProperty)}' is reachable "
                  + "more than once while writing the form — the containment tree is cyclic or has a "
                  + "component claimed by two parents. Refusing to write a corrupted .frm.");

            var inBox = component.BaseClass as InBoxComponentClass;
            vb.Begin(inBox?.TypeNameOf(component) ?? component.VBTypeName, component.GetPropertyOrDefault(VBProperties.NameProperty)!,
                unwritableQuotedProperties is null ? null : PropertyText.AddressedName(component));
            vb.BeginSortedProperties();
            WriteAllProperties(vb, component, citations, EncodeTextRecord, isSubMenu, formFont: formFont);
            vb.EndSortedProperties();
            if (component.BaseClass is RichTextBoxComponentClass)
                RichTextBoxPersistence.Write(vb, component, citations);
            else if (inBox is not null)
                WriteOwnProperties(vb, component, inBox, citations, formFont);
            // A project UserControl's own properties follow its extents, in the order the file had them (#5844).
            foreach (var raw in UserControlOwnRun(component))
                WriteCarriedProperty(vb, raw, citations);
            if (component.BaseClass is TreeViewComponentClass)
                TreeViewPersistence.Write(vb, component, citations);
            WriteChildren(component, ChildrenOf(component));
            vb.End();
        }

        WriteChildren(form, RootChildren(element.Components, form));

        // The other half of the cycle guard, and the half that matters more. A component claimed by a
        // parent that is itself never reached — the shape a cycle makes — is not written twice, it is not
        // written AT ALL: the root loop skips it as claimed, and nothing else ever asks for it. That
        // produces a valid-looking .frm with controls missing from it, which is the worst outcome in the
        // taxonomy: a save that appears to have worked.
        var unwritten = element.Components.Where(c => c != form && !written.Contains(c)).ToList();
        if (unwritten.Count > 0)
            throw new InvalidOperationException(
                "These components are in the form but no parent wrote them, so the containment tree is "
              + "cyclic or disconnected: "
              + string.Join(", ", unwritten.Select(c => c.GetPropertyOrDefault(VBProperties.NameProperty)))
              + ". Refusing to write a .frm with controls silently missing from it.");

        vb.End();

        // Resolved before the code goes after it, so nothing in the code can be read as a placeholder.
        var (designer, frxContent) = citations.Resolve(vb.GetOutput(), frxName, vb.QuotedNulOffsets);
        return (designer + code, frxContent);
    }

    private static List<ComponentInstance> OrderControlsAroundMenus(IReadOnlyList<ComponentInstance> children,
        Func<ComponentInstance, bool> isWindowless)
    {
        var controls = children.Where(c => c.BaseClass is not MenuComponentClass)
            .OrderBy(isWindowless).ToArray();
        var at = 0;
        return children.Select(c => c.BaseClass is MenuComponentClass ? c : controls[at++]).ToList();
    }

    // A menu nests through SubItems, a control through ContainedControls. One helper, so the writer has
    // a single notion of "this component's children" without the two mechanisms being merged: probing
    // SubItems on every component regardless of class is what would make a Frame writable as a menu
    // item the moment anything populated that property on it.
    private static IReadOnlyList<ComponentInstance> ChildrenOf(ComponentInstance component)
    {
        if (component.BaseClass is not MenuComponentClass)
            return component.ContainedControls;
        if (component.GetPropertyOrDefault(MenuComponentClass.SubItemsProperty) is { } subItems)
            return subItems;
        return [];
    }

    /// <summary>
    /// The children the root's block holds, in the order they are written: every component no other component claims
    /// as a child, in the order the list holds them. The designer places carried blocks among these (#1498), so it asks
    /// here rather than working them out again.
    /// </summary>
    /// <remarks>
    /// A component some other component claims as a child is written by that parent, not from the flat list,
    /// otherwise every nested component appears twice, once in the tree and once as a sibling. The root is excluded
    /// from the claim on purpose: its own children come from the flat list rather than from its ContainedControls,
    /// so a form the designer built, where nothing has recorded a containment link yet, still writes its controls
    /// instead of writing none of them.
    /// </remarks>
    public static IReadOnlyList<ComponentInstance> RootChildren(IReadOnlyList<ComponentInstance> components, ComponentInstance root)
    {
        var claimedByAParent = new HashSet<ComponentInstance>();
        foreach (var component in components)
        {
            if (component == root)
                continue;
            foreach (var child in ChildrenOf(component))
                claimedByAParent.Add(child);
        }
        return components.Where(component => component != root && !claimedByAParent.Contains(component)).ToList();
    }

    /// <summary>
    /// Pixels back to twips, rounded.
    ///
    /// The inbound conversion divides by 15, which is not exactly representable in binary floating point:
    /// 6684 twips becomes 445.6 px, and 445.6 × 15 comes back as 6683.999999999999. Written verbatim that
    /// is both ugly and unstable — the value loses another ULP on every subsequent save, so the file never
    /// reaches a fixed point and source control never quiets down.
    ///
    /// Rounding at the write boundary fixes both without pretending the value is an integer. VB6 does
    /// write genuinely fractional twips (About Dialog.frm: <c>ScaleWidth = 5380.766</c>), and six decimal
    /// places is far finer than a twip — 1/1440 inch — will ever need, so those survive unchanged.
    ///
    /// The deeper fix is to store twips natively and convert only for layout, which would make the
    /// conversion lossless rather than merely tidy. That touches the runtime window sizing and the
    /// designer, so it is deliberately not done here.
    /// </summary>
    private static double ToTwips(double pixels) =>
        Math.Round(pixels * VBScaleModeExtensions.PixelToTwips, 6);

    /// <summary>
    /// The designer root's geometry — both rectangles of it, which is why nothing else may write the
    /// root's Left/Top/Width/Height.
    ///
    /// The model holds the CLIENT rectangle. <paramref name="outerRect"/> carries the offset to the outer
    /// window rectangle for a form whose file declared one, and is null for the nineteen-in-twenty-two
    /// that did not. Writing an outer rectangle for those would be inventing geometry the author never
    /// recorded; deriving one would mean claiming to know a window frame that belongs to whichever
    /// machine next opens the form.
    /// </summary>
    private void WriteFormMeasurements(VbFrmFormatSerializer vb, ComponentInstance form,
        RootOuterRect? outerRect, FormDefinition element, bool isForm)
    {
        // ScaleWidth/ScaleHeight are in ScaleMode's units, not in twips. Deriving from the client
        // rectangle is what keeps them right across a resize, and it reproduces twenty of VB6's own
        // twenty-two designer files exactly. The other two declare ScaleMode = 0 'User, where the pair
        // is a coordinate system the developer chose. VB6 keeps those values while the client is unchanged.
        // On resize it scales each changed axis in proportion to the client, keeping the unit's size (#6434, measured in
        // a-forms-width-and-height-when-its-scalemode-is-pixel-or-user.md).
        var scale = element.Scale;
        var held = element.HeldOuterLines;
        var scaleMode = (VBScaleMode)(scale?.Mode ?? (int)VBScaleMode.Twip);
        var isUserScale = scaleMode == VBScaleMode.User;
        var (horizontalTwipsPerUnit, verticalTwipsPerUnit) = scaleMode.TwipsPerUnit();
        var loadedClientSize = form.GetPropertyOrDefault(FormDeserializer.LoadedClientSizeProperty);

        bool WriteClient(PropertyClass<double> axis, string? outerLine) =>
            outerLine is null || !element.IsOuterAxisUntouched(axis);

        if (WriteClient(VBProperties.WidthProperty, held.Width) && form.TryGetProperty(VBProperties.WidthProperty, out var width))
            WriteClientSize(VBProperties.WidthProperty, width, horizontalTwipsPerUnit, scale?.Width, loadedClientSize.Width);
        else if (held.ScaleWidth is { } scaleWidth)
            vb.WriteVerbatimProperty("ScaleWidth", [scaleWidth]);
        if (WriteClient(VBProperties.HeightProperty, held.Height) && form.TryGetProperty(VBProperties.HeightProperty, out var height))
            WriteClientSize(VBProperties.HeightProperty, height, verticalTwipsPerUnit, scale?.Height, loadedClientSize.Height);
        else if (held.ScaleHeight is { } scaleHeight)
            vb.WriteVerbatimProperty("ScaleHeight", [scaleHeight]);
        if (WriteClient(VBProperties.TopProperty, held.Top) && form.TryGetProperty(VBProperties.TopProperty, out var top))
        {
            WriteClientPosition("ClientTop", top);
        }
        if (WriteClient(VBProperties.LeftProperty, held.Left) && form.TryGetProperty(VBProperties.LeftProperty, out var left))
        {
            WriteClientPosition("ClientLeft", left);
        }

        bool IsTypedSize(PropertyClass property, double pixels) =>
            isForm && FormComponentClass.TypedSizeProperty(property) is { } typedSize
            && form.GetPropertyOrDefault(typedSize) == pixels;

        void WriteClientSize(PropertyClass<double> property, double pixels, double twipsPerUnit,
            double? declaredScale, double? loadedClientTwips)
        {
            var twips = ToTwips(IsTypedSize(property, pixels) ? Math.Round(pixels) : pixels);
            if (isForm)
                WritePosition(vb, "Client" + property.Name, property.PropertyType, twips);
            else
                vb.WriteProperty("Client" + property.Name, property.PropertyType, twips);
            // The file's number stands while it says this client's size to the three decimals VB6 writes: 2.094 inches is
            // 3015 twips, and writing 2.09375 changed a form nobody edited. A new number gets VB6's three decimals, a tie
            // rounding up (#7769, oracle PR #7779). The inner rounding drops the division's error, which would hide a tie.
            var derivedScale = twips / twipsPerUnit;
            var scaleSize = declaredScale is { } declared && (isUserScale || Math.Abs(declared - derivedScale) <= ScaleTolerance)
                ? declared
                : scaleMode is VBScaleMode.Twip or VBScaleMode.User
                    ? Math.Round(derivedScale, 6)
                    : Math.Round(Math.Round(derivedScale, 9), 3, MidpointRounding.AwayFromZero);
            if (isUserScale && declaredScale.HasValue && loadedClientTwips is { } loaded && loaded != 0
                && twips != loaded && pixels != loaded * FormDeserializer.TwipsToPixels)
            {
                var resizedScale = scaleSize * (twips / loaded);
                if (double.IsFinite(resizedScale))
                {
                    // Round the value while leaving the existing number writer to choose its spelling.
                    var culture = CultureInfo.InvariantCulture;
                    scaleSize = double.Parse(resizedScale.ToString("G6", culture), culture);
                }
            }
            vb.WriteProperty("Scale" + property.Name, property.PropertyType, scaleSize);
        }

        void WriteClientPosition(string name, double pixels)
        {
            var twips = ToTwips(pixels);
            if (isForm)
                WritePosition(vb, name, typeof(double), twips);
            else
                vb.WriteProperty(name, typeof(double), twips);
        }

        if (outerRect is null)
            return;

        // Client plus the offset the file itself recorded, rather than client plus a frame HexIDE
        // computed. A resize in the designer therefore moves both rectangles together and keeps the
        // frame the author saved, on a machine whose window metrics may be nothing like theirs.
        void WriteOuter(string name, PropertyClass<double> property, double offsetTwips, string? heldLine)
        {
            if (heldLine is not null)
            {
                if (element.IsOuterAxisUntouched(property))
                    vb.WriteVerbatimProperty(name, [heldLine]);
            }
            else if (form.TryGetProperty(property, out var clientPixels))
            {
                var pixels = IsTypedSize(property, clientPixels) ? Math.Round(clientPixels) : clientPixels;
                vb.WriteProperty(name, property.PropertyType, ToTwips(pixels) + offsetTwips);
            }
        }

        WriteOuter("Height", VBProperties.HeightProperty, outerRect.HeightOffsetTwips, held.Height);
        WriteOuter("Left", VBProperties.LeftProperty, outerRect.LeftOffsetTwips, held.Left);
        WriteOuter("Top", VBProperties.TopProperty, outerRect.TopOffsetTwips, held.Top);
        WriteOuter("Width", VBProperties.WidthProperty, outerRect.WidthOffsetTwips, held.Width);
    }

    // VB6's saved Line DrawMode comments are shifted by one (the-line-control.md, #5263).
    private static readonly string[] LineDrawModeComments =
    [
        "Blackness", "Blackness", "Not Merge Pen", "Mask Not Pen", "Not Copy Pen", "Mask Pen Not",
        "Invert", "Xor Pen", "Not Mask Pen", "Mask Pen", "Not Xor Pen", "Nop", "",
        "Copy Pen", "Merge Pen Not", "Merge Pen"
    ];

    private static FormDeserializer.LoadedPropertyComment? LoadedPropertyText(ComponentInstance instance, string name, object? value) =>
        instance.GetPropertyOrDefault(FormDeserializer.LoadedPropertyCommentsProperty) is { } comments
        && comments.TryGetValue(name, out var loaded) && Equals(value, loaded.Value) ? loaded : null;

    private static string? LoadedComment(ComponentInstance instance, string name, object? value) =>
        LoadedPropertyText(instance, name, value)?.Text;

    private static bool IsUnchangedInheritedFont(ComponentInstance instance, VBFont controlFont, VBFont? formFont) =>
        controlFont == formFont && controlFont == instance.GetPropertyOrDefault(FormDeserializer.InheritedFontProperty);

    private void WriteAllProperties(VbFrmFormatSerializer vb, ComponentInstance instance, CompanionCitations citations,
        Func<string, bool, byte[]?> encodeTextRecord, bool isSubMenu = false, bool isFormRoot = false, VBFont? formFont = null)
    {
        var inBox = instance.BaseClass as InBoxComponentClass;
        var userControl = instance.BaseClass as UserControlComponentClass;
        // StandardSize is a designer choice, never a .pag line (#1631, issuecomment-6426450412).
        // UCInvis1 (#1631) drops Height, Width and TabIndex. The invisible extender has no Visible.
        // Case u3 keeps Index and Tag, and u1 and u3 keep the control's own lines (#6564, oracle PR #6565).
        bool Omit(string name) => (instance.BaseClass is PropertyPageRootClass
            && name.Equals("StandardSize", StringComparison.OrdinalIgnoreCase)) || userControl is not null &&
            (userControl.Setting("InvisibleAtRuntime")
                ? name.ToLowerInvariant() is "height" or "width" or "tabindex" or "visible"
                : name.Equals("TabIndex", StringComparison.OrdinalIgnoreCase) && !userControl.Setting("CanGetFocus", true)
                    && !userControl.Setting("ForwardFocus"));
        foreach (var prop in instance.BaseClass.Properties)
        {
            if (Omit(prop.Name) || prop == VBProperties.NameProperty)
                continue;

            // Oracle PR #6748's untitled outer-line forms (f6/g6 and f7/g7) saved without a Caption line.
            if (isFormRoot && prop == VBProperties.CaptionProperty
                && instance.GetPropertyOrDefault(FormDeserializer.OmitEmptyOuterFrameCaptionProperty)
                && instance.GetPropertyOrDefault(VBProperties.CaptionProperty) is "")
                continue;

            if (instance.BaseClass is MenuComponentClass)
            {
                var value = instance.GetBoxedPropertyOrDefault(prop);
                if (prop == MenuComponentClass.ShortcutProperty)
                {
                    var shortcut = VBMenuShortcut.Canonicalize(value as string ?? "");
                    if (shortcut.Length > 0)
                        vb.WriteRawProperty(prop.Name, shortcut);
                    continue;
                }
                if (prop == MenuComponentClass.NegotiatePositionProperty)
                {
                    if (value is int position && position != 0)
                        vb.WriteEnumProperty(prop.Name, position, LoadedComment(instance, prop.Name, position)
                            ?? (position is >= 1 and <= 3 ? new[] { "", "Left", "Middle", "Right" }[position] : null));
                    continue;
                }
                if (prop == VBProperties.WindowListProperty && isSubMenu)
                    continue;
                if ((prop == VBProperties.EnabledProperty || prop == VBProperties.VisibleProperty) && Equals(value, true)
                    || prop == VBProperties.HelpContextIDProperty && Equals(value, 0))
                    continue;
            }

            // An in-box control's own properties go in the run after its extender's (#1082).
            if (inBox is not null && inBox.OwnProperties.Contains(prop))
                continue;

            // Invisible controls (e.g. Timer) have no Width/Height/Visible in VB6 — emitting them makes
            // vb6.exe reject the .frm ("property name Width ... is invalid"). They keep Left/Top.
            if (!instance.BaseClass.IsVisual &&
                (prop == VBProperties.WidthProperty
                 || prop == VBProperties.HeightProperty
                 || prop == VBProperties.VisibleProperty))
                continue;

            // The VB6 IDE drops even an explicit MousePointer = 0 (#1970).
            if (prop == VBProperties.MousePointerProperty
                && instance.GetPropertyOrDefault(VBProperties.MousePointerProperty) == VBCursorType.Default)
                continue;

            if (prop == VBProperties.IntervalProperty && instance.BaseClass is TimerComponentClass
                && instance.GetPropertyOrDefault(VBProperties.IntervalProperty) == 0)
                continue;

            // Standard is omitted even after switching back from Graphical (measured, #913).
            if (prop == CommandButtonProperties.ButtonStyleProperty
                && instance.GetPropertyOrDefault(CommandButtonProperties.ButtonStyleProperty) == VBButtonStyle.Standard)
                continue;

            // VB6's designer never writes a Dropdown Combo's Style, even once it was set to another and back: #926's saved
            // form has neither combo's line (measured, #1428).
            if (prop == VBProperties.ComboStyleProperty
                && instance.GetPropertyOrDefault(VBProperties.ComboStyleProperty) == VBComboStyle.DropdownCombo)
                continue;

            // VB6 writes no MultiLine line for a single-line box (corpus/inbox-controls/saved/updown/Form1.frm:23-30, #6775).
            // That it also writes none once a box is set back to False is reasoned, not measured.
            if (prop == VBProperties.MultiLineProperty && !instance.GetPropertyOrDefault(VBProperties.MultiLineProperty))
                continue;

            // The form's default style is omitted even when explicitly set (#1596).
            if (prop == FormProperties.FormBorderStyleProperty
                && instance.GetPropertyOrDefault(FormProperties.FormBorderStyleProperty) == VBFormBorderStyle.Sizable)
                continue;

            // VB6 saves these form properties only when False (#1596, oracle PR #5216).
            if (isFormRoot && (prop == VBProperties.MinButtonProperty
                || prop == VBProperties.MaxButtonProperty || prop == VBProperties.ShowInTaskbarProperty)
                && Equals(instance.GetBoxedPropertyOrDefault(prop), true))
                continue;

            // VB6 omits Manual startup after a position edit (#6140).
            if (isFormRoot && prop == VBProperties.StartUpPositionProperty
                && instance.GetPropertyOrDefault(VBProperties.StartUpPositionProperty) == VBStartupPosition.StartUpManual)
                continue;

            // VB6's designer never writes a Dropdown List's Text, and its run time ignores one (measured, #926).
            if (prop == VBProperties.TextProperty && instance.BaseClass is ComboBoxComponentClass
                && ComboBoxComponentClass.IsDropdownList(instance))
                continue;

            if (prop == VBProperties.TopProperty ||
                prop == VBProperties.LeftProperty ||
                prop == VBProperties.WidthProperty ||
                prop == VBProperties.HeightProperty)
            {
                // The designer root's geometry belongs to WriteFormMeasurements alone, which knows about
                // both of its rectangles. Writing it here as well emitted the CLIENT numbers a second
                // time under the OUTER names, so every saved form claimed a window whose frame was zero
                // pixels wide — four properties VB6 never wrote, contradicting the four it did.
                if (instance.BaseClass is FormComponentClass)
                    continue;

                if (instance.TryGetProperty<double>((PropertyClass<double>)prop, out var measurement))
                    WriteControlPosition(vb, instance, prop, measurement);
            }
            else if (prop.PropertyType == typeof(byte[]))
            {
                if (instance.TryGetBoxedProperty(prop, out var boxed) && boxed is byte[] blob)
                    vb.WriteRawProperty(prop.Name, citations.Cite(blob));
            }
            else
            {
                if (instance.TryGetBoxedProperty(prop, out var boxedValue))
                {
                    // Keep the inherited font implicit only while both values match the load-time copy (#5836).
                    if (prop == VBProperties.FontProperty && boxedValue is VBFont controlFont
                        && IsUnchangedInheritedFont(instance, controlFont, formFont))
                        continue;

                    if (prop == VBProperties.DrawModeProperty && boxedValue is int drawMode)
                    {
                        if (drawMode != 13)
                            vb.WriteEnumProperty(prop.Name, drawMode, LoadedComment(instance, prop.Name, drawMode)
                                ?? (drawMode >= 1 && drawMode <= LineDrawModeComments.Length
                                    ? LineDrawModeComments[drawMode - 1] : null));
                        continue;
                    }

                    // A TextBox's Text goes to the .frx by the rule VB6's saves follow (#5843).
                    if (prop == VBProperties.TextProperty && instance.BaseClass is TextBoxComponentClass
                        && boxedValue is string text)
                    {
                        var multiLine = TextBoxComponentClass.IsMultiLine(instance);
                        if (encodeTextRecord(text, multiLine) is { } record)
                        {
                            vb.WriteRawProperty(prop.Name, (multiLine ? "" : "$") + citations.Cite(record));
                            continue;
                        }
                    }

                    // VB6 uses the same rule for a Label's Caption (oracle PR #6699).
                    // Oracle PR #6747 measured it for other captions, tooltips, tags and ComboBox text.
                    if (boxedValue is string companionText && FormDeserializer.IsSingleLineCompanionText(instance.BaseClass, prop)
                        && !(instance.BaseClass is MenuComponentClass && companionText.Contains('\0'))
                        && encodeTextRecord(companionText, false) is { } textRecord)
                    {
                        vb.WriteRawProperty(prop.Name, "$" + citations.Cite(textRecord));
                        continue;
                    }

                    var loaded = LoadedPropertyText(instance, prop.Name, boxedValue);
                    if (loaded?.VerbatimLine is { } coordinate)
                    {
                        vb.WriteVerbatimProperty(prop.Name, [coordinate]);
                        continue;
                    }

                    // Enums carry VB6's own name for the value as a trailing comment. Vb6EnumNames returns
                    // null for anything it cannot name — an unattributed member, or a number outside the
                    // enum, which a designer file may perfectly well contain — and the writer then emits a
                    // bare value. A missing comment is a difference; a wrong one is a lie.
                    vb.WriteProperty(prop.Name, prop.PropertyType, boxedValue,
                        loaded?.Text ?? Vb6EnumNames.For(boxedValue));
                }
            }
        }

        // Under their own names, so a preserved property sorts among the modelled ones instead of being
        // appended after them. VB6 has no notion of "the ones HexIDE understood" — it writes one
        // alphabetical run.
        //
        // One of them may be a known property whose value HexIDE could not read (an invalid system colour). It is kept
        // only while nothing replaced it: once the designer sets that property, the modelled value is written and the
        // raw line is not, or the file would carry the property twice.
        var ownRun = UserControlOwnRun(instance);
        foreach (var raw in instance.UnknownRawProperties)
        {
            if (ownRun.Contains(raw))
                continue;
            if (instance.BaseClass is TreeViewComponentClass && TreeViewPersistence.IsOwn(raw.Name))
                continue;
            if (instance.BaseClass is RichTextBoxComponentClass && RichTextBoxPersistence.IsOwnProperty(raw.Name))
                continue;
            if (Omit(raw.Name) || inBox is ListViewComponentClass && IsListViewOwnProperty(raw.Name)
                || inBox is SSTabComponentClass && IsSSTabOwnLine(raw.Name)
                || inBox is not null && IsOwnRunLine(inBox, raw.Name))
                continue;
            if (instance.BaseClass.Properties.Any(p =>
                    string.Equals(p.Name, raw.Name, StringComparison.OrdinalIgnoreCase) && instance.TryGetBoxedProperty(p, out _)))
                continue;
            if (raw.EditedValue is { } editedValue)
                vb.WriteRawProperty(raw.Name, editedValue);
            else
                WriteCarriedProperty(vb, raw, citations);
        }
    }

    // A project UserControl's own run: the unedited lines after _ExtentY, as VB6 writes them after the extender's sorted
    // run and its extents (#5844). Until the control's bag can run WriteProperties (#4741), the order is the file's.
    // An edited line, a line for a property HexIDE models, and TabIndex, which the sorted run may omit,
    // stay as the sorted run treats them.
    private static List<ComponentInstance.UnknownRawProperty> UserControlOwnRun(ComponentInstance instance)
    {
        if (instance.BaseClass is not UserControlComponentClass)
            return [];
        var extentY = instance.UnknownRawProperties.FindIndex(
            raw => raw.Name.Equals("_ExtentY", StringComparison.OrdinalIgnoreCase));
        if (extentY < 0)
            return [];
        return instance.UnknownRawProperties.Skip(extentY + 1)
            .Where(raw => raw.EditedValue is null && !raw.Name.Equals("TabIndex", StringComparison.OrdinalIgnoreCase)
                && !instance.BaseClass.Properties.Any(p =>
                string.Equals(p.Name, raw.Name, StringComparison.OrdinalIgnoreCase) && instance.TryGetBoxedProperty(p, out _)))
            .ToList();
    }

    private static void WriteCarriedProperty(VbFrmFormatSerializer vb, ComponentInstance.UnknownRawProperty raw,
        CompanionCitations citations) =>
        vb.WriteVerbatimProperty(raw.Name, raw.Lines.Select(line => citations.Cite(line, raw.Records)).ToList());

    private static void WriteControlPosition(VbFrmFormatSerializer vb, ComponentInstance instance, PropertyClass property,
        double pixels)
    {
        var twips = ToTwips(pixels);
        var savedTwips = twips;
        if (instance.GetPropertyOrDefault(FormDeserializer.LoadedPositionsProperty) is { } positions
            && positions.TryGetValue(property, out var loaded))
        {
            // A move to another container can change how the original line is read (#4988).
            if (instance.Container == loaded.Container && pixels == loaded.Twips * FormDeserializer.TwipsToPixels)
            {
                vb.WriteVerbatimProperty(property.Name, [loaded.Line]);
                return;
            }
            savedTwips = Math.Round(twips, MidpointRounding.ToEven);
        }
        // The spelling follows the number written, which a loaded line rounds to whole twips (#6141).
        WritePosition(vb, property.Name, property.PropertyType, savedTwips);
    }

    private static void WritePosition(VbFrmFormatSerializer vb, string name, Type type, double savedTwips)
    {
        if (ControlPositionText.FormatExponent(savedTwips) is { } exponent)
            vb.WriteRawProperty(name, exponent);
        else
            vb.WriteProperty(name, type, savedTwips);
    }

    private static readonly string[] SSTabOwnOrder =
        ["TabOrientation", "Style", "MousePointer", "Tabs", "Tab", "TabsPerRow", "TabHeight", "TabMaxWidth",
         "WordWrap", "ShowFocusRect", "BackColor", "ForeColor", "OLEDropMode", "Font"];

    private static bool IsSSTabOwnLine(string name) =>
        SSTabOwnOrder.Contains(name, StringComparer.OrdinalIgnoreCase)
        || SSTabPageOrder(name) is not null
        || name.StartsWith("TabEnabled(", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("TabVisible(", StringComparison.OrdinalIgnoreCase);

    // Retain saved values, including the tab-zero load trap; generated page lines use the block's indent.
    private static void WriteSSTabProperties(VbFrmFormatSerializer vb, ComponentInstance instance,
        CompanionCitations citations)
    {
        void Write(ComponentInstance.UnknownRawProperty raw) =>
            vb.WriteVerbatimProperty(raw.Name, raw.Lines.Select(line => citations.Cite(line, raw.Records)).ToList(), reindent: true);
        foreach (var name in SSTabOwnOrder)
        {
            var found = false;
            foreach (var raw in instance.UnknownRawProperties.Where(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                Write(raw);
                found = true;
            }
            if (!found && name == "TabHeight")
                vb.WriteProperty(name, typeof(int), 520);
        }

        foreach (var raw in instance.UnknownRawProperties.Where(r => SSTabPageOrder(r.Name) is not null)
                     .OrderBy(r => SSTabPageOrder(r.Name)))
            Write(raw);
    }

    // Indexed names sort numerically, with each control immediately followed by its Enabled line.
    // Unrecognised names keep the existing unknown-property preservation path.
    private static (int Page, int Kind, int Control, int Suffix)? SSTabPageOrder(string name)
    {
        var open = name.IndexOf('(');
        var close = name.IndexOf(')');
        if (open < 0 || close <= open
            || !int.TryParse(name[(open + 1)..close], NumberStyles.None, CultureInfo.InvariantCulture, out var page))
            return null;
        var prefix = name[..open];
        var tail = name[(close + 1)..];
        if (prefix.Equals("TabCaption", StringComparison.OrdinalIgnoreCase) && tail.Length == 0)
            return (page, 0, 0, 0);
        if (prefix.Equals("TabPicture", StringComparison.OrdinalIgnoreCase) && tail.Length == 0)
            return (page, 1, 0, 0);
        if (!prefix.Equals("Tab", StringComparison.OrdinalIgnoreCase))
            return null;
        if (tail.Equals(".ControlEnabled", StringComparison.OrdinalIgnoreCase))
            return (page, 2, 0, 0);
        if (tail.Equals(".ControlCount", StringComparison.OrdinalIgnoreCase))
            return (page, 4, 0, 0);
        if (!tail.StartsWith(".Control(", StringComparison.OrdinalIgnoreCase))
            return null;
        var controlClose = tail.IndexOf(')');
        if (controlClose < 9
            || !int.TryParse(tail[9..controlClose], NumberStyles.None, CultureInfo.InvariantCulture, out var control))
            return null;
        var suffix = tail[(controlClose + 1)..];
        return suffix.Length == 0 ? (page, 3, control, 0)
            : suffix.Equals(".Enabled", StringComparison.OrdinalIgnoreCase) ? (page, 3, control, 1) : null;
    }

    // The lines of an in-box control's second run that HexIDE carries rather than models (#1082).
    private static bool IsOwnRunLine(InBoxComponentClass inBox, string name) =>
        name.Equals("_ExtentX", StringComparison.OrdinalIgnoreCase) || name.Equals("_ExtentY", StringComparison.OrdinalIgnoreCase)
        || name.Equals("_Version", StringComparison.OrdinalIgnoreCase)
        || (inBox is TabStripComponentClass && TabStripPersistence.OwnLine(name))
        || (inBox is MaskedEdBoxComponentClass && MaskedEdBoxPersistence.OwnLine(name))
        || (inBox is StatusBarComponentClass && (name.Equals("Panels", StringComparison.OrdinalIgnoreCase)
            || name.Equals("MouseIcon", StringComparison.OrdinalIgnoreCase)))
        || inBox is ImageListComponentClass && name.Equals("Images", StringComparison.OrdinalIgnoreCase)
        || inBox.CarriedOwnProperties.Any(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        || inBox.CarriedPropertyOrder.Contains(name, StringComparer.OrdinalIgnoreCase)
        || inBox is SliderComponentClass && (SliderComponentClass.FileProperties.Contains(name, StringComparer.OrdinalIgnoreCase)
            || name.Equals("Text", StringComparison.OrdinalIgnoreCase))
        // An own property whose saved value couldn't be read is kept as its line, and goes back in the own run (#1222).
        || inBox.OwnProperties.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// An in-box control's second run (#1082), written after its extender's as VB6 writes it (measured): <c>_ExtentX</c>,
    /// <c>_ExtentY</c> and <c>_Version</c>, then the control's own properties in the control's order, each only where it
    /// differs from the control's default but for the one it always writes, a Boolean with its comment and an enum without.
    /// </summary>
    private static void WriteOwnProperties(VbFrmFormatSerializer vb, ComponentInstance instance, InBoxComponentClass inBox,
        CompanionCitations citations, VBFont? formFont)
    {
        if (inBox is ListViewComponentClass)
        {
            WriteListViewProperties(vb, instance, citations);
            return;
        }
        ComponentInstance.UnknownRawProperty? Carried(string name) =>
            instance.UnknownRawProperties.FirstOrDefault(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is
                { Name: not null } raw ? raw : null;
        void WriteCarried(ComponentInstance.UnknownRawProperty raw) =>
            vb.WriteVerbatimProperty(raw.Name, raw.Lines.Select(line => citations.Cite(line, raw.Records)).ToList());
        static int? ValueOf(ComponentInstance.UnknownRawProperty? raw)
        {
            if (raw is not { Lines.Count: 1 } line)
                return null;
            var text = line.Lines[0];
            return int.TryParse(text[(text.IndexOf('=') + 1)..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                ? value : null;
        }

        var readX = Carried("_ExtentX");
        var readY = Carried("_ExtentY");
        // Slider's own properties remain view-only. Preserve even file-only values that the runtime clamps or
        // ignores; missing extents likewise stay missing until a measured resize supplies new ones (#1091).
        if (inBox is SliderComponentClass)
        {
            var basis = instance.GetPropertyOrDefault(InBoxComponentClass.ExtentBasisProperty);
            var unchangedSize = basis is not null
                && basis.Width == instance.GetPropertyOrDefault(VBProperties.WidthProperty)
                && basis.Height == instance.GetPropertyOrDefault(VBProperties.HeightProperty);
            if (!unchangedSize)
            {
                var resized = inBox.ExtentsToWrite(instance, ValueOf(readX), ValueOf(readY));
                vb.WriteProperty("_ExtentX", typeof(int), resized.X);
                vb.WriteProperty("_ExtentY", typeof(int), resized.Y);
            }
            if (!unchangedSize && Carried("_Version") is null)
                vb.WriteProperty("_Version", typeof(int), inBox.LibraryOf(instance).PersistedVersion);
            foreach (var raw in instance.UnknownRawProperties)
            {
                if (raw.Name.Equals("Text", StringComparison.OrdinalIgnoreCase) || !IsOwnRunLine(inBox, raw.Name))
                    continue;
                if (!unchangedSize && (raw.Name.Equals("_ExtentX", StringComparison.OrdinalIgnoreCase)
                    || raw.Name.Equals("_ExtentY", StringComparison.OrdinalIgnoreCase)))
                    continue;
                WriteCarried(raw);
            }
            return;
        }

        var extents = inBox.ExtentsToWrite(instance, ValueOf(readX), ValueOf(readY));
        if (ValueOf(readX) == extents.X && ValueOf(readY) == extents.Y)
        {
            WriteCarried(readX!.Value);
            WriteCarried(readY!.Value);
        }
        else
        {
            vb.WriteProperty("_ExtentX", typeof(int), extents.X);
            vb.WriteProperty("_ExtentY", typeof(int), extents.Y);
        }
        if (inBox is TabStripComponentClass)
        {
            TabStripPersistence.Write(vb, instance, citations);
            return;
        }
        // The StatusBar writes these before _Version (VB6 SP6, #1087 issuecomment-6427372779).
        if (inBox is StatusBarComponentClass)
            foreach (var property in new PropertyClass[] { StatusBarComponentClass.StyleProperty,
                         StatusBarComponentClass.SimpleTextProperty, StatusBarComponentClass.ShowTipsProperty })
            {
                var value = instance.GetBoxedPropertyOrDefault(property);
                if (value is not null && !Equals(value, property.BoxedDefaultValue(inBox)))
                    vb.WriteProperty(property.Name, property.PropertyType, value, LoadedComment(instance, property.Name, value));
            }
        if (inBox is not ImageListComponentClass && Carried("_Version") is { } version)
            WriteCarried(version);
        else if (inBox is not ImageListComponentClass)
            vb.WriteProperty("_Version", typeof(int), inBox.LibraryOf(instance).PersistedVersion);

        if (inBox is FlatScrollBarComponentClass && instance.GetPropertyOrDefault(FlatScrollBarComponentClass.SavedProperty) is null)
        {
            vb.WriteProperty("Arrows", typeof(int), 65536);
            vb.WriteProperty("Orientation", typeof(int), 1638401);
        }
        if (inBox is MaskedEdBoxComponentClass)
        {
            MaskedEdBoxPersistence.Write(vb, instance);
            return;
        }
        if (inBox is SSTabComponentClass)
        {
            WriteSSTabProperties(vb, instance, citations);
            return;
        }
        foreach (var name in inBox.CarriedPropertyOrder)
            if (Carried(name) is { } raw && inBox.WriteCarriedProperty(raw))
                WriteCarried(raw);

        void WriteOwnProperty(PropertyClass property)
        {
            // A saved value HexIDE couldn't read stays as the file wrote it, in its place, until something sets the
            // property. Writing the default beside it put the property in the block twice, and the next save kept only
            // the default: `Appearance = O`, a typo for 0, became 1 (#1222).
            if (!instance.TryGetBoxedProperty(property, out _) && Carried(property.Name) is { } unread)
                WriteCarried(unread);
            else if (instance.GetBoxedPropertyOrDefault(property) is { } value
                && (inBox.IsAlwaysWritten(property) || !Equals(value, property.BoxedDefaultValue(inBox))))
                vb.WriteProperty(property.Name, property.PropertyType, value, LoadedComment(instance, property.Name, value));
            foreach (var (name, after) in inBox.CarriedOwnProperties)
                if (ReferenceEquals(after, property) && Carried(name) is { } carried)
                    WriteCarried(carried);
        }

        foreach (var property in inBox.OwnProperties)
        {
            if (inBox is StatusBarComponentClass && (property == StatusBarComponentClass.StyleProperty
                || property == StatusBarComponentClass.SimpleTextProperty || property == StatusBarComponentClass.ShowTipsProperty
                || property == VBProperties.MousePointerProperty || property == VBProperties.EnabledProperty
                || property == VBProperties.FontProperty || property == VBProperties.OLEDropModeProperty))
                continue;
            WriteOwnProperty(property);
        }
        if (inBox is StatusBarComponentClass)
        {
            // Keep the saved panel block, including TextSave and its picture records, verbatim. Runtime
            // panel edits do not mutate the designer instance, just as with other control properties.
            if (Carried("Panels") is { } panels)
                WriteCarried(panels);

            // VB6 SP6 writes MousePointer, Enabled, Font, MouseIcon and OLEDropMode after Panels, in that order (#6861,
            // oracle PRs #6876 and #7019).
            WriteOwnProperty(VBProperties.MousePointerProperty);
            WriteOwnProperty(VBProperties.EnabledProperty);
            // VB6 writes an explicit StatusBar Font after Panels, even at the default (#6554, oracle PR #6560).
            if (instance.GetPropertyOrDefault(InBoxComponentClass.LoadedTypeNameProperty) is not null
                && instance.TryGetBoxedProperty(VBProperties.FontProperty, out var boxedFont)
                && boxedFont is VBFont font)
            {
                if (!IsUnchangedInheritedFont(instance, font, formFont))
                    vb.WriteFontProperty("Font", font, "{0BE35203-8F91-11CE-9DE3-00AA004BB851}");
            }
            else
                WriteOwnProperty(VBProperties.FontProperty);
            // MouseIcon isn't modelled: its line and picture record are carried, in VB6's place.
            if (Carried("MouseIcon") is { } mouseIcon)
                WriteCarried(mouseIcon);
            WriteOwnProperty(VBProperties.OLEDropModeProperty);
        }
        if (inBox is ImageListComponentClass)
        {
            if (Carried("_Version") is { } imageVersion) WriteCarried(imageVersion);
            else vb.WriteProperty("_Version", typeof(int), inBox.LibraryOf(instance).PersistedVersion);
            if (instance.GetPropertyOrDefault(ImageListComponentClass.PicturesProperty) is { Count: > 0 } pictures)
            {
                vb.BeginProperty("Images", "{2C247F25-8591-11D1-B16A-00C0F0283628}");
                vb.WriteProperty("NumListImages", typeof(int), pictures.Count);
                for (var i = 0; i < pictures.Count; i++)
                {
                    var picture = pictures[i];
                    vb.BeginProperty($"ListImage{i + 1}", "{2C247F27-8591-11D1-B16A-00C0F0283628}");
                    vb.WriteRawProperty("Picture", citations.Cite(picture.Record));
                    vb.WriteProperty("Key", typeof(string), picture.Key);
                    // Object.Tag is padded as Tag, seven columns farther right (measured, #1083).
                    if (picture.Tag.Length > 0) vb.WriteProperty("Object.Tag             ", typeof(string), picture.Tag);
                    vb.EndProperty();
                }
                vb.EndProperty();
            }
            else if (Carried("Images") is { } images) WriteCarried(images);
        }
    }

    private static bool IsListViewOwnProperty(string name) =>
        ListViewComponentClass.Instance.Member(name) is not null
        || name.StartsWith("ColumnHeader(", StringComparison.OrdinalIgnoreCase)
        || name is "_ExtentX" or "_ExtentY" or "_Version" or "NumItems" or "AllowReorder" or "ColHdrIcons";

    // Own properties stay read-only in the designer. Carry their complete runs, including duplicate OLE lines
    // and flat column blocks; only the extender's editable properties are rendered from the model (#1085).
    private static void WriteListViewProperties(VbFrmFormatSerializer vb, ComponentInstance instance,
        CompanionCitations citations)
    {
        var loaded = instance.GetPropertyOrDefault(ListViewComponentClass.FilePropertiesProperty);
        var basis = instance.GetPropertyOrDefault(InBoxComponentClass.ExtentBasisProperty);
        var width = instance.GetPropertyOrDefault(VBProperties.WidthProperty);
        var height = instance.GetPropertyOrDefault(VBProperties.HeightProperty);
        var resized = basis is null || basis.Width != width || basis.Height != height;
        if (resized)
        {
            vb.WriteProperty("_ExtentX", typeof(int), InBoxComponentClass.Extent((int)Math.Round(width)));
            vb.WriteProperty("_ExtentY", typeof(int), InBoxComponentClass.Extent((int)Math.Round(height)));
        }
        foreach (var raw in instance.UnknownRawProperties.Where(raw => IsListViewOwnProperty(raw.Name)))
        {
            if (resized && (raw.Name.Equals("_ExtentX", StringComparison.OrdinalIgnoreCase)
                || raw.Name.Equals("_ExtentY", StringComparison.OrdinalIgnoreCase)))
                continue;
            vb.WriteVerbatimProperty(raw.Name, raw.Lines.Select(line => citations.Cite(line, raw.Records)).ToList());
        }
        if (loaded is not null)
            return;
        vb.WriteProperty("LabelWrap", typeof(bool), true);
        vb.WriteProperty("HideSelection", typeof(bool), true);
        vb.WriteProperty("_Version", typeof(int), 393217);
        vb.WriteProperty("ForeColor", typeof(int), unchecked((int)0x80000008));
        vb.WriteProperty("BackColor", typeof(int), unchecked((int)0x80000005));
        vb.WriteProperty("BorderStyle", typeof(int), 1);
        vb.WriteProperty("Appearance", typeof(int), 1);
        vb.WriteProperty("NumItems", typeof(int), 0);
    }
}
