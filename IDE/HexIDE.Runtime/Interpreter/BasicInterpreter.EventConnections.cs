using System.Threading.Tasks;
using Antlr4.Runtime;
using Avalonia.Controls;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Runtime.Interpreter;

public partial class BasicInterpreter
{
    /// <summary>
    /// <c>Set o.Field = value</c>, and what <c>CallByName</c> does the same way: the reference goes into the variable, and a
    /// <c>WithEvents</c> one hears it from then on, whoever sets it (measured, #8018). One that is refused leaves the old
    /// reference and its connection as they were.
    /// </summary>
    internal async Task StoreField(VbObject owner, string name, Vb6Value old, Vb6Value value, ParserRuleContext? context = null)
    {
        var listens = owner.ClassDef.PrePass.WithEventsNames.Contains(name);
        if (listens)
            CheckListened(owner, name, value, context);
        var root = listens && value.Value is Control given ? ListeningRoot(owner, name, given, context) : null;
        AddRef(value);
        try
        {
            ExecutionContext.TryUpdateVariable(owner.InstanceEnv, name, value, context);
        }
        catch
        {
            await ReleaseRef(value);
            throw;
        }
        if (listens)
        {
            // The old one is let go of before its reference is, so what its Terminate raises isn't heard.
            if (old.Value is VbObject oldSource)
                oldSource.RemoveSink(owner, name);
            else if (old.Value is Control oldControl)
                ControlEvents.Unadvise(oldControl, owner, name);
            if (value.Value is VbObject source)
                source.AddSink(new EventSink(Vb6Value.NewObject(owner), name));
            else if (value.Value is Control control && root is not null)
                ControlEvents.Advise(control, owner, root, name);
        }
        await ReleaseRef(old);
    }

    /// <summary>
    /// Raises what VB6 raises for an object that <paramref name="listener"/>'s <c>WithEvents</c> variable can't hold, before anything
    /// changes: 13 for what isn't of its declared type, one of VB's own objects or a Font included, and 459 for an MDI form given to
    /// one <c>As Form</c>, which a plain variable takes (measured, #8018).
    /// </summary>
    internal void CheckListened(VbObject listener, string name, Vb6Value value, ParserRuleContext? context)
    {
        if (value.Value is null || !listener.InstanceEnv.TryGetVariableLocation(name, out var slot))
            return;
        var declared = ExecutionContext.State.ReceiverReadViewOf(slot);
        if (listener.ClassDef.PrePass.FormWithEventsNames.Contains(name))
        {
            // As MDIForm has no view of its own.
            if (value.Value is not VbObject { ClassDef: { Kind: InterpreterModuleKind.Form } form } || declared is null && !form.IsMdiForm)
                throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
            if (declared is not null && form.IsMdiForm)
                throw new VBRunTimeException(context, VBStandardError.ThisComponentDoesntSupportTheSetOfEvents);
        }
        else if (declared is not null)
        {
            if (ControlObjectType.IsControlClass(declared) ? value.Value is not Control : value.Value is not (VbObject or VBUserControl))
                throw new VBRunTimeException(context, VBStandardError.TypeMismatch);
            ModuleExecutionContext.CheckObjectStore(value, declared, context);
        }
    }

    // The form that hears the control. A control array's element can't be held (459, measured).
    private static IModuleExecutionRoot ListeningRoot(VbObject owner, string name, Control control, ParserRuleContext? context)
    {
        if (control is VBTabStrip)
            throw TabStripMembers.Refused("WithEvents");
        if (VBProps.GetIndex(control) is not null)
            throw new VBRunTimeException(context, VBStandardError.ThisComponentDoesntSupportTheSetOfEvents);
        // Refused, as the class's own Set of it is, rather than stored and not heard.
        return FormRoot.Execution(owner.FormWindow)
            ?? throw new NotImplementedException($"A class's WithEvents {name} holding a control is not implemented (#8338)");
    }
}
