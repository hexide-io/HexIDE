using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;

namespace HexIDE.Runtime.Integration.Tests.Views;

/// <summary>
/// A UserControl's own members in its own code, bare and behind <c>UserControl.</c> (#7123, #8207). Each table is a program VB6 SP6 ran on 2026-12-23,
/// native and p-code alike, step by step in this order: its name, its statements, and the lines it logged. See
/// docs/vb6-fidelity-oracle/a-usercontrols-own-members.md.
/// </summary>
public class UserControlOwnMembersTests
{
    // On a form in twips. ~ marks one that VB6 gave no Paint, though the control grew. Nothing measured explains it, so its Paint isn't compared.
    private const string Second = """"
        Width = 3000 ¦ UserControl.Width = 3000 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 3000 x 1200, scale 3000 x 1200 ⏎ next ⏎ size 3000 x 1200, scale 3000 x 1200, extender 3000 x 1200 ⏎ Paint
        Width = 3000 again ¦ UserControl.Width = 3000 ⏎ Out "   next" ¦ next
        Width = 3007 ¦ UserControl.Width = 3007 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ next ⏎ size 3000 x 1200, scale 3000 x 1200, extender 3000 x 1200
        Height = 1500 ¦ UserControl.Height = 1500 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 3000 x 1500, scale 3000 x 1500 ⏎ next ⏎ size 3000 x 1500, scale 3000 x 1500, extender 3000 x 1500 ⏎ Paint
        Size 2400, 1800 ¦ UserControl.Size 2400, 1800 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2400 x 1800, scale 2400 x 1800 ⏎ next ⏎ size 2400 x 1800, scale 2400 x 1800, extender 2400 x 1800 ⏎ Paint
        Size 2400, 1800 again ¦ UserControl.Size 2400, 1800 ⏎ Out "   next" ¦ next
        Size 2400, 1200 ¦ UserControl.Size 2400, 1200 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2400 x 1200, scale 2400 x 1200 ⏎ next ⏎ size 2400 x 1200, scale 2400 x 1200, extender 2400 x 1200
        Size 2408, 1192 ¦ UserControl.Size 2408, 1192 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2415 x 1185, scale 2415 x 1185 ⏎ next ⏎ size 2415 x 1185, scale 2415 x 1185, extender 2415 x 1185 ⏎ Paint
        bare Size 2400, 1200 ¦ Size 2400, 1200 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2400 x 1200, scale 2400 x 1200 ⏎ next ⏎ size 2400 x 1200, scale 2400 x 1200, extender 2400 x 1200 ⏎ Paint
        Width = 0 ¦ UserControl.Width = 0 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 0 x 1200, scale 0 x 1200 ⏎ size 0 x 1200, scale 0 x 1200, extender 0 x 1200
        Width = -5 ¦ UserControl.Width = -5 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ error 380 Invalid property value ⏎ size 0 x 1200, scale 0 x 1200, extender 0 x 1200
        Size -5, 1200 ¦ UserControl.Size -5, 1200 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ error 5 Invalid procedure call or argument ⏎ size 0 x 1200, scale 0 x 1200, extender 0 x 1200
        Size 0, 0 ¦ UserControl.Size 0, 0 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 0 x 0, scale 0 x 0 ⏎ size 0 x 0, scale 0 x 0, extender 0 x 0
        Width = abc ¦ UserControl.Width = "abc" ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ¦ error 13 Type mismatch
        Width = text 1500 ¦ UserControl.Width = "1500" ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 1500 x 0, scale 1500 x 0 ⏎ size 1500 x 0, scale 1500 x 0, extender 1500 x 0
        Width = 300000 ¦ UserControl.Width = 300000 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 300000 x 0, scale 300000 x 0 ⏎ size 300000 x 0, scale 300000 x 0, extender 300000 x 0
        Size 2400, 1200 back ¦ UserControl.Size 2400, 1200 ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2400 x 1200, scale 2400 x 1200 ⏎ size 2400 x 1200, scale 2400 x 1200, extender 2400 x 1200 ⏎ Paint
        With UserControl ¦ With UserControl ⏎ .BackColor = vbGreen ⏎ .Width = 2700 ⏎ .Cls ⏎ Out "   " & V(.BackColor) & ", " & V(.Width) ⏎ End With ⏎ UserControl.Size 2400, 1200 ¦ Resize 2700 x 1200, scale 2700 x 1200 ⏎ Long 65280, Single 2700 ⏎ Resize 2400 x 1200, scale 2400 x 1200
        BackColor = -1 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = -1 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 380 Invalid property value ⏎ Long 7
        BackColor = &H81000000 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = &H81000000 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 380 Invalid property value ⏎ Long 7
        BackColor = &H02000000 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = &H02000000 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ Long 33554432
        BackColor = 16777216 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = 16777216 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ Long 16777216
        BackColor = 16777215 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = 16777215 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ Long 16777215
        BackColor = -2147483648# ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = -2147483648# ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ Long -2147483648
        BackColor = &H80000012 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = &H80000012 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ Long -2147483630
        BackColor = &H80000018 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = &H80000018 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ Long -2147483624
        BackColor = &H80000019 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = &H80000019 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 380 Invalid property value ⏎ Long 7
        BackColor = &H8000001E ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = &H8000001E ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 380 Invalid property value ⏎ Long 7
        BackColor = &H800000FF ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = &H800000FF ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 380 Invalid property value ⏎ Long 7
        BackColor = &H80000100 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = &H80000100 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 380 Invalid property value ⏎ Long 7
        BackColor = &H1000005 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = &H1000005 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ Long 16777221
        BackColor = True ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = True ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 380 Invalid property value ⏎ Long 7
        BackColor = 'abc' ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = "abc" ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 13 Type mismatch ⏎ Long 7
        BackColor = 1E10 ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = 1E10 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 6 Overflow ⏎ Long 7
        BackColor = Empty ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = Empty ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ Long 0
        BackColor = Null ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = Null ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ error 94 Invalid use of Null ⏎ Long 7
        BackColor = #1/1/2000# ¦ UserControl.BackColor = 7 ⏎ UserControl.BackColor = #1/1/2000# ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackColor) ¦ Long 36526
        ForeColor = -5 ¦ UserControl.ForeColor = 7 ⏎ UserControl.ForeColor = -5 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.ForeColor) ¦ error 380 Invalid property value ⏎ Long 7
        Enabled = 'abc' ¦ UserControl.Enabled = True ⏎ UserControl.Enabled = "abc" ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.Enabled) ¦ error 13 Type mismatch ⏎ Boolean True
        Enabled = 2 ¦ UserControl.Enabled = True ⏎ UserControl.Enabled = 2 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.Enabled) ¦ Boolean True
        Enabled = 0 ¦ UserControl.Enabled = True ⏎ UserControl.Enabled = 0 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.Enabled) ¦ Boolean False
        Enabled = Null ¦ UserControl.Enabled = True ⏎ UserControl.Enabled = Null ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.Enabled) ¦ error 94 Invalid use of Null ⏎ Boolean True
        Enabled = 'True' ¦ UserControl.Enabled = True ⏎ UserControl.Enabled = "True" ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.Enabled) ¦ Boolean True
        Enabled = 0.4 ¦ UserControl.Enabled = True ⏎ UserControl.Enabled = 0.4 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.Enabled) ¦ Boolean True
        Enabled False: the TextBox in it ¦ UserControl.Enabled = False ⏎ Out "   own " & UserControl.Enabled & ", Text1 " & Text1.Enabled ⏎ UserControl.Enabled = True ⏎ Out "   own " & UserControl.Enabled & ", Text1 " & Text1.Enabled ¦ own False, Text1 False ⏎ own True, Text1 True
        MousePointer = 15 ¦ UserControl.MousePointer = 1 ⏎ UserControl.MousePointer = 15 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.MousePointer) ¦ Integer 15
        MousePointer = 16 ¦ UserControl.MousePointer = 1 ⏎ UserControl.MousePointer = 16 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.MousePointer) ¦ error 380 Invalid property value ⏎ Integer 1
        MousePointer = -1 ¦ UserControl.MousePointer = 1 ⏎ UserControl.MousePointer = -1 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.MousePointer) ¦ error 380 Invalid property value ⏎ Integer 1
        MousePointer = 99 ¦ UserControl.MousePointer = 1 ⏎ UserControl.MousePointer = 99 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.MousePointer) ¦ Integer 99
        MousePointer = '2' ¦ UserControl.MousePointer = 1 ⏎ UserControl.MousePointer = "2" ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.MousePointer) ¦ Integer 2
        MousePointer = 1.5 ¦ UserControl.MousePointer = 1 ⏎ UserControl.MousePointer = 1.5 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.MousePointer) ¦ Integer 2
        BackStyle = 2 ¦ UserControl.BackStyle = 1 ⏎ UserControl.BackStyle = 2 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackStyle) ¦ error 380 Invalid property value ⏎ Integer 1
        BackStyle = -1 ¦ UserControl.BackStyle = 1 ⏎ UserControl.BackStyle = -1 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackStyle) ¦ error 380 Invalid property value ⏎ Integer 1
        BackStyle = 0.5 ¦ UserControl.BackStyle = 1 ⏎ UserControl.BackStyle = 0.5 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BackStyle) ¦ Integer 0
        Appearance = 0 ¦ UserControl.Appearance = 1 ⏎ UserControl.Appearance = 0 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.Appearance) ¦ Integer 0 ⏎ Paint
        Appearance = 1 ¦ UserControl.Appearance = 1 ⏎ UserControl.Appearance = 1 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.Appearance) ¦ Integer 1 ⏎ Paint
        Appearance = 2 ¦ UserControl.Appearance = 1 ⏎ UserControl.Appearance = 2 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.Appearance) ¦ error 380 Invalid property value ⏎ Integer 1 ⏎ Paint
        the colours after Appearance ¦ Out "   " & UserControl.BackColor & " " & UserControl.ForeColor ¦ -2147483633 -2147483630
        BorderStyle = 1 ¦ UserControl.BorderStyle = 1 ⏎ Out "   next" ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2400 x 1200, scale 2340 x 1140 ⏎ next ⏎ size 2400 x 1200, scale 2340 x 1140, extender 2400 x 1200 ⏎ Paint
        BorderStyle = 1, then Width = 2700 ~ ¦ UserControl.Width = 2700 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2700 x 1200, scale 2640 x 1140 ⏎ next ⏎ size 2700 x 1200, scale 2640 x 1140, extender 2700 x 1200
        Appearance = 0 with a border ¦ UserControl.Appearance = 0 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ⏎ UserControl.Appearance = 1 ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2700 x 1200, scale 2670 x 1170 ⏎ next ⏎ size 2700 x 1200, scale 2670 x 1170, extender 2700 x 1200 ⏎ Resize 2700 x 1200, scale 2640 x 1140 ⏎ size 2700 x 1200, scale 2640 x 1140, extender 2700 x 1200 ⏎ Paint
        BorderStyle = 2 ¦ UserControl.BorderStyle = 2 ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & V(UserControl.BorderStyle) ¦ error 380 Invalid property value ⏎ Integer 1
        BorderStyle = 0 ¦ UserControl.BorderStyle = 0 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ⏎ UserControl.Width = 2400 ¦ Resize 2700 x 1200, scale 2700 x 1200 ⏎ next ⏎ size 2700 x 1200, scale 2700 x 1200, extender 2700 x 1200 ⏎ Resize 2400 x 1200, scale 2400 x 1200 ⏎ Paint
        Refresh, AutoRedraw False ¦ UserControl.AutoRedraw = False ⏎ Out "   before" ⏎ UserControl.Refresh ⏎ Out "   after" ¦ before ⏎ Paint ⏎ after
        bare Refresh ¦ Refresh ⏎ Out "   after" ¦ Paint ⏎ after
        Refresh, AutoRedraw True ¦ UserControl.AutoRedraw = True ⏎ Out "   before" ⏎ UserControl.Refresh ⏎ Out "   after" ¦ before ⏎ after
        Cls ¦ UserControl.CurrentX = 50 ⏎ UserControl.CurrentY = 60 ⏎ UserControl.Cls ⏎ Out "   " & UserControl.CurrentX & " " & UserControl.CurrentY ¦ 0 0
        BackColor clears a drawing ¦ UserControl.BackColor = vbWhite ⏎ UserControl.Line (0, 0)-(600, 600), vbRed, BF ⏎ Out "   " & UserControl.Point(300, 300) ⏎ UserControl.BackColor = vbGreen ⏎ Out "   " & UserControl.Point(300, 300) ⏎ UserControl.AutoRedraw = False ¦ 255 ⏎ 65280 ⏎ Paint
        Parent ¦ Out "   " & TypeName(UserControl.Parent) & " " & (UserControl.Parent Is Form1) & " " & Parent.Caption & " " & TypeName(Parent) & " " & (Parent Is Extender.Parent) ¦ Form1 True Form1 Form1 True
        Parent.Caption =  ¦ UserControl.Parent.Caption = "set by it" ⏎ Out "   " & Form1.Caption ¦ set by it
        Controls ¦ Out "   " & UserControl.Controls.Count & " " & Controls.Count & " " & TypeName(Controls) & " " & Controls(0).Name & " " & Controls("Label1").Name & " " & UserControl.Count & " " & V(Count) ¦ 2 2 Object Text1 Label1 2 Integer 2
        For Each in Controls ¦ Dim c As Object ⏎ For Each c In UserControl.Controls ⏎ Out "   " & c.Name ⏎ Next ¦ Text1 ⏎ Label1
        Name ¦ Out "   " & V(UserControl.Name) & " " & TypeName(Me) ¦ String Uc Uc
        Font members ¦ UserControl.FontBold = True ⏎ Out "   " & UserControl.Font.Bold & " " & Font.Bold & " " & Label1.Font.Bold & " " & V(UserControl.FontSize) & " " & V(FontName) ⏎ UserControl.Font.Size = 14 ⏎ Out "   " & V(UserControl.FontSize) ⏎ UserControl.FontName = "Arial" ⏎ FontItalic = True ⏎ Out "   " & Font.Name & " " & Font.Italic & " " & V(UserControl.FontUnderline) & " " & V(UserControl.FontStrikethru) & " " & V(UserControl.FontTransparent) ¦ True True False Single 8.25 String MS Sans Serif ⏎ Single 13.5 ⏎ Arial True Boolean False Boolean False Boolean True
        Set Font from the Label ¦ Set UserControl.Font = Label1.Font ⏎ Out "   " & (UserControl.Font Is Label1.Font) & " " & UserControl.FontBold & " " & UserControl.FontSize ⏎ UserControl.FontBold = True ⏎ Out "   " & Label1.FontBold ¦ True False 8.25 ⏎ True
        its own Property named like one ¦ Out "   bare " & Tint & ", BackColor " & BackColor ¦ bare 99, BackColor 65280
        a local named Width ¦ Dim Width As Integer ⏎ Width = 5 ⏎ Out "   " & V(Width) & ", " & UserControl.Width ¦ Integer 5, 2400
        MouseIcon ¦ Out "   " & (UserControl.MouseIcon Is Nothing) & " " & TypeName(MouseIcon) & " " & UserControl.MouseIcon.Handle ⏎ Set UserControl.MouseIcon = Nothing ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & (UserControl.MouseIcon Is Nothing) & " " & TypeName(MouseIcon) ⏎ Set UserControl.MouseIcon = LoadPicture() ⏎ If Err.Number Then Out "   error " & Err.Number & " " & Err.Description: Err.Clear ⏎ Out "   " & (UserControl.MouseIcon Is Nothing) & " " & UserControl.MouseIcon.Handle ¦ False Picture 0 ⏎ False Picture ⏎ False 0
        """";

    // With Option Explicit, on a form in pixels.
    private const string Third = """"
        Width = 3000 ¦ Width = 3000 ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 3000 x 1200, scale 3000 x 1200 ⏎ size 3000 x 1200, scale 3000 x 1200, extender 200 x 80 ⏎ Paint
        Size 1500, 900 ¦ Size 1500, 900 ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 1500 x 900, scale 1500 x 900 ⏎ size 1500 x 900, scale 1500 x 900, extender 100 x 60
        Extender.Width = 160 ¦ Extender.Width = 160 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2400 x 900, scale 2400 x 900 ⏎ next ⏎ size 2400 x 900, scale 2400 x 900, extender 160 x 60 ⏎ Paint
        Extender.Height = 80 ¦ Extender.Height = 80 ⏎ Out "   next" ⏎ Out "   size " & UserControl.Width & " x " & UserControl.Height & ", scale " & UserControl.ScaleWidth & " x " & UserControl.ScaleHeight & ", extender " & Extender.Width & " x " & Extender.Height ¦ Resize 2400 x 1200, scale 2400 x 1200 ⏎ next ⏎ size 2400 x 1200, scale 2400 x 1200, extender 160 x 80 ⏎ Paint
        bare names ¦ BackColor = vbRed ⏎ ForeColor = vbBlue ⏎ Enabled = False ⏎ MousePointer = 11 ⏎ Out "   " & UserControl.BackColor & " " & UserControl.ForeColor & " " & UserControl.Enabled & " " & UserControl.MousePointer ⏎ Enabled = True ⏎ Cls ⏎ Refresh ⏎ Out "   " & Parent.Name & " " & Controls.Count & " " & BorderStyle & " " & BackStyle & " " & Appearance ¦ 255 16711680 False 11 ⏎ Paint ⏎ Form1 2 0 1 1
        Appearance = 0 ¦ UserControl.Appearance = 1 ⏎ Out "   " & UserControl.BackColor & " " & UserControl.ForeColor ⏎ UserControl.BackColor = 7 ⏎ UserControl.ForeColor = 8 ⏎ UserControl.Appearance = 0 ⏎ Out "   " & UserControl.BackColor & " " & UserControl.ForeColor ¦ -2147483633 -2147483630 ⏎ -2147483643 -2147483640 ⏎ Paint
        Appearance = 0 again ¦ UserControl.BackColor = 7 ⏎ UserControl.ForeColor = 8 ⏎ UserControl.Appearance = 0 ⏎ Out "   " & UserControl.BackColor & " " & UserControl.ForeColor ¦ -2147483643 -2147483640 ⏎ Paint
        Appearance = 1 ¦ UserControl.Appearance = 1 ⏎ Out "   " & UserControl.BackColor & " " & UserControl.ForeColor ¦ -2147483633 -2147483630 ⏎ Paint
        Font.Bold bare ¦ Font.Bold = True ⏎ FontSize = 12 ⏎ Out "   " & UserControl.FontBold & " " & UserControl.FontSize & " " & Font.Name ¦ True 12 MS Sans Serif
        With ¦ With UserControl ⏎ .BackColor = 5 ⏎ .Font.Italic = True ⏎ .Size 2400, 1200 ⏎ .Cls ⏎ Out "   " & .BackColor & " " & .FontItalic & " " & .ScaleWidth & " " & .Parent.Name ⏎ End With ¦ 5 True 2400 Form1
        the drawing after a resize ¦ UserControl.AutoRedraw = True ⏎ UserControl.BackColor = vbWhite ⏎ UserControl.Line (0, 0)-(600, 600), vbRed, BF ⏎ UserControl.Width = 2700 ⏎ Out "   " & UserControl.Point(300, 300) ⏎ UserControl.Cls ⏎ Out "   " & UserControl.Point(300, 300) ¦ Resize 2700 x 1200, scale 2700 x 1200 ⏎ 255 ⏎ 16777215
        ForeColor leaves the drawing ¦ UserControl.Line (0, 0)-(600, 600), vbRed, BF ⏎ UserControl.ForeColor = vbGreen ⏎ Out "   " & UserControl.Point(300, 300) ⏎ UserControl.BorderStyle = 1 ⏎ Out "   " & UserControl.Point(300, 300) ⏎ UserControl.Enabled = False ⏎ Out "   " & UserControl.Point(300, 300) ⏎ UserControl.Enabled = True ¦ 255 ⏎ Resize 2700 x 1200, scale 2640 x 1140 ⏎ 255 ⏎ 255
        Paint while AutoRedraw is True ¦ UserControl.Width = 3000 ⏎ Out "   next" ¦ Resize 3000 x 1200, scale 2940 x 1140 ⏎ next
        """";

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Every_step_logs_what_VB6_logged(bool pixels)
    {
        var steps = (pixels ? Third : Second).ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim().Split(" ¦ ", 3)).ToList();
        var code = string.Concat(steps.Select((step, i) => $"Public Sub S{i}()\nOn Error Resume Next\n{step[1].Replace(" ⏎ ", "\n")}\n"
            + "If Err.Number Then Out \"error \" & Err.Number & \" \" & Err.Description: Err.Clear\nEnd Sub\n"));
        using var run = new Run(pixels, code, string.Concat(steps.Select((_, i) => $"Public Sub Step{i}()\nu1.S{i}\nEnd Sub\n")));
        var got = steps.Select((step, i) => $"{step[0]} ¦ {(step[0].EndsWith('~') ? run.Call($"Step{i}").Replace(" ⏎ Paint", "") : run.Call($"Step{i}"))}").ToList();
        run.Errors.Should().BeEmpty();
        var expected = steps.Select(step => $"{step[0]} ¦ {step[2]}").ToList();
        got.Except(expected).Should().Equal(expected.Except(got));
    }

    // Most projects give a control a BackColor or a Refresh of its own, and a height it keeps.
    [AvaloniaFact]
    public void A_name_the_control_declares_is_its_own_and_a_height_it_keeps_settles_at_once()
    {
        using var run = new Run(false, "", """
            Public Sub Go()
            o1.Go
            End Sub
            Public Sub Tall()
            o1.Height = 2000
            Debug.Print "next " & o1.Height
            End Sub
            Public Sub Wide()
            o1.Width = 3000
            Debug.Print "next " & o1.Width & " x " & o1.Height
            o1.Move 4000, 120, 2700, 900
            Debug.Print "next " & o1.Width & " x " & o1.Height
            End Sub

            """);
        run.Call("Go").Should().Be("own Let BackColor ⏎ own Get BackColor ⏎ bare 16711680 ⏎ own Let Enabled ⏎ own Get Enabled ⏎ bare False ⏎ own Refresh ⏎ Own Paint ⏎ own Let Enabled");
        run.Call("Tall").Should().Be("Own Resize 1 in, 2400 x 1995 ⏎ Own Resize 2 in, 2400 x 600 ⏎ Own Resize 2 out, 2400 x 600 ⏎ Own Resize 1 out, 2400 x 600 ⏎ next 600 ⏎ Own Paint");
        run.Call("Wide").Should().Be("Own Resize 1 in, 3000 x 600 ⏎ Own Resize 1 out, 3000 x 600 ⏎ next 3000 x 600 ⏎ Own Resize 1 in, 2700 x 900 ⏎ Own Resize 2 in, 2700 x 600 ⏎ Own Resize 2 out, 2700 x 600 ⏎ Own Resize 1 out, 2700 x 600 ⏎ next 2700 x 600 ⏎ Own Paint");
        run.Errors.Should().BeEmpty();
    }

    // VB6 gave the same pixels on a UserControl and on a borderless PictureBox of its size, 27 times with something set first (#5515). These are some of
    // them. The rest had a circle in unequal units, or a PictureBox's BorderStyle set by code.
    [AvaloniaTheory]
    [InlineData("plain", "")]
    [InlineData("FillStyle 0", "FillStyle = 0 ⏎ FillColor = vbYellow")]
    [InlineData("FillStyle 1", "FillStyle = 1 ⏎ FillColor = vbYellow")]
    [InlineData("CurrentX and Cls", "CurrentX = 40 ⏎ CurrentY = 50 ⏎ Line -(70, 70) ⏎ Cls ⏎ Line -(70, 70)")]
    [InlineData("ForeColor", "ForeColor = vbMagenta")]
    [InlineData("DrawWidth", "DrawWidth = 3")]
    [InlineData("DrawStyle", "DrawStyle = 2")]
    [InlineData("DrawMode", "DrawMode = 6")]
    [InlineData("FillStyle 2", "FillStyle = 2 ⏎ FillColor = vbRed")]
    public void It_draws_as_a_borderless_PictureBox_does(string name, string set)
    {
        const string reset = "~AutoRedraw = True ⏎ ~BackColor = vbWhite ⏎ ~ForeColor = vbBlack ⏎ ~ScaleMode = 3 ⏎ ~DrawWidth = 1 ⏎ ~DrawStyle = 0 ⏎ ~DrawMode = 13 ⏎ ~FillStyle = 1 ⏎ ~FillColor = 0 ⏎ ~Cls";
        const string shapes = "~Line (10, 10)-(50, 30) ⏎ ~Line (60, 10)-(90, 40), , B ⏎ ~Line (95, 5)-(99, 45), &HFF&, BF ⏎ ~Circle (30, 30), 12 ⏎ ~Circle (70, 30), 12, vbBlue, , , 0.5 ⏎ ~PSet (5, 5) ⏎ ~Line (5, 85)-(80, 88) ⏎ ~Line -(120, 100) ⏎ ~Line Step(-10, -30)-Step(30, 20), vbGreen, B";
        var before = string.Concat(set.Split(" ⏎ ", StringSplitOptions.RemoveEmptyEntries).Select(line => $"~{line} ⏎ "));
        string Code(string on) => ($"{reset} ⏎ {before}{shapes} ⏎ ~DrawMode = 13 ⏎ r = ~CurrentX & \" \" & ~CurrentY ⏎ ~ScaleMode = 3 ⏎ For y = 0 To 119 Step 3 ⏎ For x = 0 To 159 Step 2 ⏎ "
            + "If ~Point(x, y) <> vbWhite Then r = r & \" \" & x & \",\" & y & \"=\" & Hex$(~Point(x, y)) ⏎ Next ⏎ Next ⏎ Debug.Print r").Replace("~", on).Replace(" ⏎ ", "\n");
        const string dims = "Dim x As Long, y As Long, r As String\n";
        using var run = new Run(false, $"Public Sub Draw()\nUserControl.Size 2400, 1800\n{dims}{Code("")}\nEnd Sub\n",
            $"Public Sub DrawOwn()\nu1.Draw\nEnd Sub\nPublic Sub DrawBox()\n{dims}{Code("P1.")}\nEnd Sub\n");
        var own = run.Call("DrawOwn").Replace("Resize 2400 x 1800, scale 2400 x 1800 ⏎ ", "");
        var box = run.Call("DrawBox");
        run.Errors.Should().BeEmpty(name);
        own.Should().Contain("=").And.Be(box, name);
    }

    // The first pixel of a .ctx's picture is RGB(10, 20, 30), and VB6 shows a UserControl's saved Picture as a form's.
    [AvaloniaFact]
    public void Its_saved_Picture_lies_under_what_is_drawn()
    {
        byte[] picture = [0x42, 0x4D, 58, 0, 0, 0, 0, 0, 0, 0, 54, 0, 0, 0, 40, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 24, 0,
            0, 0, 0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 30, 20, 10, 0];
        byte[] record = [.. BitConverter.GetBytes(picture.Length + 8), 0x6C, 0x74, 0, 0, .. BitConverter.GetBytes(picture.Length), .. picture];
        using var run = new Run(false, """
            Public Sub Draw()
            ScaleMode = 3: AutoRedraw = True
            Debug.Print Hex$(Point(0, 0)) & " " & UserControl.Picture.Type & " " & CStr(Point(1, 0) = Point(9, 9))
            PSet (0, 0), vbRed: Debug.Print Hex$(Point(0, 0))
            Cls
            Debug.Print Hex$(Point(0, 0))
            End Sub

            """, "Public Sub Go()\nu1.Draw\nEnd Sub\n", record);
        run.Call("Go").Should().Be("1E140A 1 True ⏎ FF ⏎ 1E140A");
        run.Errors.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void Its_Image_remembers_a_size_it_had_only_for_a_moment()
    {
        using var run = new Run(false, """
            Public Sub Draw()
            AutoRedraw = True
            UserControl.Size 4500, 1500
            UserControl.Size 1500, 600
            Debug.Print UserControl.Image.Width & " x " & UserControl.Image.Height
            End Sub

            """, "Public Sub Go()\nu1.Draw\nEnd Sub\n");
        run.Call("Go").Should().EndWith("7938 x 2646");
        run.Errors.Should().BeEmpty();
    }

    // docs/vb6-fidelity-oracle/what-is-kept-of-a-drawing.md, whose rows a PictureBox and a form have in DrawingMethodsTests.Kept.cs.
    [AvaloniaFact]
    public void It_keeps_its_drawing_as_a_PictureBox_does()
    {
        using var run = new Run(false, """
            Private Sub P(ByVal what As String)
            Debug.Print what & " " & Hex$(Point(50, 50)) & " " & Hex$(Point(250, 50)) & " " & UserControl.Image.Width
            End Sub
            Public Sub Draw()
            Dim held As StdPicture
            UserControl.Size 4500, 1500
            ScaleMode = 3: BackColor = vbWhite: AutoRedraw = True
            Line (0, 0)-(299, 99), vbRed, BF: Set held = UserControl.Image
            AutoRedraw = False: UserControl.Size 2250, 1500: P "smaller"
            UserControl.Size 4500, 1500: P "back"
            Line (0, 0)-(120, 99), vbBlue, BF: P "over"
            AutoRedraw = True: P "on"
            BackColor = vbWhite: P "same": Debug.Print held Is UserControl.Image
            UserControl.Size 6000, 1500: P "larger": Debug.Print held Is UserControl.Image
            Set held = UserControl.Image
            BackColor = vbYellow: P "yellow"
            PaintPicture held, 0, 0: P "held"
            End Sub

            """, "Public Sub Go()\nu1.Draw\nEnd Sub\n");
        run.Call("Go").Split(" ⏎ ").Where(line => !line.StartsWith("Resize") && line != "Paint").Should().Equal(
            "smaller FF FFFFFFFF 7938", "back FF FF 7938", "over FF0000 FF 7938", "on FF FF 7938", "same FF FF 7938", "True",
            "larger FF FF 10583", "False", "yellow FFFF FFFF 10583", "held FF FF 10583");
        run.Errors.Should().BeEmpty();
    }

    // The page's row "Picture and Image": 4233 by 2117 for a control of 2400 by 1200 twips. A smaller control keeps the larger Image.
    [AvaloniaFact]
    public void Its_Image_is_the_size_of_the_control()
    {
        using var run = new Run(false, """
            Public Sub Draw()
            UserControl.Size 2400, 1200
            AutoRedraw = True
            Line (0, 0)-(2400, 1200), vbRed
            Debug.Print UserControl.Image.Width & " x " & UserControl.Image.Height
            UserControl.Size 1200, 600
            Debug.Print UserControl.Image.Width & " x " & UserControl.Image.Height
            End Sub

            """, "Public Sub Go()\nu1.Draw\nEnd Sub\n");
        run.Call("Go").Should().EndWith("4233 x 2117").And.NotContain("2117 x 1058");
        run.Errors.Should().BeEmpty();
    }

    // Read from VB6's screen (2026-12-23): a 3-D border is a PictureBox's, two pixels of four colours, and a flat one is a pixel in the window frame's colour.
    [AvaloniaTheory]
    [InlineData(1, 2)]
    [InlineData(0, 1)]
    public void Its_border_is_drawn(int appearance, int thickness)
    {
        using var run = new Run(false, $"Public Sub Edge()\nUserControl.Size 2400, 1800\nAppearance = {appearance}\nBorderStyle = 1\nEnd Sub\n", "Public Sub Go()\nu1.Edge\nEnd Sub\n");
        run.Call("Go");
        run.Errors.Should().BeEmpty();
        var own = run.Pixels("u1");
        var rim = (from y in Enumerable.Range(0, 120) from x in Enumerable.Range(0, 160) where Math.Min(Math.Min(x, y), Math.Min(159 - x, 119 - y)) < thickness select y * 160 + x).ToList();
        if (appearance == 1)
        {
            var box = run.Pixels("P2");
            rim.Select(i => own[i]).Should().Equal(rim.Select(i => box[i]));
            rim.Select(i => own[i]).Distinct().Should().HaveCount(4);
        }
        else
            rim.Select(i => own[i]).Distinct().Should().Equal(((ISolidColorBrush)VBColor.FromSystemColor(VbSystemColor.Windowframe).ToBrush()).Color.ToUInt32());
    }

    [AvaloniaTheory]
    [InlineData("Out UserControl.CanGetFocus", "Method or data member not found")]
    [InlineData("Out UserControl.hWnd", "UserControl.hWnd is not implemented (#7123)")]
    [InlineData("Out hWnd", "UserControl.hWnd is not implemented (#7123)")]
    public void What_it_lacks_is_refused_by_name(string statement, string message)
    {
        using var run = new Run(false, $"Public Sub S0()\n{statement}\nEnd Sub\n", "Public Sub Step0()\nu1.S0\nEnd Sub\n");
        run.Call("Step0");
        run.Errors.Should().ContainSingle().Which.Message.Should().Contain(message);
    }

    // VB6 SP6 built each as a program of its own on 2026-12-27, and logged what they log, native and p-code alike (#9085). Those that start with - are
    // its "Method or data member not found".
    [AvaloniaFact]
    public void What_VB6_builds_in_its_code_runs_and_the_rest_is_refused()
    {
        const string lines = """
            UserControl.Tag = "a" ⏎ v = UserControl.Tag ¦ a
            UserControl.Tag = "a" ⏎ v = Tag ¦ a
            Tag = "a" ⏎ v = UserControl.Tag ¦ a
            With UserControl ⏎ .Tag = "a" ⏎ v = .Tag ⏎ End With ¦ a
            Extender.Tag = "a" ⏎ v = UserControl.Tag & Tag & Extender.Tag ¦ its fileits filea
            UserControl.Tag = 5 ⏎ v = TypeName(Tag) & Tag ⏎ Tag = True ⏎ v = v & Tag ⏎ Tag = Empty ⏎ v = v & "." & Tag & "." ¦ String5True..
            On Error Resume Next ⏎ UserControl.Tag = Null ⏎ v = Err.Number & Tag ⏎ Err.Clear ¦ 94its file
            UserControl.Tag = "w" ⏎ Changed UserControl.Tag ⏎ v = Tag ¦ w
            - Me.Tag = "a"
            - v = Me.Tag
            Set o = UserControl.ContainedControls(0) ⏎ v = o.Name ¦ Inside
            Set c = UserControl.ContainedControls(0) ⏎ v = c.Name ¦ Inside
            Set o = ContainedControls(0) ⏎ v = o.Name ¦ Inside
            Set o = UserControl.ContainedControls.Item(0) ⏎ v = o.Name ¦ Inside
            v = UserControl.ContainedControls(0).Name ¦ Inside
            v = UserControl.ContainedControls.Count & ContainedControls.Count & TypeName(ContainedControls.Count) & TypeName(ContainedControls) ¦ 33LongContainedControls
            For Each o In UserControl.ContainedControls ⏎ v = v & " " & o.Name ⏎ Next ¦ Inside Beside Under
            v = ContainedControls(1).Name & ContainedControls(2).Name & ContainedControls("0").Name & ContainedControls(0.6).Name ¦ BesideUnderInsideBeside
            ContainedControls(0).ZOrder 1 ⏎ For Each o In ContainedControls ⏎ v = v & " " & o.Name ⏎ Next ⏎ v = v & ContainedControls(0).Name ¦ Beside Inside UnderBeside
            On Error Resume Next ⏎ Set o = UserControl.ContainedControls(3) ⏎ v = Err.Number & Err.Description & (o Is Nothing) ⏎ Err.Clear ¦ 381Invalid property array indexTrue
            On Error Resume Next ⏎ Set o = ContainedControls(-1) ⏎ v = Err.Number ⏎ Err.Clear ⏎ Set o = ContainedControls("Inside") ⏎ v = v & " " & Err.Number ⏎ Err.Clear ¦ 381 13
            On Error Resume Next ⏎ v = UserControl.ContainedControls ⏎ v = Err.Number ⏎ Err.Clear ¦ 450
            v = (ContainedControls(0) Is Form1.Inside) & ContainedControls(0).Container.Name ¦ Trueu1
            - Set o = Me.ContainedControls(0)
            UserControl.Label1.Caption = "a" ⏎ v = Label1.Caption ¦ a
            Label1.Caption = "a" ⏎ v = UserControl.Label1.Caption ¦ a
            With UserControl ⏎ .Label1.Caption = "a" ⏎ v = .Label1.Caption ⏎ End With ¦ a
            UserControl!Label1.Caption = "a" ⏎ v = UserControl!Label1.Caption ¦ a
            Set o = UserControl.Label1 ⏎ v = o.Name ¦ Label1
            UserControl.Label1 = "a" ⏎ v = UserControl.Label1 ¦ a
            UserControl.Lab(1).Caption = "a" ⏎ v = Lab(1).Caption & UserControl.Lab.Count ¦ a2
            UserControl.Label1.Move 30, 45 ⏎ v = Label1.Left & " " & Label1.Top ¦ 30 45
            With UserControl.Label1 ⏎ .Caption = "a" ⏎ End With ⏎ v = Label1.Caption ¦ a
            UserControl.Text1.Text = "a" ⏎ UserControl.Text1.SelLength = 1 ⏎ v = Text1.SelText ¦ a
            - With UserControl ⏎ .Print "X" ⏎ End With
            UserControl!Image.Caption = "a" ⏎ v = UserControl.Controls("Image").Caption & TypeName(UserControl.Image) ¦ aPicture
            - v = UserControl.Tint
            - v = UserControl.Label2.Caption
            - v = UserControl.Windowless
            - UserControl.CanGetFocus = True
            """;
        var steps = lines.ReplaceLineEndings("\n").Split('\n').Select(line => line.Trim()).ToList();
        var wrong = new List<string>();
        foreach (var step in steps)
        {
            var refused = step.StartsWith("- ");
            var parts = step[(refused ? 2 : 0)..].Split(" ¦ ");
            using var run = new Run(false, $"Public Sub S0()\nDim v As Variant, o As Object, c As Control\n{parts[0].Replace(" ⏎ ", "\n")}\nDebug.Print Trim$(v)\nEnd Sub\n",
                "Public Sub Step0()\nu1.S0\nEnd Sub\n", inside: true);
            var got = run.Call("Step0");
            if (refused ? run.Errors is not [{ } error] || !error.Message.Contains("Method or data member not found") : run.Errors.Count > 0 || got != parts[1])
                wrong.Add($"{step}  GAVE  {got} {string.Join("; ", run.Errors.Select(e => e.Message.ReplaceLineEndings(" ")))}");
        }
        wrong.Should().BeEmpty();
    }

    // The page's rows "Print": each line moves CurrentY down by a line of its font, whichever way it is written (#9085).
    [AvaloniaTheory]
    [InlineData("Print \"X\"")]
    [InlineData("UserControl.Print \"X\"")]
    [InlineData("Me.Print \"X\"")]
    [InlineData("Print \"a\", \"b\"; 1")]
    [InlineData("UserControl.Print")]
    public void Print_draws_on_it(string own)
    {
        using var run = new Run(false, $"""
            Public Sub Clear()
            AutoRedraw = True
            BackColor = vbWhite
            ForeColor = vbBlack
            CurrentX = 0
            CurrentY = 300
            End Sub
            Public Sub Draw()
            {own}
            End Sub
            Public Sub Say()
            Dim x As Long, y As Long, drawn As Boolean
            For y = 300 To 600 Step 15
            For x = 0 To 1500 Step 15
            If Point(x, y) <> vbWhite Then drawn = True
            Next
            Next
            Debug.Print CurrentX & " " & (CurrentY > 400 And CurrentY < 600) & " " & drawn
            End Sub

            """, $"Public Sub Go()\nu1.Clear\nu1.Draw\nu1.Say\nEnd Sub\n");
        run.Call("Go").Should().Be($"0 True {own != "UserControl.Print"}");
        run.Errors.Should().BeEmpty();
    }

    // One put into it lies in front of the others of its kind, one put in again too (measured, #9085).
    [AvaloniaFact]
    public void A_control_put_into_it_lies_in_front()
    {
        using var run = new Run(false, """
            Public Sub Say()
            Dim o As Object, v As String
            For Each o In ContainedControls
            v = v & o.Name & " "
            Next
            Debug.Print v
            End Sub

            """, "Public Sub Go()\nSet P1.Container = u1\nu1.Say\nSet Beside.Container = u1\nu1.Say\nSet Under.Container = u1\nu1.Say\nEnd Sub\n", inside: true);
        run.Call("Go").Should().Be("P1 Inside Beside Under ⏎ Beside P1 Inside Under ⏎ Beside P1 Inside Under");
        run.Errors.Should().BeEmpty();
    }

    // The form reads the one it gave the control, and the property only by Object (measured, #9085).
    [AvaloniaFact]
    public void A_Tag_property_of_its_own_is_a_third_one()
    {
        using var run = new Run(false, """
            Public Property Get Tag() As String
            Tag = "mine"
            End Property
            Public Sub Say()
            UserControl.Tag = "its"
            Debug.Print Tag & " " & Me.Tag & " " & UserControl.Tag & " " & Extender.Tag
            End Sub

            """, "Public Sub Go()\nu1.Tag = \"form\"\nu1.Say\nDebug.Print u1.Tag & \" \" & u1.Object.Tag\nEnd Sub\n");
        run.Call("Go").Should().Be("mine mine its form ⏎ form mine");
        run.Errors.Should().BeEmpty();
    }

    // It compiles, and there's no such method when it runs (measured, #9085).
    [AvaloniaFact]
    public void A_form_cant_print_on_it()
    {
        using var run = new Run(false, "", "Public Sub Go()\nOn Error Resume Next\nu1.Print \"X\"\nDebug.Print Err.Number\nEnd Sub\n");
        run.Call("Go").Should().Be("438");
        run.Errors.Should().BeEmpty();
    }

    // Before it's on the form there's nothing to count, and its contents come after ReadProperties (measured, #9085).
    [AvaloniaFact]
    public void What_is_inside_it_is_there_once_it_shows()
    {
        using var run = new Run(false, """
            Private seen As String
            Private Sub See(ByVal at As String)
            On Error Resume Next
            Dim n As Long
            n = -1
            n = UserControl.ContainedControls.Count
            seen = seen & at & " " & Tag & " " & n & " " & Err.Number & ", "
            End Sub
            Private Sub UserControl_Initialize()
            See "Initialize"
            End Sub
            Private Sub UserControl_ReadProperties(PropBag As PropertyBag)
            See "ReadProperties"
            End Sub
            Private Sub UserControl_Show()
            See "Show"
            End Sub
            Public Sub Say()
            Debug.Print seen
            End Sub

            """, "Public Sub Go()\nu1.Say\nEnd Sub\n", inside: true);
        run.Call("Go").Should().Be("Initialize its file -1 398, ReadProperties its file 0 0, Show its file 3 0,");
        run.Errors.Should().BeEmpty();
    }

    private sealed class Run : IDisposable
    {
        private readonly CancellationTokenSource cancel = new();
        private readonly List<string> printed = [];
        private readonly VBFormRuntime window;
        public readonly List<Exception> Errors = [];

        public Run(bool pixels, string steps, string formCode, byte[]? picture = null, bool inside = false)
        {
            VBDebugConsole.Output += printed.Add;
            VBWindowContext.Faulted += Faulted;
            VBWindowContext.RunTimeError += Faulted;
            VBWindowContext.CompileError += Faulted;
            _ = VBLoader.RunForm(Build(pixels, steps, formCode, picture, inside), cancel.Token, out window);
            Pump();
        }

        /// <summary>Runs a Sub of the form's, and what it logged with what came of it once idle.</summary>
        public string Call(string sub)
        {
            printed.Clear();
            window.Context.ExecuteSub(sub);
            Pump();
            return string.Join(" ⏎ ", printed.Select(line => line.Trim()));
        }

        /// <summary>The named control as it's painted, a pixel to a unit.</summary>
        public uint[] Pixels(string name)
        {
            var control = window.GetVisualDescendants().OfType<Control>().Single(c => VBProps.GetName(c) == name);
            window.UpdateLayout();
            using var frame = new RenderTargetBitmap(new PixelSize(160, 120));
            frame.Render(control);
            var pixels = new uint[160 * 120];
            var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try { frame.CopyPixels(new PixelRect(0, 0, 160, 120), pin.AddrOfPinnedObject(), pixels.Length * 4, 160 * 4); }
            finally { pin.Free(); }
            return pixels;
        }

        private static void Pump()
        {
            for (var i = 0; i < 10; i++)
                Dispatcher.UIThread.RunJobs();
        }

        private void Faulted(VBWindowContext context, Exception e) => Errors.Add(e);

        public void Dispose()
        {
            cancel.Cancel();
            Pump();
            VBDebugConsole.Output -= printed.Add;
            VBWindowContext.Faulted -= Faulted;
            VBWindowContext.RunTimeError -= Faulted;
            VBWindowContext.CompileError -= Faulted;
        }
    }

    private const string Contents = "Begin VB.Label Under\nHeight = 300\nLeft = 1800\nTabIndex = 7\nTop = 600\nWidth = 300\nEnd\n"
        + "Begin VB.CommandButton Inside\nHeight = 300\nLeft = 0\nTabIndex = 8\nTop = 600\nWidth = 900\nEnd\n"
        + "Begin VB.CommandButton Beside\nHeight = 300\nLeft = 900\nTabIndex = 9\nTop = 600\nWidth = 900\nEnd\n";

    private const string Shared = """
        Private Sub Out(ByVal s As String)
        Debug.Print s
        End Sub
        Private Sub Changed(s As String)
        s = "changed"
        End Sub
        Private Function V(ByVal x As Variant) As String
        V = TypeName(x) & " " & x
        End Function
        Public Property Get Tint() As Long
        Tint = 99
        End Property
        Private Sub UserControl_Resize()
        Out "Resize " & UserControl.Width & " x " & UserControl.Height & ", scale " & ScaleWidth & " x " & ScaleHeight
        End Sub
        Private Sub UserControl_Paint()
        Out "Paint"
        End Sub

        """;

    private const string Own = """
        Private depth As Integer
        Public Property Get BackColor() As Long
        Debug.Print "own Get BackColor"
        BackColor = UserControl.BackColor
        End Property
        Public Property Let BackColor(ByVal c As Long)
        Debug.Print "own Let BackColor"
        UserControl.BackColor = c
        PropertyChanged "BackColor"
        End Property
        Public Property Get Enabled() As Boolean
        Debug.Print "own Get Enabled"
        Enabled = UserControl.Enabled
        End Property
        Public Property Let Enabled(ByVal b As Boolean)
        Debug.Print "own Let Enabled"
        UserControl.Enabled = b
        End Property
        Public Sub Refresh()
        Debug.Print "own Refresh"
        UserControl.Refresh
        End Sub
        Public Sub Go()
        BackColor = vbBlue
        Debug.Print "bare " & BackColor
        Enabled = False
        Debug.Print "bare " & Enabled
        Refresh
        Enabled = True
        End Sub
        Private Sub UserControl_Resize()
        depth = depth + 1
        Debug.Print "Own Resize " & depth & " in, " & UserControl.Width & " x " & UserControl.Height
        If UserControl.Height <> 600 Then UserControl.Height = 600
        Debug.Print "Own Resize " & depth & " out, " & UserControl.Width & " x " & UserControl.Height
        depth = depth - 1
        End Sub
        Private Sub UserControl_Paint()
        Debug.Print "Own Paint"
        End Sub

        """;

    // With inside, u1 is a ControlContainer that holds a Label and two buttons. A Label lies behind them, wherever it is in the file.
    private static FormDefinition Build(bool pixels, string steps, string formCode, byte[]? picture, bool inside)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P");
        var registry = new Dictionary<string, ComponentBaseClass>();
        void Control(string name, string blocks, string code)
        {
            code = $"Attribute VB_Name = \"{name}\"\n{code}".ReplaceLineEndings("\r\n");
            var definition = new FormDeserializer().Deserialize(project,
                $"VERSION 5.00\nBegin VB.UserControl {name}\nClientHeight = 1200\nClientWidth = 2400\n{blocks}End\n{code}".ReplaceLineEndings("\r\n"), new UserControlKeyTests.Sink(),
                picture is null ? null : new Dictionary<int, byte[]> { [0] = picture }, extraComponents: registry)!;
            var module = new ModuleDefinition(project, name, ModuleKind.UserControl);
            module.UpdateCode(code);
            module.UpdateFormPart(definition);
            project.AddModule(module);
            registry[$"P.{name}"] = UserControlComponentClass.ForModule($"P.{name}", definition, registry);
        }
        Control("Uc", (inside ? "ControlContainer = -1  'True\nTag = \"its file\"\n" : "") + (picture is null ? "" : "Picture = \"Uc.ctx\":0000\n") + "Begin VB.TextBox Text1\nHeight = 315\nLeft = 1200\nTabIndex = 1\nTop = 120\nWidth = 900\nEnd\n"
            + "Begin VB.Label Label1\nCaption = \"x\"\nHeight = 255\nLeft = 120\nTabIndex = 0\nTop = 120\nWidth = 900\nEnd\n"
            + (inside ? "Begin VB.Label Image\nHeight = 255\nLeft = 600\nTabIndex = 4\nTop = 900\nWidth = 300\nEnd\nBegin VB.Label Lab\nHeight = 255\nIndex = 0\nLeft = 0\nTabIndex = 2\nTop = 900\nWidth = 300\nEnd\n"
                + "Begin VB.Label Lab\nHeight = 255\nIndex = 1\nLeft = 300\nTabIndex = 3\nTop = 900\nWidth = 300\nEnd\n" : ""), (pixels ? "Option Explicit\n" : "") + Shared + steps);
        Control("Own", "", Own);
        var scale = pixels ? "ScaleMode = 3\nScaleHeight = 400\nScaleWidth = 600\n" : "";
        var form = new FormDeserializer().Deserialize(project, ($"VERSION 5.00\nBegin VB.Form Form1\nCaption = \"Form1\"\nClientHeight = 6000\nClientWidth = 9000\n{scale}"
            + $"Begin P.Uc u1\nHeight = 1200\nLeft = 120\nTabIndex = 0\nTop = 120\nWidth = 2400\n{(inside ? "Tag = \"the form\"\n" + Contents : "")}End\n"
            + "Begin P.Own o1\nHeight = 1200\nLeft = 4000\nTabIndex = 1\nTop = 120\nWidth = 2400\nEnd\n"
            + "Begin VB.PictureBox P1\nBorderStyle = 0\nHeight = 1800\nLeft = 4000\nTabIndex = 2\nTop = 3000\nWidth = 2400\nEnd\n"
            + "Begin VB.PictureBox P2\nHeight = 1800\nLeft = 1200\nTabIndex = 3\nTop = 3000\nWidth = 2400\nEnd\n"
            + $"End\nAttribute VB_Name = \"Form1\"\n{formCode}").ReplaceLineEndings("\r\n"), new UserControlKeyTests.Sink(), extraComponents: registry)!;
        project.AddForm(form);
        return form;
    }
}
