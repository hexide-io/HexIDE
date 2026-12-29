using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Running;

namespace HexIDE.Runtime.AvaloniaInterop;

public static class AvaloniaMethodsInteroperability
{
    private sealed record Method(int Min, int Max, Func<Control, IReadOnlyList<Vb6Value>, Vb6Value> Invoke);

    private static readonly IReadOnlyDictionary<string, Method> ListMethods = new Dictionary<string, Method>(StringComparer.OrdinalIgnoreCase)
    {
        ["AddItem"] = new(1, 2, (c, args) =>
        {
            if (args.Count < 1)
                throw new VBRunTimeException(VBStandardError.ArgumentNotOptionalOrInvalidPropertyAssignment);
            ListMembers.AddItem((ItemsControl)c, args);
            return Vb6Value.Nothing;
        }),
        ["RemoveItem"] = new(1, 1, (c, args) =>
        {
            ListMembers.RemoveItem((ItemsControl)c, args);
            return Vb6Value.Nothing;
        }),
        ["Clear"] = new(0, 0, (c, _) =>
        {
            if (c is VBComboBox combo)
                combo.ClearFromCode();
            else
                ((ItemsControl)c).Items.Clear();
            return Vb6Value.Nothing;
        }),
    };

    private static readonly IReadOnlyDictionary<string, Method> CommonMethods = new Dictionary<string, Method>(StringComparer.OrdinalIgnoreCase)
    {
        ["Move"] = new(1, 4, (c, args) => c switch
        {
            Window form => MoveForm(form, args),
            MdiChildFrame child => MoveChild(child, args),
            _ => Move(c, args)
        }),
        ["ZOrder"] = new(0, 1, ZOrder),
        ["SetFocus"] = new(0, 0, (c, _) => SetFocus(c)),
    };

    /// <summary>Move, ZOrder or SetFocus, whose arguments have been counted.</summary>
    internal static void CallCommon(Control control, string name, IReadOnlyList<Vb6Value> args) => CommonMethods[name].Invoke(control, args);

    private static Method? ResolveMethod(Control control, string name)
    {
        if (control is ItemsControl && !FileSystemListMembers.IsFileSystemList(control)
            && ListMethods.TryGetValue(name, out var listMethod)) return listMethod;
        if (CommonMethods.TryGetValue(name, out var method)
            && !(name.Equals("ZOrder", StringComparison.OrdinalIgnoreCase) && control is Window)
            && !(name.Equals("SetFocus", StringComparison.OrdinalIgnoreCase) && FormRoot.View(control) is null && !control.Focusable))
            return method;
        return null;
    }

    internal static (int Min, int Max)? CallByNameArity(Control control, string name)
    {
        if (ResolveMethod(control, name) is { } method) return (method.Min, method.Max);
        if (ListMembers.IsList(control) && ListMembers.IsExtension(control, name)) return (1, 2);
        // Both units have a default, though the type library doesn't say so (measured: one argument is enough).
        if (control is VBPictureBox && RuntimeScale.IsConversion(name)) return (1, 3);
        if (VB6FormMembers.TryGet(name, out var member) && member.IsMethod
            && (name.Equals("Refresh", StringComparison.OrdinalIgnoreCase)
                || control is VBPictureBox && (RuntimeDrawing.IsMethod(name)
                    || name.Equals("TextWidth", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("TextHeight", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("PaintPicture", StringComparison.OrdinalIgnoreCase))))
            return (member.RequiredArgs, member.MaxArgs);
        // Keep known but unimplemented methods on their existing refusal path.
        if (VB6FormMembers.TryGet(name, out member) && member.IsMethod) return (0, int.MaxValue);
        var typeName = VB6BuiltIns.ControlTypeName(control);
        foreach (var component in Serialization.FormDeserializer.InBoxComponents)
            if (component.ControlClassName.Equals(typeName, StringComparison.OrdinalIgnoreCase)
                && component.Member(name) is { Kind: Components.InBox.MemberKind.Method })
                return (0, int.MaxValue);
        return null;
    }

    public static Vb6Value Call(this Control c, string method, IReadOnlyList<Vb6Value> args) =>
        Call(c, method, args, null);

    private static Vb6Value Call(Control c, string method, IReadOnlyList<Vb6Value> args, Vb6Value? receiver)
    {
        VBProps.RefuseIfRemoved(c);
        if (receiver is { } control)
            VB6ControlMembers.RefuseUnlisted(control, method, VB6ControlMembers.Access.Call, args.Count);
        if (c is VBOLE ole)
            return OleMembers.Call(ole, method, args);
        if (ExtenderMembers.TryCall(receiver, c, method, args))
            return Vb6Value.Nothing;
        if (c is PendingControl pending)
            return pending.TryCall(method, args) ? Vb6Value.Nothing : throw pending.Refuse(receiver, method);
        if (c is not VBUserControl && RuntimeDrawing.Of(c) is not null && RuntimeDrawing.IsMethod(method))
            return RuntimeDrawing.Call(c, method, args);
        if (c is not VBUserControl && RuntimeScale.Of(c) is not null && RuntimeScale.IsConversion(method))
            return RuntimeScale.ConvertUnits(c, method, args);
        if (c is VBMSFlexGrid grid) return FlexGridMembers.Call(grid, method, args, receiver is { } held && RuntimeScale.IsLateBound(held));

        if (c is VBMonthView monthView && (Components.InBox.MonthViewComponentClass.Instance.Member(method) is not null
            || method.Equals("AboutBox", StringComparison.OrdinalIgnoreCase)))
        {
            monthView.Call(method, args.ToList());
            return Vb6Value.Nothing;
        }
        if (c is VBListView listView && Components.InBox.ListViewComponentClass.Instance.Member(method) is not null)
            return listView.CallMember(method, args);
        if (c is VBImageList or VBFlatScrollBar or VBUpDown && method.Equals("AboutBox", StringComparison.OrdinalIgnoreCase))
            throw Components.InBox.InBoxComponentClass.AboutBoxRefusal(VB6BuiltIns.ControlTypeName(c));
        if (c is VBUpDown && method.Equals("OLEDrag", StringComparison.OrdinalIgnoreCase))
            throw new NotImplementedException($"UpDown {method} is not implemented (#1093)");
        if (c is VBAnimation animation && method.ToLowerInvariant() is "open" or "play" or "stop" or "close" or "oledrag" or "aboutbox")
            return animation.Call(method, args);
        if (c is VBFlatScrollBar)
        {
            if (method.Equals("SetFocus", StringComparison.OrdinalIgnoreCase))
                throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
        }
        if (method.Equals("Refresh", StringComparison.OrdinalIgnoreCase) && (c is VBFlatScrollBar || ControlRefresh.Takes(c)))
        {
            if (args.Count != 0)
            {
                var error = VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment;
                if (receiver is { } typedReceiver && !ExpressionExecutor.IsLateBoundMemberRead(typedReceiver))
                    throw new VBCompileErrorException(error.Description);
                throw new VBRunTimeException(error);
            }
            if (c is VBFlatScrollBar)
                c.InvalidateVisual();
            else
                ControlRefresh.Refresh(c);
            return Vb6Value.Nothing;
        }
        if (c is VBDTPicker && (method.Equals("OLEDrag", StringComparison.OrdinalIgnoreCase)
                                || method.Equals("AboutBox", StringComparison.OrdinalIgnoreCase)))
            throw new NotImplementedException($"DTPicker {method} is not implemented (#1094)");
        if (c is VBMaskEdBox && Components.InBox.MaskedEdBoxComponentClass.Instance.Member(method) is not null)
            throw VBMaskEdBox.Refused(method);
        if (c is VBTimer)
            throw TimerMembers.MethodError(method, args.Count,
                receiver is { } timerReference && ExpressionExecutor.IsLateBoundMemberRead(timerReference));

        if (c is VBTabStrip strip && TabStripMembers.IsOwn(method))
        {
            if (!method.Equals("DeselectAll", StringComparison.OrdinalIgnoreCase))
                throw TabStripMembers.Refused(method);
            strip.Model.DeselectAll((int)(long)strip.Values["Style"].Value!);
            return Vb6Value.Nothing;
        }
        if (c is VBToolbar)
            VBToolbar.RefusePending(method);
        // An in-box control's own methods, and those it lacks, by its member table (#1082). One it lacks, such as a
        // ProgressBar's SetFocus, is refused as a property it lacks is: VB6's compile error on the early-bound call, which
        // is 438 late-bound (measured).
        if (SliderMembers.TryCall(c, method) is { } slider)
            return slider ? Vb6Value.Nothing : throw new VBMethodOrDataMemberNotFoundException(method, Vb6Value.ValueType.Control);
        if (RichTextBoxMembers.TryCall(c, method, args, out var fromBox)) return fromBox;
        if (c is VBSSTab && Components.InBox.SSTabComponentClass.Instance.Member(method) is { Implemented: false })
            throw new NotImplementedException($"SSTab {method} is not implemented");
        if ((StatusBarMembers.TryCall(c, method) ?? ProgressBarMembers.TryCall(c, method, args)) is { } inBox)
            return inBox ? Vb6Value.Nothing : throw new VBMethodOrDataMemberNotFoundException(method, Vb6Value.ValueType.Control);
        // A form's Show and Hide, on a window the program drives (#822). Its load came first, where the member was looked
        // up. A modal Show waits for the form, so only a statement, through CallAsync, can make one.
        if (FormRoot.View(c) is { } view)
        {
            if (view.Context.IsMdiForm && method.Equals("Arrange", StringComparison.OrdinalIgnoreCase))
                throw MDIFormRunRefusal.For("MDIForm.Arrange");
            if (method.Equals("show", StringComparison.OrdinalIgnoreCase))
            {
                if (IsModal(args))
                {
                    if (view is MdiChildFrame)
                        throw MDIFormRunRefusal.For("Form.Show vbModal (MDI child)");
                    throw new NotImplementedException("Show vbModal is not implemented here, only as a statement (#822).");
                }
                if (view.Context.Program is { } program)
                    program.Show(view);
                else
                    view.ShowForm();
                return Vb6Value.Nothing;
            }
            if (method.Equals("hide", StringComparison.OrdinalIgnoreCase))
            {
                if (view.Context.Program is { } program)
                    program.Hide(view);
                else
                    view.HideForm();
                return Vb6Value.Nothing;
            }
        }
        if (c is ItemsControl extensionList && ListMembers.IsList(c) && ListMembers.IsExtension(c, method))
            return ListMembers.CallExtension(extensionList, method, args);

        // Through an object, AddItem's text is converted as a String property's is, and Null is 13 (measured, #8211).
        if (args.Count > 0 && receiver is { } reached && ExpressionExecutor.IsLateBoundMemberRead(reached))
        {
            if (ListMembers.IsList(c) && method.Equals("AddItem", StringComparison.OrdinalIgnoreCase))
                args = [VB6ControlMembers.LateBoundText(args[0], isString: true), .. args.Skip(1)];
            else if (args[0].IsNull && method.Equals("Move", StringComparison.OrdinalIgnoreCase))
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
        }

        // Measured on eighteen controls, late-bound (#9011). Early-bound, VB6 refuses the statement at compile time.
        if (CommonMethods.TryGetValue(method, out var common) && (args.Count < common.Min || args.Count > common.Max) && FormRoot.View(c) is null
            && receiver is { } late && ExpressionExecutor.IsLateBoundMemberRead(late))
            throw new VBRunTimeException(VBStandardError.WrongNumberOfArgumentsOrInvalidPropertyAssignment);

        if (ResolveMethod(c, method) is { } resolved
            && (!method.Equals("SetFocus", StringComparison.OrdinalIgnoreCase) || args.Count == 0))
            return resolved.Invoke(c, args);

        if (c is VBTreeView)
            throw new NotImplementedException($"TreeView.{method} (#1086)");

        // A method VB6 has and HexIDE does not, such as Refresh, SetFocus or Cls. This was a
        // plain Exception, which the IDE reports as an internal fault. It is HexIDE's gap, not the program's, so
        // it says so, and it is never trappable: On Error Resume Next stepping over a Move that never happened
        // would leave the program believing the control had moved (#754). Intrinsic controls reached late-bound
        // distinguish a member VB6 itself lacks (438) using the measured inventory (#1433).
        // The same inventory distinguishes an absent member early-bound (#6607).
        if (receiver is { } reference) VB6ControlMembers.RefuseUnresolved(reference, method);
        var target = VBProps.GetName(c) ?? c.GetType().Name;
        throw new NotImplementedException($"The {method} method is not implemented for {target}");
    }

    /// <summary>
    /// SetFocus (#1061), as measured on vb6.exe, native and p-code alike, on the console ("SetFocus" in the oracle):
    /// <list type="bullet">
    /// <item>on a form that isn't shown it is 5, Invalid procedure call: in its Form_Load, on a control or on the form
    /// itself, and on a control of a form loaded but not shown;</item>
    /// <item>on a disabled or invisible control it is 5, and nothing changes;</item>
    /// <item>otherwise the control has the focus at once, and its form is activated if another one had it. The old
    /// control's LostFocus and the new one's GotFocus come after the handler that called SetFocus has returned, as
    /// messages Windows posts, or after Form_Load where Load called Me.Show first (#8066);</item>
    /// <item>it raises no Validate, and on the control that already has the focus it raises nothing.</item>
    /// </list>
    /// A control that can't take the focus, such as a Label, has no SetFocus in VB6. Parsed Label calls get the
    /// missing-member error from the inventory before this is reached (#6607). Calls without a VB receiver still
    /// use the generic not-implemented refusal.
    /// </summary>
    private static Vb6Value SetFocus(Control c)
    {
        var form = FormRoot.View(c);
        var view = form ?? c.GetLogicalAncestors().OfType<IFormView>().FirstOrDefault();
        if (view is not { IsShown: true } || form is null && (!c.IsEffectivelyVisible || !c.IsEffectivelyEnabled))
            throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
        if (form is null && !c.Focusable)
            throw new NotImplementedException($"{VB6BuiltIns.ControlTypeName(c)}.SetFocus is not implemented (#1094)");
        view.ActivateForm();
        // Some platforms report the activation later. The form is the active one once this returns (measured, #8063).
        if (form is { HeldBy: null } and not MdiChildFrame)
            view.Context.Program?.Activated(view.Context);
        if (form is null || form is MdiChildFrame { IsActive: true })
        {
            using var posting = view.Context.Events.Posting();
            if (form is MdiChildFrame child)
                child.RestoreControlFocus();
            else
                c.Focus();
        }
        return Vb6Value.Nothing;
    }

    private static readonly PropertyClass[] MoveOrder =
        [VBProperties.LeftProperty, VBProperties.TopProperty, VBProperties.WidthProperty, VBProperties.HeightProperty];

    /// <summary>
    /// A control's Move (#1071): Left, then Top, Width and Height where they are given, each as its property takes it, in
    /// the container's ScaleMode. Measured: <c>Move 100</c> sets Left alone and <c>Move 200, 300</c> Left and Top, 450.5
    /// reads 450, and a negative width is 5 with nothing moved, Left included. A text that isn't a number and an Error value are
    /// 13, and a value past a Long in twips is 6, wherever they stand and with nothing moved (#7827). Null is 94 as Left, by the
    /// control's own name, and 13 as any other. So every argument is checked before any is set.
    /// </summary>
    private static Vb6Value Move(Control c, IReadOnlyList<Vb6Value> args)
    {
        var layout = MdiFormLayout.Of(c);
        layout?.RefuseRightBoxChange(c, "Move");
        if (MdiFormLayout.OfBar(c) is not null)
            throw MDIFormRunRefusal.For($"MDIForm ({VB6BuiltIns.ControlTypeName(c)} Move)");
        if (c is VBPictureBox box && layout?.SharesEdge(box) == true)
            throw MDIFormRunRefusal.For("MDIForm (PictureBox Move on a shared edge)");
        RefuseLeftOut(c, args);
        args = MoveArguments(args);
        // #1474: a TextBox's optional gap, by name or position, raises 448 before anything moves.
        if (c is VBTextBox && args.Skip(1).Any(a => a.IsMissing))
            throw new VBRunTimeException(VBStandardError.NamedArgumentNotFound);
        // #7584 extends the gap rule to the other measured control types before any geometry is set.
        if ((ControlMethodParameters.HasMeasuredMove(c) || ExtenderMembers.IsFromLibrary(c)) && args.Count is 3 or 4 && !args[0].IsMissing
            && args.Skip(1).SkipWhile(a => !a.IsMissing).Any(a => !a.IsMissing))
            throw new VBRunTimeException(VBStandardError.NamedArgumentNotFound);
        // Unmeasured omissions, and Move with none at all, retain their refusal.
        if (args.Count is 0 or > 4 || args.Any(a => a.IsMissing))
            throw new NotImplementedException($"The Move method with {args.Count} arguments, or with one omitted, is not implemented");
        for (var i = 0; i < args.Count; i++)
        {
            if (i > 0 && args[i].IsNull || AvaloniaInteroperability.ConvertForAssignment(MoveOrder[i], args[i]) is not double value)
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            if (i >= 2 && value < 0)
                throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
            ControlPositions.ToPixels(c, MoveOrder[i], value);
        }
        // #7168: an aligned PictureBox on an ordinary form takes only the thickness supplied to Move.
        // For the right box that is Width, inferred from the measured Move on the left box.
        var thickness = c is VBPictureBox picture
            ? FormPictureBoxLayout.Of(picture)?.MoveThicknessProperty(picture, includesTop: args.Count >= 2)
            : null;
        // A UserControl's new Width and Height raise one Resize (measured, #7123).
        using var once = (c as VBUserControl)?.Moving();
        // So do a PictureBox's (measured, #9117).
        using var resize = c is VBPictureBox moving && args.Count == 4 && thickness is null && layout is null
            ? moving.ResizeOnce() : null;
        for (var i = 0; i < args.Count; i++)
        {
            var property = MoveOrder[i];
            if (thickness is not null && property != thickness)
            {
                // Keep the coordinate validation for arguments whose invalid values were not measured.
                if (AvaloniaInteroperability.ConvertForAssignment(property, args[i]) is double position)
                    ControlPositions.ToPixels(c, property, position);
                continue;
            }
            if (!AvaloniaInteroperability.TrySetFromMove(c, property, args[i]))
                throw new NotImplementedException($"The Move method is not implemented for {VBProps.GetName(c) ?? c.GetType().Name}");
        }
        ControlPositions.EnforceMinimumAfterMove(c);
        return Vb6Value.Nothing;
    }

    /// <summary>
    /// A form's Move (#1569), as measured on vb6.exe ("A form's Move" in the oracle):
    /// <list type="bullet">
    /// <item>Left, then Top, Width and Height where they are given, always in twips: a form has no container, and its own
    /// ScaleMode doesn't apply. A half twip rounds to even.</item>
    /// <item>Every value is checked before any is set: a negative size is 5, a value past a Long in twips 6, and Null 94,
    /// with the form left where it was.</item>
    /// <item>A change of size raises one Resize, with both new, where assigning Width and then Height raises two.</item>
    /// <item><c>Move</c> with nothing, or with Left left out, is "Argument not optional", and five arguments "Wrong number of
    /// arguments", both compile errors. <c>Move 600, , 4800</c> compiles, and raises 448 with nothing moved.</item>
    /// </list>
    /// Left and Top go where an assignment to them puts them, which doesn't yet move the window (#852).
    /// </summary>
    private static Vb6Value MoveForm(Window form, IReadOnlyList<Vb6Value> args)
    {
        args = MoveArguments(args);
        CheckFormMoveArguments(args);
        // #4793, docs/vb6-fidelity-oracle/a-forms-move.md: 384 only while shown; a never-shown form still moves.
        if (form.IsVisible && form.WindowState != WindowState.Normal)
            throw new VBRunTimeException(VBStandardError.FormCantBeMovedOrSized);
        if (args.Count >= 3)
            FormRoot.View(form)?.Context.MdiLayout?.RefuseRightBoxChange(form, "Move");
        for (var i = 0; i < args.Count; i++)
        {
            var twips = FormMoveTwips(i, args[i]);
            CheckFormMoveSize(i, twips);
            ControlPositions.ToPixels(form, MoveOrder[i], twips);   // 6 past a Long, before anything moves
        }
        using ((form as IRuntimeFormView)?.ResizeOnce())
        {
            for (var i = 0; i < args.Count; i++)
                if (!AvaloniaInteroperability.TrySet(form, MoveOrder[i], args[i]))
                    throw new NotImplementedException($"The Move method is not implemented for {VBProps.GetName(form) ?? form.GetType().Name}");
        }
        return Vb6Value.Nothing;
    }

    private static Vb6Value MoveChild(MdiChildFrame child, IReadOnlyList<Vb6Value> args)
    {
        args = MoveArguments(args);
        CheckFormMoveArguments(args);
        var minimized = child.State == WindowState.Minimized;
        Span<double> twips = stackalloc double[4];
        for (var i = 0; i < args.Count; i++)
        {
            // An optional Null is a type mismatch, where Left's is 94. Coercion precedes a minimized child's 384, but the negative-size and
            // Long range checks follow it (each measured, #7839).
            if (i > 0 && args[i].IsNull)
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            twips[i] = FormMoveTwips(i, args[i]);
            if (!minimized)
            {
                CheckFormMoveSize(i, twips[i]);
                twips[i] = ControlPositions.RoundTwips(twips[i]);
            }
        }
        child.SetGeometry(twips[0], args.Count > 1 ? twips[1] : null,
            args.Count > 2 ? twips[2] : null, args.Count > 3 ? twips[3] : null);
        return Vb6Value.Nothing;
    }

    // Move and ZOrder of a control that isn't VB's own are the form's, not the control's, and take no argument that was left out further up: 13
    // (measured on a UserControl, #7995).
    private static void RefuseLeftOut(Control c, IReadOnlyList<Vb6Value> args)
    {
        if (args.Any(a => a.IsLeftOut) && !ControlObjectType.IsIntrinsic(VB6BuiltIns.ControlTypeName(c)))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
    }

    // What a Move is given of arguments left out further up: the first is 13, and those at the end aren't written, as in `Text1.Move 10, v`. One
    // before another that is written stays, and is 448 (measured, #7995).
    private static IReadOnlyList<Vb6Value> MoveArguments(IReadOnlyList<Vb6Value> args)
    {
        if (args.Count > 0 && args[0].IsLeftOut)
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        while (args.Count > 1 && args[^1].IsLeftOut)
            args = args.Take(args.Count - 1).ToList();
        return args;
    }

    private static void CheckFormMoveArguments(IReadOnlyList<Vb6Value> args)
    {
        if (args.Count == 0 || args[0].IsMissing)
            throw new VBCompileErrorException("Argument not optional");
        if (args.Count > 4)
            throw new VBCompileErrorException("Wrong number of arguments or invalid property assignment");
        if (args.Any(a => a.IsMissing))
            throw new VBRunTimeException(VBStandardError.NamedArgumentNotFound);
    }

    // Null is 94 as Left, by the form's own name, and 13 as any other (measured, #8211).
    private static double FormMoveTwips(int index, Vb6Value value) =>
        (index == 0 || !value.IsNull) && AvaloniaInteroperability.ConvertForAssignment(MoveOrder[index], value) is double twips
            ? twips : throw new VBRunTimeException(VBStandardError.TypeMismatch);

    private static void CheckFormMoveSize(int index, double twips)
    {
        if (index >= 2 && twips < 0)
            throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
    }

    /// <summary>
    /// A control's ZOrder (#1503), as measured on vb6.exe at run time ("What ZOrder does at run time" in the oracle):
    /// <list type="bullet">
    /// <item>0, the default, puts it over every control of its plane in its container, and 1 under them. A Label never
    /// rises over a windowed control, nor a windowed control sinks under a Label.</item>
    /// <item>A container takes its contents with it, and an array element moves alone.</item>
    /// <item>The position is an Integer: 2 and -1 are 5, a half goes to even, 32768 is 6, and "x" is 13. So is Null,
    /// where CInt gives 94.</item>
    /// </list>
    /// </summary>
    private static Vb6Value ZOrder(Control c, IReadOnlyList<Vb6Value> args)
    {
        RefuseLeftOut(c, args);
        MdiFormLayout.Of(c)?.RefuseRightBoxChange(c, "ZOrder");
        if (args.Count > 1)
            throw new NotImplementedException("The ZOrder method with more than one argument is not implemented");
        var position = 0;
        if (args.Count == 1 && !args[0].IsMissing)
        {
            if (args[0].IsNull)
                throw new VBRunTimeException(VBStandardError.TypeMismatch);
            position = Convert.ToInt32(VB6BuiltIns.NumericArgument(args[0], Vb6Value.ValueType.Integer).Value);
        }
        if (position is not (0 or 1))
            throw new VBRunTimeException(VBStandardError.InvalidProcedureCall);
        if (c.Parent is Panel container)
        {
            var windowless = ControlStacking.IsWindowless(c);
            if (position == 0)
                ControlStacking.PlaceOver(c, windowless, container);
            else
                ControlStacking.PlaceUnder(c, windowless, container);
        }
        return Vb6Value.Nothing;
    }

    /// <summary>
    /// <see cref="Call"/>, for a statement, which can wait: <c>Form2.Show vbModal</c> returns once Form2 has gone (#822).
    /// </summary>
    public static ValueTask<Vb6Value> CallAsync(this Control c, string method, IReadOnlyList<Vb6Value> args) =>
        c.CallAsync(method, args, null);

    internal static ValueTask<Vb6Value> CallAsync(this Control c, string method, IReadOnlyList<Vb6Value> args, VbObject? callingForm) =>
        CallAsync(c, method, args, callingForm, null);

    internal static ValueTask<Vb6Value> CallAsync(this Vb6Value receiver, string method, IReadOnlyList<Vb6Value> args, VbObject? callingForm) =>
        CallAsync((Control)receiver.Value!, method, args, callingForm, receiver);

    private static async ValueTask<Vb6Value> CallAsync(Control c, string method, IReadOnlyList<Vb6Value> args,
        VbObject? callingForm, Vb6Value? receiver)
    {
        VBProps.RefuseIfRemoved(c);
        if (c is VBListView list && method.Equals("StartLabelEdit", StringComparison.OrdinalIgnoreCase) && args.Count == 0)
        {
            await list.StartLabelEdit();
            return Vb6Value.Nothing;
        }
        if (c is VBTreeView tree && method.Equals("StartLabelEdit", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Count != 0) throw new NotImplementedException();
            await tree.StartLabelEditAsync();
            return Vb6Value.Nothing;
        }
        // A CommonDialog's ShowOpen and the rest wait for the dialog (#1084).
        if (c is VBCommonDialog dialog && VBCommonDialog.Handles(method))
            return await dialog.CallAsync(method, args);
        if (FormRoot.View(c) is { } view && method.Equals("show", StringComparison.OrdinalIgnoreCase) && IsModal(args))
        {
            var program = view.Context.Program
                          ?? throw new NotImplementedException("Show vbModal needs a program of forms, which this host doesn't run (#822).");
            var owner = args.Count > 1 && !args[1].IsMissing ? args[1].Value as VbObject : callingForm;
            await program.ShowModal(view, owner is { FormLoaded: true, FormWindow: IRuntimeFormView { NativeWindow: { IsVisible: true } window } }
                ? window : null);
            return Vb6Value.Nothing;
        }
        // Early-bound, late-bound and as a statement alike. A Validate that cancels is 380 (measured, #7947).
        if (FormRoot.View(c) is { } validated && args.Count == 0
            && method.Equals("ValidateControls", StringComparison.OrdinalIgnoreCase))
        {
            if (await FocusMoves.Refuses(validated.Context))
                throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
            return Vb6Value.Nothing;
        }
        return Call(c, method, args, receiver);
    }

    // Show's style: 0 is modeless and 1 modal, converted as CInt converts it, so 0.6 is modal and 1.5 is 2. Anything else is
    // 5, "Invalid procedure call or argument", after the form has loaded (measured, #822).
    private static bool IsModal(IReadOnlyList<Vb6Value> args)
    {
        // Null is 13 as either argument, and Empty as the owner (measured, #7995).
        if (args.Count > 0 && args[0].IsNull || args.Count > 1
                && (args[1].IsNull || args[1].Type == Vb6Value.ValueType.EmptyVariant || args[1].Type == Vb6Value.ValueType.Error && !args[1].IsMissing))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (args.Count == 0 || args[0].IsMissing)
            return false;
        var style = Convert.ToInt32(VB6BuiltIns.NumericArgument(args[0], Vb6Value.ValueType.Integer).Value,
            System.Globalization.CultureInfo.InvariantCulture);
        return style switch
        {
            0 => false,
            1 => true,
            _ => throw new VBRunTimeException(VBStandardError.InvalidProcedureCall),
        };
    }
}
