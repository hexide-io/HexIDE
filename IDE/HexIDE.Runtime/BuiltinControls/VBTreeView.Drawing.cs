using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components.InBox;

namespace HexIDE.Runtime.BuiltinControls;

internal sealed partial class VBTreeView
{
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.DrawRectangle(Brushes.White, null, new Rect(Bounds.Size));
        VBClientEdge.Draw(context, Bounds.Size, sunken, singleBorder);
        using var clip = context.PushClip(new Rect(ClientEdge, ClientEdge,
            ClientWidth, ClientHeight));
        var row = 0;
        foreach (var root in Nodes.Roots) DrawNode(root, 0);

        void DrawNode(TreeNode node, int depth)
        {
            const double height = RowHeight;
            var step = indentation * 96 / 2540;
            var x = ClientEdge + (depth + 1) * step - horizontal.Value;
            var y = ClientEdge + (row++ - vertical.Value) * height;
            var center = y + height / 2;
            var branch = x - step / 2;
            var pen = new Pen(Brushes.Gray, 1);
            if (depth > 0 || lineStyle == 1)
            {
                if ((style & 4) != 0)
                {
                    context.DrawLine(pen, new Point(branch, y), new Point(branch, center));
                    context.DrawLine(pen, new Point(branch, center), new Point(x, center));
                    if (node.Next is not null)
                        context.DrawLine(pen, new Point(branch, center), new Point(branch, y + SubtreeRows(node) * height));
                }
                if ((style & 2) != 0 && node.ChildNodes.Count > 0)
                {
                    context.DrawRectangle(Brushes.White, pen, new Rect(branch - 4, center - 4, 8, 8));
                    context.DrawLine(pen, new Point(branch - 2, center), new Point(branch + 2, center));
                    if (!node.Expanded)
                        context.DrawLine(pen, new Point(branch, center - 2), new Point(branch, center + 2));
                }
            }
            if (Nodes.Checkboxes)
            {
                context.DrawRectangle(Brushes.White, pen, new Rect(x, center - 6, 12, 12));
                if (node.Checked)
                {
                    context.DrawLine(new Pen(Brushes.Black, 2), new Point(x + 2, center), new Point(x + 5, center + 3));
                    context.DrawLine(new Pen(Brushes.Black, 2), new Point(x + 5, center + 3), new Point(x + 10, center - 3));
                }
                x += 16;
            }
            var focused = IsFocused && IsEnabled;
            var selected = node.Selected && (focused || !hideSelection);
            var text = new FormattedText(node.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, node.Bold ? FontWeight.Bold : FontWeight.Normal),
                13, selected && focused ? Brushes.White : selected && !IsEnabled ? SystemBrush(VbSystemColor.Graytext)
                    : VBColor.FromOle(node.ForeColor).ToBrush());
            if (!selected && node.BackColor != unchecked((int)0x80000005))
                context.DrawRectangle(VBColor.FromOle(node.BackColor).ToBrush(), null, new Rect(x, y, text.Width + 4, height));
            // Without the focus it's on the button's grey, and a disabled TreeView's text is grey too (measured, #1086).
            if (selected)
                context.DrawRectangle(focused ? Brushes.Navy : SystemBrush(VbSystemColor.Btnface), null,
                    new Rect(x, y, text.Width + 4, height));
            context.DrawText(text, new Point(x + 2, y));
            if (node.Expanded)
                foreach (var child in node.ChildNodes) DrawNode(child, depth + 1);
        }
    }

    private static IBrush SystemBrush(VbSystemColor color) => VBColor.FromSystemColor(color).ToBrush();

    private static int SubtreeRows(TreeNode node) => 1 +
        (node.Expanded ? node.ChildNodes.Sum(SubtreeRows) : 0);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsFocusedProperty || change.Property == IsEnabledProperty) InvalidateVisual();
    }
}
