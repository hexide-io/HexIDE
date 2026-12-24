using System.Collections.Immutable;

namespace HexIDE.TwinBasic;

/// <summary>A detached, immutable snapshot. Names are archive names, never host filesystem paths.</summary>
public sealed record TwinBasicContainer(short Version, TwinBasicDirectory Root);

public abstract record TwinBasicEntry(string Name, ulong Revision, uint Flags, byte Category)
{
    // twinBASIC's TWINPACK File Format page names them: 1 and 2 hide an entry, 4 is one that's never saved, 8 is linked, and
    // the rest are reserved. Only 0 and 8 have been seen in a saved file.
    private const uint Hidden = 1 | 2, Linked = 8;

    internal bool IsHidden => (Flags & Hidden) != 0;

    /// <summary>Whether the entry's content is its own. False means nothing may read it as text, settings or source.</summary>
    internal bool HoldsItsContent => !IsLinked && !HasUnknownFlags;

    /// <summary>
    /// Whether twinBASIC keeps this file outside the project, so its content is that file's path and not its text
    /// (docs/twinbasic-oracle/a-linked-file.md). Never with an unknown flag, which could mean the content is something else.
    /// </summary>
    internal bool IsLinked => (Flags & Linked) != 0 && !HasUnknownFlags;

    /// <summary>Whether twinBASIC marked this entry in a way no saved file has, so what its content holds isn't known.</summary>
    internal bool HasUnknownFlags => (Flags & ~(Hidden | Linked)) != 0;
}

public sealed record TwinBasicDirectory(
    string Name, ulong Revision, uint Flags, byte Category, ImmutableArray<TwinBasicEntry> Children)
    : TwinBasicEntry(Name, Revision, Flags, Category);

/// <summary>Content is opaque: only a consumer that knows the file type should decode it as text.</summary>
public sealed record TwinBasicFile(
    string Name, ulong Revision, uint Flags, byte Category,
    ImmutableArray<byte> Content, ImmutableArray<uint> Revisions)
    : TwinBasicEntry(Name, Revision, Flags, Category);

/// <summary>Policy limits, not restrictions claimed by the file format. Depth zero is the root.</summary>
public sealed record TwinBasicReadLimits(
    int MaxContainerBytes = 64 * 1024 * 1024,
    int MaxEntries = 100_000,
    int MaxDepth = 128,
    int MaxNameBytes = 16 * 1024);

public sealed class TwinBasicFormatException(long offset, string entryPath, string reason)
    : IOException($"{reason} (offset 0x{offset:X}, entry '{entryPath}').")
{
    public long Offset { get; } = offset;
    public string EntryPath { get; } = entryPath;
}
