using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Standalone;

namespace HexIDE.Runtime.Integration.Tests.Standalone;

/// <summary>What a Mac's menu bar calls a made program, beside the Apple. It said "Avalonia Application", and "About Avalonia" (#8665).</summary>
public sealed class MacProgramMenuTests
{
    [AvaloniaTheory]
    [InlineData("Cash Book", "Cash Book")]
    [InlineData("", "Book 2.1")]
    public void A_program_goes_by_its_title_and_without_one_by_its_file(string title, string expected)
    {
        var app = new App();

        app.ShowAsProgram(Titled(title), "/Users/Shared/Book 2.1", isMacOS: true);

        app.Name.Should().Be(expected);
        NativeMenu.GetMenu(app)!.Items.Should().BeEmpty("Avalonia adds its About where there's no menu");
    }

    private static ProjectDefinition Titled(string title)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1");
        project.UnknownPreSectionLines.Add((0, $"Title=\"{title}\""));
        return project;
    }

    // Avalonia puts its own items after a line, as the system's exporter does here, and the line would be the menu's first item.
    [AvaloniaFact]
    public void The_menu_doesnt_begin_with_a_line_and_Hide_Others_has_its_usual_key()
    {
        var app = new App();
        app.ShowAsProgram(Titled("Cash Book"), "Book", isMacOS: true);
        var menu = NativeMenu.GetMenu(app)!;
        var (first, second) = (new NativeMenuItemSeparator(), new NativeMenuItemSeparator());
        var hideOthers = new NativeMenuItem("Hide Others") { Gesture = new KeyGesture(Key.Q, KeyModifiers.Meta | KeyModifiers.Alt) };

        foreach (var item in new[] { first, new NativeMenuItem("Services"), second, hideOthers })
            menu.Add(item);

        first.IsVisible.Should().BeFalse();
        second.IsVisible.Should().BeTrue();
        hideOthers.Gesture.Should().Be(new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt));
    }

    [AvaloniaFact]
    public void One_that_cant_start_goes_by_its_file()
    {
        var app = new App();

        app.ShowAsProgram(null, "/Users/Shared/Book", isMacOS: true);

        app.Name.Should().Be("Book");
    }

    [AvaloniaFact]
    public void Elsewhere_nothing_changes()
    {
        var app = new App();

        app.ShowAsProgram(Titled("Cash Book"), "Book", isMacOS: false);

        NativeMenu.GetMenu(app).Should().BeNull();
        app.Name.Should().Be(new App().Name);
    }
}
