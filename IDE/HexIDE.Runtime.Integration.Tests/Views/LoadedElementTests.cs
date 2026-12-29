using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// What <c>Load</c> gives a library control's new array element (#9011): what code has set on the first one, and the items it has added, but for what a form's
/// file has no place for. Every answer is VB6's own to this very program, SP6, native and p-code alike (2026-12-26): the-members-every-control-has.md.
/// </summary>
public class LoadedElementTests
{
    // The control, the property, what it's set to, how it reads then, and how the new element's reads.
    private static readonly string[] Settings =
    [
        "ListView|View|3|3|3",
        "ListView|GridLines|True|True|True",
        "ListView|FullRowSelect|True|True|True",
        "ListView|LabelEdit|1|1|1",
        "ListView|HideSelection|False|False|False",
        "ListView|Sorted|True|True|True",
        "ListView|SortOrder|1|1|1",
        "ListView|MultiSelect|True|True|True",
        "ListView|Checkboxes|True|True|True",
        "ListView|BackColor|255|255|255",
        "ListView|ForeColor|65280|65280|65280",
        "ListView|Arrange|1|1|1",
        "ListView|LabelWrap|False|False|False",
        "ListView|AllowColumnReorder|True|True|True",
        "ListView|FlatScrollBar|True|True|True",
        "ListView|HotTracking|True|True|True",
        "ListView|HoverSelection|True|True|True",
        "ListView|TextBackground|1|1|1",
        "ListView|PictureAlignment|2|2|2",
        "ListView|Font.Name|\"Arial\"|Arial|Arial",
        "ListView|Font.Bold|True|True|True",
        "ListView|Tag|\"g\"|g|g",
        "ListView|ToolTipText|\"t\"|t|t",
        "ListView|Enabled|False|False|False",
        "TreeView|Style|6|6|6",
        "TreeView|LineStyle|1|1|1",
        "TreeView|Indentation|600|599.811|599.811",
        "TreeView|LabelEdit|1|1|1",
        "TreeView|PathSeparator|\"/\"|/|/",
        "TreeView|Sorted|True|True|True",
        "TreeView|HideSelection|False|False|False",
        "TreeView|Checkboxes|True|True|True",
        "TreeView|Scroll|False|False|False",
        "TreeView|SingleSel|True|True|True",
        "TreeView|Tag|\"g\"|g|g",
        "TreeView|ToolTipText|\"t\"|t|t",
        "TreeView|Enabled|False|False|False",
        "ProgressBar|Min|10|10|10",
        "ProgressBar|Max|200|200|200",
        "ProgressBar|Value|50|50|0",
        "ProgressBar|Orientation|1|1|1",
        "ProgressBar|Scrolling|1|1|1",
        "ProgressBar|BorderStyle|1|1|1",
        "ProgressBar|Appearance|0|0|0",
        "ProgressBar|OLEDropMode|1|1|1",
        "ProgressBar|Tag|\"g\"|g|g",
        "ProgressBar|ToolTipText|\"t\"|t|t",
        "ProgressBar|Enabled|False|False|False",
        "ProgressBar|MousePointer|11|11|11",
        "Slider|Min|1|1|1",
        "Slider|Max|50|50|50",
        "Slider|Value|7|7|7",
        "Slider|SmallChange|2|2|2",
        "Slider|LargeChange|9|9|9",
        "Slider|Orientation|1|1|1",
        "Slider|SelectRange|True|True|True",
        "Slider|TickStyle|2|2|2",
        "Slider|TickFrequency|5|5|5",
        "Slider|TextPosition|1|1|1",
        "Slider|BorderStyle|1|1|1",
        "Slider|OLEDropMode|1|1|1",
        "Slider|Tag|\"g\"|g|g",
        "Slider|ToolTipText|\"t\"|t|t",
        "Slider|Enabled|False|False|False",
        "Slider|MousePointer|11|11|11",
        "StatusBar|Style|1|1|1",
        "StatusBar|SimpleText|\"s\"|s|s",
        "StatusBar|Tag|\"g\"|g|g",
        "StatusBar|ToolTipText|\"t\"|t|t",
        "StatusBar|Enabled|False|False|False",
        "TabStrip|Style|1|1|1",
        "TabStrip|Placement|1|1|1",
        "TabStrip|MultiRow|True|True|True",
        "TabStrip|TabWidthStyle|2|2|2",
        "TabStrip|TabFixedHeight|400|400|400",
        "TabStrip|MultiSelect|True|True|True",
        "TabStrip|Separators|True|True|True",
        "TabStrip|TabStyle|1|1|1",
        "TabStrip|OLEDropMode|1|1|1",
        "TabStrip|Tag|\"g\"|g|g",
        "TabStrip|ToolTipText|\"t\"|t|t",
        "TabStrip|Enabled|False|False|False",
        "TabStrip|MousePointer|11|11|11",
        "MSFlexGrid|Rows|6|6|6",
        "MSFlexGrid|Cols|5|5|5",
        "MSFlexGrid|BackColor|255|255|255",
        "MSFlexGrid|ForeColor|65280|65280|65280",
        "MSFlexGrid|BackColorFixed|255|255|255",
        "MSFlexGrid|GridLines|2|2|2",
        "MSFlexGrid|GridLinesFixed|1|1|1",
        "MSFlexGrid|GridColor|255|255|255",
        "MSFlexGrid|GridLineWidth|2|2|2",
        "MSFlexGrid|FillStyle|1|1|1",
        "MSFlexGrid|SelectionMode|1|1|1",
        "MSFlexGrid|AllowBigSelection|False|False|False",
        "MSFlexGrid|HighLight|2|2|2",
        "MSFlexGrid|FocusRect|2|2|2",
        "MSFlexGrid|ScrollBars|1|1|1",
        "MSFlexGrid|WordWrap|True|True|True",
        "MSFlexGrid|RowHeightMin|300|300|300",
        "MSFlexGrid|RowHeight(0)|600|600|240",
        "MSFlexGrid|ColWidth(1)|700|705|960",
        "MSFlexGrid|ColAlignment(1)|4|4|9",
        "MSFlexGrid|TextMatrix(1,1)|\"x\"|x|",
        "MSFlexGrid|TextMatrix(0,1)|\"h\"|h|",
        "MSFlexGrid|Tag|\"g\"|g|g",
        "MSFlexGrid|ToolTipText|\"t\"|t|t",
        "MSFlexGrid|Enabled|False|False|False",
        "MSFlexGrid|MousePointer|11|11|11",
        "MSFlexGrid|ScrollTrack|True|True|True",
        "MSFlexGrid|AllowUserResizing|3|3|3",
        "MSFlexGrid|MergeCells|1|1|1",
        "MSFlexGrid|TextStyle|1|1|1",
        "MSFlexGrid|Redraw|False|False|False",
        "MSFlexGrid|BorderStyle|0|0|0",
        "MSFlexGrid|Appearance|0|0|0",
        "MSFlexGrid|Font.Name|\"Arial\"|Arial|Arial",
        "MSFlexGrid|Font.Size|14|13.5|13.5",
        "MSFlexGrid|Font.Bold|True|True|True",
        "MSFlexGrid|Font.Italic|True|True|True",
        "RichTextBox|Text|\"abc\"|abc|abc",
        "RichTextBox|SelBold|True|True|False",
        "RichTextBox|Locked|True|True|True",
        "RichTextBox|MaxLength|20|20|20",
        "RichTextBox|Tag|\"g\"|g|g",
        "RichTextBox|ToolTipText|\"t\"|t|t",
        "RichTextBox|Enabled|False|False|False",
        "SSTab|Tabs|4|4|4",
        "SSTab|Tab|2|2|2",
        "SSTab|TabsPerRow|2|2|2",
        "SSTab|TabHeight|600|600|600",
        "SSTab|TabMaxWidth|900|900|900",
        "SSTab|Style|1|1|1",
        "SSTab|TabOrientation|1|1|1",
        "SSTab|Caption|\"c\"|c|c",
        "SSTab|TabCaption(1)|\"d\"|d|d",
        "SSTab|TabEnabled(1)|False|False|True",
        "SSTab|ShowFocusRect|False|False|False",
        "SSTab|WordWrap|False|False|False",
        "SSTab|Tag|\"g\"|g|g",
        "SSTab|ToolTipText|\"t\"|t|t",
        "SSTab|Enabled|False|False|False",
        "MaskEdBox|Mask|\"##-##\"|##-##|##-##",
        "MaskEdBox|PromptInclude|False|False|False",
        "MaskEdBox|AllowPrompt|True|True|True",
        "MaskEdBox|AutoTab|True|True|True",
        "MaskEdBox|Text|\"12\"|12|",
        "MaskEdBox|ClipMode|1|1|1",
        "MaskEdBox|MaxLength|9|9|9",
        "MaskEdBox|Tag|\"g\"|g|g",
        "MaskEdBox|ToolTipText|\"t\"|t|t",
        "MaskEdBox|Enabled|False|False|False",
        "ImageList|ImageWidth|20|20|20",
        "ImageList|ImageHeight|21|21|21",
        "ImageList|MaskColor|255|255|255",
        "ImageList|UseMaskColor|False|False|False",
        "ImageList|BackColor|255|255|255",
        "CommonDialog|DialogTitle|\"t\"|t|t",
        "CommonDialog|FileName|\"f.txt\"|f.txt|f.txt",
        "CommonDialog|FilterIndex|1|1|1",
        "CommonDialog|Flags|4|4|4",
        "CommonDialog|Color|255|255|255",
        "CommonDialog|CancelError|True|True|True",
        "CommonDialog|DefaultExt|\"x\"|x|x",
        "CommonDialog|Copies|3|3|3",
        "CommonDialog|FromPage|1|1|1",
        "CommonDialog|ToPage|2|2|2",
        "CommonDialog|Min|1|1|1",
        "CommonDialog|Max|9|9|9",
        "CommonDialog|FontName|\"Arial\"|Arial|Arial",
        "CommonDialog|FontSize|14|14|14",
        "CommonDialog|FontBold|True|True|True",
        "CommonDialog|PrinterDefault|False|False|False",
        "CommonDialog|HelpContext|5|5|5",
        "CommonDialog|HelpFile|\"h\"|h|h",
        "CommonDialog|MaxFileSize|300|300|300",
        "CommonDialog|Orientation|2|2|2",
    ];

    // Those that HexIDE refuses by name, on a control outside an array too. One that it learns goes up to the others.
    private static readonly string[] NotYet =
    [
        "ListView|BorderStyle|1|1|1",
        "ListView|Appearance|0|0|0",
        "ListView|OLEDragMode|1|1|1",
        "ListView|OLEDropMode|1|1|1",
        "ListView|Font.Size|14|13.5|13.5",
        "ListView|Font.Italic|True|True|True",
        "ListView|MousePointer|11|11|11",
        "TreeView|FullRowSelect|True|True|True",
        "TreeView|HotTracking|True|True|True",
        "TreeView|BorderStyle|1|1|1",
        "TreeView|Appearance|0|0|0",
        "TreeView|OLEDragMode|1|1|1",
        "TreeView|OLEDropMode|1|1|1",
        "TreeView|Font.Name|\"Arial\"|Arial|Arial",
        "TreeView|Font.Size|14|13.5|13.5",
        "TreeView|Font.Bold|True|True|True",
        "TreeView|Font.Italic|True|True|True",
        "TreeView|MousePointer|11|11|11",
        "StatusBar|OLEDropMode|1|1|1",
        "StatusBar|Font.Name|\"Arial\"|Arial|Arial",
        "StatusBar|Font.Size|14|13.5|13.5",
        "StatusBar|Font.Bold|True|True|True",
        "StatusBar|Font.Italic|True|True|True",
        "StatusBar|MousePointer|11|11|11",
        "TabStrip|TabMinWidth|700|700.1575|700.1575",
        "TabStrip|Font.Name|\"Arial\"|Arial|Arial",
        "TabStrip|Font.Size|14|13.5|13.5",
        "TabStrip|Font.Bold|True|True|True",
        "TabStrip|Font.Italic|True|True|True",
        "RichTextBox|BackColor|255|255|255",
        "RichTextBox|RightMargin|900|900|900",
        "RichTextBox|BulletIndent|300|300|300",
        "RichTextBox|HideSelection|False|False|False",
        "RichTextBox|AutoVerbMenu|True|True|True",
        "RichTextBox|OLEDropMode|1|1|1",
        "RichTextBox|Font.Name|\"Arial\"|Arial|Arial",
        "RichTextBox|Font.Size|14|13.5|13.5",
        "RichTextBox|Font.Bold|True|True|True",
        "RichTextBox|Font.Italic|True|True|True",
        "RichTextBox|MousePointer|11|11|11",
        "SSTab|BackColor|255|255|255",
        "SSTab|ForeColor|255|255|255",
        "SSTab|OLEDropMode|1|1|1",
        "SSTab|Font.Name|\"Arial\"|Arial|Arial",
        "SSTab|Font.Size|14|13.5|13.5",
        "SSTab|Font.Bold|True|True|True",
        "SSTab|Font.Italic|True|True|True",
        "SSTab|MousePointer|11|11|11",
        "MaskEdBox|PromptChar|\"*\"|*|*",
        "MaskEdBox|Format|\"0.0\"|0.0|0.0",
        "MaskEdBox|BackColor|255|255|255",
        "MaskEdBox|ForeColor|255|255|255",
        "MaskEdBox|BorderStyle|0|0|0",
        "MaskEdBox|Appearance|0|0|0",
        "MaskEdBox|OLEDragMode|1|1|1",
        "MaskEdBox|OLEDropMode|1|1|1",
        "MaskEdBox|Font.Name|\"Arial\"|Arial|Arial",
        "MaskEdBox|Font.Size|14|13.5|13.5",
        "MaskEdBox|Font.Bold|True|True|True",
        "MaskEdBox|Font.Italic|True|True|True",
        "MaskEdBox|MousePointer|11|11|11",
    ];

    // The control, what's done to the first one, and what the new one then says. "e91" is an error's number.
    private static readonly (string Name, string Do, string Answers)[] Items =
    [
        ("ListView", """
            c.View = 3
            c.ColumnHeaders.Add , "h1", "head", 2000
            c.ColumnHeaders.Add , "h2", "second", 900, 1
            c.ColumnHeaders(2).Tag = "ct"
            c.ColumnHeaders(2).Position = 1
            c.Checkboxes = True
            c.MultiSelect = True
            c.ListItems.Add , "k1", "one"
            c.ListItems.Add , "k2", "two"
            c.ListItems.Add , "k3", "three"
            c.ListItems(2).SubItems(1) = "sub"
            c.ListItems(2).Checked = True
            c.ListItems(2).Selected = True
            c.ListItems(2).Bold = True
            c.ListItems(2).ForeColor = 255
            c.ListItems(2).Tag = "it"
            c.ListItems(2).ToolTipText = "tip"
            c.ListItems(2).Ghosted = True
            c.ListItems(2).ListSubItems(1).ForeColor = 65280
            c.ListItems(2).ListSubItems(1).Bold = True
            c.ListItems(2).ListSubItems(1).Tag = "st"
            c.ListItems(2).ListSubItems(1).ToolTipText = "stip"
            c.ListItems(2).ListSubItems(1).Key = "sk"
            Set c.ListItems(3).Tag = Form1
            """, """
            ColumnHeaders.Count = 2
            ColumnHeaders(1).Text = head
            ColumnHeaders(1).Key = h1
            ColumnHeaders(1).Width = 2000.126
            ColumnHeaders(2).Alignment = 1
            ColumnHeaders(2).Tag = ct
            ColumnHeaders(2).Position = 2
            ColumnHeaders(2).SubItemIndex = 1
            ListItems.Count = 3
            ListItems(1).Text = one
            ListItems(2).Text = two
            ListItems(2).Key = k2
            ListItems(2).SubItems(1) = sub
            ListItems(2).Checked = True
            ListItems(1).Selected = False
            ListItems(2).Selected = False
            SelectedItem.Index = e91
            ListItems(2).Bold = False
            ListItems(2).Tag =
            ListItems(2).ToolTipText =
            ListItems(2).Ghosted = False
            ListItems(2).ListSubItems.Count = 1
            ListItems(1).ListSubItems.Count = 0
            ListItems(2).ListSubItems(1).ForeColor = 65280
            ListItems(2).ListSubItems(1).Bold = True
            ListItems(2).ListSubItems(1).Tag =
            ListItems(2).ListSubItems(1).ToolTipText = stip
            ListItems(2).ListSubItems(1).Key = sk
            ListItems(3).Tag.Name = e424
            DropHighlight.Index = e91
            """),
        ("TreeView", """
            c.Checkboxes = True
            c.Nodes.Add , , "r1", "root"
            c.Nodes.Add "r1", 4, "k1", "child"
            c.Nodes.Add "k1", 4, "k2", "grandchild"
            c.Nodes.Add , , "r2", "second"
            c.Nodes(1).Expanded = True
            c.Nodes(2).Selected = True
            c.Nodes(2).Checked = True
            c.Nodes(2).Bold = True
            c.Nodes(2).ForeColor = 255
            c.Nodes(2).BackColor = 65280
            c.Nodes(2).Tag = "nt"
            c.Nodes(1).Sorted = True
            Set c.Nodes(4).Tag = Form1
            """, """
            Nodes.Count = 4
            Nodes(1).Text = root
            Nodes(2).Text = child
            Nodes(3).Text = grandchild
            Nodes(4).Text = second
            Nodes(2).Key = k1
            Nodes(2).Parent.Key = r1
            Nodes(3).Parent.Key = k1
            Nodes(3).FullPath = root\child\grandchild
            Nodes(1).Expanded = True
            Nodes(2).Expanded = True
            Nodes(2).Selected = True
            SelectedItem.Key = k1
            Nodes(2).Checked = True
            Nodes(2).Bold = True
            Nodes(2).ForeColor = 255
            Nodes(2).BackColor = 65280
            Nodes(2).Tag =
            Nodes(1).Sorted = True
            Nodes(4).Tag.Name = e424
            """),
        ("StatusBar", """
            c.Panels(1).Text = "first"
            c.Panels.Add , "k", "one", 6
            c.Panels(2).Tag = "pt"
            c.Panels(2).ToolTipText = "tip"
            c.Panels(2).AutoSize = 1
            c.Panels(2).MinWidth = 700
            c.Panels(2).Alignment = 1
            c.Panels(2).Bevel = 2
            c.Panels(2).Enabled = False
            Set c.Panels(1).Picture = LoadPicture("@bmp")
            c.Panels.Add , "h", "hidden"
            c.Panels(3).Visible = False
            c.Panels(1).Width = 1800
            """, """
            Panels.Count = 3
            Panels(1).Text = first
            Panels(1).Width = 1800
            Panels(1).Picture.Type = 1
            Panels(2).Text = one
            Panels(2).Key = k
            Panels(2).Style = 6
            Panels(2).Tag = pt
            Panels(2).ToolTipText = tip
            Panels(2).AutoSize = 1
            Panels(2).MinWidth = 700.1575
            Panels(2).Alignment = 1
            Panels(2).Bevel = 2
            Panels(2).Enabled = False
            Panels(3).Visible = False
            """),
        ("TabStrip", """
            c.Tabs(1).Caption = "first"
            c.Tabs.Add , "k", "second"
            c.Tabs.Add , , "third"
            c.Tabs(2).Tag = "tt"
            c.Tabs(2).ToolTipText = "tip"
            c.Tabs(2).HighLighted = True
            c.Tabs(3).Selected = True
            """, """
            Tabs.Count = 3
            Tabs(1).Caption = first
            Tabs(2).Caption = second
            Tabs(2).Key = k
            Tabs(2).Tag = tt
            Tabs(2).ToolTipText = tip
            Tabs(2).HighLighted = False
            Tabs(3).Selected = False
            SelectedItem.Index = 1
            Tabs(1).ToolTipText =
            Tabs(1).HighLighted = False
            """),
        ("ImageList", """
            c.ListImages.Add , "k", LoadPicture("@bmp")
            c.ListImages.Add , , LoadPicture("@bmp")
            c.ListImages(1).Tag = "lt"
            """, """
            ListImages.Count = 2
            ListImages(1).Key = k
            ListImages(1).Tag = lt
            ListImages(1).Picture.Type = 1
            ListImages(2).Key =
            ImageWidth = 16
            ImageHeight = 12
            """),
        ("RichTextBox", """
            c.Text = "abc def"
            c.SelStart = 0
            c.SelLength = 3
            c.SelBold = True
            c.SelColor = 255
            c.SelStart = 5
            """, """
            Text = abc def
            SelStart = 0
            SelBold = True
            """),
        ("SSTab", """
            c.TabCaption(1) = "second"
            c.TabVisible(1) = False
            c.TabEnabled(2) = False
            Set c.TabPicture(0) = LoadPicture("@bmp")
            c.Tab = 2
            """, """
            TabCaption(1) = second
            TabVisible(1) = True
            TabEnabled(2) = True
            TabPicture(0).Type = 1
            Tab = 2
            Rows = 1
            """),
        ("MaskEdBox", """
            c.Mask = "##-##"
            c.Text = "12-34"
            c.SelStart = 2
            """, """
            Mask = ##-##
            Text = __-__
            ClipText =
            SelStart = 0
            MaxLength = 5
            """),
        ("MSFlexGrid", """
            c.Rows = 6
            c.Cols = 5
            c.FixedRows = 2
            c.TextMatrix(3, 3) = "x"
            c.Row = 4
            c.Col = 3
            c.RowSel = 5
            c.CellBackColor = 255
            c.RowHeight(1) = 600
            c.TopRow = 3
            """, """
            Rows = 6
            Cols = 5
            FixedRows = 2
            Row = 2
            RowSel = 2
            TextMatrix(3, 3) =
            CellBackColor = 0
            RowHeight(1) = 240
            TopRow = 2
            """),
        ("TreeView", """
            c.Nodes.Add , , "a", "a"
            c.Nodes.Add , , "b", "b"
            c.Nodes.Add "a", 4, "a1", "a1"
            c.Nodes.Add "a1", 4, "a11", "a11"
            c.Nodes.Add "b", 4, "b1", "b1"
            c.Nodes.Add "a", 3, "a0", "a0"
            c.Nodes.Add "b1", 4, "b11", "b11"
            c.Nodes("b").Expanded = True
            Set c.DragIcon = LoadPicture("@ico")
            """, """
            Nodes(1).Key = a
            Nodes(2).Key = b
            Nodes(3).Key = a1
            Nodes(4).Key = a11
            Nodes(5).Key = b1
            Nodes(6).Key = a0
            Nodes(7).Key = b11
            Nodes("a").Expanded = True
            Nodes("b").Expanded = True
            Nodes("a1").Expanded = True
            Nodes("b1").Expanded = True
            Nodes("a11").Expanded = False
            Nodes("a0").Expanded = False
            Nodes("a0").Next.Key = e91
            Nodes("a").Next.Key = b
            Nodes("b").FirstSibling.Key = a
            SelectedItem.Key = e91
            DragIcon.Type = 3
            """),
        ("StatusBar", """
            Set c.Panels(1).Tag = Form1
            c.Panels.Add
            c.Panels(2).Tag = 42
            c.Panels.Add
            c.Panels(3).Tag = Array(1, 2)
            c.Panels(3).AutoSize = 2
            """, """
            Panels(1).Tag.Name = e424
            Panels(1).Tag =
            Panels(2).Tag = 42
            Panels(3).Tag =
            Panels(3).AutoSize = 2
            Panels(3).Width = 1440
            """),
        ("TabStrip", """
            Set c.Tabs(1).Tag = Form1
            c.Tabs.Add
            c.Tabs(2).Tag = 42
            c.Tabs.Clear
            c.Tabs.Add , "x", "only"
            c.Tabs(1).Tag = 42
            """, """
            Tabs.Count = 1
            Tabs(1).Caption = only
            Tabs(1).Tag = 42
            SelectedItem.Index = 1
            """),
        ("ImageList", """
            c.ListImages.Add , "k", LoadPicture("@bmp")
            c.ListImages(1).Tag = 42
            """, """
            ListImages.Count = 1
            ListImages(1).Tag = 42
            ListImages(1).Key = k
            """),
        ("Slider", """
            c.Max = 50
            c.Text = "tx"
            c.SelectRange = True
            c.SelStart = 3
            c.SelLength = 4
            c.Value = 20
            """, """
            Max = 50
            Text =
            SelectRange = True
            SelStart = 3
            SelLength = 4
            Value = 20
            """),
        ("MSFlexGrid", """
            c.RowHeightMin = 600
            c.FormatString = "A|B|C"
            """, """
            RowHeight(0) = 600
            FormatString = A|B|C
            Cols = 3
            TextMatrix(0, 1) = B
            """),
        ("CommonDialog", """
            c.FontName = "Arial"
            c.FontItalic = True
            c.FontUnderline = True
            c.FontStrikethru = True
            c.HelpCommand = 3
            c.HelpKey = "k"
            c.FileName = "C:\x.txt"
            """, """
            FontName = Arial
            FontItalic = True
            FontUnderline = True
            FontStrikethru = True
            HelpCommand = 3
            HelpKey = k
            FileName = C:\x.txt
            FileTitle =
            """),
        ("MaskEdBox", """
            c.MaxLength = 9
            c.Text = "abc"
            Set c.DragIcon = LoadPicture("@ico")
            """, """
            MaxLength = 9
            Text =
            Mask =
            DragIcon.Type = 3
            """),
        ("SSTab", """
            c.Tabs = 5
            c.TabsPerRow = 2
            c.Tab = 4
            c.TabCaption(4) = "five"
            c.Tabs = 4
            """, """
            Tabs = 4
            Tab = 0
            TabCaption(3) = Tab 3
            Rows = 2
            """),
    ];

    public static TheoryData<string> Rows => new(Settings);
    public static TheoryData<string> Refused => new(NotYet);
    public static TheoryData<int> Programs => new(Enumerable.Range(0, Items.Length));

    [AvaloniaTheory]
    [MemberData(nameof(Rows))]
    public async Task A_setting_from_code(string row)
    {
        // Off Windows Font.Name takes only a font that's there (#6873), and a Linux machine may not have Arial.
        var fonts = Avalonia.Media.FontManager.Current.SystemFonts.Select(font => font.Name).ToList();
        if (row.Contains("|Font.Name|") && !fonts.Contains("Arial")) row = row.Replace("Arial", fonts[0]);
        var x = row.Split('|', 5);
        (await Run(x[0], $"c.{x[1]} = {x[2]}", $"    Debug.Print c.{x[1]} & \" > \" & z.{x[1]}\n")).Should().Equal($"{x[3]} > {x[4]}");
    }

    [AvaloniaTheory]
    [MemberData(nameof(Refused))]
    public async Task A_setting_that_HexIDE_refuses(string row)
    {
        var x = row.Split('|', 5);
        var run = () => Run(x[0], $"c.{x[1]} = {x[2]}", $"    Debug.Print c.{x[1]} & \" > \" & z.{x[1]}\n");
        await run.Should().ThrowAsync<NotImplementedException>();
    }

    [AvaloniaTheory]
    [MemberData(nameof(Programs))]
    public async Task What_code_has_added(int program)
    {
        var (name, statements, answers) = Items[program];
        var lines = answers.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var bitmap = Path.GetTempFileName();
        var icon = Path.GetTempFileName();
        try
        {
            await File.WriteAllBytesAsync(bitmap, Bitmap, TestContext.Current.CancellationToken);
            await File.WriteAllBytesAsync(icon, SavePictureTests.Fixture("x.ico"), TestContext.Current.CancellationToken);
            (await Run(name, statements.Replace("@bmp", bitmap).Replace("@ico", icon), string.Concat(lines.Select(line =>
            {
                var member = line[..line.IndexOf(" =", StringComparison.Ordinal)];
                return $"    b = \"\": Err.Clear: b = z.{member}: If Err.Number Then b = \"e\" & Err.Number\n    Debug.Print RTrim(\"{member.Replace("\"", "\"\"")} = \" & b)\n";
            })))).Should().Equal(lines);
        }
        finally
        {
            File.Delete(bitmap);
            File.Delete(icon);
        }
    }

    // 16 by 12 pixels, one bit each, as in the measurement.
    private static byte[] Bitmap
    {
        get
        {
            var file = new byte[62 + 12 * 4];
            (file[0], file[1], file[2], file[10], file[14], file[18], file[22], file[26], file[28]) = ((byte)'B', (byte)'M', (byte)file.Length, 62, 40, 16, 12, 1, 1);
            (file[58], file[59], file[60]) = (255, 255, 255);
            return file;
        }
    }

    /// <summary>VB6 has an error for this one, 372. HexIDE says by name what it doesn't do.</summary>
    [AvaloniaFact]
    public async Task A_ListView_with_pictures_in_its_items_is_refused()
    {
        var run = () => Run("ListView", "c.ColumnHeaders.Add , , \"h\"\nSet c.ColumnHeaders(1).Tag = Form1", "");
        await run.Should().ThrowAsync<NotImplementedException>().WithMessage("*ListView*(#1085)*");
    }

    /// <summary>With its ImageList bound and no item that uses it, VB6 loads the ListView, and the new one is bound too.</summary>
    [AvaloniaFact]
    public void A_ListView_keeps_its_ImageList()
    {
        var form = MembersOfEveryControlTests.FormWith("ListView", ["      Index           =   0"]).ReplaceLineEndings("\n").Replace("\nEnd\n",
            "\n   Begin MSComctlLib.ImageList Pictures\n      Left = 3000\n      Top = 120\n      _ExtentX = 1005\n      _ExtentY = 1005\n      _Version = 393216\n   End\nEnd\n");
        using var run = OptionTabStopTests.Start((form + $"""
            Private Sub Form_Load()
                Pictures.ImageWidth = 16: Pictures.ImageHeight = 16
                Pictures.ListImages.Add , , {PictureThroughAFormTests.PictureFile("x.ico")}
                Set xListView(0).SmallIcons = Pictures
                xListView(0).ListItems.Add , "z", "zebra"
                xListView(0).ListItems.Add , "a", "ape"
                xListView(0).Sorted = True
                xListView(0).HideColumnHeaders = True
                Load xListView(1)
                Caption = xListView(1).SmallIcons.Name & xListView(1).ListItems.Count & xListView(1).ListItems(1).Text & xListView(1).HideColumnHeaders & xListView(1).Sorted
            End Sub

            """).ReplaceLineEndings("\r\n"));
        run.Errors.Should().BeEmpty();
        run.Window.Title.Should().Be("Pictures2apeTrueTrue");
    }

    /// <summary>The new element's pointer is set as well, not only read (#9011).</summary>
    [AvaloniaTheory]
    [InlineData("Slider")]
    [InlineData("MSFlexGrid")]
    public void The_pointer_is_shown_too(string name)
    {
        using var run = OptionTabStopTests.Start(MembersOfEveryControlTests.FormWith(name, ["      Index           =   0"])
            + $"Private Sub Form_Load()\r\n    x{name}(0).MousePointer = 11\r\n    Load x{name}(1)\r\nEnd Sub\r\n");
        run.Errors.Should().BeEmpty();
        run.Window.GetLogicalDescendants().OfType<Control>().Where(c => VBProps.GetName(c) == "x" + name)
            .Select(c => VBCursorTypeExtensions.PointerOf(c.Cursor)).Should().Equal(VBCursorType.Hourglass, VBCursorType.Hourglass);
    }

    [AvaloniaFact]
    public async Task A_RichTextBoxs_text_keeps_its_looks() =>
        (await Run("RichTextBox", "c.Text = \"abc def\": c.SelLength = 3: c.SelBold = True: c.SelColor = 255: c.SelStart = 5",
            "    Debug.Print (z.TextRTF = c.TextRTF) & \" \" & z.SelStart & \" \" & z.SelBold & \" \" & c.SelBold\n")).Should().Equal("True 0 True False");

    // Runs the statements on the first element, loads another, and asks the two.
    private static Task<List<string>> Run(string name, string statements, string questions) =>
        MembersOfEveryControlTests.Run(name, $"""
                Dim c As Object, z As Object, b As String
                On Error GoTo 0
                Set c = Form1.x{name}(0)
            {statements}
                Load Form1.x{name}(1)
                Set z = Form1.x{name}(1)
                On Error Resume Next
            {questions}
            """, "      Index           =   0");
}
