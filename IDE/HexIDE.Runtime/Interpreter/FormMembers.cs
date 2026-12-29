using System;
using System.Collections.Generic;
using System.Linq;
using HexIDE.Imaging;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Running;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Interpreter;

/// <summary>
/// A form's own built-in members, reached by name from its code: bare (<c>Caption = "x"</c>, implicit <c>Me</c>, #995)
/// or through <c>Me</c> and the form's name. The member is VB6's when <see cref="VB6FormMembers"/> has it, which is read
/// from VB6.OLB; the value is the window's.
/// </summary>
/// <remarks>
/// VB6 resolves a bare name in a form module against the form after the procedure's locals and the form's own
/// variables, controls and procedures, and before the project's globals (measured, #822: the form's <c>Caption</c> wins
/// over a module's <c>Public Caption</c>, and its <c>Tag</c> over a module's <c>Function Tag</c>). Its locals still shadow
/// it (measured: a <c>Dim Caption</c> in Load is that local). A name that is a VB6 member HexIDE can't read or set is
/// refused as not implemented, never left to become a new variable: <c>CurrentX = 0</c> quietly making a variable is
/// the silent wrong result #995 was filed for.
/// </remarks>
internal static class FormMembers
{
    /// <summary>
    /// VB6's compile error for assigning to a Form member that has no let, bare or through <c>Me</c>: measured for
    /// <c>hWnd</c>, <c>hDC</c>, <c>Count</c> and <c>HasDC</c>. Not the "read-only property" message one might expect.
    /// </summary>
    public const string AssignToReadOnly =
        "Function or interface marked as restricted, or the function uses an Automation type not supported in Visual Basic";

    /// <summary>
    /// The form a bare name in <paramref name="env"/>'s procedure belongs to, and VB6's Form member of that name.
    /// A UserControl uses the same lookup for its own members (#7123); names outside a form or a UserControl keep
    /// their existing resolution.
    /// </summary>
    public static bool TryBare(ModuleExecutionContext context, ExecutionEnvironment env, string name,
        out VbObject form, out VB6FormMembers.Member member)
    {
        form = null!;
        member = null!;
        if (!context.TryInspectVariable(env, "Me", out var me)
            || me.Value is not VbObject owner
            || !(owner is { ClassDef.Kind: InterpreterModuleKind.Form, FormWindow: not null }
                 // Most projects give a control a BackColor or a Refresh of its own, which is what the bare name then means (measured, #7123).
                 || owner is { ClassDef.HostedControl: true, UserControlHost: not null } && !Declares(owner, name))
            || !IsMember(owner, name, out member))
            return false;
        form = owner;
        owner.Interpreter?.NoteMemberAccess(owner, name);
        return true;
    }

    private static bool Declares(VbObject control, string name) =>
        control.ClassDef.PrePass.Procedures.ContainsKey(name) || control.ClassDef.PrePass.Properties.ContainsKey(name);

    internal static bool IsCoordinateMember(string name) => name.ToUpperInvariant() is
        "SCALEMODE" or "SCALELEFT" or "SCALETOP" or "SCALEWIDTH" or "SCALEHEIGHT" or "SCALEX" or "SCALEY";

    /// <summary>
    /// Whether a call of a Form property, with <paramref name="argCount"/> arguments, is VBA's function of the same name.
    /// VB6 takes VBA's when the arguments fit it, and otherwise refuses the call as the property's (measured: in a form,
    /// <c>Left("abc", 1)</c> is <c>a</c>, while <c>Left(5)</c> and <c>Left("abc", 1, 2)</c> are "Wrong number of arguments
    /// or invalid property assignment", where in a module <c>Left(5)</c> is "Argument not optional"). A project's own
    /// Function is never the fallback: <c>Caption(1)</c> is refused though a module declares <c>Function Caption(n)</c>.
    /// Left is the one Form member that is also a VBA function (the rest of VB6's intrinsic names the Form shares, Name,
    /// is a statement), and it takes two arguments.
    /// </summary>
    public static bool CallIsVbas(string name, int argCount) =>
        string.Equals(name, "Left", StringComparison.OrdinalIgnoreCase) && argCount == 2;

    /// <summary>Whether VB6's Form has a member of this name.</summary>
    public static bool IsMember(string name, out VB6FormMembers.Member member) => VB6FormMembers.TryGet(name, out member);

    internal static bool IsMember(VbObject form, string name, out VB6FormMembers.Member member) => form.ClassDef.HostedControl
        ? VB6FormMembers.TryGetUserControl(name, out member) : form.ClassDef.IsMdiForm
        ? VB6FormMembers.TryGetMdiForm(name, out member)
        : IsMember(name, out member);

    internal static void RefuseEarlyBoundFormOnlyMember(VbObject form, string name, Vb6Value receiver)
    {
        if (form.ClassDef.IsMdiForm && !RuntimeScale.IsLateBound(receiver)
            && VB6FormMembers.TryGet(name, out _) && !VB6FormMembers.TryGetMdiForm(name, out _))
            throw new VBMethodOrDataMemberNotFoundException(name, receiver.Type);
    }

    /// <summary>Read a property of the form, or refuse it as not implemented where VB6 has it and HexIDE doesn't.</summary>
    public static Vb6Value Read(VbObject form, string name)
    {
        if (form.UserControlHost is { } own)
            return own.ReadOwn(name);
        // How many Controls it has (measured, #9027).
        if (name.Equals("Count", StringComparison.OrdinalIgnoreCase))
            return new Vb6Value(GetControls(form).Count);
        var window = Owner(form, name);
        if (form.ClassDef.IsMdiForm)
        {
            if (name.Equals("AutoShowChildren", StringComparison.OrdinalIgnoreCase))
                return new Vb6Value(FormRoot.View(window)!.Context.AutoShowChildren);
            if (name.Equals("ActiveForm", StringComparison.OrdinalIgnoreCase))
                return FormRoot.View(window)?.Context.MdiWorkspace?.ActiveChild?.Context.FormInstance is { } child
                    ? Vb6Value.NewObject(child) : Vb6Value.Nothing;
        }
        if (window is MdiChildFrame childFrame)
        {
            if (name.Equals("MDIChild", StringComparison.OrdinalIgnoreCase))
                return new Vb6Value(true);
            if (IsWindowState(name))
                return new Vb6Value(childFrame.State == Avalonia.Controls.WindowState.Minimized ? 1 : 0);
        }
        if (IsIcon(name))
        {
            if (form.FormIconPicture is { } icon)
                return new Vb6Value(icon);
            if (window is Avalonia.Controls.Window iconWindow && FormIcon.PictureOf(iconWindow) is { } picture)
                return new Vb6Value(picture);
        }
        if (IsMouseIcon(name))
        {
            if (form.FormMouseIconPicture is { } mouseIcon)
                return new Vb6Value(mouseIcon);
            // Only a form whose file has no MouseIcon line reads as an empty picture (oracle PR #6477). Where the file
            // can't be read here, refuse rather than guess.
            if (FormRoot.View(window)?.Context.FormDefinition is not { } definition)
                throw new NotImplementedException($"Reading {form.ClassName}'s MouseIcon is not implemented without its form file (#6489)");
            var root = VBLoader.FormComponentOf(definition);
            return new Vb6Value(form.FormMouseIconPicture = SavedMouseIcon(form, root));
        }
        // A form's Name is its module's, read-only at run time: no property of the window holds it.
        if (IsName(name))
            return new Vb6Value(form.ClassName);
        if (string.Equals(name, "ActiveControl", StringComparison.OrdinalIgnoreCase) && window is IRuntimeFormView runtime)
            return runtime is { Context.LettingGoOfFocus: false, ActiveControl: { } control } ? new Vb6Value(control).ViewedAs("Control") : Vb6Value.Nothing;
        if (IsControls(name) && form.Controls is { } controls)
            return new Vb6Value(controls);
        if (RuntimeDrawing.TryGet(window, name, out var drawingValue))
            return drawingValue;
        if (RuntimeScale.TryGet(window, name, out var scaleValue))
            return scaleValue;
        if (IsWindowState(name) && window is Avalonia.Controls.Window stateWindow)
            return ReadWindowState(stateWindow);
        foreach (var property in VBProperties.PropertiesByName.GetValueOrDefault(name, []))
            if (AvaloniaInteroperability.TryGet(window, property, out var value))
                return value;
        if (FontMembers.TryGet(window, name, out var fontMember))
            return fontMember;
        throw new NotImplementedException($"Reading {form.ClassName}'s {name} is not implemented{TrackedBy(name)}");
    }

    /// <summary>
    /// Assign a property of the form: VB6's compile error where the member has no let, and not implemented where VB6 can
    /// set it and HexIDE can't.
    /// </summary>
    public static void Write(VbObject form, string name, VB6FormMembers.Member member, Vb6Value value,
        bool directMouseIconOperand = false, bool lateBound = false)
    {
        // VB6 raises 382 for it through an Object, the only way a program it compiles can assign it; early-bound, it refuses
        // the statement at compile time (measured, #1431).
        if (IsName(name))
            throw IdentityMembers.ReadOnlyAtRunTime("Name");
        if (!member.CanLet)
        {
            if (form.ClassDef.IsMdiForm && lateBound
                && (name.Equals("ScaleWidth", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("ScaleHeight", StringComparison.OrdinalIgnoreCase)))
                throw new VBRunTimeException(VBStandardError.PropertySetCantBeUsedWithAReadOnlyProperty);
            // Through an Object it's an error the program can catch (measured, #9027).
            if (lateBound && name.Equals("Count", StringComparison.OrdinalIgnoreCase))
                throw new VBRunTimeException(new VBStandardError(383, "'Count' property is read-only"));
            throw new VBCompileErrorException(AssignToReadOnly);
        }
        if (lateBound && !form.ClassDef.IsMdiForm)
            value = VB6ControlMembers.LateBoundText(value,
                name.ToUpperInvariant() is "CAPTION" or "TAG" or "FONTNAME" or "LINKTOPIC");
        if (form.UserControlHost is { } own)
        {
            own.WriteOwn(name, value);
            return;
        }
        var window = Owner(form, name);
        if (form.ClassDef.IsMdiForm && name.Equals("AutoShowChildren", StringComparison.OrdinalIgnoreCase))
        {
            if (value.Type != Vb6Value.ValueType.Boolean)
                throw MDIFormRunRefusal.AutoShowChildren();
            FormRoot.View(window)!.Context.AutoShowChildren = (bool)value.Value!;
            return;
        }
        if (window is MdiChildFrame child && IsWindowState(name))
        {
            child.ChangeState(WindowStateValue(value));
            return;
        }
        if (RuntimeDrawing.TrySet(window, name, value))
            return;
        if (IsPictureProperty(name))
        {
            WritePictureProperty(form, name, value, directMouseIconOperand);
            return;
        }
        if (RuntimeScale.TrySet(window, name, value))
            return;
        if (IsWindowState(name) && window is Avalonia.Controls.Window stateWindow)
        {
            WriteWindowState(stateWindow, value);
            return;
        }
        foreach (var property in VBProperties.PropertiesByName.GetValueOrDefault(name, []))
        {
            if (window is MdiChildFrame childFrame && ControlPositions.IsPosition(property))
            {
                WriteChildGeometry(childFrame, property, value);
                return;
            }
            if (AvaloniaInteroperability.TrySet(window, property, value))
                return;
        }
        // The form's own font: its controls keep theirs, as vb6.exe measured (#1141).
        if (FontMembers.TrySet(window, name, value))
            return;
        throw new NotImplementedException($"Setting {form.ClassName}'s {name} is not implemented{TrackedBy(name)}");
    }

    private static void WriteChildGeometry(MdiChildFrame child, PropertyClass property, Vb6Value value)
    {
        var assigned = (double)AvaloniaInteroperability.ConvertForAssignment(property, value)!;
        if (assigned < 0 && (property == VBProperties.WidthProperty || property == VBProperties.HeightProperty))
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        var twips = ControlPositions.RoundTwips(assigned);
        child.SetGeometry(
            left: property == VBProperties.LeftProperty ? twips : null,
            top: property == VBProperties.TopProperty ? twips : null,
            width: property == VBProperties.WidthProperty ? twips : null,
            height: property == VBProperties.HeightProperty ? twips : null);
    }

    /// <summary>Read a method's result through the form's window.</summary>
    public static Vb6Value Call(VbObject form, string name, IReadOnlyList<Vb6Value> args, bool lateBound = false)
    {
        if (name.Equals("Refresh", StringComparison.OrdinalIgnoreCase))
            throw new NotImplementedException("Refresh used as a value is not implemented (#991)");
        if (name.Equals("Cls", StringComparison.OrdinalIgnoreCase))
            throw RuntimeDrawing.Refused("Cls used as a value");
        // Through an object, Null is 13 as Left too (measured, #8211).
        if (lateBound && args is [{ IsNull: true }, ..] && name.Equals("Move", StringComparison.OrdinalIgnoreCase))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        var owner = Owner(form, name);
        return RuntimeScale.IsConversion(name)
            ? RuntimeScale.ConvertUnits(owner, name, args, lateBound)
            : form.UserControlHost is { } own ? own.CallOwn(name, args)
            : owner.Call(name, args);
    }

    private static Avalonia.Controls.Control Owner(VbObject form, string name) => form.ClassDef.HostedControl
        ? form.UserControlHost! : form.BuiltInMembersFor(name)!;

    internal static bool IsIcon(string name) => string.Equals(name, "Icon", StringComparison.OrdinalIgnoreCase);

    internal static bool IsMouseIcon(string name) => string.Equals(name, "MouseIcon", StringComparison.OrdinalIgnoreCase);

    internal static bool IsIconProperty(string name) => IsIcon(name) || IsMouseIcon(name);

    /// <summary>A form's properties that take a picture, with Set and without.</summary>
    internal static bool IsPictureProperty(string name) => IsIconProperty(name) || IsPicture(name);

    internal static bool IsPicture(string name) => string.Equals(name, "Picture", StringComparison.OrdinalIgnoreCase);

    internal static void WritePictureProperty(VbObject form, string name, Vb6Value value, bool directMouseIconOperand = false,
        bool byReference = false)
    {
        if (IsMouseIcon(name))
            WriteMouseIcon(form, value, directMouseIconOperand);
        else if (IsPicture(name))
            WritePicture(form, value, byReference);
        else
            WriteIcon(form, value);
    }

    // #8883: docs/vb6-fidelity-oracle/paintpicture-and-image.md.
    private static void WritePicture(VbObject form, Vb6Value value, bool byReference)
    {
        if (form.ClassDef.IsMdiForm)
            throw new NotImplementedException("An MDI form's Picture is not implemented (#8883)");
        // A PictureBox or an Image stands for its Picture.
        if (value.Value is VBPictureBox or VBImage)
            AvaloniaInteroperability.TryGet((Avalonia.Controls.Control)value.Value, VBProperties.PictureProperty, out value);
        var isObject = value.Type == Vb6Value.ValueType.Object || value.Type == Vb6Value.ValueType.Control
            || value.Type == Vb6Value.ValueType.CSharpProxyObject;
        var picture = value.Value switch
        {
            PanelPicture given => given,
            null when isObject || value.Type == Vb6Value.ValueType.Nothing => new PanelPicture([]),
            ImageListPictureObject => throw new NotImplementedException("An ImageList's picture as a form's Picture is not implemented (#8883)"),
            _ => throw new VBRunTimeException(isObject ? VBStandardError.InvalidPicture : VBStandardError.TypeMismatch),
        };
        RuntimeDrawing.SetFormPicture(Owner(form, "Picture"), picture, byReference);
    }

    internal static void WriteIcon(VbObject form, Vb6Value value)
    {
        var window = form.BuiltInMembersFor("Icon") as Avalonia.Controls.Window
            ?? throw new NotImplementedException("Setting a form's Icon without a window is not implemented (#4603)");
        var nothing = value.Type == Vb6Value.ValueType.Object && value.Value is null;
        var picture = nothing ? new PanelPicture([]) : value.Value as PanelPicture
            ?? throw new NotImplementedException("This Form.Icon assignment is unmeasured (#4603)");
        // #4603's SP6 measurements: a bitmap is 380; an empty picture leaves the window alone, Nothing clears it.
        RequireIconOrEmpty(picture);
        var bytes = picture.DrawingBytes;
        if (bytes.Length != 0)
            new FormIcon(FormIconKind.Own, bytes).Apply(window);
        else if (nothing)
            new FormIcon(FormIconKind.None, null).Apply(window);
        form.FormIconPicture = picture;
    }

    /// <summary>The MouseIcon a form's or a UserControl's file has, or an empty picture.</summary>
    internal static PanelPicture SavedMouseIcon(VbObject form, ComponentInstance root) =>
        root.GetPropertyOrDefault(FormDeserializer.SavedMouseIconLineProperty)
            ? ReadSavedMouseIcon(form, root) : new PanelPicture([]) { EmptyHandleMeasured = true };

    private static PanelPicture ReadSavedMouseIcon(VbObject form, ComponentInstance root)
    {
        NotImplementedException Refused() =>
            new($"Reading {form.ClassName}'s saved MouseIcon is not implemented before the program sets it (#6489)");

        // Oracle PR #6524 read a Form's saved MouseIcon. An MDIForm's was not measured (#5313).
        if (form.ClassDef.IsMdiForm)
            throw Refused();
        var raw = root.UnknownRawProperties.FirstOrDefault(p => IsMouseIcon(p.Name));
        // S1–S3 (oracle PR #6524) use a length-prefixed StdPicture containing the whole icon or cursor file.
        if (raw.Records is not { Count: 1 } records || FrxImageHelper.PicturePayload(records.Values.Single()) is not { } file)
            throw Refused();
        if (FrxImageHelper.DetectKind(file) is not (FrxImageHelper.FrxBlobKind.Icon or FrxImageHelper.FrxBlobKind.Cursor))
            throw Refused();
        try
        {
            return PanelPicture.FromFile(file, loadPicture: true);
        }
        catch (Exception e) when (e is VBRunTimeException
            || e is NotImplementedException && e.Message != PanelPicture.UnimplementedCursorImage)
        {
            throw Refused();
        }
    }

    internal static void WriteMouseIcon(VbObject form, Vb6Value value, bool directOperand)
    {
        if (form.UserControlHost is null && form.BuiltInMembersFor("MouseIcon") is null)
            throw new NotImplementedException("Setting a form's MouseIcon without a window is not implemented (#6489)");
        // Oracle PR #6477: a Collection and a form raise 13, and Nothing gives an empty Picture.
        if (value.Value is VbCollection or VbObject { ClassDef.Kind: InterpreterModuleKind.Form })
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        var nothing = value.Type == Vb6Value.ValueType.Object && value.Value is null;
        var picture = nothing ? new PanelPicture([]) : value.Value as PanelPicture;
        // Oracle PR #6569 measured an MDIForm's MouseIcon only with a Picture or Nothing (#5313).
        if (picture is null && directOperand && !form.ClassDef.IsMdiForm)
        {
            // Oracle PR #6524: picture controls supply a copy of Picture. CommandButton and project classes
            // raise 13, even if a class's default member returns a picture.
            if (value.Value is VBCommandButton or VbObject { ClassDef: { Kind: InterpreterModuleKind.Class, HostedControl: false } })
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            if (value.Value is Avalonia.Controls.Control control && control is VBPictureBox or VBImage
                && AvaloniaInteroperability.TryGet(control, VBProperties.PictureProperty, out var source)
                && source.Value is PanelPicture controlPicture)
                picture = controlPicture.Copy();
            if (value.HeldAsVariant && !value.Type.IsArray && value.Type != Vb6Value.ValueType.Object
                && value.Type != Vb6Value.ValueType.Control && value.Type != Vb6Value.ValueType.CSharpProxyObject)
                throw new VBRunTimeException(VBStandardError.ObjectRequired);
            if (value.HasFixedType && (value.Type == Vb6Value.ValueType.String || VbNumeric.IsCoreNumeric(value.Type)))
                throw new VBCompileErrorException("Type mismatch");
        }
        if (picture is null)
            throw new NotImplementedException("This Form.MouseIcon assignment is unmeasured (#6489)");
        RequireIconOrEmpty(picture);
        if (picture.FileBytes.Length == 0)
            picture.EmptyHandleMeasured = true;
        form.FormMouseIconPicture = picture;
    }

    private static void RequireIconOrEmpty(PanelPicture picture)
    {
        if (picture.FileBytes.Length != 0
            && FrxImageHelper.DetectKind(picture.FileBytes) != FrxImageHelper.FrxBlobKind.Icon)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }

    private static bool IsName(string name) => string.Equals(name, "Name", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a member is the form's Controls collection, whose default member takes an index (#1060).</summary>
    public static bool IsControls(string name) => string.Equals(name, "Controls", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <c>Controls(i)</c> on a form, bare or through its name: the collection's default member, Item. A form whose controls
    /// no loader has placed has no collection, and is refused as before.
    /// </summary>
    public static Vb6Value ControlsItem(VbObject form, IReadOnlyList<Vb6Value> args) =>
        GetControls(form).Item(args);

    // Controls(name) returns an Object. The form's bang syntax shares the lookup but is early-bound (#7539).
    internal static Vb6Value ReadControlsItem(VbObject form, IReadOnlyList<Vb6Value> args) =>
        GetControls(form).ReadItem(args);

    /// <summary>The form's Controls, which is what a form in parentheses stands for (measured, #8155).</summary>
    internal static Vb6Value Controls(VbObject form) => new(GetControls(form));

    private static FormControls GetControls(VbObject form)
    {
        form.BuiltInMembersFor("Controls");
        return form.Controls
            ?? throw new NotImplementedException($"Reading {form.ClassName}'s Controls is not implemented: no controls were placed on it");
    }

    private static bool IsWindowState(string name) => string.Equals(name, "WindowState", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// WindowState, an Integer: 0 normal, 1 minimized, 2 maximized (#1152). A form not yet shown reads 0 whatever it was
    /// set to or saved with, and reads the state it showed in once shown (measured).
    /// </summary>
    private static Vb6Value ReadWindowState(Avalonia.Controls.Window window) =>
        new(window.IsVisible
            ? window.WindowState switch
            {
                Avalonia.Controls.WindowState.Minimized => 1,
                Avalonia.Controls.WindowState.Maximized or Avalonia.Controls.WindowState.FullScreen => 2,
                _ => 0,
            }
            : 0);

    /// <summary>
    /// Sets WindowState: a hidden form takes it when it is shown, and a shown one at once, raising Resize as its size
    /// changes (measured). Converted as an Integer is, so 1.6 is 2; Null is 94, and anything but 0, 1 or 2 is 380.
    /// </summary>
    private static void WriteWindowState(Avalonia.Controls.Window window, Vb6Value value)
    {
        var previous = window.WindowState;
        var state = WindowStateValue(value);
        if (state != previous)
            FormRoot.View(window)?.Context.MdiLayout?.RefuseRightBoxChange(window, "WindowState");
        window.WindowState = state;
        // #991: a code restore raises Resize before its next statement; native notifications still settle together.
        if (previous == Avalonia.Controls.WindowState.Minimized && window.WindowState != previous)
            FormRoot.View(window)?.Context.WindowResized(paintGrowth: true);
    }

    private static Avalonia.Controls.WindowState WindowStateValue(Vb6Value value)
    {
        if (value.IsNull)
            throw new VBRunTimeException(VBStandardError.InvalidUseOfNull);
        var state = Convert.ToInt32(VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.Integer, null).Value,
            System.Globalization.CultureInfo.InvariantCulture);
        return AvaloniaWindowState(state) ?? throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }

    /// <summary>VB6's WindowState as Avalonia's, or null for a value VB6 refuses.</summary>
    internal static Avalonia.Controls.WindowState? AvaloniaWindowState(int state) => state switch
    {
        0 => Avalonia.Controls.WindowState.Normal,
        1 => Avalonia.Controls.WindowState.Minimized,
        2 => Avalonia.Controls.WindowState.Maximized,
        _ => null,
    };

    /// <summary>
    /// The issue that tracks a Form member HexIDE lacks, as its refusal names it, or empty where no issue does yet. A
    /// refusal that names its issue tells the reader whether it is known, and where to look.
    /// </summary>
    internal static string TrackedBy(string name) =>
        name.StartsWith("Scale", StringComparison.OrdinalIgnoreCase) ? ": the rest of the form's coordinate system is #4693" : "";
}
