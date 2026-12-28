using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Headless.XUnit;
using AwesomeAssertions.Execution;
using HexIDE.Addins;
using HexIDE.Desktop.Server;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Lsp;
using HexIDE.Projects;
using HexIDE.Runtime.AvaloniaInterop;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Runtime.Serialization;
using HexIDE.Tests.Projects;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// The Properties window, the toolbar's readout, the form designer and automation take VB6's scale rules from the positions
/// service the provider registered (#3411 slice 2.4f-6, #5758), not from the provider's <c>DesignPositions</c> and
/// <c>LineComponentClass</c>. The rules decide values written into the user's form, so only a granted owner registers them,
/// each call is contained, and an answer the IDE can't use counts as none: a position is then shown as the model holds it,
/// a typed one is refused, and a Line isn't moved.
/// </summary>
public class DesignPositionsTests : IDisposable
{
    // Rules no real scale gives, so a site that ignores them shows it: a position shows half a point more than its pixels, a
    // typed one is twice the pixels, and a Line's units are 30 twips across and 45 down. Each call is noted. With Spelled,
    // a position's text is its value in exponent form; with Text, every position answers that text instead.
    private sealed class NotingPositions : IDesignPositions
    {
        public List<string> Calls { get; } = [];
        public string? Failing { get; set; }
        public bool LineUnmeasured { get; set; }
        public bool Spelled { get; set; }
        public string? Text { get; set; }

        public (double Value, string Unit, string? Text) Shown(FormDefinition form, ComponentInstance component,
            PropertyClass property, double pixels)
        {
            Calls.Add($"Shown {property.Name}");
            if (Failing == "throws")
                throw new InvalidOperationException("thrown by the test");
            var text = Text ?? (Spelled ? (pixels + 0.5).ToString("0.00e0", CultureInfo.InvariantCulture) : null);
            return Failing switch
            {
                "unit" => (pixels + 0.5, "furlongs", text),
                "nan" => (double.NaN, "points", text),
                _ => (pixels + 0.5, "points", text),
            };
        }

        public double? ToPixels(FormDefinition form, ComponentInstance component, PropertyClass property, double value)
        {
            Calls.Add($"ToPixels {property.Name} {value}");
            if (Failing == "throws")
                throw new InvalidOperationException("thrown by the test");
            if (value == 999)
                return null;
            return Failing switch
            {
                "infinite pixels" => double.PositiveInfinity,
                "negative size" when ReferenceEquals(property, VBProperties.WidthProperty) => -1,
                _ => value * 2,
            };
        }

        public (double X, double Y)? LineTwipsPerUnit(FormDefinition form, ComponentInstance line)
        {
            Calls.Add("Line");
            if (Failing == "throws")
                throw new InvalidOperationException("thrown by the test");
            if (LineUnmeasured)
                return null;
            return Failing switch
            {
                "zero line unit" => (0, 45),
                "nan line unit" => (double.NaN, 45),
                _ => (30, 45),
            };
        }
    }

    private sealed class Captured : Serilog.Core.ILogEventSink, IDisposable
    {
        private readonly Serilog.ILogger previous = Serilog.Log.Logger;
        public List<Serilog.Events.LogEvent> Events { get; } = [];
        public Captured() => Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(this).CreateLogger();
        public void Emit(Serilog.Events.LogEvent logEvent) { lock (Events) Events.Add(logEvent); }
        public void Dispose() => Serilog.Log.Logger = previous;

        public List<Serilog.Events.LogEventLevel> Reports() => PositionReports().Select(e => e.Level).ToList();

        public List<Serilog.Events.LogEvent> PositionReports()
        {
            lock (Events)
                return Events.Where(e => e.MessageTemplate.Text.Contains("failed its", StringComparison.Ordinal)
                        && e.Properties.TryGetValue("Contract", out var contract)
                        && contract.ToString() == "\"IDesignPositions\"")
                    .ToList();
        }
    }

    private static readonly AddinOrigin Owner = new("test.positions", "Test positions") { IsComposed = true };
    private static readonly AddinOrigin Other = new("test.other-positions", "Other positions") { IsComposed = true };

    private static RegistrationGrant[] Granted(params AddinOrigin[] owners) =>
        [.. owners.Select(owner => new RegistrationGrant(owner.Id, Composed: true) { DesignPositions = true })];

    private readonly NotingPositions positions = new();
    private readonly Captured log = new();
    private readonly FormDefinition form;
    private readonly IProjectService writer = Substitute.For<IProjectService>();
    private readonly List<IDisposable> disposables = [];
    private IDisposable? registered;
    private FormEditViewModel? designer;

    // Form1, a twips form, holds Command1 at 10, 20 pixels, 80 by 30, and Line1 from 100, 100 to 200, 200 in its units.
    public DesignPositionsTests()
    {
        DesignerClassCalls.ForgetReported();
        var project = new ProjectDefinition(VBProjectType.EXE, "Project1") { WorkingDirectory = Path.GetTempPath() };
        var button = new ComponentInstance(CommandButtonComponentClass.Instance, "Command1");
        button.SetProperty(VBProperties.LeftProperty, 10);
        button.SetProperty(VBProperties.TopProperty, 20);
        button.SetProperty(VBProperties.WidthProperty, 80);
        button.SetProperty(VBProperties.HeightProperty, 30);
        var line = new ComponentInstance(LineComponentClass.Instance, "Line1");
        line.SetProperty(VBProperties.X1Property, 100);
        line.SetProperty(VBProperties.Y1Property, 100);
        line.SetProperty(VBProperties.X2Property, 200);
        line.SetProperty(VBProperties.Y2Property, 200);
        form = new FormDefinition(project, [new ComponentInstance(FormComponentClass.Instance, "Form1"), button, line], "")
        {
            AbsolutePath = Path.Join(project.WorkingDirectory, "hexide-5758-" + Guid.NewGuid() + ".frm"),
        };
        project.AddForm(form);
        writer.SaveForm(form, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>()).Returns(true);
    }

    public void Dispose()
    {
        foreach (var disposable in disposables)
            disposable.Dispose();
        designer?.Dispose();
        if (registered is not null)
        {
            registered.Dispose();
            App.RegisterProviderPositions();
        }
        log.Dispose();
        DesignerClassCalls.ForgetReported();
        GC.SuppressFinalize(this);
    }

    private static TestApp App => (TestApp)Avalonia.Application.Current!;

    // Takes the provider's rules out of this test's application, and puts the test's in, or none.
    private void Use(IDesignPositions? rules)
    {
        App.ProviderPositions!.Dispose();
        registered = rules is null
            ? new NoRegistration()
            : new AddinDesignPositionService { Grants = Granted(Owner) }.Register(rules, Owner);
    }

    private sealed class NoRegistration : IDisposable { public void Dispose() { } }

    private ComponentInstance Button => form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Command1");

    private ComponentInstance Line => form.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Line1");

    private FormEditViewModel Open(FormDefinition? definition = null) =>
        designer = new FormEditViewModel(null!, new EventBus(), writer, null!, null!, Substitute.For<ISettingsService>(),
            Substitute.For<ILocalizationService>()).Initialize(definition ?? form);

    private ComponentInstanceViewModel Placed(string name) => designer!.AllComponents.Single(c => c.Name == name);

    private PropertiesToolViewModel Window()
    {
        var localization = Substitute.For<ILocalizationService>();
        localization.GetString(Arg.Any<string>()).Returns(call => call.Arg<string>());
        var dock = Substitute.For<IDocumentDockService>();
        dock.ActiveDocument.Returns(designer);
        var window = new PropertiesToolViewModel(dock, Substitute.For<IEventBus>(), Substitute.For<IWindowManager>(), localization);
        designer!.SelectedComponent = Placed("Command1");
        return window;
    }

    private static PropertyViewModel Row(PropertiesToolViewModel window, string name) =>
        window.Properties.OfType<PropertyViewModel>().Single(p => p.Name == name);

    private FocusedProjectUtil Readout()
    {
        var dock = Substitute.For<IDocumentDockService>();
        var focus = new FocusedProjectUtil(dock, Substitute.For<IProjectManager>());
        dock.ActiveDocument.Returns(designer);
        dock.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(dock,
            new PropertyChangedEventArgs(nameof(dock.ActiveDocument)));
        designer!.SelectedComponent = Placed("Command1");
        return focus;
    }

    private HexIdeTools Tools(Func<(PixelSize Bounds, double Scaling)?>? primaryScreen = null)
    {
        var projects = Substitute.For<IProjectManager>();
        projects.LoadedProjects.Returns([form.Owner]);
        var dock = Substitute.For<IDocumentDockService>();
        dock.OpenDocuments.Returns(designer is null ? [] : [designer]);
        var context = new IdeContext(projects, dock, Substitute.For<ILspClient>(),
            null!, Substitute.For<IProjectRunnerService>(), writer, new EventBus(), null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
        disposables.Add(context);
        return new HexIdeTools(context)
        {
            PrimaryScreen = primaryScreen ?? DesignerClassCalls.PrimaryScreen,
        };
    }

    private async Task<PropertyRow> ToolRow(string name) =>
        (await Tools().GetFormControlsAsync("Form1", controlName: "Command1")).Properties!.Single(p => p.Name == name);

    // ── Registration ─────────────────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void Only_a_granted_owner_registers_the_rules_and_only_one_at_a_time()
    {
        var scope = new object();

        var refused = () => new AddinDesignPositionService { Scope = scope, Grants = [] }.Register(positions, Owner);
        refused.Should().Throw<InvalidOperationException>().WithMessage("*isn't one HexIDE lets give*");
        AddinDesignPositionService.For(scope).Should().BeNull();

        var service = new AddinDesignPositionService { Scope = scope, Grants = Granted(Owner, Other) };
        var first = service.Register(positions, Owner);
        var second = () => service.Register(new NotingPositions(), Other);
        second.Should().Throw<InvalidOperationException>().WithMessage("*Test positions (test.positions) gives them already*");
        AddinDesignPositionService.For(scope).Should().BeSameAs(positions);

        first.Dispose();
        AddinDesignPositionService.For(scope).Should().BeNull();
        using var replaced = service.Register(new NotingPositions(), Other);
        AddinDesignPositionService.For(scope).Should().NotBeNull().And.NotBeSameAs(positions);
    }

    [AvaloniaFact]
    public void The_provider_holds_the_only_grant()
    {
        RegistrationGrants.All.Where(grant => grant.DesignPositions).Select(grant => grant.OwnerId)
            .Should().Equal(RegistrationGrants.BasicProvider);
    }

    // ── Each site asks the rules ─────────────────────────────────────────────────────────────────────────────────

    [AvaloniaFact]
    public void The_Properties_window_shows_and_takes_a_position_in_the_rules_units()
    {
        form.Owner.Format = new StandInFormat();
        Use(positions);
        Open();
        var window = Window();

        Row(window, "Left").Value.Should().Be(10.5);
        Row(window, "Width").Value.Should().Be(80.5);

        Row(window, "Left").Value = "4";

        Button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(8);
        positions.Calls.Should().Contain("ToPixels Left 4");
        log.Reports().Should().BeEmpty();
    }

    // The window shows the rules' spelling of a position, not a VB6 rule of its own (#6414). Automation and the toolbar's
    // readout keep the number: VB6 wasn't measured there.
    [Vb6Format]
    [AvaloniaFact]
    public async Task The_Properties_window_shows_the_rules_spelling_of_a_position()
    {
        positions.Spelled = true;
        Use(positions);
        Open();
        var window = Window();

        Row(window, "Left").Value.Should().Be("1.05e1");
        Row(window, "Width").Value.Should().Be("8.05e1");
        (await ToolRow("Left")).Value.Should().Be("10.5");
        Readout().FocusedComponentPosition.Should().Be("10.5, 20.5");
        log.Reports().Should().BeEmpty();
    }

    // A text that isn't the answer's value spelled another way is logged and dropped. The rest of the answer stands, so the
    // row shows the value as a number, as for an answer with no text (#6414), not the model's pixels.
    [AvaloniaTheory]
    [InlineData("1.00e9")]
    [InlineData(" 1.05e1")]
    [InlineData("1.05e1 ")]
    [InlineData("1,05e1")]
    [InlineData("10.5 points")]
    [InlineData("")]
    [InlineData("NaN")]
    [InlineData("0000000000000000000000000000010.5")]
    public void A_text_that_doesnt_spell_its_value_is_dropped_and_the_value_shown(string text)
    {
        form.Owner.Format = new StandInFormat();
        positions.Text = text;
        Use(positions);
        Open();

        Row(Window(), "Left").Value.Should().Be(10.5d);
        var reports = log.PositionReports();
        reports.Should().NotBeEmpty();
        reports[0].Level.Should().Be(Serilog.Events.LogEventLevel.Warning);
        reports[0].MessageTemplate.Text.Should().Contain("drops text that doesn't spell its value")
            .And.Contain("shows the value as a number in its unit");
    }

    [AvaloniaFact]
    public void The_readout_shows_the_rules_values()
    {
        Use(positions);
        Open();

        var focus = Readout();

        focus.FocusedComponentPosition.Should().Be("10.5, 20.5");
        focus.FocusedComponentSize.Should().Be("80.5 x 30.5");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task Automation_reads_sets_and_reads_back_a_position_in_the_rules_units()
    {
        Use(positions);
        Open();

        var row = await ToolRow("Left");
        var reply = await Tools().SetControlPropertyAsync("Form1", "Command1", "Left", "4");

        row.Value.Should().Be("10.5");
        row.Note.Should().Be("in points, as the Properties window shows it");
        reply.Success.Should().BeTrue();
        Button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(8);
        reply.Note.Should().Contain("Command1.Left is now 8.5 points.");
    }

    // #5762, measured in https://github.com/hexide-io/HexIDE/pull/6133.
    [AvaloniaTheory]
    [InlineData("Left", "2147483648", "Overflow")]
    [InlineData("Top", "2147483648", "Overflow")]
    [InlineData("Width", "2147483648", "Overflow")]
    [InlineData("Height", "2147483648", "Overflow")]
    [InlineData("Left", "1e15", "Overflow")]
    [InlineData("Left", "1E+39", "Invalid property value")]
    [InlineData("Width", "-1", "Invalid property value")]
    [InlineData("Height", "-1", "Invalid property value")]
    // Single rounding to 2^31, measured at load in #4096.
    [InlineData("Left", "2147483647", "Overflow")]
    // Below -2^31: reasoned, not measured (#5762).
    [InlineData("Left", "-1e15", "Overflow")]
    public async Task Automation_refuses_a_position_without_changing_or_saving_the_form(
        string property, string input, string message)
    {
        Open();
        var before = new FormSerializer().Serialize(form, "Form1.frm").frmText;

        var reply = await Tools().SetControlPropertyAsync("Form1", "Command1", property, input);

        reply.Success.Should().BeFalse(reply.Note);
        reply.Error.Should().Contain(message).And.Contain("Nothing was changed.");
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(before);
        await writer.DidNotReceive().SaveForm(form, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>());
    }

    // #5762, measured in https://github.com/hexide-io/HexIDE/pull/6133.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Left", "-1", -1, null, "-1")]
    [InlineData("Left", "1000", 1000, null, "1000")]
    [InlineData("Left", "99990", 99990, null, "99990")]
    [InlineData("Left", "245745", 245745, null, "2.45745e5")]
    [InlineData("Top", "-245760", -245760, null, "-2.45760e5")]
    [InlineData("Width", "300000", 245745, 16383, "2.45745e5")]
    [InlineData("Height", "300000", 245745, 16383, "2.45745e5")]
    [InlineData("Top", "300000", 245745, 16383, "2.45745e5")]
    [InlineData("Left", "-300000", -245760, -16384, "-2.45760e5")]
    [InlineData("Left", "2147483520", 245745, 16383, "2.45745e5")]
    // Chosen divergence from VB6: exactly -2^31 clamps to the lower bound (#5762).
    [InlineData("Left", "-2147483649", -245760, -16384, "-2.45760e5")]
    public async Task Automation_saves_the_bounded_position(string property, string input, int twips, int? limit, string savedValue)
    {
        Open();
        string? saved = null;
        writer.SaveForm(form, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>()).Returns(_ =>
        {
            saved = new FormSerializer().Serialize(form, "Form1.frm").frmText;
            return true;
        });

        var reply = await Tools().SetControlPropertyAsync("Form1", "Command1", property, input);

        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().Contain($"Command1.{property} is now {twips} twips");
        if (limit is { } pixels)
            reply.Note.Should().Contain($"clamped to {pixels} pixels, the VB6 designer's bound.");
        else
            reply.Note.Should().NotContain("clamped");
        saved.Should().MatchRegex($@"(?m)^ +{property} += +{Regex.Escape(savedValue)}\r?$");
    }

    // #6140, measured on VB6 SP6 in the oracle's "A form's own Left, Top, Width and Height typed out of range".
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("Left", "300000", 245745, 16383, "2.45865e5", true)]
    [InlineData("Left", "-300000", -245760, -16384, "-2.45640e5", false)]
    [InlineData("Top", "300000", 245745, 16383, "2.46210e5", false)]
    [InlineData("Top", "-300000", -245760, -16384, "-2.45295e5", true)]
    public async Task Automation_saves_the_forms_bounded_outer_position(
        string property, string input, int twips, int limit, string savedValue, bool designerOpen)
    {
        SetMeasuredFormGeometry();
        if (designerOpen)
            Open();
        string? saved = null;
        writer.SaveForm(form, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>()).Returns(_ =>
        {
            saved = new FormSerializer().Serialize(form, "Form1.frm").frmText;
            return true;
        });

        var reply = await Tools().SetControlPropertyAsync("Form1", "Form1", property, input);

        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().Contain($"Form1.{property} is now {twips} twips")
            .And.Contain($"clamped to {limit} pixels, the VB6 designer's bound.");
        saved.Should().MatchRegex($@"(?m)^ +Client{property} += +{Regex.Escape(savedValue)}\r?$")
            .And.NotContain("StartUpPosition");
    }

    // #6140, measured on VB6 SP6 in the oracle's "A form's own Left, Top, Width and Height typed out of range"
    // and "A form's Width and Height typed out of range on a second screen size".
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(1920, 1200, "Width", "6000", 6000, "5760", 5760, null)]
    [InlineData(1920, 1200, "Width", "300000", 28800, "28560", 28560, 1920)]
    [InlineData(1920, 1200, "Width", "2147483520", 28800, "28560", 28560, 1920)]
    [InlineData(1920, 1200, "Width", "2147483648", null, "4560", 4560, null)]
    [InlineData(1920, 1200, "Height", "4000", 4000, "3420", 3420, null)]
    [InlineData(1920, 1200, "Height", "300000", 18000, "17415", 17415, 1200)]
    [InlineData(1920, 1200, "Height", "2147483520", 18000, "17415", 17415, 1200)]
    [InlineData(1920, 1200, "Height", "2147483648", null, "3015", 3015, null)]
    [InlineData(1280, 1024, "Width", "6000", 6000, "5760", 5760, null)]
    [InlineData(1280, 1024, "Width", "300000", 19200, "18960", 18960, 1280)]
    [InlineData(1280, 1024, "Height", "4000", 4000, "3420", 3420, null)]
    [InlineData(1280, 1024, "Height", "300000", 15360, "14775", 14775, 1024)]
    // HexIDE's fallback for an unavailable screen, and its chosen DIP limit and exponent spelling at 150%.
    [InlineData(0, 0, "Width", "300000", 245985, null, 245745, 16383)]
    [InlineData(12000, 1800, "Width", "300000", 120000, "1.19760e5", 119760, 8000, 1.5)]
    // At 175% a 1920-pixel screen is 1097.14 device-independent pixels; HexIDE bounds the size to 1097 whole ones.
    [InlineData(1920, 1080, "Width", "300000", 16455, "16215", 16215, 1097, 1.75)]
    public async Task Automation_saves_the_forms_outer_size_bounded_by_the_screen(
        int width, int height, string property, string input, int? twips, string? client, int scale, int? limit,
        double scaling = 1)
    {
        SetMeasuredFormGeometry();
        if (property == "Height")
            Open();
        var serializer = new FormSerializer();
        var before = serializer.Serialize(form, "Form1.frm").frmText;
        string? saved = null;
        writer.SaveForm(form, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>()).Returns(_ =>
        {
            saved = serializer.Serialize(form, "Form1.frm").frmText;
            return true;
        });

        var reply = await Tools(() => width == 0 ? null : (new PixelSize(width, height), scaling))
            .SetControlPropertyAsync("Form1", "Form1", property, input);

        using var assertions = new AssertionScope();
        if (twips is null)
        {
            reply.Success.Should().BeFalse(reply.Note);
            reply.Error.Should().Contain("Overflow").And.Contain("Nothing was changed.");
            saved.Should().BeNull();
            saved = serializer.Serialize(form, "Form1.frm").frmText;
            saved.Should().Be(before);
        }
        else
        {
            reply.Success.Should().BeTrue(reply.Error);
            reply.Note.Should().Contain($"Form1.{property} is now {twips} twips");
            if (limit is { } pixels)
                reply.Note.Should().Contain($"clamped to {pixels} pixels, the VB6 designer's bound.");
            else
                reply.Note.Should().NotContain("clamped");
        }
        if (client is not null)
            saved.Should().MatchRegex($@"(?m)^ +Client{property} += +{Regex.Escape(client)}\r?$");
        saved.Should().MatchRegex($@"(?m)^ +Scale{property} += +{scale}\r?$")
            .And.MatchRegex(@"(?m)^ +StartUpPosition += +3\b");
    }

    // VB6 SP6, a-forms-width-and-height-when-its-scalemode-is-pixel-or-user.md (#6434).
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(VBScaleMode.Pixel, "Width", "300000", 28800, "28560", "1904", 1920)]
    [InlineData(VBScaleMode.Pixel, "Height", "4000", 4000, "3420", "228", null)]
    [InlineData(VBScaleMode.Pixel, "Height", "300000", 18000, "17415", "1161", 1200)]
    [InlineData(VBScaleMode.User, "Width", "300000", 28800, "28560", "626.316", 1920)]
    [InlineData(VBScaleMode.User, "Height", "4000", 4000, "3420", "113.433", null)]
    [InlineData(VBScaleMode.User, "Height", "300000", 18000, "17415", "577.612", 1200)]
    public async Task Automation_saves_a_typed_outer_size_on_a_Pixel_or_User_form(
        VBScaleMode mode, string property, string input, int twips, string client, string scale, int? limit)
    {
        var saves = new List<string>();
        var scaled = LoadScaleForm(mode, saves);
        if (property == "Height")
            Open(scaled);

        var reply = await Tools(() => (new PixelSize(1920, 1200), 1))
            .SetControlPropertyAsync("Form2", "Form2", property, input);

        var saved = saves.Should().ContainSingle().Which;
        using var assertions = new AssertionScope();
        reply.Success.Should().BeTrue(reply.Error);
        reply.Note.Should().Contain($"Form2.{property} is now {twips} twips");
        if (limit is { } pixels)
            reply.Note.Should().Contain($"clamped to {pixels} pixels, the VB6 designer's bound.");
        else
            reply.Note.Should().NotContain("clamped");
        Measurement(saved, "Client" + property).Should().Be(client);
        Measurement(saved, "Scale" + property).Should().Be(scale);
        var otherAxis = property == "Width" ? "Height" : "Width";
        Measurement(saved, "Client" + otherAxis).Should().Be(otherAxis == "Width" ? "4560" : "3015");
        Measurement(saved, "Scale" + otherAxis).Should().Be(mode == VBScaleMode.User ? "100"
            : otherAxis == "Width" ? "304" : "201");
        saved.Should().MatchRegex(@"(?m)^ +StartUpPosition += +3\b");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task A_second_typed_User_form_height_uses_the_loaded_scale()
    {
        var saves = new List<string>();
        Open(LoadScaleForm(VBScaleMode.User, saves));
        var tools = Tools(() => (new PixelSize(1920, 1200), 1));

        (await tools.SetControlPropertyAsync("Form2", "Form2", "Height", "4000")).Success.Should().BeTrue();
        (await tools.SetControlPropertyAsync("Form2", "Form2", "Height", "5000")).Success.Should().BeTrue();

        saves.Select(saved => Measurement(saved, "ClientHeight")).Should().Equal("3420", "4410");
        saves.Select(saved => Measurement(saved, "ScaleHeight")).Should().Equal("113.433", "146.269");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task Typing_the_current_User_form_height_preserves_its_declared_scale()
    {
        var saves = new List<string>();
        Open(LoadScaleForm(VBScaleMode.User, saves));

        (await Tools(() => (new PixelSize(1920, 1200), 1))
            .SetControlPropertyAsync("Form2", "Form2", "Height", "3600")).Success.Should().BeTrue();

        var saved = saves.Should().ContainSingle().Which;
        Measurement(saved, "ClientHeight").Should().Be("3015");
        Measurement(saved, "ScaleHeight").Should().Be("100");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task A_large_Pixel_form_client_size_uses_the_form_position_exponent_spelling()
    {
        var saves = new List<string>();
        LoadScaleForm(VBScaleMode.Pixel, saves);

        (await Tools(() => (new PixelSize(12000, 1800), 1.5))
            .SetControlPropertyAsync("Form2", "Form2", "Width", "300000")).Success.Should().BeTrue();

        Measurement(saves.Should().ContainSingle().Which, "ClientWidth").Should().Be("1.19760e5");
    }

    [Vb6Format]
    [AvaloniaFact]
    public async Task Typing_a_User_forms_width_preserves_its_controls_saved_left()
    {
        var saves = new List<string>();
        var scaled = LoadScaleForm(VBScaleMode.User, saves, """
               Begin VB.CommandButton Command1
                  Height = 495
                  Left = 120
                  Top = 120
                  Width = 1215
               End
            """);
        Open(scaled);
        var before = new FormSerializer().Serialize(scaled, "Form2.frm").frmText;

        (await Tools(() => (new PixelSize(1920, 1200), 1))
            .SetControlPropertyAsync("Form2", "Form2", "Width", "300000")).Success.Should().BeTrue();

        Measurement(before, "Left").Should().Be("120");
        Measurement(saves.Should().ContainSingle().Which, "Left").Should().Be("120");
    }

    private FormDefinition LoadScaleForm(VBScaleMode mode, List<string> saves, string child = "")
    {
        var scaled = new FormDeserializer().Deserialize(form.Owner, $"""
            VERSION 5.00
            Begin VB.Form Form2
               ClientHeight = 3015
               ClientLeft = 120
               ClientTop = 465
               ClientWidth = 4560
               ScaleHeight = {(mode == VBScaleMode.User ? 100 : 201)}
               ScaleMode = {(int)mode}
               ScaleWidth = {(mode == VBScaleMode.User ? 100 : 304)}
               StartUpPosition = 3
            {child}
            End
            Attribute VB_Name = "Form2"
            """, new NullSink())!;
        scaled.AbsolutePath = Path.Join(form.Owner.WorkingDirectory, "hexide-6434-" + Guid.NewGuid() + ".frm");
        form.Owner.AddForm(scaled);
        writer.SaveForm(scaled, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>()).Returns(_ =>
        {
            saves.Add(new FormSerializer().Serialize(scaled, "Form2.frm").frmText);
            return true;
        });
        return scaled;
    }

    private static string Measurement(string saved, string property) =>
        Regex.Match(saved, $@"(?m)^ +{property} += +(\S+)").Groups[1].Value;

    // #6140: the whole-pixel save follows the typed size through undo. Undoing a second typed Height puts back the
    // first one's 3420, not the 3415 its fractional pixels would give, and undoing that puts back the file's 3015.
    [Vb6Format]
    [AvaloniaFact]
    public async Task Undoing_a_typed_form_height_saves_the_previous_client_height()
    {
        SetMeasuredFormGeometry();
        var document = Open();
        writer.SaveForm(form, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>()).Returns(true);
        var serializer = new FormSerializer();
        var before = serializer.Serialize(form, "Form1.frm").frmText;
        var tools = Tools(() => (new PixelSize(1920, 1200), 1));
        string ClientHeight() =>
            Regex.Match(serializer.Serialize(form, "Form1.frm").frmText, @"(?m)^ +ClientHeight += +(\S+)\r?$").Groups[1].Value;

        (await tools.SetControlPropertyAsync("Form1", "Form1", "Height", "4000")).Success.Should().BeTrue();
        ClientHeight().Should().Be("3420");
        (await tools.SetControlPropertyAsync("Form1", "Form1", "Height", "5000")).Success.Should().BeTrue();
        ClientHeight().Should().Be("4410");

        document.UndoStack.Undo();
        ClientHeight().Should().Be("3420");
        document.UndoStack.Undo();
        serializer.Serialize(form, "Form1.frm").frmText.Should().Be(before);
        ClientHeight().Should().Be("3015");
    }

    [AvaloniaTheory]
    [InlineData("Left")]
    [InlineData("Top")]
    public async Task Form_position_overflow_keeps_the_position_and_startup_mode(string property)
    {
        SetMeasuredFormGeometry();
        Open();
        var before = new FormSerializer().Serialize(form, "Form1.frm").frmText;

        var reply = await Tools().SetControlPropertyAsync("Form1", "Form1", property, "2147483648");

        reply.Success.Should().BeFalse(reply.Note);
        reply.Error.Should().Contain("Overflow").And.Contain("Nothing was changed.");
        new FormSerializer().Serialize(form, "Form1.frm").frmText.Should().Be(before);
        await writer.DidNotReceive().SaveForm(form, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>());
    }

    private void SetMeasuredFormGeometry()
    {
        var root = form.Components[0];
        NewFormClientRectangle.Apply(root);
        root.SetProperty(VBProperties.StartUpPositionProperty, VBStartupPosition.StartUpWindowsDefault);
    }

    // A non-twips scale is reasoned, not measured (#5762). 143165576 pixels is 2147483640 twips.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("16384", 16383, null)]
    [InlineData("143165576", 8, "Overflow")]
    public async Task Automation_checks_a_pixel_scale_position_in_twips(string input, double pixels, string? message)
    {
        var pixelForm = PixelForm(form.Owner);
        pixelForm.AbsolutePath = Path.Join(form.Owner.WorkingDirectory, "hexide-5762-" + Guid.NewGuid() + ".frm");
        form.Owner.AddForm(pixelForm);
        writer.SaveForm(pixelForm, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>()).Returns(true);
        Open(pixelForm);

        var reply = await Tools().SetControlPropertyAsync("Form2", "Text1", "Left", input);

        if (message is null)
        {
            reply.Success.Should().BeTrue(reply.Error);
            reply.Note.Should().Contain("Text1.Left is now 16383 pixels").And.Contain("clamped to 16383 pixels, the VB6 designer's bound.");
        }
        else
        {
            reply.Success.Should().BeFalse(reply.Note);
            reply.Error.Should().Contain(message).And.Contain("Nothing was changed.");
        }
        Placed("Text1").Instance.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(pixels);
    }

    [AvaloniaFact]
    public void A_Line_is_laid_out_drawn_and_moved_in_the_rules_units()
    {
        Use(positions);
        Open();
        var line = Placed("Line1");

        line.LineTwipsPerUnit.Should().Be((30, 45));
        // 100 units of 30 twips is 200 pixels across, and of 45 twips 300 pixels down, less the 2-pixel pad round the pen.
        line.RelativeLeft.Should().Be(198);
        line.RelativeTop.Should().Be(298);

        // 3 pixels is 45 twips: 1.5 units across, 1 unit down.
        line.Left += 3;
        line.Top += 3;

        Line.GetPropertyOrDefault(VBProperties.X1Property).Should().Be(101.5);
        Line.GetPropertyOrDefault(VBProperties.X2Property).Should().Be(201.5);
        Line.GetPropertyOrDefault(VBProperties.Y1Property).Should().Be(101);
        Line.GetPropertyOrDefault(VBProperties.Y2Property).Should().Be(201);
    }

    // A scale the rules can't run is an answer, not a failure: the Line is laid out in twips but isn't moved (#5759),
    // and nothing is logged.
    [AvaloniaFact]
    public void A_Line_in_a_scale_the_rules_cant_run_is_not_moved()
    {
        positions.LineUnmeasured = true;
        Use(positions);
        Open();
        var line = Placed("Line1");

        line.LineTwipsPerUnit.Should().Be((1, 1));
        line.Left += 3;
        line.Top += 3;

        Line.GetPropertyOrDefault(VBProperties.X1Property).Should().Be(100);
        Line.GetPropertyOrDefault(VBProperties.Y1Property).Should().Be(100);
        Line.GetPropertyOrDefault(VBProperties.X2Property).Should().Be(200);
        Line.GetPropertyOrDefault(VBProperties.Y2Property).Should().Be(200);
        log.Reports().Should().BeEmpty();
    }

    // A typed value no position holds is the rules' answer too: refused, with nothing changed and nothing logged.
    [AvaloniaFact]
    public async Task A_value_no_position_holds_is_refused_and_not_logged()
    {
        form.Owner.Format = new StandInFormat();
        Use(positions);
        Open();
        var window = Window();

        Row(window, "Left").Value = "999";
        var reply = await Tools().SetControlPropertyAsync("Form1", "Command1", "Left", "999");

        Button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(10);
        reply.Success.Should().BeFalse();
        reply.Error.Should().Be("Cannot set 'Left' to '999': no position can hold it. Nothing was changed.");
        log.Reports().Should().BeEmpty();
    }

    // ── Failures ─────────────────────────────────────────────────────────────────────────────────────────────────

    // Rules that throw, or that aren't registered at all: each position is shown as the model holds it, in pixels with no
    // unit, a typed one is refused with nothing changed, and a Line is laid out in twips but not moved. A throw is logged
    // as a warning the first time and at debug after that.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("throws")]
    [InlineData("none")]
    public async Task Without_an_answer_positions_show_as_the_model_holds_them_and_nothing_changes(string failure)
    {
        positions.Failing = failure;
        Use(failure == "none" ? null : positions);
        Open();
        var window = Window();
        var focus = Readout();
        var line = Placed("Line1");

        Row(window, "Left").Value.Should().Be(10d);
        Row(window, "Left").Value = "4";
        focus.FocusedComponentPosition.Should().Be("10, 20");
        var row = await ToolRow("Left");
        var reply = await Tools().SetControlPropertyAsync("Form1", "Command1", "Left", "4");
        line.LineTwipsPerUnit.Should().Be((1, 1));
        line.Left += 3;

        Button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(10);
        row.Value.Should().Be("10");
        row.Note.Should().BeNull();
        reply.Success.Should().BeFalse();
        reply.Error.Should().StartWith("Cannot set 'Left' to '4': its units couldn't be worked out, so nothing was changed.");
        Line.GetPropertyOrDefault(VBProperties.X1Property).Should().Be(100);
        if (failure == "none")
            log.Reports().Should().BeEmpty();
        else
        {
            log.Reports().Should().NotBeEmpty();
            log.Reports()[0].Should().Be(Serilog.Events.LogEventLevel.Warning);
            log.Reports().Skip(1).Should().OnlyContain(level => level == Serilog.Events.LogEventLevel.Debug);
        }
    }

    // An answer the IDE can't use is no answer, and logged: a unit VB6 doesn't show, a value or pixels that aren't finite,
    // a Width below zero, and a Line unit that isn't finite and above zero.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData("unit")]
    [InlineData("nan")]
    [InlineData("infinite pixels")]
    [InlineData("negative size")]
    [InlineData("zero line unit")]
    [InlineData("nan line unit")]
    public async Task An_answer_the_IDE_cant_use_counts_as_none(string failure)
    {
        positions.Failing = failure;
        Use(positions);
        Open();

        switch (failure)
        {
            case "unit" or "nan":
                (await ToolRow("Left")).Should().Be(new PropertyRow("Left", "10", true));
                Row(Window(), "Left").Value.Should().Be(10d);
                break;
            case "infinite pixels" or "negative size":
                var property = failure == "infinite pixels" ? "Left" : "Width";
                var reply = await Tools().SetControlPropertyAsync("Form1", "Command1", property, "4");
                reply.Success.Should().BeFalse();
                Button.GetPropertyOrDefault(VBProperties.LeftProperty).Should().Be(10);
                Button.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(80);
                break;
            default:
                var line = Placed("Line1");
                line.LineTwipsPerUnit.Should().Be((1, 1));
                line.Left += 3;
                Line.GetPropertyOrDefault(VBProperties.X1Property).Should().Be(100);
                break;
        }
        log.Reports().Should().NotBeEmpty();
        log.Reports()[0].Should().Be(Serilog.Events.LogEventLevel.Warning);
        if (failure == "unit")
            log.PositionReports()[0].MessageTemplate.Text.Should().Contain("answers as though it had none");
    }

    // ── The provider's rules ─────────────────────────────────────────────────────────────────────────────────────

    private static FormDefinition PixelForm(ProjectDefinition project, string pictureOrigin = "") =>
        new FormDeserializer().Deserialize(project,
            "VERSION 5.00\r\nBegin VB.Form Form2\r\n   ClientHeight = 3090\r\n   ClientWidth = 4680\r\n   ScaleMode = 3\r\n"
            + "   Begin VB.TextBox Text1\r\n      Left = 120\r\n      Top = 120\r\n      Width = 1215\r\n      Height = 495\r\n   End\r\n"
            + "   Begin VB.PictureBox Picture1\r\n      Height = 1500\r\n      Left = 240\r\n      ScaleHeight = 10\r\n"
            + "      ScaleMode = 0\r\n      ScaleWidth = 10\r\n" + pictureOrigin + "      Top = 240\r\n      Width = 1500\r\n"
            + "      Begin VB.Line Line1\r\n         X1 = 1\r\n         X2 = 5\r\n         Y1 = 1\r\n         Y2 = 5\r\n      End\r\n"
            + "   End\r\n"
            + "   Begin VB.Line Line2\r\n      X1 = 10\r\n      X2 = 50\r\n      Y1 = 10\r\n      Y2 = 50\r\n   End\r\n"
            + "End\r\nAttribute VB_Name = \"Form2\"\r\n", new NullSink())!;

    // What the provider registers answers as DesignPositions and TwipsPerUnit do, with their refusals as answers.
    [AvaloniaFact]
    public void The_providers_rules_answer_as_its_own_types_do()
    {
        var rules = new ProviderDesignPositions();
        var pixelForm = PixelForm(new ProjectDefinition(VBProjectType.EXE, "P"));
        var text = pixelForm.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == "Text1");
        ComponentInstance Named(string name) =>
            pixelForm.Components.Single(c => c.GetPropertyOrDefault(VBProperties.NameProperty) == name);

        rules.Shown(pixelForm, text, VBProperties.LeftProperty, 8).Should().Be((8d, "pixels", (string?)null));
        rules.ToPixels(pixelForm, text, VBProperties.LeftProperty, 10.5).Should().Be(158 / 15d);
        rules.ToPixels(pixelForm, text, VBProperties.LeftProperty, double.MaxValue).Should().BeNull();
        rules.LineTwipsPerUnit(pixelForm, Named("Line2")).Should().Be((15d, 15d));
        // #7556: each unit is 1440 client twips (1500 less the 60-twip border) divided by the extent of 10.
        rules.LineTwipsPerUnit(pixelForm, Named("Line1")).Should().Be((144d, 144d));
    }

    // The provider spells a control's whole twip from 100000 to 999999 in exponent form, as VB6's window does (#6141), and
    // answers no text for anything else; the IDE applied this rule itself until #6414.
    [AvaloniaTheory]
    [InlineData("Left", 16383, 245745, "2.45745e5")]
    [InlineData("Top", -16384, -245760, "-2.45760e5")]
    [InlineData("Width", 16383, 245745, "2.45745e5")]
    [InlineData("Left", 6666, 99990, null)]
    [InlineData("Left", 6666.7, 100000.5, null)]
    public void The_providers_rules_spell_a_large_whole_twip(string property, double pixels, double twips, string? spelled)
    {
        var rules = new ProviderDesignPositions();
        var propertyClass = VBProperties.LeftProperty.Name == property ? VBProperties.LeftProperty
            : VBProperties.TopProperty.Name == property ? VBProperties.TopProperty
            : VBProperties.WidthProperty;

        rules.Shown(form, Button, propertyClass, pixels).Should().Be((twips, "twips", spelled));
    }

    // The form's own size, shown with its frame, gets no text, as the IDE's rule gave it none before #6414.
    [AvaloniaFact]
    public void The_providers_rules_give_the_forms_own_size_no_text()
    {
        var shown = new ProviderDesignPositions().Shown(form, form.Components[0], VBProperties.WidthProperty, 16383);

        shown.Unit.Should().Be("twips");
        shown.Text.Should().BeNull();
    }

    // #8923: on an add-in's form a typed position was refused, and in a container it was taken as twips: 120 became 8 pixels.
    [Vb6Format]
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_position_on_an_add_ins_own_form_is_shown_and_typed_in_pixels(bool inContainer)
    {
        var holder = new ComponentInstance(FrameComponentClass.Instance, "Frame1");
        var control = new ComponentInstance(CommandButtonComponentClass.Instance, "Command1");
        control.SetProperty(VBProperties.WidthProperty, 80);
        if (inContainer)
            control.SetContainer(holder);
        var addins = new FormDefinition(form.Owner,
            [new ComponentInstance(StandInFormClass.Instance, "Window1"), holder, control], "")
        {
            AbsolutePath = Path.Join(form.Owner.WorkingDirectory, "hexide-8923-" + Guid.NewGuid() + ".sform"),
        };
        form.Owner.AddForm(addins);
        writer.SaveForm(addins, false, interactive: false, rewrites: Arg.Any<SaveRewriteReport>()).Returns(true);
        Open(addins);
        var window = Window();
        var width = Row(window, "Width");

        width.Value.Should().Be(80d);
        width.Value = "120";
        control.GetPropertyOrDefault(VBProperties.WidthProperty).Should().Be(120);

        var row = (await Tools().GetFormControlsAsync("Window1", controlName: "Command1")).Properties!.Single(p => p.Name == "Width");
        (row.Value, row.Note).Should().Be(("120", "in pixels, as the Properties window shows it"));
    }

    [AvaloniaTheory]
    [InlineData("", 144, 1.3125, 5.3125)]
    [InlineData("      ScaleLeft = 10\r\n", 1, 1, 5)]
    public void The_registered_provider_moves_a_Line_in_a_User_scale_PictureBox_with_no_origin(
        string origin, double unit, double first, double second)
    {
        var project = new ProjectDefinition(VBProjectType.EXE, "P") { WorkingDirectory = Path.GetTempPath() };
        var pixelForm = PixelForm(project, origin);
        pixelForm.AbsolutePath = Path.Join(project.WorkingDirectory, "hexide-5759-" + Guid.NewGuid() + ".frm");
        project.AddForm(pixelForm);
        Open(pixelForm);
        var userLine = Placed("Line1");
        var pixelLine = Placed("Line2");

        userLine.LineTwipsPerUnit.Should().Be((unit, unit));
        userLine.Left += 3;
        userLine.Top += 3;
        pixelLine.Left += 3;
        pixelLine.Top += 3;

        pixelLine.Instance.GetPropertyOrDefault(VBProperties.X1Property).Should().Be(13);
        pixelLine.Instance.GetPropertyOrDefault(VBProperties.X2Property).Should().Be(53);
        pixelLine.Instance.GetPropertyOrDefault(VBProperties.Y1Property).Should().Be(13);
        pixelLine.Instance.GetPropertyOrDefault(VBProperties.Y2Property).Should().Be(53);
        log.Reports().Should().BeEmpty();

        // #7556: 3 pixels move each end by 45 twips / 144 twips per unit when the designer can use the scale.
        userLine.Instance.GetPropertyOrDefault(VBProperties.X1Property).Should().Be(first);
        userLine.Instance.GetPropertyOrDefault(VBProperties.X2Property).Should().Be(second);
        userLine.Instance.GetPropertyOrDefault(VBProperties.Y1Property).Should().Be(first);
        userLine.Instance.GetPropertyOrDefault(VBProperties.Y2Property).Should().Be(second);
    }

    private sealed class NullSink : IDeserializeErrorSink { public void LogError(string message) { } }
}
