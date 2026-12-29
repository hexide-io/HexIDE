using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Classic.Avalonia.Theme;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.Interpreter;
using HexIDE.Runtime.BuiltinTypes;

namespace HexIDE.Runtime.BuiltinControls;

public class VBCommandButton : Button, IPictureButton
{
    protected override Type StyleKeyOverride => typeof(VBCommandButton);

    internal static readonly StyledProperty<VBButtonStyle> StyleProperty =
        AvaloniaProperty.Register<VBCommandButton, VBButtonStyle>("Style", VBButtonStyle.Standard);

    internal VBButtonStyle Style
    {
        get => GetValue(StyleProperty);
        set => SetValue(StyleProperty, value);
    }

    private ButtonPictures? pictures;
    internal ButtonPictures Pictures => pictures ??= new ButtonPictures(this, UpdateLook);
    ButtonPictures IPictureButton.Pictures => Pictures;

    /// <summary>What it shows above its caption now. With <c>Style</c> 0 VB6 keeps a picture and shows none (measured, #8896).</summary>
    internal Bitmap? ShownPicture =>
        Style == VBButtonStyle.Graphical ? pictures?.Shown(IsEnabled, IsPressed) : null;

    private void UpdateLook()
    {
        layout?.InvalidateArrange();
        layout?.InvalidateVisual();
    }

    // Alt and the caption's underlined letter: the control being left is asked first. The button has the focus in its Click, so a
    // SetFocus there takes it on, and the focus events come after the Click (measured, #7947).
    protected override void OnAccessKey(Avalonia.Interactivity.RoutedEventArgs e) => FocusMoves.ByUser(this, () =>
    {
        using (PressOrder.Hold())
        {
            Focus();
            base.OnAccessKey(e);
        }
    });

    private ContentPresenter? captionPresenter;
    private ClassicBorderDecorator? buttonEdge;
    private CommandButtonCaptionPanel? layout;

    /// <summary>Alt and a letter its caption marks (<see cref="AvaloniaInterop.UserControlKeys"/>).</summary>
    internal void PressAccessKey() => OnAccessKey(new Avalonia.Interactivity.RoutedEventArgs());

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (buttonEdge != null)
            buttonEdge.PropertyChanged -= OnEdgePropertyChanged;
        base.OnApplyTemplate(e);
        captionPresenter = e.NameScope.Find<ContentPresenter>("PART_ContentPresenter");
        buttonEdge = e.NameScope.Find<ClassicBorderDecorator>("ButtonEdge");
        layout = e.NameScope.Find<CommandButtonCaptionPanel>("Layout");
        if (buttonEdge != null)
            buttonEdge.PropertyChanged += OnEdgePropertyChanged;
        UpdateCaptionEffect();
    }

    // The edge's highlight follows the theme, so the copy follows the edge.
    private void OnEdgePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ClassicBorderDecorator.BorderLightLightBrushProperty)
            UpdateCaptionEffect();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StyleProperty)
        {
            AttachedProperties.UpdateBackColor(this);
            PseudoClasses.Set(":graphical", Style == VBButtonStyle.Graphical);
        }
        if (change.Property == IsEffectivelyEnabledProperty || change.Property == IsEnabledProperty || change.Property == StyleProperty)
            UpdateCaptionEffect();
        if (change.Property == IsEnabledProperty || change.Property == StyleProperty || change.Property == IsPressedProperty)
            UpdateLook();
    }

    private void UpdateCaptionEffect()
    {
        if (captionPresenter == null)
            return;
        // VB6 SP6 draws a disabled caption in the edge's shadow colour over a copy in its highlight colour, one pixel
        // down and right (#4551 / #4586, oracle PR #5031). A drop shadow draws the copy and leaves one caption for
        // automation and access keys. It's set here because an effect in a style setter has no resource host.
        // With Style 1 it's the system's grey text, with no copy (measured, #8896).
        captionPresenter.Effect = !VBEnabled.IsEnabledForDrawing(this) && Style == VBButtonStyle.Standard && buttonEdge?.BorderLightLightBrush is ISolidColorBrush highlight
            ? new DropShadowEffect { OffsetX = 1, OffsetY = 1, BlurRadius = 0, Opacity = 1, Color = highlight.Color }
            : null;
    }

    /// <summary>Whether it has the black frame, the one with the focus or else the Default one.</summary>
    internal bool IsDisplayedAsDefault { get; private set; }

    internal void SetDisplayAsDefault(bool value)
    {
        PseudoClasses.Set(":default", value);
        IsDisplayedAsDefault = value;
        UpdateLook();
    }

    private bool defaultButton;
    private bool cancelButton;

    internal bool Default
    {
        get => defaultButton;
        set => SetRole(value, false);
    }

    internal bool Cancel
    {
        get => cancelButton;
        set => SetRole(value, true);
    }

    // #4371, oracle PR #4376: each role has one holder; disabling or hiding it keeps the role.
    private void SetRole(bool value, bool cancel)
    {
        if (cancel)
            cancelButton = value;
        else
            defaultButton = value;
        if (value && FormControls.TryOf(this, out var form))
            foreach (var control in form.All)
                if (control is VBCommandButton other && other != this)
                {
                    if (cancel)
                        other.cancelButton = false;
                    else
                        other.defaultButton = false;
                }
        if (!cancel)
            UserControlKeys.UpdateDefault(this);
    }

    static VBCommandButton()
    {
        ControlKeyEvents.Attach<VBCommandButton>();
        AttachedEvents.AttachFocusEvents<VBCommandButton>();
        // An arrow moves the focus to the previous or next control in its container (measured, #1625).
        ArrowNavigation.Attach<VBCommandButton>();
        AttachedEvents.AttachClick<VBCommandButton>();
        // MouseUp follows Click, which the Button raised in its own release handler (measured, #974).
        AttachedEvents.AttachMouse<VBCommandButton>();
        ContentTemplateProperty.OverrideDefaultValue<VBCommandButton>(AccessTextDataTemplate.Access);
        // Named as the caption reads, not with the _ the drawn text marks its access key with (#954).
        VBCaption.NameByCaption<VBCommandButton>(ContentProperty);
    }
}
