using HexIDE.IDE;

namespace HexIDE.Desktop.Server;

/// <summary>
/// The Debug automation server's <see cref="IProgramAutomation"/>, over Core's lock-key overrides, which the run engine reads.
/// </summary>
/// <remarks>
/// Internal, and made only by <see cref="IdeContext"/>, so no add-in can obtain one (#7001). The runner design replaces it
/// with one that forwards to the runner process (task 4.3).
/// </remarks>
internal sealed class DebugProgramAutomation : IProgramAutomation
{
    public void SetLockKey(LockKey key, bool? on) => LockKeyOverrides.Set(key, on);
}
