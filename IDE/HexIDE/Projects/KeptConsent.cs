namespace HexIDE.Projects;

/// <summary>What a consent kept for a project lets it do (#5984, #6486).</summary>
internal enum KeptConsentKind
{
    /// <summary>A save may write a file outside the project's or group's folder (<see cref="OutsideSaveConsent"/>).</summary>
    Save,

    /// <summary>The program may be made in a folder on another computer (<see cref="NetworkOutputConsent"/>).</summary>
    Make,

    /// <summary>Make and Run with VB6 may make the program in a folder on another computer, or outside the project's folder on
    /// this one, and start it from there.</summary>
    Run,

    /// <summary>A build may open a file on another computer (#7806).</summary>
    Read,
}

/// <summary>
/// A consent kept in the profile for a project, as Options lists it so it can be forgotten (#5984, #6486): the project or
/// group file it was given for, the file or folder it covers, and the keys forgetting it revokes. Both paths are the text
/// the consent file holds. Nothing reads either of them, so listing or forgetting a consent contacts no other computer.
/// </summary>
internal sealed record KeptConsent(KeptConsentKind Kind, string Owner, string Target, IReadOnlyList<string> Keys);
