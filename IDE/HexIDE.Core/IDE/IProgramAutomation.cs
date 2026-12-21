namespace HexIDE.IDE;

/// <summary>
/// What automation does to a running program, beside what the IDE observes of it through <see cref="IRunningProgram"/>.
/// </summary>
/// <remarks>
/// The type is public, since a type isn't a capability. Its only instance is handed over in the automation grant's
/// context: it is never set on a public static, returned from <c>IRunEngine</c> or <c>IHexIdeHost</c>, or registered
/// where an add-in resolves services. So an add-in can't change what a running program reads (#7001). The runner design
/// moves input, snapshots and dialog answers here too (<c>openspec/changes/2026-12-14-run-programs-in-a-runner-process</c>,
/// task 4.3).
/// </remarks>
public interface IProgramAutomation
{
    /// <summary>Sets a lock key's reading as a running program reads it, or returns it to the keyboard with null.</summary>
    void SetLockKey(LockKey key, bool? on);
}
