using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using HexIDE.Runtime;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// What an object parameter or result takes when forms and controls are among the types and the values (#8229), and wrong arguments
/// through a variable As Form (#8230). VB6's own logs, measured on SP6, native and p-code alike, on 2026-12-23.
/// </summary>
public class ObjectArgumentFormTests
{
    private sealed class NullSink : IDeserializeErrorSink
    {
        public void LogError(string _) { }
    }

    private const string Types = """
        Public r As String
        Public h As Holder
        Function MakeShape() As IShape
            Set MakeShape = New Disc
        End Function
        Sub VK(ByVal p As K)
            r = "ran"
        End Sub
        Function RK(ByVal x As Variant) As K
            Set RK = x
        End Function
        Sub VOther(ByVal p As Other)
            r = "ran"
        End Sub
        Function ROther(ByVal x As Variant) As Other
            Set ROther = x
        End Function
        Sub VIShape(ByVal p As IShape)
            r = "ran"
        End Sub
        Function RIShape(ByVal x As Variant) As IShape
            Set RIShape = x
        End Function
        Sub VObject(ByVal p As Object)
            r = "ran"
        End Sub
        Function RObject(ByVal x As Variant) As Object
            Set RObject = x
        End Function
        Sub VCollection(ByVal p As Collection)
            r = "ran"
        End Sub
        Function RCollection(ByVal x As Variant) As Collection
            Set RCollection = x
        End Function
        Sub VForm1(ByVal p As Form1)
            r = "ran"
        End Sub
        Function RForm1(ByVal x As Variant) As Form1
            Set RForm1 = x
        End Function
        Sub VForm(ByVal p As Form)
            r = "ran"
        End Sub
        Function RForm(ByVal x As Variant) As Form
            Set RForm = x
        End Function
        Sub VControl(ByVal p As Control)
            r = "ran"
        End Sub
        Function RControl(ByVal x As Variant) As Control
            Set RControl = x
        End Function
        Sub VTextBox(ByVal p As TextBox)
            r = "ran"
        End Sub
        Function RTextBox(ByVal x As Variant) As TextBox
            Set RTextBox = x
        End Function
        Sub VVariant(ByVal p As Variant)
            r = "ran"
        End Sub
        Function RVariant(ByVal x As Variant) As Variant
            Set RVariant = x
        End Function
        """;

    private const string Program = """
        Public Sub RunAll()
            Dim v As Variant, o As Object, w As Variant, s As String
            Set h = New Holder
            On Error Resume Next
            v = Empty: Set v = New K: s = "K |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = New Disc: s = "Disc |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = MakeShape(): s = "IShape view |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = New Collection: s = "Collection |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = Form1: s = "Form1 |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = Form2: s = "Form2 |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = Form1.Text1: s = "TextBox |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = Form1.Label1: s = "Label |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: Set v = Nothing: s = "Nothing |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: v = 5: s = "5 |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: v = "abc": s = "text |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: v = Empty: s = "Empty |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            v = Empty: v = Null: s = "Null |"
            r = "": Err.Clear: VK v: s = s & " K:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VK v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RK(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VOther v: s = s & " Other:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VOther v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = ROther(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VIShape v: s = s & " IShape:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VIShape v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RIShape(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VObject v: s = s & " Object:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VObject v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RObject(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VCollection v: s = s & " Collection:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VCollection v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RCollection(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: s = s & " Form1:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm1 v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm1(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VForm v: s = s & " Form:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VForm v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RForm(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VControl v: s = s & " Control:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VControl v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RControl(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: s = s & " TextBox:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VTextBox v: s = s & "/" & r & Err.Number
            r = "": Err.Clear: Set w = RTextBox(v): s = s & "/" & Err.Number
            r = "": Err.Clear: VVariant v: s = s & " Variant:" & r & Err.Number
            Set o = h: r = "": Err.Clear: o.VVariant v: s = s & "/" & r & Err.Number
            Debug.Print s
            Debug.Print "end"
        End Sub
        """;

    private const string Holder = """
        Public Sub VK(ByVal p As K)
            r = "ran"
        End Sub
        Public Sub VOther(ByVal p As Other)
            r = "ran"
        End Sub
        Public Sub VIShape(ByVal p As IShape)
            r = "ran"
        End Sub
        Public Sub VObject(ByVal p As Object)
            r = "ran"
        End Sub
        Public Sub VCollection(ByVal p As Collection)
            r = "ran"
        End Sub
        Public Sub VForm1(ByVal p As Form1)
            r = "ran"
        End Sub
        Public Sub VForm(ByVal p As Form)
            r = "ran"
        End Sub
        Public Sub VControl(ByVal p As Control)
            r = "ran"
        End Sub
        Public Sub VTextBox(ByVal p As TextBox)
            r = "ran"
        End Sub
        Public Sub VVariant(ByVal p As Variant)
            r = "ran"
        End Sub
        """;

    private const string Controls = """
           Begin VB.TextBox Text1
              Left = 0
           End
           Begin VB.Label Label1
              Left = 0
           End
        """;

    // The indexed Property Let is left out: a form can't have one yet.
    private const string Members = """
        Public Fld As Long
        Public Arr As Variant
        Public Obj As Object
        Public Sub S0()
            Debug.Print "    in S0"
        End Sub
        Public Sub S1(ByVal a As Variant)
            Debug.Print "    in S1 " & a
        End Sub
        Public Sub S2(ByVal a As Variant, Optional ByVal b As Variant)
            Debug.Print "    in S2 " & a & " " & IsMissing(b)
        End Sub
        Public Sub SP(ByVal a As Variant, ParamArray r() As Variant)
            Debug.Print "    in SP " & a & " " & UBound(r)
        End Sub
        Public Function F0() As Long
            Debug.Print "    in F0": F0 = 7
        End Function
        Public Function F0V() As Variant
            Debug.Print "    in F0V": F0V = Array(4, 5, 6)
        End Function
        Public Function F0N() As Variant
            Debug.Print "    in F0N": F0N = 7
        End Function
        Public Function F0O() As Collection
            Debug.Print "    in F0O": Set F0O = New Collection: F0O.Add 9
        End Function
        Public Function F1(ByVal a As Long) As Long
            Debug.Print "    in F1 " & a: F1 = a
        End Function
        Public Property Get P0() As Long
            Debug.Print "    in P0": P0 = 3
        End Property
        Public Property Let P0(ByVal v As Long)
            Debug.Print "    in Let P0 " & v
        End Property
        Public Property Get P1(ByVal i As Long) As Long
            Debug.Print "    in P1 " & i: P1 = i
        End Property
        Public Property Set PS(ByVal v As Object)
            Debug.Print "    in Set PS"
        End Property
        Public Property Get RO() As Long
            RO = 1
        End Property
        """;

    // The program's own objects, and library ones, given to every kind of type.
    private const string Kinds = """
        Public r As String
        Sub VOther(ByVal p As Other)
            r = "ran"
        End Sub
        Function ROther(ByVal x As Variant) As Other
            Set ROther = x
        End Function
        Sub VIShape(ByVal p As IShape)
            r = "ran"
        End Sub
        Function RIShape(ByVal x As Variant) As IShape
            Set RIShape = x
        End Function
        Sub VForm1(ByVal p As Form1)
            r = "ran"
        End Sub
        Function RForm1(ByVal x As Variant) As Form1
            Set RForm1 = x
        End Function
        Sub VForm(ByVal p As Form)
            r = "ran"
        End Sub
        Function RForm(ByVal x As Variant) As Form
            Set RForm = x
        End Function
        Sub VControl(ByVal p As Control)
            r = "ran"
        End Sub
        Function RControl(ByVal x As Variant) As Control
            Set RControl = x
        End Function
        Sub VTextBox(ByVal p As TextBox)
            r = "ran"
        End Sub
        Function RTextBox(ByVal x As Variant) As TextBox
            Set RTextBox = x
        End Function
        Sub VCollection(ByVal p As Collection)
            r = "ran"
        End Sub
        Function RCollection(ByVal x As Variant) As Collection
            Set RCollection = x
        End Function
        Sub VVbaColl(ByVal p As VBA.Collection)
            r = "ran"
        End Sub
        Function RVbaColl(ByVal x As Variant) As VBA.Collection
            Set RVbaColl = x
        End Function
        Sub VStdFont(ByVal p As StdFont)
            r = "ran"
        End Sub
        Function RStdFont(ByVal x As Variant) As StdFont
            Set RStdFont = x
        End Function
        Sub VIFont(ByVal p As stdole.IFontDisp)
            r = "ran"
        End Sub
        Function RIFont(ByVal x As Variant) As stdole.IFontDisp
            Set RIFont = x
        End Function
        Sub VStdPic(ByVal p As StdPicture)
            r = "ran"
        End Sub
        Function RStdPic(ByVal x As Variant) As StdPicture
            Set RStdPic = x
        End Function
        Sub VIPic(ByVal p As IPictureDisp)
            r = "ran"
        End Sub
        Function RIPic(ByVal x As Variant) As IPictureDisp
            Set RIPic = x
        End Function
        Sub VErr(ByVal p As ErrObject)
            r = "ran"
        End Sub
        Function RErr(ByVal x As Variant) As ErrObject
            Set RErr = x
        End Function
        Sub VUnknown(ByVal p As IUnknown)
            r = "ran"
        End Sub
        Function RUnknown(ByVal x As Variant) As IUnknown
            Set RUnknown = x
        End Function
        Sub VObject(ByVal p As Object)
            r = "ran"
        End Sub
        Function RObject(ByVal x As Variant) As Object
            Set RObject = x
        End Function
        Public Sub RunKinds()
            Dim v As Variant, w As Variant, s As String, c As String
            On Error Resume Next
            v = Empty: Err.Clear: Set v = App: s = "App |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = Screen: s = "Screen |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = Clipboard: s = "Clipboard |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = Printer: s = "Printer |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = New StdFont: s = "New StdFont |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = Form1.Font: s = "Form1.Font |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = Err: s = "Err |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = Form1.Controls: s = "Controls |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = Forms: s = "Forms |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = New Collection: s = "Collection |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = New K: s = "K |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = Form1.Text1: s = "TextBox |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            v = Empty: Err.Clear: Set v = Form1: s = "Form1 |" & IIf(Err.Number, " [" & Err.Number & "]", "")
            r = "": Err.Clear: VOther v: c = r & Err.Number: Err.Clear: Set w = ROther(v): s = s & " Other:" & c & "/" & Err.Number
            r = "": Err.Clear: VIShape v: c = r & Err.Number: Err.Clear: Set w = RIShape(v): s = s & " IShape:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm1 v: c = r & Err.Number: Err.Clear: Set w = RForm1(v): s = s & " Form1:" & c & "/" & Err.Number
            r = "": Err.Clear: VForm v: c = r & Err.Number: Err.Clear: Set w = RForm(v): s = s & " Form:" & c & "/" & Err.Number
            r = "": Err.Clear: VControl v: c = r & Err.Number: Err.Clear: Set w = RControl(v): s = s & " Control:" & c & "/" & Err.Number
            r = "": Err.Clear: VTextBox v: c = r & Err.Number: Err.Clear: Set w = RTextBox(v): s = s & " TextBox:" & c & "/" & Err.Number
            r = "": Err.Clear: VCollection v: c = r & Err.Number: Err.Clear: Set w = RCollection(v): s = s & " Collection:" & c & "/" & Err.Number
            r = "": Err.Clear: VVbaColl v: c = r & Err.Number: Err.Clear: Set w = RVbaColl(v): s = s & " VbaColl:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdFont v: c = r & Err.Number: Err.Clear: Set w = RStdFont(v): s = s & " StdFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VIFont v: c = r & Err.Number: Err.Clear: Set w = RIFont(v): s = s & " IFont:" & c & "/" & Err.Number
            r = "": Err.Clear: VStdPic v: c = r & Err.Number: Err.Clear: Set w = RStdPic(v): s = s & " StdPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VIPic v: c = r & Err.Number: Err.Clear: Set w = RIPic(v): s = s & " IPic:" & c & "/" & Err.Number
            r = "": Err.Clear: VErr v: c = r & Err.Number: Err.Clear: Set w = RErr(v): s = s & " Err:" & c & "/" & Err.Number
            r = "": Err.Clear: VUnknown v: c = r & Err.Number: Err.Clear: Set w = RUnknown(v): s = s & " Unknown:" & c & "/" & Err.Number
            r = "": Err.Clear: VObject v: c = r & Err.Number: Err.Clear: Set w = RObject(v): s = s & " Object:" & c & "/" & Err.Number
            Debug.Print s
            Debug.Print "end"
        End Sub
        """;


    private static List<string> Run(string load)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        FormDefinition Form(string name, string controls, string code)
        {
            var text = $"VERSION 5.00\nBegin VB.Form {name}\n   Caption = \"{name}\"\n{controls}\nEnd\nAttribute VB_Name = \"{name}\"\n{code}";
            var form = new FormDeserializer().Deserialize(project, text.ReplaceLineEndings("\r\n"), new NullSink())!;
            project.AddForm(form);
            return form;
        }
        void Module(string name, ModuleKind kind, string code)
        {
            var module = new ModuleDefinition(project, name, kind);
            module.UpdateCode(code.ReplaceLineEndings("\r\n"));
            project.AddModule(module);
        }
        var form1 = Form("Form1", Controls, $"Private Sub Form_Load()\n{load}\nEnd Sub\n");
        Form("Form2", "", Members);
        // The two programs share their procedures' names.
        if (load == "RunKinds")
            Module("Module1", ModuleKind.StandardModule, Kinds);
        else
        {
            Module("Module1", ModuleKind.StandardModule, Types);
            Module("Module2", ModuleKind.StandardModule, Program);
            Module("Module3", ModuleKind.StandardModule, "Function Boom() As Variant\nDebug.Print \"boom\": Boom = 1\nEnd Function\n");
        }
        Module("Holder", ModuleKind.ClassModule, Holder);
        Module("K", ModuleKind.ClassModule, "Public X As Long\n");
        Module("Other", ModuleKind.ClassModule, "Public X As Long\n");
        Module("IShape", ModuleKind.ClassModule, "Public Sub Draw()\nEnd Sub\n");
        Module("Disc", ModuleKind.ClassModule, "Implements IShape\nPrivate Sub IShape_Draw()\nEnd Sub\n");

        var printed = new List<string>();
        Action<string> print = printed.Add;
        void OnFaulted(VBWindowContext _, Exception e) => printed.Add(e.ToString());
        void OnRunTimeError(VBWindowContext _, VBRunTimeException e) => printed.Add(e.ToString());
        void OnCompileError(VBWindowContext _, VBCompileErrorException e) => printed.Add(e.ToString());
        VBDebugConsole.Output += print;
        VBWindowContext.Faulted += OnFaulted;
        VBWindowContext.RunTimeError += OnRunTimeError;
        VBWindowContext.CompileError += OnCompileError;
        var cancel = new CancellationTokenSource();
        try
        {
            _ = VBLoader.RunForm(form1, cancel.Token, out _);
            Pump();
        }
        finally
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= print;
            VBWindowContext.Faulted -= OnFaulted;
            VBWindowContext.RunTimeError -= OnRunTimeError;
            VBWindowContext.CompileError -= OnCompileError;
        }
        return printed;
    }

    private static void Pump()
    {
        for (var i = 0; i < 20; i++)
            Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Each_type_given_each_kind_of_value() =>
        Run("RunAll").Should().Equal("""
            K | K:ran0/ran0/0 Other:13/13/13 IShape:13/13/13 Object:ran0/ran0/0 Collection:13/13/13 Form1:13/13/13 Form:13/13/13 Control:13/13/13 TextBox:13/13/13 Variant:ran0/ran0
            Disc | K:13/13/13 Other:13/13/13 IShape:ran0/ran0/0 Object:ran0/ran0/0 Collection:13/13/13 Form1:13/13/13 Form:13/13/13 Control:13/13/13 TextBox:13/13/13 Variant:ran0/ran0
            IShape view | K:13/13/13 Other:13/13/13 IShape:ran0/ran0/0 Object:ran0/ran0/0 Collection:13/13/13 Form1:13/13/13 Form:13/13/13 Control:13/13/13 TextBox:13/13/13 Variant:ran0/ran0
            Collection | K:13/13/13 Other:13/13/13 IShape:13/13/13 Object:ran0/ran0/0 Collection:ran0/ran0/0 Form1:13/13/13 Form:13/13/13 Control:13/13/13 TextBox:13/13/13 Variant:ran0/ran0
            Form1 | K:13/13/13 Other:13/13/13 IShape:13/13/13 Object:ran0/ran0/0 Collection:13/13/13 Form1:ran0/ran0/0 Form:ran0/ran0/0 Control:13/13/13 TextBox:13/13/13 Variant:ran0/ran0
            Form2 | K:13/13/13 Other:13/13/13 IShape:13/13/13 Object:ran0/ran0/0 Collection:13/13/13 Form1:13/13/13 Form:ran0/ran0/0 Control:13/13/13 TextBox:13/13/13 Variant:ran0/ran0
            TextBox | K:13/13/13 Other:13/13/13 IShape:13/13/13 Object:ran0/ran0/0 Collection:13/13/13 Form1:13/13/13 Form:13/13/13 Control:ran0/ran0/0 TextBox:ran0/ran0/0 Variant:ran0/ran0
            Label | K:13/13/13 Other:13/13/13 IShape:13/13/13 Object:ran0/ran0/0 Collection:13/13/13 Form1:13/13/13 Form:13/13/13 Control:ran0/ran0/0 TextBox:13/13/13 Variant:ran0/ran0
            Nothing | K:ran0/ran0/0 Other:ran0/ran0/0 IShape:ran0/ran0/0 Object:ran0/ran0/0 Collection:ran0/ran0/0 Form1:ran0/ran0/0 Form:ran0/ran0/0 Control:ran0/ran0/0 TextBox:ran0/ran0/0 Variant:ran0/ran0
            5 | K:424/13/424 Other:424/13/424 IShape:424/13/424 Object:424/13/424 Collection:424/13/424 Form1:424/13/424 Form:424/13/424 Control:424/13/424 TextBox:424/13/424 Variant:ran0/ran0
            text | K:424/13/424 Other:424/13/424 IShape:424/13/424 Object:424/13/424 Collection:424/13/424 Form1:424/13/424 Form:424/13/424 Control:424/13/424 TextBox:424/13/424 Variant:ran0/ran0
            Empty | K:424/13/424 Other:424/13/424 IShape:424/13/424 Object:424/13/424 Collection:424/13/424 Form1:424/13/424 Form:424/13/424 Control:424/13/424 TextBox:424/13/424 Variant:ran0/ran0
            Null | K:424/13/424 Other:424/13/424 IShape:424/13/424 Object:424/13/424 Collection:424/13/424 Form1:424/13/424 Form:424/13/424 Control:424/13/424 TextBox:424/13/424 Variant:ran0/ran0
            end
            """.ReplaceLineEndings("\n").Split('\n'));

    [AvaloniaFact]
    public void The_programs_own_objects_and_library_ones() =>
        Run("RunKinds").Should().Equal("""
            App | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:ran0/0 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            Screen | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:ran0/0 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            Clipboard | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:ran0/0 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            Printer | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:ran0/0 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            New StdFont | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:13/13 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:ran0/0 IFont:ran0/0 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            Form1.Font | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:13/13 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:ran0/0 IFont:ran0/0 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            Err | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:13/13 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:ran0/0 Unknown:ran0/0 Object:ran0/0
            Controls | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:13/13 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            Forms | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:13/13 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            Collection | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:13/13 TextBox:13/13 Collection:ran0/0 VbaColl:ran0/0 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            K | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:13/13 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            TextBox | Other:13/13 IShape:13/13 Form1:13/13 Form:13/13 Control:ran0/0 TextBox:ran0/0 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            Form1 | Other:13/13 IShape:13/13 Form1:ran0/0 Form:ran0/0 Control:13/13 TextBox:13/13 Collection:13/13 VbaColl:13/13 StdFont:13/13 IFont:13/13 StdPic:13/13 IPic:13/13 Err:13/13 Unknown:ran0/0 Object:ran0/0
            end
            """.ReplaceLineEndings("\n").Split('\n'));

    public static TheoryData<string, string> Calls => new()
    {
        { "h.S0 1", "450 Empty" },
        { "h.S0", "in S0; 0 Empty" },
        { "h.S1", "449 Empty" },
        { "h.S1 1, 2", "450 Empty" },
        { "h.S1 1", "in S1 1; 0 Empty" },
        { "h.S2", "449 Empty" },
        { "h.S2 1, 2, 3", "450 Empty" },
        { "h.S2 , 2", "13 Empty" },
        { "h.S1 a:=1", "in S1 1; 0 Empty" },
        { "h.S1 z:=1", "448 Empty" },
        { "h.S1 1, a:=2", "450 Empty" },
        { "h.S2 b:=1", "450 Empty" },
        { "h.S2 1, 2, z:=3", "448 Empty" },
        { "h.S2 1, z:=3", "448 Empty" },
        { "h.SP", "449 Empty" },
        { "h.SP 1, 2, 3", "in SP 1 1; 0 Empty" },
        { "h.SP 1, r:=2", "446 Empty" },
        { "v = h.F0(1)", "in F0; 451 Empty" },
        { "v = h.F0V(1)", "in F0V; 451 Empty" },
        { "v = h.F0V(1, 2)", "in F0V; 451 Empty" },
        { "v = h.F0N(1)", "in F0N; 451 Empty" },
        { "v = h.F0O(1)", "in F0O; 0 Integer 9" },
        { "v = h.F1", "449 Empty" },
        { "v = h.F1()", "449 Empty" },
        { "v = h.F1(1, 2)", "450 Empty" },
        { "v = h.F1(z:=1)", "448 Empty" },
        { "h.F1 1, 2", "450 Empty" },
        { "h.F1", "449 Empty" },
        { "h.F0 1", "450 Empty" },
        { "v = h.P0(1)", "in P0; 451 Empty" },
        { "v = h.P1", "449 Empty" },
        { "v = h.P1(1, 2)", "450 Empty" },
        { "h.P0(1) = 2", "in P0; 451 Empty" },
        { "h.P1(1, 2) = 3", "450 Empty" },
        { "Set h.PS(1) = h", "450 Empty" },
        { "h.PS = 5", "450 Empty" },
        { "h.RO = 1", "451 Empty" },
        { "Set h.P0 = h", "450 Empty" },
        { "v = h.Fld(1)", "451 Empty" },
        { "h.Fld(1) = 2", "451 Empty" },
        { "v = h.Fld()", "0 Long 0" },
        { "v = h.Arr(1)", "451 Empty" },
        { "v = h.Arr(1, 2)", "451 Empty" },
        { "h.Arr(1) = 5", "451 Empty" },
        { "h.Fld 1", "438 Empty" },
        { "v = h.S0", "in S0; 0 Empty" },
        { "v = h.S1(1)", "in S1 1; 0 Empty" },
        { "h.S1 Boom(), 2", "boom; 450 Empty" },
        { "h.S1 1, Boom()", "boom; 450 Empty" },
        { "h.Obj 1", "438 Empty" },
        { "v = h.Obj(1)", "438 Empty" },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Calls))]
    public void A_call_through_a_variable_As_Form(string call, string expected) =>
        string.Join("; ", Run($"Dim h As Form, v As Variant\nSet h = Form2\nh.Arr = Array(1, 2, 3)\nOn Error Resume Next\n{call}\nDebug.Print Err.Number & \" \" & TypeName(v) & \" \" & IIf(IsArray(v) Or IsObject(v), \"\", v)").Select(l => l.Trim()))
            .Should().Be(expected);
}
