using System.Runtime.CompilerServices;
using HexIDE.Runtime.Net;

namespace HexIDE.Integration.Tests;

/// <summary>
/// No program that a test runs gets a connection (#6394): some of the programs in the corpus were written by strangers, twenty years ago, and would
/// call whatever address is in them. A test about connections turns them on for its own program.
/// </summary>
internal static class NoConnections
{
    [ModuleInitializer]
    internal static void Initialize() => Environment.SetEnvironmentVariable(ProgramConnections.OffVariable, "1");
}
