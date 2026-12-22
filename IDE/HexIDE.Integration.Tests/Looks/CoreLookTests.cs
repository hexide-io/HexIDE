using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media;
using HexIDE.Addins;
using HexIDE.Looks;

namespace HexIDE.Integration.Tests.Looks;

/// <summary>What a pin to the core look holds, and where a look given to a window stops (#7491, <c>ide-looks</c>).</summary>
public class CoreLookTests
{
    private static Border Pinned(Control child)
    {
        var border = new Border();
        CoreLook.SetPinned(border, true);
        border.Child = child;
        return border;
    }

    // Thumb is one the core has no theme for, so a pin that only repeated the core's themes would let the look's through.
    [AvaloniaFact]
    public void Every_type_a_look_may_style_takes_it_outside_a_pin_and_never_inside_one()
    {
        var outside = new StackPanel();
        var inside = new StackPanel();
        foreach (var type in LookRules.ThemeTypes)
        {
            outside.Children.Add((Control)Activator.CreateInstance(type)!);
            inside.Children.Add((Control)Activator.CreateInstance(type)!);
        }
        LoudLook.Core(typeof(Thumb)).Should().BeNull("the case a pin must answer with a theme of its own");

        var window = LoudLook.Show(new StackPanel { Children = { outside, Pinned(inside) } });
        try
        {
            outside.Children.Should().AllSatisfy(control => LoudLook.Reached(control).Should().BeTrue($"the look themes {control.GetType().Name}"));
            LoudLook.Everything(inside).Where(LoudLook.Reached).Select(control => control.GetType().Name).Should().BeEmpty();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_font_or_text_colour_a_look_sets_around_a_pin_doesnt_come_down_into_it()
    {
        var loud = new TextBlock { Text = "outside" };
        var text = new TextBlock { Text = "inside" };
        var own = new TextBlock { Text = "its own" };
        var pinnedOwn = new HeaderedContentControl { FontSize = 9, Content = own };
        CoreLook.SetPinned(pinnedOwn, true);
        var window = LoudLook.Show(new HeaderedContentControl
        {
            Content = new StackPanel { Children = { loud, Pinned(text), pinnedOwn } },
        });
        try
        {
            loud.FontSize.Should().Be(LoudLook.FontSize, "the look's font comes down where nothing is pinned");
            loud.Foreground.Should().BeSameAs(Brushes.Magenta);

            text.FontSize.Should().Be(window.FontSize);
            text.Foreground.Should().BeSameAs(window.Foreground);
            own.FontSize.Should().Be(9, "a size the pinned element was given is its own");

            window.Foreground = Brushes.Teal;
            text.Foreground.Should().BeSameAs(Brushes.Teal, "a colour theme changes the window's text colour while it's open");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void With_no_look_a_pin_sets_nothing()
    {
        var button = new Button { Content = "x" };
        var pinned = Pinned(button);
        var window = new Window { Content = new HeaderedContentControl { FontSize = 20, Content = pinned } };
        window.Show();
        try
        {
            LoudLook.Settle(window);
            pinned.IsSet(Avalonia.Controls.Documents.TextElement.FontSizeProperty).Should().BeFalse();
            button.FontSize.Should().Be(20, "what's around it still comes down, as before pins");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_pin_holds_when_its_element_is_given_new_resources()
    {
        var button = new Button();
        var pinned = Pinned(button);
        pinned.Resources = new ResourceDictionary { ["Own"] = "kept" };
        var window = LoudLook.Show(pinned);
        try
        {
            LoudLook.Reached(button).Should().BeFalse();
            pinned.TryGetResource("Own", null, out var own).Should().BeTrue();
            own.Should().Be("kept");
        }
        finally { window.Close(); }
    }

    // Its controls have their themes by then, so a pin that did nothing would be the dangerous outcome.
    [AvaloniaFact]
    public void Pinning_or_giving_a_look_too_late_fails_loudly()
    {
        var border = new Border();
        var window = new Window { Content = border };
        window.Show();
        try
        {
            FluentActions.Invoking(() => CoreLook.SetPinned(border, true)).Should().Throw<InvalidOperationException>().WithMessage("*after it was shown*");
            FluentActions.Invoking(() => LookScope.Apply(window, LoudLook.Create())).Should().Throw<InvalidOperationException>().WithMessage("*before its content*");
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Another_window_never_reads_a_look_given_to_the_IDEs()
    {
        var ideButton = new Button();
        var programButton = new HexIDE.Runtime.BuiltinControls.VBCommandButton();
        var ide = LoudLook.Show(ideButton);
        var program = new Window { Content = programButton };
        program.Show(ide);
        try
        {
            LoudLook.Settle(program);
            LoudLook.Reached(ideButton).Should().BeTrue();
            LoudLook.Reached(programButton).Should().BeFalse();
        }
        finally
        {
            program.Close();
            ide.Close();
        }
    }
}
