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
        var root = listens && value.Value is Control ? FormRoot.Execution(owner.FormWindow) : null;
        if (root is not null)
            RefuseListening(owner, name, value, context);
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
            // A class can't listen to a control yet (#8338).
            else if (value.Value is Control control && root is not null)
                ControlEvents.Advise(control, owner, root, name);
        }
        await ReleaseRef(old);
    }

    // What a form's WithEvents variable can't hold: a control of another kind is 13, and an element of a control array 459 (measured).
    private void RefuseListening(VbObject owner, string name, Vb6Value value, ParserRuleContext? context)
    {
        if (value.Value is VBTabStrip)
            throw TabStripMembers.Refused("WithEvents");
        if (value.Value is Control control && VBProps.GetIndex(control) is not null)
            throw new VBRunTimeException(context, VBStandardError.ThisComponentDoesntSupportTheSetOfEvents);
        if (owner.InstanceEnv.TryGetVariableLocation(name, out var slot)
            && ExecutionContext.State.ReceiverReadViewOf(slot) is { } view && ControlObjectType.IsControlClass(view))
            ModuleExecutionContext.CheckObjectStore(value, view, context);
    }
}
