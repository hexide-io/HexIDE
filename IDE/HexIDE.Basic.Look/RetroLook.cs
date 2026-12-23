using System.Runtime.CompilerServices;
using HexIDE.Addins;

namespace HexIDE.Basic.Look;

/// <summary>The retro look (#7491): the IDE's chrome with Windows 95's bevels, in whatever colours the colour theme gives.</summary>
public static class RetroLook
{
    /// <summary>Its id, which HexIDE's grant to the Basic provider names.</summary>
    public const string Id = "hexide.basic/retro";

    /// <summary>The text key of its name, which the provider's language packs supply.</summary>
    public const string NameKey = "Str.Look.Retro";

    /// <summary>Offers the look through <paramref name="host"/>, the provider's own. The IDE shows nothing of it until a person
    /// selects it.</summary>
    /// <remarks>It's registered from here, not from the provider's entry assembly, because the IDE takes a look only from the
    /// assembly that asks. The IDE knows which that is by its caller, so this must not be compiled away into its own caller.</remarks>
    /// <returns>What takes the look off the IDE's list again.</returns>
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    public static IDisposable Register(IHexIdeHost host) =>
        host.RegisterLook(new AddinLook(Id, NameKey, new Uri("avares://HexIDE.Basic.Look/Retro.axaml")));
}
