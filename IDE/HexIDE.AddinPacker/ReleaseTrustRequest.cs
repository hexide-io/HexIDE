namespace HexIDE.AddinPacker;

public sealed class ReleaseTrustRequest
{
    public required string RootOut { get; init; }
    public required string IntermediateOut { get; init; }
    public required string FirstPartyOut { get; init; }
    public required string PublicOut { get; init; }
    public required string IntermediateId { get; init; }
    public required string IntermediateName { get; init; }
    public required string FirstPartyId { get; init; }
    public required string FirstPartyName { get; init; }

    /// <summary>
    /// The namespaces the first-party record issues, or null for none (#5891). They bind a first-party add-in's
    /// language-server message and command prefixes, so they're settled when the record is made: changing them later means
    /// re-signing the record with the intermediate key, offline.
    /// </summary>
    public IReadOnlyList<string>? FirstPartyNamespaces { get; init; }
}
