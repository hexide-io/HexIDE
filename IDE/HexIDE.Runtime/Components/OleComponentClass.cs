using Avalonia.Controls;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using static HexIDE.Runtime.Components.VBProperties;

namespace HexIDE.Runtime.Components;

internal sealed class OleComponentClass : ComponentBaseClass
{
    // The enum comments are the four spellings in the VB6 IDE captures (oracle PR #6449).
    internal enum Activation
    {
        [Vb6Name("Manual")] Manual = 0,
    }

    internal enum Display
    {
        [Vb6Name("Icon")] Icon = 1,
    }

    internal enum ObjectTypeAllowed
    {
        [Vb6Name("Embedded")] Embedded = 1,
    }

    internal enum Sizing
    {
        [Vb6Name("Stretch")] Stretch = 1,
    }

    // The defaults and saved settings were read in VB6 SP6 (#856 and oracle PR #5333).
    internal static readonly PropertyClass<Activation> AutoActivate = new("AutoActivate", "When the OLE object activates.", PropertyCategory.Behavior, (Activation)2);
    internal static readonly PropertyClass<Display> DisplayType = new("DisplayType", "How the OLE object is displayed.", PropertyCategory.Appearance);
    internal static readonly PropertyClass<ObjectTypeAllowed> OLETypeAllowed = new("OLETypeAllowed", "Whether the container accepts linked or embedded objects.", PropertyCategory.Behavior, (ObjectTypeAllowed)2);
    internal static readonly PropertyClass<Sizing> SizeMode = new("SizeMode", "How the OLE object is sized within the container.", PropertyCategory.Appearance);
    internal static readonly PropertyClass<string> Class = new("Class", "The registered class of the OLE object.", PropertyCategory.Misc, "");
    internal static readonly PropertyClass<string> SourceDoc = new("SourceDoc", "The source document of the OLE object.", PropertyCategory.Misc, "");
    internal static readonly PropertyClass<string> SourceItem = new("SourceItem", "The item within the source document.", PropertyCategory.Misc, "");
    internal static readonly PropertyClass<string> HostName = new("HostName", "The container name supplied to the OLE server.", PropertyCategory.Misc, "");
    internal static readonly PropertyClass<string> DataField = new("DataField", "The field used for data binding.", PropertyCategory.Misc, "");
    internal static readonly PropertyClass<bool> AutoVerbMenu = new("AutoVerbMenu", "Whether the container automatically shows the OLE object's verb menu.", PropertyCategory.Behavior, true);
    internal static readonly PropertyClass<bool> OLEDropAllowed = new("OLEDropAllowed", "Whether OLE objects can be dropped into the container.", PropertyCategory.Behavior);
    internal static readonly PropertyClass<int> DragMode = new("DragMode", "How dragging starts.", PropertyCategory.Behavior);
    internal static readonly PropertyClass<int> MiscFlags = new("MiscFlags", "Additional flags for the OLE container.", PropertyCategory.Behavior);
    internal static readonly PropertyClass<int> UpdateOptions = new("UpdateOptions", "When a linked OLE object is updated.", PropertyCategory.Behavior);
    internal static readonly PropertyClass<int> Verb = new("Verb", "The OLE verb selected for the object.", PropertyCategory.Behavior);

    // The values were read back, but no comment spellings were captured for these properties on OLE.
    internal static readonly PropertyClass<int> Appearance = new("Appearance", AppearanceProperty.Description, PropertyCategory.Appearance, 1);
    internal static readonly PropertyClass<int> BackStyle = new("BackStyle", "Whether the container background is opaque or transparent.", PropertyCategory.Appearance, 1);
    internal static readonly PropertyClass<int> BorderStyle = new("BorderStyle", BorderStyleProperty.Description, PropertyCategory.Appearance, 1);
    internal static readonly PropertyClass<int> MousePointer = new("MousePointer", MousePointerProperty.Description, PropertyCategory.Misc);

    private OleComponentClass() : base([
        AutoActivate, DisplayType, OLETypeAllowed, SizeMode, Class, SourceDoc, SourceItem, HostName, DataField,
        AutoVerbMenu, OLEDropAllowed, DragMode, MiscFlags, UpdateOptions, Verb,
        Appearance, BackColorProperty, BackStyle, BorderStyle, MousePointer,
        HelpContextIDProperty, WhatsThisHelpIdProperty, CausesValidationProperty,
        EnabledProperty, TabIndexProperty, TabStopProperty,
        OleObjectBlobProperty, MouseIconProperty, DragIconProperty])
    {
    }

    static OleComponentClass()
    {
        BackColorProperty.OverrideDefault<OleComponentClass>(VBColor.FromSystemColor(VbSystemColor.Window));
    }

    public override string Name => "OLE";
    public override string VBTypeName => "VB.OLE";

    // VB6 saves an empty one among the Labels, and draws it under a CommandButton and in file order with a Label, in the
    // designer and as it runs (measured, #7943). One holding an object wasn't measured, and may have a window once activated.
    public override bool IsWindowless => true;

    protected override Control InstantiateInternal(ComponentInstance instance) => new VBOLE(instance);

    internal static ComponentBaseClass Instance { get; } = new OleComponentClass();
}
