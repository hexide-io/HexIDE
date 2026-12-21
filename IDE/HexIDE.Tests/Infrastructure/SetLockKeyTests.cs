using System.Reflection;
using HexIDE.Runtime.Serialization;
using HexIDE.Desktop.Server;
using HexIDE.IDE;
using HexIDE.Lsp;
using HexIDE.Runtime.BuiltinControls;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// set_lock_key sets a lock key's toggle as a running program reads it, so a StatusBar key panel's on state can be
/// live-checked: press_key can't change the toggle Windows keeps (#2296). Every reply lists all four keys.
/// </summary>
public sealed class SetLockKeyTests : IDisposable
{
    private readonly IdeContext context = new(Substitute.For<IProjectManager>(), Substitute.For<IDocumentDockService>(),
        Substitute.For<ILspClient>(), null!, Substitute.For<IProjectRunnerService>(),
        null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
    private readonly HexIdeTools tools;
    private readonly IRunningProgram previous = RunningProgram.Current;

    // The tool reads the lock keys through the installed program. Install the interpreter's here, rather than rely on an
    // earlier headless test having started TestApp, which installs it: run alone, this class read none and failed.
    public SetLockKeyTests()
    {
        RunningProgram.Current = new HexIDE.Runtime.Running.InterpreterRunningProgram();
        tools = new HexIdeTools(context);
    }

    public void Dispose()
    {
        foreach (var key in Enum.GetValues<LockKey>())
            LockKeyOverrides.Set(key, null);
        context.Dispose();
        RunningProgram.Current = previous;
    }

    private static readonly LockKeySource Unset = OperatingSystem.IsWindows() ? LockKeySource.Keyboard : LockKeySource.Window;

    [Fact]
    public async Task Setting_a_key_reports_it_set_and_the_rest_as_the_keyboard_has_them()
    {
        var reply = await tools.SetLockKeyAsync("capslock", "ON", TestContext.Current.CancellationToken);

        reply.Success.Should().BeTrue();
        reply.Keys.Select(k => k.Key).Should().Equal(LockKey.CapsLock, LockKey.NumLock, LockKey.Insert, LockKey.ScrollLock);
        reply.Keys[0].Should().Be(new LockKeyRow(LockKey.CapsLock, true, LockKeySource.Set));
        foreach (var row in reply.Keys.Skip(1))
            row.Should().Be(new LockKeyRow(row.Key, LockKeys.Keyboard(row.Key), Unset));
        reply.Note.Should().StartWith("CapsLock now reads on to a running program");
        LockKeyOverrides.Get(LockKey.CapsLock).Should().BeTrue();
    }

    [Fact]
    public async Task Keyboard_returns_a_key_to_the_keyboard()
    {
        await tools.SetLockKeyAsync("NumLock", "Off", TestContext.Current.CancellationToken);

        var reply = await tools.SetLockKeyAsync("NumLock", "Keyboard", TestContext.Current.CancellationToken);

        reply.Success.Should().BeTrue();
        reply.Keys[1].Should().Be(new LockKeyRow(LockKey.NumLock, LockKeys.Keyboard(LockKey.NumLock), Unset));
        reply.Note.Should().Be("NumLock now follows the keyboard again.");
        LockKeyOverrides.Get(LockKey.NumLock).Should().BeNull();
    }

    [Fact]
    public async Task With_neither_argument_nothing_changes_and_all_four_are_listed()
    {
        await tools.SetLockKeyAsync("Insert", "On", TestContext.Current.CancellationToken);

        var reply = await tools.SetLockKeyAsync(ct: TestContext.Current.CancellationToken);

        reply.Success.Should().BeTrue();
        reply.Note.Should().StartWith("Nothing was changed.");
        reply.Keys.Should().HaveCount(4);
        reply.Keys[2].Should().Be(new LockKeyRow(LockKey.Insert, true, LockKeySource.Set));
    }

    [Theory]
    [InlineData("Shift", "On", "'Shift' is not a lock key")]
    [InlineData("1", "On", "'1' is not a lock key")]
    [InlineData("ScrollLock", "Maybe", "'Maybe' is not a state")]
    [InlineData(null, "On", "'state' was given without 'key'")]
    [InlineData("ScrollLock", null, "'key' was given without 'state'")]
    public async Task A_refusal_changes_nothing_and_names_the_vocabulary(string? key, string? state, string why)
    {
        var reply = await tools.SetLockKeyAsync(key, state, TestContext.Current.CancellationToken);

        reply.Success.Should().BeFalse();
        reply.Error.Should().Be($"Nothing was changed: {why}" + (key is null || state is null
            ? ". Pass both, or neither to read the keys; " : "; ")
            + "'key' is CapsLock, NumLock, Insert or ScrollLock, and 'state' is On, Off or Keyboard.");
        reply.Keys.Should().HaveCount(4).And.OnlyContain(k => k.Source == Unset);
    }

    // #7001: a running program is public, so it offers no way to change what the program reads. Only the automation
    // context holds an IProgramAutomation.
    [Fact]
    public void A_running_program_offers_no_way_to_set_a_lock_key()
    {
        typeof(IRunningProgram).GetMethods()
            .Where(m => m.GetParameters().Any(p => p.ParameterType == typeof(LockKey)))
            .Select(m => m.Name)
            .Should().Equal(nameof(IRunningProgram.ReadLockKey));
    }

    [Fact]
    public void The_automation_context_holds_the_only_program_automation()
    {
        context.ProgramAutomation.Should().BeOfType<DebugProgramAutomation>();
        typeof(DebugProgramAutomation).IsVisible.Should().BeFalse("an add-in could otherwise make one of its own");
    }

    [Fact]
    public void No_public_member_hands_out_program_automation()
    {
        const BindingFlags Reachable = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var assemblies = new[] { typeof(IRunningProgram).Assembly, typeof(ScriptedFileDialogs).Assembly, typeof(LockKeys).Assembly };
        var leaks = assemblies.Distinct().SelectMany(a => a.GetExportedTypes()).SelectMany(type =>
            (typeof(IProgramAutomation).IsAssignableFrom(type) && type != typeof(IProgramAutomation)
                ? [$"{type.FullName} implements it"] : Array.Empty<string>())
            .Concat(type.GetProperties(Reachable).Where(p => Hands(p.PropertyType)).Select(p => $"{type.FullName}.{p.Name}"))
            .Concat(type.GetFields(Reachable).Where(f => Hands(f.FieldType)).Select(f => $"{type.FullName}.{f.Name}"))
            .Concat(type.GetMethods(Reachable)
                .Where(m => !m.IsSpecialName && (Hands(m.ReturnType)
                    || m.GetParameters().Any(p => p.ParameterType.IsByRef && Hands(p.ParameterType.GetElementType()!))))
                .Select(m => $"{type.FullName}.{m.Name}")))
            .ToList();

        leaks.Should().BeEmpty("only the automation grant's context may hold an IProgramAutomation (#7001)");
    }

    // An add-in shares these assemblies, so a public setter anywhere in them would be the same reach by another route
    // (the supervisor's review of #7001).
    [Fact]
    public void No_public_member_of_an_add_in_reachable_assembly_sets_a_lock_key()
    {
        const BindingFlags Reachable = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var assemblies = new[] { typeof(IRunningProgram).Assembly, typeof(ScriptedFileDialogs).Assembly, typeof(LockKeys).Assembly };
        var setters = assemblies.Distinct().SelectMany(a => a.GetExportedTypes())
            .Where(type => type != typeof(IProgramAutomation))
            .SelectMany(type => type.GetMethods(Reachable)
                .Where(m => m.GetParameters().Select(p => p.ParameterType).SequenceEqual([typeof(LockKey), typeof(bool?)]))
                .Select(m => $"{type.FullName}.{m.Name}"))
            .ToList();

        setters.Should().BeEmpty("only the automation context sets a lock key (#7001)");
        typeof(LockKeyOverrides).GetMethod(nameof(LockKeyOverrides.Set), BindingFlags.Public | BindingFlags.Static).Should().BeNull();
    }

    private static bool Hands(Type type) => typeof(IProgramAutomation).IsAssignableFrom(type)
        || (type.IsGenericType && type.GetGenericArguments().Any(Hands))
        || (type.IsArray && Hands(type.GetElementType()!));
}
