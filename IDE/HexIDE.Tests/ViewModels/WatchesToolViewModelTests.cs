using System;
using System.Linq;
using System.Threading.Tasks;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;
using HexIDE.Tools;

namespace HexIDE.Tests.ViewModels;

public class WatchesToolViewModelTests
{
    // Measured rows: docs/vb6-fidelity-oracle/a-watch-and-its-context.md (#4543).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Interpreter_rows_follow_measured_context_then_expression_order(bool allModules)
    {
        var expressions = allModules ? new[] { "p", "Loc", "zq", "g", "1 + 1" } : new[] { "v", "m", "g" };
        var contexts = allModules ? Enumerable.Repeat(WatchExpression.AllModulesContext, 5).ToArray()
            : new[] { "Class1.X(Let)", "Class1", "Module1" };
        var sut = CreateSut();
        for (var i = 0; i < expressions.Length; ++i)
            _watchService.Add(new WatchExpression(expressions[i], WatchType.Expression, contexts[i]));

        sut.Rows.Select(r => r.Expression).Should().Equal(allModules
            ? new[] { "1 + 1", "Loc", "g", "p", "zq" } : new[] { "m", "v", "g" });
        _watchService.Watches.Select(w => w.Expression).Should().Equal(expressions);
    }

    [AvaloniaFact]
    public void Blank_context_sorts_first_and_equal_rows_keep_added_order()
    {
        var named = new WatchExpression("a", WatchType.Expression, "Class1");
        var first = new WatchExpression("z", WatchType.Expression, WatchExpression.AllModulesContext);
        var second = new WatchExpression("z", WatchType.BreakWhenTrue, WatchExpression.AllModulesContext);
        _watchService.Add(named);
        _watchService.Add(first);
        _watchService.Add(second);
        var sut = CreateSut();

        sut.Rows.Select(r => r.Watch).Should().Equal(first, second, named);
        _watchService.Watches.Should().Equal(named, first, second);
    }

    [AvaloniaFact]
    public async Task Editing_and_deleting_a_sorted_row_targets_its_definition()
    {
        var later = new WatchExpression("zq", WatchType.Expression, "Module1");
        var earlier = new WatchExpression("g", WatchType.Expression, "Module1");
        _watchService.Add(later);
        _watchService.Add(earlier);
        var sut = CreateSut();
        sut.SelectedItem = sut.Rows[0];
        await sut.EditSelected();
        var dialog = (HexIDE.Forms.ViewModels.AddWatchDialogViewModel)
            _windowManager.ReceivedCalls().Single(c => c.GetMethodInfo().Name == "ShowDialog").GetArguments()[0]!;
        dialog.Expression = "zz";
        dialog.OkCommand.Execute(null);

        earlier.Expression.Should().Be("zz");
        sut.Rows.Select(r => r.Watch).Should().Equal(later, earlier);
        _watchService.Watches.Should().Equal(later, earlier);
        // The edited watch stays selected, though it moved, so Delete works on it (measured, #8486).
        sut.SelectedRow!.Watch.Should().BeSameAs(earlier);
        sut.SelectedRow.Expression.Should().Be("zz");
        sut.DeleteSelected();
        _watchService.Watches.Should().Equal(later);
        sut.Rows.Single().Watch.Should().BeSameAs(later);
    }

    [AvaloniaFact]
    public async Task An_edited_watch_keeps_its_row()
    {
        _watchService.Add(new WatchExpression("a", WatchType.Expression, "Module1"));
        _watchService.Add(new WatchExpression("c", WatchType.Expression, "Module1"));
        var sut = CreateSut();
        var row = sut.Rows[0];
        sut.SelectedItem = row;
        await sut.EditSelected();
        var dialog = LastDialog();
        dialog.Expression = "b";
        dialog.OkCommand.Execute(null);

        sut.Rows[0].Should().BeSameAs(row);
        row.Expression.Should().Be("b");
        sut.SelectedRow.Should().BeSameAs(row);
    }

    // docs/vb6-fidelity-oracle/the-vb6-ide-while-a-program-is-stopped.md: with no watch, only Add Watch is live.
    [AvaloniaFact]
    public void The_menu_offers_Edit_and_Delete_only_for_a_selected_watch()
    {
        _watchService.Add(new WatchExpression("a", WatchType.Expression, "Module1"));
        var sut = CreateSut();
        sut.EditWatchCommand.CanExecute(null).Should().BeFalse();
        sut.DeleteWatchCommand.CanExecute(null).Should().BeFalse();
        sut.AddWatchCommand.CanExecute(null).Should().BeTrue();

        var told = 0;
        sut.DeleteWatchCommand.CanExecuteChanged += (_, _) => told++;
        sut.SelectedItem = sut.Rows[0];
        told.Should().Be(1);
        sut.EditWatchCommand.CanExecute(null).Should().BeTrue();
        sut.DeleteWatchCommand.CanExecute(null).Should().BeTrue();
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_is_offered_in_Edit_Watch_and_not_in_Add_Watch(bool edits)
    {
        _watchService.Add(new WatchExpression("a", WatchType.Expression, "Module1"));
        var sut = CreateSut();
        sut.SelectedItem = sut.Rows[0];
        await (edits ? sut.EditSelected() : sut.OpenAddWatchDialog());
        var dialog = LastDialog();
        dialog.IsEditing.Should().Be(edits);
        dialog.DeleteCommand.CanExecute(null).Should().Be(edits);
        if (!edits)
        {
            // OK waits for an expression.
            dialog.OkCommand.CanExecute(null).Should().BeFalse();
            dialog.Expression = " ";
            dialog.OkCommand.CanExecute(null).Should().BeFalse();
            dialog.Expression = "b";
            dialog.OkCommand.CanExecute(null).Should().BeTrue();
            return;
        }
        var closed = false;
        dialog.CloseRequested += _ => closed = true;
        dialog.DeleteCommand.Execute(null);
        closed.Should().BeTrue();
        _watchService.Watches.Should().BeEmpty();
        sut.Rows.Should().BeEmpty();
    }

    private HexIDE.Forms.ViewModels.AddWatchDialogViewModel LastDialog() =>
        (HexIDE.Forms.ViewModels.AddWatchDialogViewModel)_windowManager.ReceivedCalls()
            .Last(c => c.GetMethodInfo().Name == "ShowDialog").GetArguments()[0]!;

    // docs/vb6-fidelity-oracle/a-watch-and-its-context.md, "What Quick Watch looks at" (#8481).
    [AvaloniaTheory]
    [InlineData(null, "Str.CodeEditor.Msg.NoWatchExpression")]
    [InlineData("  ", "Str.CodeEditor.Msg.NoWatchExpression")]
    [InlineData("count +", "Str.CodeEditor.Msg.InvalidWatchExpression")]
    [InlineData("a = 1\r\nb = 2", "Str.CodeEditor.Msg.InvalidWatchExpression")]
    public async Task Quick_Watch_says_when_there_is_no_expression(string? expression, string message)
    {
        _debug.EvaluateScopedWatchAsync("count +", Arg.Any<string>()).Returns(new DebugEvalResult(false, "Syntax error", "", false,
            new DebugNode("count +", "Syntax error", "")) { Malformed = true });
        (await CreateSut().QuickWatch(expression)).Should().BeFalse();
        await _windowManager.Received(1).MessageBox(message, buttons: HexIDE.IDE.MessageBoxButtons.Ok);
        await _windowManager.DidNotReceiveWithAnyArgs().ShowDialog(default!);
    }

    [AvaloniaTheory]
    [InlineData("n", "3", "Long", "3")]
    [InlineData("s", "one\r\ntwo", "String", "\"one  two\"")]
    [InlineData("v", "5", "Variant/String", "\"5\"")]
    [InlineData("s", "", "String", "\"\"")]
    public async Task Quick_Watch_shows_the_value_and_Add_watches_it(string expression, string display, string type, string shown)
    {
        _debug.GetLocals().Returns(new DebugScope("Module1.Main", []));
        var node = type.EndsWith("String") ? $"\"{display}\"" : display;
        _debug.EvaluateScopedWatchAsync(expression, "Module1.Main")
            .Returns(new DebugEvalResult(true, display, type, false, new DebugNode(expression, node, type)));
        var sut = CreateSut();
        HexIDE.Forms.ViewModels.QuickWatchDialogViewModel? box = null;
        _windowManager.ShowDialog(Arg.Do<HexIDE.IDE.IDialog>(dialog =>
        {
            box = (HexIDE.Forms.ViewModels.QuickWatchDialogViewModel)dialog;
            box.AddCommand.Execute(null);
        })).Returns(true);

        (await sut.QuickWatch($" {expression} ")).Should().BeTrue();

        box!.Context.Should().Be("Module1.Main");
        box.Expression.Should().Be(expression);
        box.Value.Should().Be(shown);
        var watch = _watchService.Watches.Single();
        (watch.Expression, watch.Type, watch.Context).Should().Be((expression, WatchType.Expression, "Module1.Main"));
        sut.SelectedRow!.Watch.Should().BeSameAs(watch);
        await _debug.Received(1).EvaluateScopedWatchAsync(expression, "Module1.Main");
    }

    [AvaloniaFact]
    public async Task Quick_Watch_cancelled_adds_nothing_and_before_a_run_is_out_of_context()
    {
        var sut = CreateSut();
        (await sut.QuickWatch("n")).Should().BeFalse();
        var box = (HexIDE.Forms.ViewModels.QuickWatchDialogViewModel)_windowManager.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == "ShowDialog").GetArguments()[0]!;
        box.Value.Should().Be("Str.Tool.Watches.OutOfContext");
        box.Context.Should().Be("Str.Dialog.AddWatch.AllContext");
        bool? added = null;
        box.CloseRequested += result => added = result;
        box.CancelCommand.Execute(null);
        added.Should().BeFalse();
        _watchService.Watches.Should().BeEmpty();
    }

    [Theory]
    [InlineData("_Quick Watch...", "Quick Watch")]
    [InlineData("クイックウォッチ(_Q)...", "クイックウォッチ")]
    [InlineData("مراقبة سريعة...", "مراقبة سريعة")]
    public void Quick_Watchs_title_is_the_menus_words(string menu, string title)
    {
        _localization.GetString("Str.Menu.Debug.QuickWatch").Returns(menu);
        new HexIDE.Forms.ViewModels.QuickWatchDialogViewModel(_localization, _watchService,
            new WatchExpression("n", WatchType.Expression, "M"), "M", "1").Title.Should().Be(title);
    }

    [AvaloniaFact]
    public void A_watched_value_takes_one_line()
    {
        _watchService.Add(new WatchExpression("s", WatchType.Expression, "Module1"));
        var sut = CreateSut();
        sut.Rows[0].Update(new DebugEvalResult(true, "one\r\ntwo", "String", false, new DebugNode("s", "\"one\r\ntwo\"", "String")));
        sut.Rows[0].Value.Should().Be("\"one  two\"");
    }

    [Fact]
    public void External_watch_dialog_disables_and_refuses_break_condition_types()
    {
        var store = new WatchService();
        var dialog = new HexIDE.Forms.ViewModels.AddWatchDialogViewModel(_localization, store, "Caller", expressionOnly: true)
        { Expression = "answer", IsBreakWhenTrue = true };
        dialog.AllowsBreakConditions.Should().BeFalse();
        dialog.OkCommand.Execute(null);
        store.Watches.Single().Type.Should().Be(WatchType.Expression);
        var interpreter = new HexIDE.Forms.ViewModels.AddWatchDialogViewModel(_localization, store, "Caller")
        { Expression = "answer > 0", IsBreakWhenTrue = true };
        interpreter.AllowsBreakConditions.Should().BeTrue();
        interpreter.OkCommand.Execute(null);
        store.Watches.Last().Type.Should().Be(WatchType.BreakWhenTrue);
    }

    [AvaloniaFact]
    public async Task AllProceduresContext_IsStoredIndependentlyOfLanguage()
    {
        _localization.GetString("Str.Dialog.AddWatch.AllContext").Returns("(Alle Prozeduren)");
        var sut = CreateSut();
        await sut.OpenAddWatchDialog("count");
        var dialog = (HexIDE.Forms.ViewModels.AddWatchDialogViewModel)
            _windowManager.ReceivedCalls().Single(c => c.GetMethodInfo().Name == "ShowDialog").GetArguments()[0]!;
        dialog.OkCommand.Execute(null);
        _watchService.Watches.Single().Context.Should().Be("(All Procedures)");
        sut.Rows.Single().Context.Should().Be("(Alle Prozeduren)");
    }

    [AvaloniaFact]
    public void WatchContext_RefreshesOnLanguageSwitch_WithoutChangingNamedContext()
    {
        _localization.GetString("Str.Dialog.AddWatch.AllContext").Returns("(All Procedures)");
        _watchService.Add(new WatchExpression("count", WatchType.Expression, "(All Procedures)"));
        _watchService.Add(new WatchExpression("other", WatchType.Expression, "Module1.Go"));
        var sut = CreateSut();
        var row = sut.Rows[0];
        var notified = false;
        row.PropertyChanged += (_, e) => { if (e.PropertyName == "Context") notified = true; };
        _localization.GetString("Str.Dialog.AddWatch.AllContext").Returns("(Alle Prozeduren)");
        _localization.LanguageChanged += Raise.Event<Action>();
        row.Context.Should().Be("(Alle Prozeduren)");
        notified.Should().BeTrue();
        sut.Rows[1].Context.Should().Be("Module1.Go");
    }

    [Fact]
    public void DialogContext_RefreshesOnLanguageSwitch_AndStoresCanonicalContext()
    {
        _localization.GetString("Str.Dialog.AddWatch.AllContext").Returns("(All Procedures)");
        var dialog = new HexIDE.Forms.ViewModels.AddWatchDialogViewModel(
            _localization, _watchService, "(All Procedures)", "count");
        var notified = false;
        dialog.PropertyChanged += (_, e) => { if (e.PropertyName == "Context") notified = true; };
        _localization.GetString("Str.Dialog.AddWatch.AllContext").Returns("(Alle Prozeduren)");
        _localization.LanguageChanged += Raise.Event<Action>();
        dialog.Context.Should().Be("(Alle Prozeduren)");
        notified.Should().BeTrue();
        dialog.OkCommand.Execute(null);
        _watchService.Watches.Single().Context.Should().Be("(All Procedures)");
    }

    private readonly ILocalizationService _localization = Substitute.For<ILocalizationService>();
    private readonly WatchService _watchService = new();
    private readonly IDebugController _debug = Substitute.For<IDebugController>();
    private readonly IWindowManager _windowManager = Substitute.For<IWindowManager>();

    public WatchesToolViewModelTests()
    {
        _localization.GetString(Arg.Any<string>()).Returns(ci => ci.Arg<string>());   // echo the key
    }

    private WatchesToolViewModel CreateSut() => new(_localization, _watchService, _debug, _windowManager);

    private static DebugEvalResult OkResult(string display, string type)
        => new(true, display, type, false, new DebugNode("x", display, type));

    // Measured design-time/after-End Type column: docs/vb6-fidelity-oracle/a-watch-and-its-context.md.
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InactiveWatch_HasEmptyType(bool afterEnd)
    {
        _watchService.Add(new WatchExpression("modvar", WatchType.Expression, "Module1"));
        var sut = CreateSut();
        if (afterEnd)
        {
            _debug.State.Returns(DebugState.Paused);
            _debug.EvaluateScopedWatchAsync("modvar", "Module1")
                .Returns(Task.FromResult<DebugEvalResult?>(OkResult("5", "Integer")));
            _debug.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.StopStatement, "Module1", 7));
            await Task.Yield();
            sut.Rows[0].TypeName.Should().Be("Integer");
            _debug.State.Returns(DebugState.Stopped);
            _debug.Continued += Raise.Event<Action>();
        }
        sut.Rows[0].TypeName.Should().Be("Empty");
        sut.Rows[0].Value.Should().Be("Str.Tool.Watches.OutOfContext");
    }

    [AvaloniaFact]
    public void AddingWatchToService_CreatesRow()
    {
        var sut = CreateSut();
        _watchService.Add(new WatchExpression("count", WatchType.Expression, "Module1.Go"));
        sut.Rows.Select(r => r.Expression).Should().Equal("count");
    }

    [AvaloniaFact]
    public async Task Stopped_EvaluatesEachWatch()
    {
        _debug.State.Returns(DebugState.Paused);
        _debug.EvaluateScopedWatchAsync("count", "Module1.Go").Returns(Task.FromResult<DebugEvalResult?>(OkResult("42", "Integer")));
        _watchService.Add(new WatchExpression("count", WatchType.Expression, "Module1.Go"));
        var sut = CreateSut();

        _debug.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.Breakpoint, "Module1", 7));
        await Task.Yield();   // let the async-void evaluation drain

        sut.Rows[0].Value.Should().Be("42");
        sut.Rows[0].TypeName.Should().Be("Integer");
    }

    [AvaloniaFact]
    public async Task Continued_BlanksValue()
    {
        _debug.State.Returns(DebugState.Paused);
        _debug.EvaluateScopedWatchAsync("count", "Module1.Go").Returns(Task.FromResult<DebugEvalResult?>(OkResult("42", "Integer")));
        _watchService.Add(new WatchExpression("count", WatchType.Expression, "Module1.Go"));
        var sut = CreateSut();
        _debug.Stopped += Raise.Event<Action<StoppedInfo>>(new StoppedInfo(StopReason.Breakpoint, "Module1", 7));
        await Task.Yield();
        sut.Rows[0].Value.Should().Be("42");

        _debug.Continued += Raise.Event<Action>();

        sut.Rows[0].Value.Should().Be("Str.Tool.Watches.OutOfContext");   // localization echoes the key
        sut.Rows[0].TypeName.Should().BeEmpty();
    }

    [AvaloniaFact]
    public void DeleteSelected_RemovesWatch()
    {
        _watchService.Add(new WatchExpression("count", WatchType.Expression, "Module1.Go"));
        var sut = CreateSut();
        sut.SelectedItem = sut.Rows[0];

        sut.DeleteSelected();

        _watchService.Watches.Should().BeEmpty();
        sut.Rows.Should().BeEmpty();
    }
    [Theory]
    [InlineData("c", "Class1")]
    [InlineData("p", "TPoint")]
    [InlineData("a", "Long(0 to 2)")]
    public void What_opens_to_its_members_has_no_value_of_its_own(string name, string type)
    {
        var node = new DebugNode(name, string.Empty, type, () => [new DebugNode("X", "7", "Long")]);

        HexIDE.Debugging.ValueText.Of(new DebugEvalResult(true, type, type, false, node)).Should().BeEmpty("VB6's Quick Watch leaves it blank, as Locals does (#8481)");
    }
}
