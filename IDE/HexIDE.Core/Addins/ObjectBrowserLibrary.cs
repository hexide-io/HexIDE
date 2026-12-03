namespace HexIDE.Addins;

/// <summary>
/// A library the Object Browser lists beside the project's own, under a name an add-in's grant names (#6215): VBA's
/// built-in functions, from the Basic provider.
/// </summary>
/// <remarks>
/// <para>
/// <b>VB-shaped.</b> A flat list of members, as VBA's globals are. It's reshaped, into classes and then their members,
/// before a second owner is granted a library; the guard on the grant names that reshape.
/// </para>
/// <para>
/// <b>Asked when the library is chosen</b>, with the Object Browser's own cancellation, and no time limit of its own: a
/// member list that never comes leaves the library loading, as a request that never answers did.
/// </para>
/// </remarks>
/// <param name="Name">The library's name in the Object Browser's list, as the owner's grant names it.</param>
/// <param name="Members">
/// Its members. Null when the owner can't say now, as when its language server isn't running: the Object Browser says so,
/// and asks again when the library is next chosen. A throw is logged, naming the owner, and shown as the library's error.
/// </param>
public sealed record ObjectBrowserLibrary(string Name, Func<CancellationToken, Task<IReadOnlyList<LibraryMember>?>> Members);

/// <summary>One member of an <see cref="ObjectBrowserLibrary"/>: VBA's are its built-in functions.</summary>
/// <param name="Name">The member's name.</param>
/// <param name="Signature">Its signature, as the Object Browser shows it.</param>
/// <param name="Documentation">What it does, or null.</param>
public sealed record LibraryMember(string Name, string Signature, string? Documentation = null);
