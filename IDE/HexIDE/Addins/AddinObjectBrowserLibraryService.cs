using Serilog;

namespace HexIDE.Addins;

/// <summary>
/// The libraries add-ins list in the Object Browser, by name (#6215): VBA's built-in functions, from the Basic provider.
/// </summary>
/// <remarks>
/// <para>
/// <b>Deny by default.</b> Only an owner whose grant names a library may register it
/// (<see cref="RegistrationGrant.ObjectBrowserLibraries"/>), held exactly, since what it lists is shown as that library's
/// members. Today that's the Basic provider, for <c>VBA</c>.
/// </para>
/// <para>
/// <b>Only adds.</b> A second registration under a name already held is refused, naming both owners, so nothing replaces a
/// library silently.
/// </para>
/// </remarks>
internal sealed class AddinObjectBrowserLibraryService
{
    /// <summary>Who may register what. HexIDE's own table; a test gives its own owners grants here.</summary>
    internal IReadOnlyList<RegistrationGrant> Grants { get; init; } = RegistrationGrants.All;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Registration> _held = new(StringComparer.Ordinal);

    /// <summary>Raised with a library's name when it's registered or taken out, on the thread that did it.</summary>
    internal event Action<string>? Changed;

    internal IDisposable Register(ObjectBrowserLibrary library, AddinOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(library.Name);
        ArgumentNullException.ThrowIfNull(library.Members);
        var name = library.Name;
        if (RegistrationGrants.For(origin, Grants)?.ObjectBrowserLibraries.Contains(name, StringComparer.Ordinal) != true)
        {
            Log.Warning("Object Browser libraries: refused {Addin} ({AddinId}): its grant doesn't name the library {Library}",
                origin.Title, origin.Id, name);
            throw new InvalidOperationException($"{origin.Title} isn't one HexIDE lets list the {name} library in the Object Browser.");
        }

        Registration registration;
        lock (_gate)
        {
            if (_held.TryGetValue(name, out var held))
            {
                Log.Warning("Object Browser libraries: refused {Addin} ({AddinId}): {Owner} ({OwnerId}) lists {Library} already",
                    origin.Title, origin.Id, held.Owner.Title, held.Owner.Id, name);
                throw new InvalidOperationException(
                    $"{origin.Title} can't list the {name} library: {held.Owner.Title} ({held.Owner.Id}) lists it already.");
            }
            registration = new Registration(this, origin, library);
            _held[name] = registration;
        }

        Log.Information("Object Browser libraries: {Addin} ({AddinId}) lists {Library}", origin.Title, origin.Id, name);
        Changed?.Invoke(name);
        return registration;
    }

    /// <summary>Whether a library is registered as <paramref name="name"/>.</summary>
    internal bool Has(string name)
    {
        lock (_gate) return _held.ContainsKey(name);
    }

    /// <summary>
    /// The members of the library registered as <paramref name="name"/>: null when none is, or when its owner can't say now.
    /// A throw is logged, naming the owner, and passed on, for the Object Browser to show as the library's error.
    /// </summary>
    internal async Task<IReadOnlyList<LibraryMember>?> MembersAsync(string name, CancellationToken cancellationToken)
    {
        Registration? registration;
        lock (_gate) _held.TryGetValue(name, out registration);
        if (registration is null) return null;
        try
        {
            return await registration.Library.Members(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warning(ex, "Object Browser libraries: {Addin} ({AddinId}) failed listing {Library}",
                registration.Owner.Title, registration.Owner.Id, name);
            throw;
        }
    }

    private sealed class Registration(AddinObjectBrowserLibraryService service, AddinOrigin owner, ObjectBrowserLibrary library)
        : IDisposable
    {
        private int _disposed;

        internal AddinOrigin Owner => owner;
        internal ObjectBrowserLibrary Library => library;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            bool removed;
            lock (service._gate)
                removed = service._held.TryGetValue(library.Name, out var held) && ReferenceEquals(held, this)
                    && service._held.Remove(library.Name);
            if (removed) service.Changed?.Invoke(library.Name);
        }
    }
}
