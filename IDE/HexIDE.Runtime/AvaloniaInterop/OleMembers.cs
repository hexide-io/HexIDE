using System;
using System.Collections.Generic;
using System.Globalization;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.AvaloniaInterop;

// Empty-container measurements from #856 and oracle PR #5333.
internal static class OleMembers
{
    internal static bool TryRead(VBOLE ole, string member, bool hasArgs, out Vb6Value value)
    {
        if (hasArgs) throw Refused(member);
        if (member.Equals(TagProperty.Name, StringComparison.OrdinalIgnoreCase))
            AttachedProperties.RefuseUnreadableCompanionProperty(ole, TagProperty.Name);
        foreach (var raw in ole.Definition.UnknownRawProperties)
            if (raw.Name.Equals(member, StringComparison.OrdinalIgnoreCase))
                throw Refused(member);

        switch (member.ToLowerInvariant())
        {
            // The ordinary extender reads still use the runtime position, parent and control-array index.
            case "left": case "top": case "width": case "height": case "name": case "index": case "container":
                value = default;
                return false;
            case "tabindex":
                value = new Vb6Value(TabOrder.Get(ole));
                return true;
            case "action":
                throw new VBRunTimeException(VBStandardError.PropertyGetCantBeExecutedOnWriteOnlyProperty);
            case "tooltiptext": case "font": case "forecolor":
                throw NoSuchMember();
            case "data": case "datatext": case "lpoleobject": case "object": case "objectacceptformatscount":
            case "objectgetformatscount": case "objectverbscount": case "picture":
                throw NoObject(ole, member);
            case "oletype":
                RequireEmpty(ole, member);
                value = new Vb6Value((short)3);
                return true;
            case "hwnd":
                RequireEmpty(ole, member);
                value = new Vb6Value(0L);
                return true;
            case "appisrunning": case "datachanged": case "pasteok":
                RequireEmpty(ole, member);
                value = new Vb6Value(false);
                return true;
            case "filenumber":
                RequireEmpty(ole, member);
                value = new Vb6Value((short)0);
                return true;
            case "format":
                RequireEmpty(ole, member);
                value = new Vb6Value("");
                return true;
            case "dragicon":
                RequireEmpty(ole, member);
                if (ole.Definition.GetPropertyOrDefault(DragIconProperty) is not null) throw Refused(member);
                value = new Vb6Value(ole.EmptyDragIcon);
                return true;
            case "mouseicon":
                RequireEmpty(ole, member);
                if (ole.Definition.GetPropertyOrDefault(MouseIconProperty) is not null) throw Refused(member);
                value = new Vb6Value(ole.EmptyMouseIcon);
                return true;
            case "tag":
                value = new Vb6Value(ole.Tag as string ?? "");
                return true;
        }

        if (ole.Definition.BaseClass.PropertiesByName.TryGetValue(member, out var property))
        {
            // P2 read an explicitly saved CausesValidation. Its omitted value is unmeasured on OLE.
            if (property == CausesValidationProperty && !ole.Definition.TryGetProperty(CausesValidationProperty, out _))
                throw Refused(member);
            value = ole.Definition.GetBoxedPropertyOrDefault(property) switch
            {
                string text => new Vb6Value(text),
                bool flag => new Vb6Value(flag),
                VBColor color => new Vb6Value((long)color.ToOle()),
                int number when property == HelpContextIDProperty || property == WhatsThisHelpIdProperty => new Vb6Value((long)number),
                int number when number is >= short.MinValue and <= short.MaxValue => new Vb6Value((short)number),
                Enum option when Convert.ToInt32(option, CultureInfo.InvariantCulture) is >= short.MinValue and <= short.MaxValue
                    => new Vb6Value(Convert.ToInt16(option, CultureInfo.InvariantCulture)),
                _ => throw Refused(member),
            };
            return true;
        }

        throw Refused(member);
    }

    internal static void CheckWrite(VBOLE ole, string member, IReadOnlyList<Vb6Value>? args, Vb6Value value)
    {
        if (args is not null) throw Refused(member);
        switch (member.ToLowerInvariant())
        {
            case "left": case "top": case "width": case "height": case "name": case "index":
                return;
            case "action" when value.Type == Vb6Value.ValueType.Integer && value.Value is 7:
                throw NoObject(ole, member);
        }
        throw Refused(member);
    }

    internal static Vb6Value Call(VBOLE ole, string member, IReadOnlyList<Vb6Value> args)
    {
        switch (member.ToLowerInvariant())
        {
            case "doverb" when args.Count == 0:
                throw NoObject(ole, member);
            case "delete" when args.Count == 0:
                RequireEmpty(ole, member);
                return Vb6Value.Nothing;
            case "createembed" when args.Count == 1 && args[0].Value is "":
                RequireEmpty(ole, member);
                throw new VBRunTimeException(VBStandardError.ClassIsNotSet);
            default:
                throw Refused(member);
        }
    }

    private static VBRunTimeException NoObject(VBOLE ole, string member)
    {
        RequireEmpty(ole, member);
        return new VBRunTimeException(VBStandardError.NoObject);
    }

    private static VBRunTimeException NoSuchMember() => new(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);

    private static void RequireEmpty(VBOLE ole, string member)
    {
        if (ole.HasObjectState) throw Refused(member);
    }

    internal static NotImplementedException Refused(string member) => new($"OLE.{member} is not implemented (#858).");
}
