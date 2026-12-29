using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Components.InBox;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// <c>Select Case</c> with a text that a control's item holds (#8987). VB6 compares each Case as text, as it was measured for a String variable,
/// field, property and Function, and each of these properties is declared as String.
/// </summary>
public class SelectCaseOnAnItemsTextTests
{
    private const string Form = """
        VERSION 5.00
        Begin VB.Form Form1
           Begin MSComctlLib.TreeView Tv
              Height = 1200
              Width = 2000
           End
           Begin MSComctlLib.Toolbar Tb
              Height = 1200
              Width = 2000
           End
           Begin MSComctlLib.StatusBar Sb
              Height = 375
              Width = 2000
           End
           Begin MSComctlLib.ListView Lv
              Height = 1200
              Width = 2000
              View = 3
           End
        End
        Attribute VB_Name = "Form1"
        """;

    [AvaloniaTheory]
    [InlineData("Dim s As String\ns = X", "s")]
    [InlineData("Tv.Nodes.Add , , , X", "Tv.Nodes(1).Text")]
    [InlineData("Tb.Buttons.Add , , X", "Tb.Buttons(1).Caption")]
    [InlineData("Sb.Panels(1).Text = X", "Sb.Panels(1).Text")]
    [InlineData("Lv.ListItems.Add , , X", "Lv.ListItems(1).Text")]
    [InlineData("Lv.ListItems.Add , , X", "Lv.ListItems(1)")]
    [InlineData("Lv.ColumnHeaders.Add: Lv.ColumnHeaders.Add: Lv.ListItems.Add: Lv.ListItems(1).SubItems(1) = X", "Lv.ListItems(1).SubItems(1)")]
    public async Task It_is_compared_as_text(string store, string selector)
    {
        string[] tests = ["10", "5 To 10", "Is > 9", "Is < 9", "10, \"abc\"", "True", "\"abc\"", "\"ABC\"", "Is <> 10"];
        var (_, _, ctx, env) = ContainerRuntimeHarness.Spawn(Form);

        var printed = await ContainerRuntimeHarness.Run(ctx, env,
            store.Replace("X", "\"abc\"") + "\n" + string.Concat(tests.Select(test => $"Select Case {selector}\nCase {test}: Debug.Print \"yes\"\nCase Else: Debug.Print \"no\"\nEnd Select\n")),
            appInfo: new AppInfo(ControlLibraries: [ControlLibraries.MSComctlLib]));

        printed.Select(value => $"{value.Value}").Should().Equal("no", "no", "yes", "no", "yes", "no", "yes", "no", "yes");
    }
}
