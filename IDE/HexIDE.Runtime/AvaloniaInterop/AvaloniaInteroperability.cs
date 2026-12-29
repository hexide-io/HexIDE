using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using HexIDE.Runtime.BuiltinControls;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.Utils;

namespace HexIDE.Runtime.AvaloniaInterop;

public static class AvaloniaInteroperability
{
    private static List<IAvaloniaBinding> bindings = new();

    // A PictureBox's or Image's Picture reads as one object until the picture is assigned again: `Picture1.Picture Is
    // Picture1.Picture` and the Image's are True (measured, native and p-code, #4297's probe). An SSTab tab given the
    // control copies it into an object of its own, which is why `TabPicture(0) Is Picture1.Picture` is False.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control,
        System.Runtime.CompilerServices.StrongBox<(byte[]? Bytes, PanelPicture? Picture)>> controlPictures = new();

    private static PanelPicture PictureOf(Control control, byte[]? bytes)
    {
        var held = controlPictures.GetOrCreateValue(control);
        if (held.Value.Picture is null || !ReferenceEquals(held.Value.Bytes, bytes))
            held.Value = (bytes, SSTabMembers.ControlPicture(bytes, png: VBProps.GetRDCoreAdditions(control),
                limit: VBProps.GetPictureLimit(control)));
        return held.Value.Picture!;
    }

    private static void RememberPicture(Control control, byte[]? bytes, Vb6Value value, bool byReference)
    {
        var picture = value.Value as PanelPicture;
        if (byReference && !value.HeldAsVariant && picture?.ControlPictureIdentityMeasured == true)
        {
            controlPictures.GetOrCreateValue(control).Value = (bytes, picture);
            return;
        }

        // A control's separate Picture object must retain a LoadPicture icon's original save restriction (#992).
        // It also needs the cursor's save layout even though the control draws it from an icon (#6525).
        if (picture is not { SaveLayoutUnmeasured: true } and not { FromCursor: true }) return;
        var held = controlPictures.GetOrCreateValue(control);
        if (!ReferenceEquals(held.Value.Bytes, bytes) || held.Value.Picture?.SaveLayoutUnmeasured != picture.SaveLayoutUnmeasured
            || held.Value.Picture?.FromCursor != picture.FromCursor
            || held.Value.Picture?.HasInvertingPixels != picture.HasInvertingPixels)
            held.Value = (bytes, new PanelPicture(picture.FileBytes)
            {
                SaveLayoutUnmeasured = picture.SaveLayoutUnmeasured,
                FromCursor = picture.FromCursor,
                HasInvertingPixels = picture.HasInvertingPixels,
                Limit = picture.Limit,
            });
    }

    private static Dictionary<PropertyClass, List<IAvaloniaBinding>> bindingsByProperty = new();

    // VB6 coerces any numeric to a numeric property (e.g. `Command1.Left = 100` assigns an Integer to the Double
    // Left). The CLR box types must be converted before a `is TProperty` check, which is exact.
    private static readonly HashSet<Type> NumericTypes = new()
    {
        typeof(byte), typeof(sbyte), typeof(short), typeof(ushort), typeof(int), typeof(uint),
        typeof(long), typeof(ulong), typeof(float), typeof(double), typeof(decimal),
    };
    private static bool IsNumeric(Type t) => NumericTypes.Contains(t);

    private interface IAvaloniaBinding
    {
        public PropertyClass UntypedProperty { get; }

        public object? GetUntyped(Control control);

        public void SetUntyped(Control control, object? val);

        public bool IsValidControl(Control control);
    }

    private class AvaloniaBinding<TControl, TProperty> : IAvaloniaBinding
    {
        private readonly Predicate<TControl>? appliesTo;
        public PropertyClass<TProperty> Property { get; }
        public Func<TControl, TProperty> Getter { get; }
        public Action<TControl, TProperty> Setter { get; }

        public AvaloniaBinding(PropertyClass<TProperty> property,
            Func<TControl, TProperty> getter,
            Action<TControl, TProperty> setter,
            Predicate<TControl>? appliesTo)
        {
            Property = property;
            Getter = getter;
            Setter = setter;
            this.appliesTo = appliesTo;
        }

        public TProperty Get(TControl control) => Getter(control);

        public void Set(TControl control, TProperty val) => Setter(control, val);

        public PropertyClass UntypedProperty => Property;

        public object? GetUntyped(Control control)
        {
            if (control is TControl t)
                return Get(t);
            throw new Exception("Invalid type for getting " + Property.Name + ", got " + control.GetType() +
                                " expected " + typeof(TControl));
        }

        public void SetUntyped(Control control, object? val)
        {
            if (control is not TControl t)
                throw new Exception("Invalid type for setting " + Property.Name + ", got " + control.GetType() +
                                    " expected " + typeof(TControl));
            if (val is int && typeof(TProperty).IsEnum)
                val = Enum.ToObject(typeof(TProperty), val);
            // Re-box across numeric CLR types before the exact type check: `Command1.Left = 100` hands a boxed Int32
            // to a Double property. Without this the assignment throws, the caller swallows it, and the control never
            // moves/resizes — the ubiquitous integer-literal case. (Overflow on a narrowing convert is left to the caller.)
            else if (val is not null && IsNumeric(val.GetType()) && IsNumeric(typeof(TProperty))
                     && val.GetType() != typeof(TProperty))
                val = Convert.ChangeType(val, typeof(TProperty));
            if (val is not TProperty v)
                throw new Exception("Invalid value type for setting " + Property.Name + ", got " + val?.GetType() +
                                    " expected " + typeof(TProperty));
            Set(t, v);
        }

        public bool IsValidControl(Control control)
        {
            return control is TControl typed && (appliesTo is null || appliesTo(typed));
        }
    }

    static AvaloniaInteroperability()
    {
        Register<Window, double>(VBProperties.LeftProperty, w => FormPosition.Read(w, false) / VBScaleModeExtensions.PixelToTwips,
            (w, value) => FormPosition.Write(w, false, value));
        Register<Window, double>(VBProperties.TopProperty, w => FormPosition.Read(w, true) / VBScaleModeExtensions.PixelToTwips,
            (w, value) => FormPosition.Write(w, true, value));
        Register<VBUserControl, double>(VBProperties.LeftProperty, w => Canvas.GetLeft(w).OrZero(), (c, left) => c.SetRuntimeLeft(left));
        Register<VBUserControl, double>(VBProperties.TopProperty, w => Canvas.GetTop(w).OrZero(), (c, top) => c.SetRuntimeTop(top));
        Register<Control, double>(VBProperties.LeftProperty, w => Canvas.GetLeft(w).OrZero(), Canvas.SetLeft);
        Register<Control, double>(VBProperties.TopProperty, w => Canvas.GetTop(w).OrZero(), Canvas.SetTop);
        Register<VBUserControl, double>(VBProperties.WidthProperty, c => c.Width, (c, width) => c.SetRuntimeWidth(width));
        Register<Control, double>(VBProperties.WidthProperty, Layoutable.WidthProperty);
        Register<VBLabel, bool>(VBProperties.AutoSizeProperty, LabelAutoSize.Get, LabelAutoSize.Set);
        Register<VBPictureBox, bool>(VBProperties.AutoSizeProperty, box => box.AutoSize, (box, value) => box.SetRuntimeAutoSize(value));
        Register<VBPictureBox, VBBorder>(VBProperties.BorderStyleProperty, box => box.BorderStyle,
            (box, value) => box.SetBorder(value, box.Appearance));
        Register<VBPictureBox, VBAppearance>(VBProperties.AppearanceProperty, box => box.Appearance,
            (box, value) => box.SetBorder(box.BorderStyle, value));
        Register<VBImage, bool>(VBProperties.StretchProperty, image => image.Stretch, (image, value) => image.SetRuntimeStretch(value));
        Register<VBFrame, VBBorder>(VBProperties.BorderStyleProperty, frame => frame.BorderStyle, (frame, value) => frame.BorderStyle = value);
        Register<VBFrame, VBAppearance>(VBProperties.AppearanceProperty, frame => frame.Appearance, (frame, value) => frame.Appearance = value);
        Register<VBImage, VBAppearance>(VBProperties.AppearanceProperty, image => image.Appearance, (image, value) => image.Appearance = value);
        Register<VBImage, VBBorder>(VBProperties.BorderStyleProperty, image => image.BorderStyle, (image, value) => image.SetRuntimeBorderStyle(value));
        Register<Control, VBCursorType>(VBProperties.MousePointerProperty, AttachedProperties.GetMousePointer, (control, value) =>
        {
            control.Cursor = value.ToCursor();
            AttachedProperties.SetMousePointer(control, value);
        });
        Register<Control, bool, FlowDirection>(VBProperties.RightToLeftProperty, Visual.FlowDirectionProperty, x => x ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, x => x == FlowDirection.RightToLeft);
        Register<VBUserControl, double>(VBProperties.HeightProperty, c => c.Height, (c, height) => c.SetRuntimeHeight(height));
        Register<Control, double>(VBProperties.HeightProperty, Layoutable.HeightProperty);
        // Not Visual.IsVisibleProperty: hiding a CONTAINER that way unrealises everything inside it, and an
        // unrealised control dispatches no events at all. See VBVisibility.
        Register<Control, bool>(VBProperties.KeyPreviewProperty, AttachedProperties.GetKeyPreview, AttachedProperties.SetKeyPreview);
        Register<Control, bool>(VBProperties.VisibleProperty, VBVisibility.GetForProgram, VBVisibility.Set);
        // A disabled container masks the read, but the setter keeps the control's own value (#2245, measured).
        Register<Control, bool>(VBProperties.EnabledProperty, VBEnabled.Get, (c, value) => c.IsEnabled = value);
        Register<Control, object?>(VBProperties.TagProperty, Control.TagProperty);
        // The controls the VB6 type library has it on, OLE apart (OleMembers): not a Label, a Frame, an Image or a Timer (#7947).
        RegisterCausesValidation<VBTextBox>();
        RegisterCausesValidation<VBCommandButton>();
        RegisterCausesValidation<VBCheckBox>();
        RegisterCausesValidation<VBOptionButton>();
        RegisterCausesValidation<VBListBox>();
        RegisterCausesValidation<VBComboBox>();
        RegisterCausesValidation<VBScrollBar>();
        RegisterCausesValidation<VBPictureBox>();
        Register<Control, bool>(VBProperties.CausesValidationProperty, AttachedProperties.GetCausesValidation, AttachedProperties.SetCausesValidation,
            ExtenderMembers.TakesFocus);
        Register<Control, int>(VBProperties.HelpContextIDProperty, AttachedProperties.GetHelpContextID, AttachedProperties.SetHelpContextID,
            c => ExtenderMembers.HasShared(c, "HelpContextID"));
        Register<Control, int>(VBProperties.WhatsThisHelpIdProperty, AttachedProperties.GetWhatsThisHelpID, AttachedProperties.SetWhatsThisHelpID,
            c => ExtenderMembers.HasShared(c, "WhatsThisHelpID"));
        Register<Control, int>(OleComponentClass.DragMode, AttachedProperties.GetDragMode, (c, mode) =>
        {
            // HexIDE doesn't drag a control yet, so it doesn't say that it will.
            if (mode == 1)
                throw ExtenderMembers.Dragging(c);
            AttachedProperties.SetDragMode(c, mode);
        }, c => ExtenderMembers.HasShared(c, "DragMode"));
        // ToolTipText, on the built-in controls registered here, on a UserControl and on a library's (#1403, #8034, #9011), and on no other:
        // an intrinsic scroll bar, Shape, Line, Timer, menu or form has none (measured, #1403). The tip shown is the value, and "" where
        // none was given.
        RegisterToolTipText<VBCommandButton>();
        RegisterToolTipText<VBTextBox>();
        RegisterToolTipText<VBComboBox>();
        RegisterToolTipText<VBListBox>();
        RegisterToolTipText<VBCheckBox>();
        RegisterToolTipText<VBOptionButton>();
        RegisterToolTipText<VBFrame>();
        RegisterToolTipText<VBPictureBox>();
        RegisterToolTipText<VBLabel>();
        RegisterToolTipText<VBImage>();
        RegisterToolTipText<VBUserControl>();
        RegisterToolTipText<Control>(c => ExtenderMembers.IsFromLibrary(c) && !ExtenderMembers.Lacks(c, "ToolTipText"));
        // TabIndex and TabStop, on the controls VB6 gives them (measured, #1974). A TabIndex set renumbers the form.
        Register<Control, int>(VBProperties.TabIndexProperty, TabOrder.Get, TabOrder.Set,
            c => !UserControlMembers.IsUserControl(c) && TabOrder.HasTabIndex(c));
        Register<Control, bool>(VBProperties.TabStopProperty, TabOrder.GetTabStop, TabOrder.SetTabStop,
            c => !UserControlMembers.IsUserControl(c) && TabOrder.HasTabStop(c));
        // A Label paints its own BackColor (VBLabel.Render), not the attached one every other control's template
        // draws, so it is bound first: a run-time assignment then paints, and a read gives the form's colour (#795).
        Register<VBLabel, VBColor>(VBProperties.BackColorProperty, VBLabel.BackColorProperty);
        Register<TemplatedControl, VBColor, VBColor?>(VBProperties.BackColorProperty, AttachedProperties.BackColorProperty, x => x, x=> x ?? default);
        Register<TemplatedControl, VBColor, VBColor?>(VBProperties.ForeColorProperty, AttachedProperties.ForeColorProperty, x => x, x=> x ?? default);
        Register<VBLabel, VBFont>(VBProperties.FontProperty, label => AttachedProperties.GetFont(label) ?? VBFont.Default,
            (label, font) => AttachedProperties.SetFont(label, font));
        Register<TemplatedControl, VBFont, VBFont?>(VBProperties.FontProperty, AttachedProperties.FontProperty, x => x, x=> x ?? default);
        Register<Window, string>(VBProperties.CaptionProperty, (window) => window.Title ?? "", (window, value) => window.Title = value);
        Register<MdiChildFrame, string>(VBProperties.CaptionProperty, child => child.Caption, (child, value) => child.Caption = value);

        Register<VBCheckBox, VBAppearance>(VBProperties.AppearanceProperty, VBCheckBox.AppearanceProperty);
        Register<VBCheckBox, VBMarkAlignment>(CommandButtonProperties.MarkAlignmentProperty, checkBox => checkBox.Alignment, (checkBox, value) => checkBox.Alignment = value);
        Register<VBCheckBox, VBButtonStyle>(CommandButtonProperties.ButtonStyleProperty, checkBox => checkBox.Style,
            (_, _) => throw TextBoxMembers.ReadOnlyAtRunTime("Style"));
        Register<VBOptionButton, VBMarkAlignment>(CommandButtonProperties.MarkAlignmentProperty, option => option.Alignment, (option, value) => option.Alignment = value);
        Register<VBOptionButton, VBButtonStyle>(CommandButtonProperties.ButtonStyleProperty, option => option.Style,
            (_, _) => throw TextBoxMembers.ReadOnlyAtRunTime("Style"));
        // A Label's BackStyle can be set by a program, as VB6 measured (#795): opaque, then a BackColor paints. Bound,
        // because without it the assignment was a trappable 461 that On Error Resume Next swallowed, and the
        // transparent-Label rule then dropped the BackColor that followed, a wrong value with no error.
        Register<VBLabel, VBBorder>(VBProperties.BorderStyleProperty, label => label.BorderStyle, LabelAutoSize.SetBorderStyle);
        Register<VBLabel, bool>(VBProperties.WordWrapProperty, label => label.WordWrap, LabelAutoSize.SetWordWrap);
        Register<VBLabel, BackStyles>(VBProperties.BackStyleProperty, VBLabel.BackStyleProperty);
        Register<VBLabel, VBTextAlignment>(VBProperties.AlignmentProperty, VBLabel.AlignmentProperty);
        Register<VBLabel, VBAppearance>(VBProperties.AppearanceProperty, VBLabel.AppearanceProperty);
        Register<VBLabel, bool>(VBProperties.UseMnemonicProperty, VBLabel.RecognizesAccessKeyProperty);
        Register<VBCheckBox, VBCheckValue>(VBProperties.CheckValueProperty, checkBox => checkBox.Value, (checkBox, value) =>
        {
            // Code that changes it raises Click, whichever value it had and gets, and code that doesn't raises none (measured, #7242 and #8237).
            var raiseClick = checkBox.Value != value;
            checkBox.Value = value;
            if (raiseClick)
                checkBox.ExecuteSub(ComponentBaseClass.ClickEvent);
        });

        // The registration whose absence was #95: without a line here `Option1.Value` resolves to nothing and
        // raises error 461, which is the whole interface of an option button unreachable from VB6 code.
        Register<VBOptionButton, VBAppearance>(VBProperties.AppearanceProperty, VBOptionButton.AppearanceProperty);
        Register<VBOptionButton, bool>(VBProperties.OptionValueProperty, VBOptionButton.ValueProperty);

        // Shape's measured default reads and Object writes (#790, oracle PR #5194).
        Register<VBShape, ShapeTypes>(VBProperties.ShapeProperty, VBShape.ShapeTypeProperty);
        Register<VBShape, VBColor>(VBProperties.BorderColorProperty, VBShape.BorderColorProperty);

        Register<VBCommandButton, VBButtonStyle>(CommandButtonProperties.ButtonStyleProperty, button => button.Style,
            (_, _) => throw TextBoxMembers.ReadOnlyAtRunTime("Style"));
        Register<VBCommandButton, VBColor>(ButtonPictureProperties.MaskColorProperty, button => button.Pictures.MaskColor, (button, value) => button.Pictures.MaskColor = value);
        Register<VBCommandButton, bool>(ButtonPictureProperties.UseMaskColorProperty, button => button.Pictures.UseMaskColor, (button, value) => button.Pictures.UseMaskColor = value);
        Register<VBCheckBox, VBColor>(ButtonPictureProperties.MaskColorProperty, checkBox => checkBox.Pictures.MaskColor, (checkBox, value) => checkBox.Pictures.MaskColor = value);
        Register<VBCheckBox, bool>(ButtonPictureProperties.UseMaskColorProperty, checkBox => checkBox.Pictures.UseMaskColor, (checkBox, value) => checkBox.Pictures.UseMaskColor = value);
        Register<VBOptionButton, VBColor>(ButtonPictureProperties.MaskColorProperty, option => option.Pictures.MaskColor, (option, value) => option.Pictures.MaskColor = value);
        Register<VBOptionButton, bool>(ButtonPictureProperties.UseMaskColorProperty, option => option.Pictures.UseMaskColor, (option, value) => option.Pictures.UseMaskColor = value);
        Register<VBCommandButton, bool>(VBProperties.DefaultProperty, button => button.Default, (button, value) => button.Default = value);
        Register<VBCommandButton, bool>(VBProperties.CancelProperty, button => button.Cancel, (button, value) => button.Cancel = value);

        Register<VBCommandButton, bool>(VBProperties.CommandValueProperty, _ => false, (button, value) =>
        {
            // False does nothing, and Value reads False after either (measured, #2065, #8000).
            if (value)
                button.ExecuteSub(ComponentBaseClass.ClickEvent);
        });

        Register<VBLabel, string>(VBProperties.CaptionProperty, label => label.Text ?? "", LabelAutoSize.Caption);
        Register<VBFrame, string, object?>(VBProperties.CaptionProperty, HeaderedContentControl.HeaderProperty,
            x => x, x => x as string ?? "");
        Register<VBCheckBox, string, object?>(VBProperties.CaptionProperty, ContentControl.ContentProperty, x => x, x => x as string ?? "");
        Register<VBOptionButton, string, object?>(VBProperties.CaptionProperty, ContentControl.ContentProperty, x => x, x => x as string ?? "");
        Register<VBCommandButton, string, object?>(VBProperties.CaptionProperty, ContentControl.ContentProperty, x => x, x => x as string ?? "");

        // Setting Text from code puts the caret at the start (measured, #1150); typing, which sets it too, does not come here.
        Register<VBTextBox, string>(VBProperties.TextProperty, box => box.Text ?? "", TextBoxMembers.SetText);

        Register<VBScrollBar, int>(VBProperties.ValueProperty, bar => bar.VbValue, (bar, value) => bar.VbValue = value);
        Register<VBScrollBar, int>(VBProperties.MinProperty, bar => bar.VbMin, (bar, value) => bar.SetRuntimeRange(value, bar.VbMax));
        Register<VBScrollBar, int>(VBProperties.MaxProperty, bar => bar.VbMax, (bar, value) => bar.SetRuntimeRange(bar.VbMin, value));
        Register<VBScrollBar, int>(VBProperties.SmallChangeProperty, bar => (int)bar.SmallChange, (bar, value) => bar.SmallChange = value);
        Register<VBScrollBar, int>(VBProperties.LargeChangeProperty, bar => (int)bar.LargeChange, (bar, value) => bar.LargeChange = value);

        Register<VBTimer, int>(VBProperties.IntervalProperty, VBTimer.IntervalProperty);

        // In an open list the mouse moves a combo box's (#8908).
        Register<ComboBox, int>(VBProperties.ListIndexProperty, c => c is VBComboBox v ? v.ListIndex : c.SelectedIndex, (c, index) => c.SelectedIndex = index);
        // A multi-select list's ListIndex is its focused item, not a selected one (#1413).
        Register<ListBox, int>(VBProperties.ListIndexProperty, l => l is VBListBox v ? v.ListIndex : l.SelectedIndex,
            (l, index) => l.SelectedIndex = index);
        // Read-only to a program: TrySet refuses it before it gets here.
        Register<VBListBox, VBMultiSelect>(VBProperties.MultiSelectProperty, l => l.MultiSelect,
            (_, _) => throw new VBCompileErrorException("Can't assign to read-only property"));
        Register<VBComboBox, VBComboStyle>(VBProperties.ComboStyleProperty, c => c.ComboStyle,
            (_, _) => throw new VBCompileErrorException("Can't assign to read-only property"));

        // A Line's members are read and written by LineMembers, which types and checks them as VB6 does (#163). They are
        // bound here as well so that the Locals window lists them, as it lists every bound property.
        Register<VBLine, double>(VBProperties.X1Property, l => l.Read(VBLine.X1), (l, v) => l.Write(VBLine.X1, v));
        Register<VBLine, double>(VBProperties.Y1Property, l => l.Read(VBLine.Y1), (l, v) => l.Write(VBLine.Y1, v));
        Register<VBLine, double>(VBProperties.X2Property, l => l.Read(VBLine.X2), (l, v) => l.Write(VBLine.X2, v));
        Register<VBLine, double>(VBProperties.Y2Property, l => l.Read(VBLine.Y2), (l, v) => l.Write(VBLine.Y2, v));
        Register<VBLine, double>(VBProperties.BorderWidthProperty, l => l.BorderWidth, (l, v) => l.BorderWidth = (int)v);
        Register<VBLine, BorderStyles>(VBProperties.ShapeBorderStyleProperty, VBLine.BorderStyleProperty);
        Register<VBLine, VBColor>(VBProperties.BorderColorProperty, VBLine.BorderColorProperty);
        Register<VBLine, int>(VBProperties.DrawModeProperty, VBLine.DrawModeProperty);

        Register<VBShape, VBColor>(VBProperties.BackColorProperty, VBShape.BackColorProperty);
        Register<VBShape, BackStyles>(VBProperties.BackStyleProperty, VBShape.BackStyleProperty);
        Register<VBShape, BorderStyles>(VBProperties.ShapeBorderStyleProperty, VBShape.BorderStyleProperty);
        Register<VBShape, double>(VBProperties.BorderWidthProperty, VBShape.BorderWidthProperty);
        Register<VBShape, VBColor>(VBProperties.FillColorProperty, VBShape.FillColorProperty);
        Register<VBShape, FillStyles>(VBProperties.FillStyleProperty, VBShape.FillStyleProperty);
        Register<VBShape, int>(VBProperties.DrawModeProperty, s => s.DrawMode!.Value, (s, v) => s.DrawMode = v);
    }

    private static VBColor ToVbColor(IBrush? brush)
    {
        if (brush is not SolidColorBrush solidColorBrush)
            return VBColor.Black;

        return VBColorAvaloniaExtensions.FromAvaloniaColor(solidColorBrush.Color);
    }

    // Kept on every control, and a property of those VB6 gives it to.
    private static void RegisterCausesValidation<TControl>() where TControl : Control =>
        Register<TControl, bool>(VBProperties.CausesValidationProperty, AttachedProperties.GetCausesValidation, AttachedProperties.SetCausesValidation);

    private static void RegisterToolTipText<TControl>(Predicate<TControl>? appliesTo = null) where TControl : Control =>
        Register<TControl, string?>(VBProperties.ToolTipTextProperty,
            c => (c is VBSlider slider ? slider.HoverTip : ToolTip.GetTip(c) as string) ?? "",
            (c, tip) =>
            {
                var text = string.IsNullOrEmpty(tip) ? null : tip;
                if (c is VBSlider slider)
                    slider.HoverTip = text;
                else
                    ToolTip.SetTip(c, text);
            }, appliesTo);

    private static void Register<TControl, TProperty>(PropertyClass<TProperty> property,
        Func<TControl, TProperty> getter,
        Action<TControl, TProperty> setter,
        Predicate<TControl>? appliesTo = null)
    {
        var binding = new AvaloniaBinding<TControl, TProperty>(property, getter, setter, appliesTo);
        bindings.Add(binding);
        if (!bindingsByProperty.TryGetValue(property, out var prop))
            prop = bindingsByProperty[property] = new();
        prop.Add(binding);
    }

    private static void Register<TControl, TProperty>(PropertyClass<TProperty> vbProperty, AvaloniaProperty<TProperty> avaloniaProperty) where TControl : Control
    {
        Register<TControl, TProperty>(vbProperty, w =>
        {
            if (w.GetValue(avaloniaProperty) is TProperty prop)
                return prop;
            return default!;
        }, (w, v) => w.SetValue(avaloniaProperty, v));
    }

    private static void Register<TControl, TProperty, TAvaProperty>(PropertyClass<TProperty> vbProperty,
        AvaloniaProperty<TAvaProperty> avaloniaProperty,
        Func<TProperty, TAvaProperty> propertyToAva,
        Func<TAvaProperty, TProperty> avaToProperty) where TControl : Control
    {
        Register<TControl, TProperty>(vbProperty, w =>
        {
            if (w.GetValue(avaloniaProperty) is TAvaProperty prop)
                return avaToProperty(prop);
            return default!;
        }, (w, v) => w.SetValue(avaloniaProperty, propertyToAva(v)));
    }

    public static bool TrySet(Control control, PropertyClass property, Vb6Value value) =>
        TrySet(control, property, value, byReference: false);

    internal static bool TrySet(Control control, PropertyClass property, Vb6Value value, bool byReference) =>
        TrySet(control, property, value, byReference, fromMove: false);

    // CallByName also accepts Nothing on Picture (#7569), including on a PictureBox.
    internal static bool TrySetCallByNamePicture(Control control, PropertyClass property, Vb6Value value)
    {
        if (control is IPictureButton)
            return TrySet(control, property, value, byReference: true);
        if (control is VBPictureBox && value == Vb6Value.Nothing)
            value = new Vb6Value(new PanelPicture([]));
        return TrySet(control, VBProperties.PictureProperty, value, byReference: true);
    }

    internal static bool TrySetFromMove(Control control, PropertyClass property, Vb6Value value) =>
        TrySet(control, property, value, byReference: false, fromMove: true);

    private static bool TrySet(Control control, PropertyClass property, Vb6Value value, bool byReference, bool fromMove)
    {
        VBProps.RefuseIfRemoved(control);
        if (control is VBToolbar toolbar && ControlPositions.IsPosition(property))
            toolbar.RefuseUnmeasuredLayoutChange();
        if (ReferenceEquals(property, VBProperties.AlignProperty))
            MdiFormLayout.Of(control)?.RefuseRightBoxChange(control, "Align");
        if (control is VBTimer && !TimerMembers.HasProperty(property.Name))
            return false;
        // Style shares its name with other controls' properties; refuse before their conversion/checks (#913, #8905).
        if (control is VBCommandButton or VBCheckBox or VBOptionButton && property.Name.Equals("Style", StringComparison.OrdinalIgnoreCase))
            throw TextBoxMembers.ReadOnlyAtRunTime("Style");
        CheckScrollBarColour(control, property.Name);
        if (control is VBTimer && ControlPositions.IsPosition(property))
            throw IdentityMembers.ReadOnlyAtRunTime(property.Name);
        if (control is VBImage image && ReferenceEquals(property, VBProperties.PictureProperty)
            && (value.Value is PanelPicture || value == Vb6Value.Nothing))
        {
            var picture = value.Value as PanelPicture;
            picture?.RequireDrawable();
            image.SetRuntimePicture(picture);
            RememberPicture(image, image.Picture, value, byReference);
            return true;
        }
        if (control is VBPictureBox box && ReferenceEquals(property, VBProperties.PictureProperty))
        {
            if (byReference && value == Vb6Value.Nothing)
                RuntimeDrawing.BeforePicture(box);
            if (byReference && value == Vb6Value.Nothing && box.TryClearRuntimePicture())
            {
                controlPictures.Remove(box);
                box.ExecuteSub(TextBoxComponentClass.ChangeEvent);
                return true;
            }
            if (value.Value is not PanelPicture picture)
                throw UnmeasuredAssignment(property, value);
            var drawn = picture.DrawingBytes;
            RuntimeDrawing.BeforePicture(box);
            box.PictureData = drawn;
            // Fitting it raises Resize, whose handler can have given the box another picture, which was remembered then.
            if (ReferenceEquals(box.PictureData, drawn))
                RememberPicture(box, drawn, value, byReference);
            // Every assignment, even the same Picture again, after any Resize (#9119).
            box.ExecuteSub(TextBoxComponentClass.ChangeEvent);
            return true;
        }
        if (ButtonPictures.Of(control) is { } pictures && ButtonPictures.KindOf(property) is { } kind)
        {
            // Measured (#8896): a number or a String is 13, and an object that's no picture is 481.
            if (value.Value is not PanelPicture && !(byReference && value == Vb6Value.Nothing))
                throw byReference && value.Type == Vb6Value.ValueType.Object ? new VBRunTimeException(VBStandardError.InvalidPicture)
                    : value.Value is string or short or int or double ? new VBRunTimeException(VBStandardError.TypeMismatch)
                    : UnmeasuredAssignment(property, value);
            pictures.Give(kind, value.Value as PanelPicture);
            return true;
        }
        // #7168: a Frame ignores its PictureBox's Align assignment. Keep the refusal for unmeasured conversions.
        if (ReferenceEquals(property, VBProperties.AlignProperty)
            && control is VBPictureBox { LoadedAlign: VBAlign.vbNone, IsInFrame: true }
            && value.Value is byte or int or long
            && Convert.ToInt64(value.Value) is >= (long)VBAlign.vbNone and <= (long)VBAlign.vbAlignRight)
            return true;
        if (ReferenceEquals(property, VBProperties.AlignProperty)
            && control is VBPictureBox { LoadedAlign: VBAlign.vbNone } unaligned
            && value.Value is byte or int or long && Convert.ToInt64(value.Value) == (long)VBAlign.vbAlignTop
            && FormPictureBoxLayout.Of(unaligned) is { } layout)
        {
            layout.AlignTop(unaligned);
            return true;
        }
        if (ReferenceEquals(property, VBProperties.FontProperty) && ControlFont.AppliesTo(control))
        {
            if (value.Type != Vb6Value.ValueType.String)
                throw new NotImplementedException("Font value conversion is not implemented (#934)");
            // A value assignment writes Name; Set is handled separately by the statement executor.
            _ = ControlFont.Get(control);
            return FontMembers.TrySet(control, "FontName", value);
        }
        if (control is VBLine line && LineMembers.TrySet(line, property, value) is { } lineMember)
            return lineMember;
        if (control is VBShape shape && ShapeMembers.TrySet(shape, property, value))
            return true;
        if (MenuMembers.IsMenu(control) && MenuMembers.TrySet(control, property, value) is { } menuMember)
            return menuMember;

        // VB6 refuses both at compile time, whatever the value (measured, #1413 and #1428).
        if (ReferenceEquals(property, VBProperties.MultiSelectProperty) || ReferenceEquals(property, VBProperties.ComboStyleProperty))
            throw new VBCompileErrorException("Can't assign to read-only property");

        if (bindingsByProperty.TryGetValue(property, out var props))
        {
            foreach (var prop in props)
            {
                if (!prop.IsValidControl(control))
                    continue;

                var converted = ConvertForAssignment(property, value);
                if (ControlPositions.IsPosition(property) && converted is double assigned)
                    converted = ControlPositions.ToPixels(control, property, assigned, fromMove);
                if (control is VBPictureBox picture && (MdiFormLayout.Of(picture)?.TryAssign(picture, property, converted) == true
                    || FormPictureBoxLayout.Of(picture)?.TryAssign(picture, property, converted) == true))
                    return true;
                if (!fromMove && control is VBStatusBar barWithLayout && barWithLayout.FormLayout?.TryAssign(property, converted) == true)
                    return true;
                if (property == VBProperties.VisibleProperty && MdiFormLayout.OfBar(control) is { } mdi)
                {
                    mdi.SetBarVisible(control, (bool)converted!);
                    return true;
                }
                if (property == VBProperties.VisibleProperty && FormToolbarArrayLayout.TrySetVisible(control, (bool)converted!))
                    return true;
                if (control is VBScrollBar bar && ReferenceEquals(property, VBProperties.ValueProperty) && converted is int position)
                    CheckScrollBarValue(bar, position);
                // ListIndex takes -1 (nothing selected) to ListCount - 1, and 380 outside it, from a String too, in a
                // ListBox and a ComboBox alike (measured). Avalonia would drop the value instead.
                if (control is ItemsControl items && ReferenceEquals(property, VBProperties.ListIndexProperty)
                    && converted is int index && (index < -1 || index >= items.ItemCount))
                    throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
                // A ListBox raises Click when code moves its selection (measured, #1374).
                if (control is VBListBox list && ReferenceEquals(property, VBProperties.ListIndexProperty) && converted is int listIndex)
                {
                    list.SetListIndexFromCode(listIndex);
                    return true;
                }
                // And so does a ComboBox (measured, #1429).
                if (control is VBComboBox combo && ReferenceEquals(property, VBProperties.ListIndexProperty) && converted is int comboIndex)
                {
                    combo.SetListIndexFromCode(comboIndex);
                    return true;
                }
                // A transparent Label keeps the BackColor it has: VB6 drops one assigned at run time, without an
                // error, so it reads back the old colour and shows that colour if the label is later made opaque
                // (measured, #795). Only once the label is opaque does an assignment take. The value is converted
                // first, so one VB6 refuses is still refused.
                if (control is VBLabel { BackStyle: BackStyles.Transparent } && ReferenceEquals(property, VBProperties.BackColorProperty))
                    return true;
                // #4448: colours notify only on a changed value, after the new ambient is readable.
                var ambient = ReferenceEquals(property, VBProperties.BackColorProperty) ? "BackColor"
                    : ReferenceEquals(property, VBProperties.ForeColorProperty) ? "ForeColor" : null;
                var ambientChanged = ambient is not null && !Equals(prop.GetUntyped(control), converted);
                // A VB size assignment raises Resize inside the setter; native window notifications settle together (#2389).
                using (control is IRuntimeFormView runtime && (ReferenceEquals(property, VBProperties.WidthProperty)
                    || ReferenceEquals(property, VBProperties.HeightProperty)) ? runtime.ResizeOnce() : null)
                {
                    AttachedProperties.ClearUnreadableCompanionProperty(control, property.Name);
                    prop.SetUntyped(control, converted);
                    if (property == VBProperties.LeftProperty && control is VBStatusBar movedBar)
                        movedBar.FormLayout?.RecordManualPlacement();
                    ControlPositions.EnforceOtherDimension(control, property);
                    if (!fromMove && (ReferenceEquals(property, VBProperties.LeftProperty)
                        || ReferenceEquals(property, VBProperties.TopProperty)))
                        ControlPositions.EnforceMinimumAfterMove(control);
                }
                if (ambientChanged)
                    FormAmbients.Changed(control, ambient!);
                if (ReferenceEquals(property, VBProperties.AppearanceProperty) && converted is VBAppearance appearance)
                    TakeColoursOf(appearance, control);
                return true;
            }
        }

        return false;
    }

    // Any assignment to Appearance, one of the value it has included, gives these controls both colours of that look, whatever a program
    // chose before (measured, #796 and #8905). A TextBox, ListBox and ComboBox keep theirs.
    private static void TakeColoursOf(VBAppearance appearance, Control control)
    {
        if (control is not (VBLabel or VBFrame or VBCheckBox or VBOptionButton))
            return;
        var flat = appearance == VBAppearance.Flat;
        var back = VBColor.FromSystemColor(flat ? VbSystemColor.Window : VbSystemColor.Btnface);
        if (control is VBLabel label)
            label.BackColor = back;
        else
            AttachedProperties.SetBackColor(control, back);
        AttachedProperties.SetForeColor(control, VBColor.FromSystemColor(flat ? VbSystemColor.Windowtext : VbSystemColor.Btntext));
    }

    /// <summary>A scroll bar's Value outside either ordering of Min..Max is 380 in VB6, from a String too.</summary>
    private static void CheckScrollBarValue(VBScrollBar bar, int position)
    {
        if (position < Math.Min(bar.VbMin, bar.VbMax) || position > Math.Max(bar.VbMin, bar.VbMax))
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }

    internal static NotImplementedException UnmeasuredAssignment(PropertyClass property, Vb6Value value) =>
        new($"Assigning {value.Type} to the {property.Name} property is not implemented");

    /// <summary>
    /// What an assignment to <paramref name="property"/> stores: the right-hand side converted to the property's
    /// VB6 type, by the rule that converts a value stored into a declared variable of that type.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Measured on vb6.exe (docs/vb6-fidelity-oracle/assigning-to-a-control-property.md, "Assigning to a control property"). A String property
    /// takes CStr of anything (<c>Label1.Caption = 5</c> is "5", <c>= True</c> is "True", Empty is ""). A numeric
    /// property parses a String and raises 13 when it cannot, and rounds half to even. Null raises 94 everywhere.
    /// Each of these raises before the property changes. That is exactly <see cref="VbNumeric.CoerceOnStore"/>,
    /// so the boundary uses it rather than growing a second opinion. Before, a number into a String property threw
    /// a plain CLR exception, which ended the run as an internal error (#754) and was silent before that (#768).
    /// </para>
    /// <para>
    /// What a declared variable does not do is the range check. An enum or colour property, and
    /// <c>Timer.Interval</c>, raises 380 for a value VB6 refuses, which is <c>Check1.Value = True</c> as much as
    /// <c>Check1.Value = 3</c>: True is -1. The value is first converted as an Integer or a Long, so a value too
    /// big for that is Overflow (6), and garbage is Type mismatch (13), before the range is looked at.
    /// </para>
    /// </remarks>
    internal static object? ConvertForAssignment(PropertyClass property, Vb6Value value)
    {
        var type = property.PropertyType;

        // A colour read from a control is a Long in VB6, so copying one (`Text1.BackColor = Label1.BackColor`),
        // restoring one saved in a Variant, or showing one (`Caption = BackColor`) takes it as that Long.
        if (value.Value is VBColor color)
            value = new Vb6Value((long)color.ToOle());

        // A control, an object or an array on the right is not a value to convert. For a control VB6 reads its
        // default property (`Label1.Caption = Text1` takes Text1.Text), which HexIDE does not implement, and
        // converting the reference itself would store a .NET type name as the caption. So it fails clearly instead
        // of answering wrong, for a Boolean property too: there it used to give a trappable 13, which On Error
        // Resume Next would step over. What VB6 does with each of these was not measured for this change.
        // An Error value is 13 for every property that holds a value, and for Move's arguments (measured, #7827). It's asked first,
        // because CBool would make it True. A picture is 424 or 13, by the binding, and stays refused below.
        if (value.Type == Vb6Value.ValueType.Error && (type == typeof(string) || type == typeof(VBColor) || type.IsEnum || type.IsPrimitive
                || ReferenceEquals(property, VBProperties.TagProperty)))
            throw new VBRunTimeException(VBStandardError.TypeMismatch);
        if (!IsScalar(value))
            throw UnmeasuredAssignment(property, value);

        // Tag is a String in VB6 (`Label1.Tag = 5` reads back "5", measured in
        // docs/vb6-fidelity-oracle/assigning-to-a-control-property.md). An unset Tag reads back "" (TryGet).
        // The guard above still refuses a control, an object or an array.
        if (ReferenceEquals(property, VBProperties.TagProperty))
            return VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, null).Value;

        // Non-zero is True (0.4 included: it is "non-zero", not "rounds to 1"), "False" and "1" parse, Empty is
        // False (measured: `Command1.Enabled = Empty` is False, no error), "banana" is 13 and Null is 94. CBool is
        // the interpreter's own, already pinned, so the boundary agrees with `CBool(x)` written out longhand.
        if (type == typeof(bool))
            return value.Value is bool ? value.Value : VB6BuiltIns.CBool(value).Value;

        // Null is 94 here, ToolTipText included. #1403 measured 13 for it through an Object, where every property gives 13
        // (#7569). A ComboBox's Text is 13 (#926), and is refused in ListMembers before this.

        // As CStr writes it: a Date in the program's locale, day first under en-GB (#777).
        if (type == typeof(string))
            return VbNumeric.CoerceOnStore(value, Vb6Value.ValueType.String, null).Value;

        if (type == typeof(VBColor))
            return VBColor.FromOle(OleColor(value));

        if (type.IsEnum)
            return value.Value?.GetType() == type ? value.Value : Enum.ToObject(type, EnumValue(type, value));

        if (type == typeof(double))
        {
            // A position or size is a whole number of twips in a Long, though it reads back as a Single (measured).
            // ControlPositions rounds it, in twips, and checks the Long range there, where the unit is known: `Left =
            // 1E+20`, which a Single could hold, is Overflow (6). Any other double property keeps the Long check here,
            // so one registered later, such as BorderWidth, does not lose it.
            if (!ControlPositions.IsPosition(property))
                Coerce(value, Vb6Value.ValueType.Long);
            return System.Convert.ToDouble(Coerce(value, Vb6Value.ValueType.Double));
        }

        if (type == typeof(int))
        {
            // ListIndex, a scroll bar's Value and TabIndex are Integers in VB6 (each reads back with TypeName Integer,
            // measured), so a value past 32767 is Overflow, 6, before any range check: `ListIndex = 40000` is 6, and so is
            // `TabIndex = 40000` (#1974). The rest of the int properties are Longs, `Interval` among them.
            var integer = ReferenceEquals(property, VBProperties.ListIndexProperty) || ReferenceEquals(property, VBProperties.ValueProperty)
                || ReferenceEquals(property, VBProperties.TabIndexProperty) || ReferenceEquals(property, VBProperties.MinProperty)
                || ReferenceEquals(property, VBProperties.MaxProperty) || ReferenceEquals(property, VBProperties.SmallChangeProperty)
                || ReferenceEquals(property, VBProperties.LargeChangeProperty) || ReferenceEquals(property, OleComponentClass.DragMode);
            var number = System.Convert.ToInt32(Coerce(value, integer ? Vb6Value.ValueType.Integer : Vb6Value.ValueType.Long));
            if (ReferenceEquals(property, VBProperties.IntervalProperty) && number is < 0 or > 65535
                || ReferenceEquals(property, OleComponentClass.DragMode) && number is not (0 or 1))
                throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
            return number;
        }

        return value.Value;
    }

    private static bool IsScalar(Vb6Value value) =>
        value.Type == Vb6Value.ValueType.EmptyVariant || value.IsNull || VbNumeric.IsDeclarableScalar(value.Type);

    private static object Coerce(Vb6Value value, Vb6Value.ValueType target) =>
        VbNumeric.CoerceOnStore(value, target, null).Value!;

    /// <summary>
    /// The OLE_COLOR a value names, or 380 when VB6 would refuse it. Measured: the high byte selects the kind, and
    /// each kind has its own range. 0x00 is an RGB value, any low 24 bits. 0x80 is a system colour, 0 to &amp;H18:
    /// &amp;H19 to &amp;H20 were each probed and refused. Every other high byte is refused here; five were probed,
    /// &amp;H03, &amp;H04, &amp;H7F, &amp;HC0 and &amp;HFF, and VB6 refused each, so the rest are inferred. A negative
    /// number that is not a system colour is refused too (`BackColor = True` is -1). The palette kinds, 0x01 (an index, 0 to
    /// &amp;HFFFF) and 0x02 (palette-relative RGB, any), VB6 accepts and keeps as given (#786).
    /// </summary>
    internal static long OleColor(Vb6Value value)
    {
        var ole = System.Convert.ToInt64(Coerce(value, Vb6Value.ValueType.Long));
        var bits = (uint)ole;
        var low = bits & 0xFFFFFF;
        var valid = (bits >> 24) switch
        {
            0x00 => true,
            0x01 => low <= 0xFFFF,
            0x02 => true,
            0x80 => low <= 0x18,
            _ => false,
        };
        if (!valid)
            throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
        return ole;
    }

    /// <summary>
    /// The enum value a value names, converted as an Integer, or 380 when it is not one of the property's values.
    /// </summary>
    internal static int EnumValue(Type type, Vb6Value value)
    {
        var number = System.Convert.ToInt32(Coerce(value, Vb6Value.ValueType.Integer));
        // MousePointer's members are exactly what VB6 accepts, 0 to 15 and 99, measured (#768, #120).
        return Enum.IsDefined(type, number) ? number : throw new VBRunTimeException(VBStandardError.InvalidPropertyValue);
    }

    internal static bool IsScrollBarColour(Control control, string name) => control is VBScrollBar
        && (name.Equals("BackColor", StringComparison.OrdinalIgnoreCase)
            || name.Equals("ForeColor", StringComparison.OrdinalIgnoreCase));

    private static void CheckScrollBarColour(Control control, string name)
    {
        if (IsScrollBarColour(control, name))
            throw new VBRunTimeException(VBStandardError.ObjectDoesntSupportThisPropertyOrMethod);
    }

    public static bool TryGet(Control c, PropertyClass property, out Vb6Value value)
    {
        VBProps.RefuseIfRemoved(c);
        AttachedProperties.RefuseUnreadableCompanionProperty(c, property.Name);
        if (c is VBTimer && !TimerMembers.HasProperty(property.Name))
        {
            value = default;
            return false;
        }
        CheckScrollBarColour(c, property.Name);
        if (c is VBTimer timer && ReferenceEquals(property, VBProperties.IntervalProperty))
        {
            value = new Vb6Value((long)timer.Interval);
            return true;
        }
        if (ReferenceEquals(property, VBProperties.FontProperty) && ControlFont.AppliesTo(c))
        {
            value = new Vb6Value(ControlFont.Get(c));
            return true;
        }
        if (ReferenceEquals(property, VBProperties.PictureProperty) && c is VBPictureBox or VBImage)
        {
            value = new Vb6Value(PictureOf(c, c is VBPictureBox box ? box.PictureForProgram : ((VBImage)c).Picture));
            return true;
        }
        if (ButtonPictures.Of(c) is { } pictures && ButtonPictures.KindOf(property) is { } kind)
        {
            value = new Vb6Value(pictures.Read(kind));
            return true;
        }
        if (ReferenceEquals(property, VBProperties.AlignProperty) && c is VBPictureBox { LoadedAlign: { } align })
        {
            value = new Vb6Value((int)align);
            return true;
        }
        if (ReferenceEquals(property, VBProperties.DragIconProperty) && ExtenderMembers.HasShared(c, "DragIcon"))
        {
            value = new Vb6Value(ControlDragIcon.Read(c));
            return true;
        }
        if (ReferenceEquals(property, VBProperties.DragIconProperty) && ControlDragIcon.Assigned(c, mouse: false) is { } dragIcon)
        {
            value = new Vb6Value(dragIcon);
            return true;
        }
        if (ReferenceEquals(property, VBProperties.MouseIconProperty) && ControlDragIcon.Assigned(c, mouse: true) is { } mouseIcon)
        {
            value = new Vb6Value(mouseIcon);
            return true;
        }
        if (c is VBShape shape && ShapeMembers.TryGet(shape, property, out value) is { } shapeMember)
            return shapeMember;
        if (c is VBLine line && LineMembers.TryGet(line, property, out value) is { } lineMember)
            return lineMember;
        if (MenuMembers.IsMenu(c) && MenuMembers.TryGet(c, property, out value) is { } menuMember)
            return menuMember;
        // A form a modal form holds reads Enabled False (measured, #822). The hold is apart from its own Enabled, which is
        // what it reads once the modal form has gone.
        if (FormRoot.View(c) is { HeldBy: not null } && ReferenceEquals(property, VBProperties.EnabledProperty))
        {
            value = new Vb6Value(false);
            return true;
        }
        if (bindingsByProperty.TryGetValue(property, out var props))
        {
            foreach (var prop in props)
            {
                if (!prop.IsValidControl(c))
                    continue;

                var raw = prop.GetUntyped(c);
                // A position or size is twips, or the container's ScaleMode, as a Single (#933), where HexIDE holds pixels.
                if (ControlPositions.IsPosition(property) && raw is double pixels)
                {
                    value = ControlPositions.Read(c, property, pixels);
                    return true;
                }
                // A colour is a Long to a VB6 program (measured: `Text1.BackColor` reads back 255, TypeName Long), so
                // it prints as a number and compares with one: `If Label1.BackColor = vbRed` is True (#789). An unset
                // Tag is "" in VB6, so `X.Tag = Y.Tag` copies an empty string rather than raising 94.
                // The String bindings and Tag keep their declared type on read (#7561, assigning-to-a-control-property.md).
                value = raw switch
                {
                    VBColor colour => new Vb6Value((long)colour.ToOle()),
                    int number when ReferenceEquals(property, VBProperties.HelpContextIDProperty) || ReferenceEquals(property, VBProperties.WhatsThisHelpIdProperty)
                        => new Vb6Value((long)number),
                    null when ReferenceEquals(property, VBProperties.TagProperty) => new Vb6Value("").AsFixedType(),
                    string text when property is PropertyClass<string> || ReferenceEquals(property, VBProperties.TagProperty)
                        => new Vb6Value(text).AsFixedType(),
                    _ => FromObject(raw),
                };
                return true;
            }
        }

        value = default!;
        return false;
    }

    // #807: the .frm model stores pixels and a VBFont descriptor, whereas TryGet exposes container units and a Font
    // object. Use the same binding's stored value for instantiation, after checking that the run-time read is supported.
    internal static bool TryGetForInstantiation(Control control, PropertyClass property, out object? value)
    {
        value = null;
        if (property == VBProperties.NameProperty || property == VBProperties.DesignIndexProperty
            || property == VBProperties.VisibleProperty || property == VBProperties.TabIndexProperty
            || property == VBProperties.MultiSelectProperty || property == VBProperties.ComboStyleProperty
            || control is VBComboBox && property == VBProperties.HeightProperty)
            return false;
        try
        {
            if (!TryGet(control, property, out _) || !bindingsByProperty.TryGetValue(property, out var candidates))
                return false;
            foreach (var binding in candidates)
            {
                if (!binding.IsValidControl(control))
                    continue;
                value = binding.GetUntyped(control);
                return true;
            }
        }
        catch (VBRunTimeException) { }       // An unreadable property keeps its .frm value.
        catch (NotImplementedException) { }
        return false;
    }

    /// <summary>Enumerate the VB6 properties readable on a live control (name → current value), NAME-SORTED — the
    /// Locals property surface (P8/D7). A property is included only when a registered binding applies to this
    /// control's runtime members; duplicates by name are collapsed.</summary>
    /// <remarks>
    /// A property whose read raises is listed with the raised error's own description and no value, rather than ending
    /// the read (#2289). Locals lists a Timer by VB6's measured rows instead (<see cref="TimerMembers.LocalsRows"/>, #2329).
    /// </remarks>
    public static IReadOnlyList<(string Name, Vb6Value Value, string? Error)> ReadProperties(Control c)
    {
        var byName = new SortedDictionary<string, (Vb6Value Value, string? Error)>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in bindingsByProperty.Keys)
        {
            if (byName.ContainsKey(property.Name))
                continue;
            if (IsScrollBarColour(c, property.Name))
                continue;
            // A control with no Font doesn't list one, rather than listing the 438 a read of it raises (#934).
            if (ReferenceEquals(property, VBProperties.FontProperty) && ControlFont.IsAbsent(c))
                continue;
            try
            {
                if (TryGet(c, property, out var value))
                    byName[property.Name] = (value, null);
            }
            catch (VBRunTimeException ex)
            {
                byName[property.Name] = (default, ex.Error.Description);
            }
            // Not a raise VB6 would make, but a fault in one getter shouldn't hide the rest, as a watch shows its message.
            catch (Exception ex)
            {
                byName[property.Name] = (default, ex.Message.ReplaceLineEndings(" ").Trim());
            }
        }
        var list = new List<(string, Vb6Value, string?)>(byName.Count);
        foreach (var kv in byName)
            list.Add((kv.Key, kv.Value.Value, kv.Value.Error));
        return list;
    }

    private static Vb6Value FromObject(object? untyped)
    {
        if (untyped is null)
            return Vb6Value.Null;
        if (untyped is Vb6Value already)          // a property already exposing a VB6 value — pass it straight through
            return already;
        if (untyped is int i)
            return new Vb6Value(i);
        if (untyped is long l)
            return new Vb6Value(l);
        if (untyped is short sh)
            return new Vb6Value((int)sh);         // fits Integer (magnitude rule keeps it Integer, not Long)
        if (untyped is byte by)
            return new Vb6Value(by);
        if (untyped is string s)
            return new Vb6Value(s);
        if (untyped is float f)
            return new Vb6Value(f);
        if (untyped is double d)
            return new Vb6Value(d);
        if (untyped is decimal m)
            return new Vb6Value((double)m);       // no Currency ctor here — nearest numeric mapping
        if (untyped is bool b)
            return new Vb6Value(b);
        if (untyped is DateTime dt)
            return new Vb6Value(VbDate.FromDateTime(dt));
        if (untyped is VBColor col)
            return new Vb6Value(col);
        if (untyped.GetType().IsEnum)
            return new Vb6Value((int)untyped);
        // A control property of a type we don't map yet (a novel Avalonia struct) must not crash a running program
        // with an uncatchable NotImplementedException — render it as a String instead. Approximation-only (a
        // long/Currency-valued property previously threw; see docs/interpreter-gaps.md).
        return new Vb6Value(untyped.ToString());
    }
}
