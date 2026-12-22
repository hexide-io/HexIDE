using System.Threading.Tasks;
using Avalonia.Headless.XUnit;
using HexIDE.Integration.Tests.Views;
using HexIDE.Runtime.Interpreter;

namespace HexIDE.Runtime.Integration.Tests.Views;

public class ImageListRuntimeTests
{
    // #7588, oracle PR #7682: VB6 SP6 native and p-code agree on this sequence into a second, empty ImageList.
    [AvaloniaFact]
    public async Task Form_icon_can_be_added_under_keys_that_differ_only_in_case()
    {
        var output = await ContainerRuntimeHarness.RunSubMain("""
            VERSION 5.00
            Begin VB.Form Form1
               Begin MSComctlLib.ImageList ImageList2
                  Left = 2715
                  Top = 1965
               End
            End
            Attribute VB_Name = "Form1"
            """, """
            Sub Main()
                Load Form1
                Form1.ImageList2.ListImages.Add , "Key1", Form1.Icon
                On Error Resume Next
                Set item = Form1.ImageList2.ListImages("key1")
                Debug.Print Err.Number
                Err.Clear
                Set item = Form1.ImageList2.ListImages("KEY1")
                Debug.Print Err.Number
                On Error GoTo 0
                Form1.ImageList2.ListImages.Add , "KEY1", Form1.Icon
                Debug.Print Form1.ImageList2.ListImages.Count
                Debug.Print Form1.ImageList2.ImageWidth
                Debug.Print Form1.ImageList2.ImageHeight
                Unload Form1
            End Sub
            """);
        output.Should().Equal(new Vb6Value(35601L), new Vb6Value(35601L), new Vb6Value(2),
            // The default icon holds several sizes, and VB6 takes its 32 by 32 image.
            new Vb6Value(32), new Vb6Value(32));
    }
}
