using Avalonia.Controls;
using Avalonia.Threading;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.BuiltinControls;

internal sealed partial class VBTreeView : Decorator, ICSharpPropertyBag, IHoldsTags
{
    IEnumerable<InBoxTag> IHoldsTags.Tags => Nodes.Tags;

    private const double RowHeight = 16;
    private readonly Canvas labelHost = new();

    internal TreeNodes Nodes { get; }

    internal int ClientEdge { get; private set; } = 2;

    // Height is the declared .frm twips converted to pixels by the loader, available before layout.
    internal long GetVisibleCount()
    {
        UpdateScroll();
        return WholeRows;
    }

    internal void LoadEdge(int appearance, int borderStyle)
    {
        sunken = appearance == 1;
        singleBorder = borderStyle == 1;
        ClientEdge = (sunken ? 2 : 0) + (singleBorder ? 1 : 0);
        InvalidateArrange();
        InvalidateVisual();
    }

    private bool sunken = true;
    private bool singleBorder;

    public VBTreeView()
    {
        Child = labelHost;
        Focusable = true;
        PointerPressed += HandlePointerPressed;
        Nodes = new TreeNodes(() => Dispatcher.UIThread.Post(() => Nodes!.ProcessPendingSort(), DispatcherPriority.Background)) { Control = this };
        Nodes.Changed += () => { UpdateScroll(); InvalidateArrange(); InvalidateVisual(); };
        Nodes.ScrollIntoView = EnsureNodeVisible;
        InitializeScrollBars();
        Nodes.ExpansionChanged += (node, expanded) => Raise(expanded ? "Expand" : "Collapse", new Vb6Value(node));
    }
    private long style = 7;
    private long lineStyle;
    private long labelEdit;
    private double indentation = 1000;
    private bool hideSelection = true;
    private bool singleSel;

    private static readonly HashSet<string> Shared = new(StringComparer.OrdinalIgnoreCase)
    {
        "Name", "Index", "Left", "Top", "Width", "Height", "Visible", "Tag", "ToolTipText", "TabIndex", "TabStop",
        "Container", "Parent", "Object",
    };

    public bool TryGetProperty(string name, out Vb6Value value)
    {
        value = default;
        if (Shared.Contains(name)) return false;
        value = name.ToLowerInvariant() switch
        {
            "nodes" => new(Nodes),
            "selecteditem" => TreeNodes.Wrap(Nodes.SelectedItem),
            "style" => new(style),
            "linestyle" => new(lineStyle),
            "labeledit" => new(labelEdit),
            "indentation" => new((float)indentation * (1440f / 2540)),
            "hideselection" => new(hideSelection),
            "singlesel" => new(singleSel),
            "scroll" => new(scroll),
            "enabled" => new(IsEnabled),
            "checkboxes" => new(Nodes.Checkboxes),
            "sorted" => new(Nodes.Sorted),
            "pathseparator" => new(Nodes.PathSeparator),
            _ => throw new NotImplementedException(),
        };
        return true;
    }

    public bool TrySetProperty(string name, Vb6Value value)
    {
        if (Shared.Contains(name)) return false;
        switch (name.ToLowerInvariant())
        {
            case "style": style = InBoxValues.Within(value, 7); break;
            case "linestyle": lineStyle = InBoxValues.Within(value, 1); break;
            case "labeledit": labelEdit = InBoxValues.Within(value, 1); break;
            case "indentation":
                var number = InBoxValues.Double(value);
                // What VB6 makes of still larger ones, such as 1E+10, is a number run over, and isn't copied (measured, #8913).
                if (number is < 0 or > 786774944) throw TreeNodes.Error(380);
                indentation = ToolbarItems.RoundToHimetric(number);
                break;
            case "hideselection": hideSelection = InBoxValues.Boolean(value); break;
            case "scroll": scroll = InBoxValues.Boolean(value); break;
            case "enabled": IsEnabled = InBoxValues.Boolean(value); break;
            case "singlesel": singleSel = InBoxValues.Boolean(value); break;
            case "checkboxes": Nodes.Checkboxes = InBoxValues.Boolean(value); break;
            case "sorted": Nodes.Sorted = InBoxValues.Boolean(value); break;
            case "pathseparator": Nodes.PathSeparator = InBoxValues.Shown(InBoxValues.Text(value)); break;
            default: throw new NotImplementedException();
        }
        UpdateScroll();
        InvalidateArrange();
        InvalidateVisual();
        return true;
    }

    internal void SetObjectProperty(string name, Vb6Value value)
    {
        switch (name.ToLowerInvariant())
        {
            case "nodes": throw TreeNodes.Error(383);
            case "selecteditem":
                if (value.Value is not null && value.Value is not TreeNode) throw new NotImplementedException();
                Nodes.SelectedItem = (TreeNode?)value.Value;
                break;
            default: throw new NotImplementedException();
        }
    }

    internal void LoadHimetricIndentation(double value) => indentation = value;

    /// <summary>For a control array's new element (measured, #9011).</summary>
    internal void CopyTo(VBTreeView element)
    {
        (element.style, element.lineStyle, element.labelEdit, element.indentation) = (style, lineStyle, labelEdit, indentation);
        (element.hideSelection, element.singleSel, element.scroll) = (hideSelection, singleSel, scroll);
        Nodes.CopyTo(element.Nodes);
    }
}
