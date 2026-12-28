namespace HexIDE.AddinPacker.Interactive;

/// <summary>What an option's answer must be. It decides how hexide-pack checks an answer and how it asks.</summary>
public enum OptionKind
{
    /// <summary>Any text that isn't blank.</summary>
    Text,
    /// <summary>A publisher or intermediate id, as <c>PublisherId.IsValid</c> accepts.</summary>
    PublisherId,
    /// <summary>An add-in's id, as <c>PackageId.IsValid</c> accepts.</summary>
    PackageId,
    /// <summary>A name users see, as the packer's display-name rule accepts.</summary>
    DisplayName,
    /// <summary>A comma-separated list of namespaces, each one a publisher may be issued.</summary>
    Namespaces,
    /// <summary>A HexIDE version, such as 0.7.0.</summary>
    HexideVersion,
    /// <summary>A file that exists. A key file's path is checked for existence only; it is never opened here.</summary>
    ExistingFile,
    /// <summary>A folder that exists.</summary>
    ExistingFolder,
    /// <summary>A folder holding <see cref="PackerCommands.TrustFiles"/>, checked by name only.</summary>
    TrustFolder,
    /// <summary>A private key file that exists, checked for existence only and never opened here. Skipping it needs the
    /// trust folder to hold <c>firstparty.key</c> (<see cref="AnswerChecks.NeededWhenSkipped"/>).</summary>
    SigningKey,
    /// <summary>A file inside the answer to <c>--src</c>.</summary>
    FileInSource,
    /// <summary>A folder the command writes public output to.</summary>
    OutputFolder,
    /// <summary>A <c>.hexpkg</c> file the command writes, which mustn't exist yet.</summary>
    PackageFile,
    /// <summary>A folder the command writes private keys to. Refused inside a git clone.</summary>
    KeyFolder,
    /// <summary>One of <see cref="PackerCommands.Capabilities"/>.</summary>
    Capability,
    /// <summary>A publisher's existing private key file, checked for existence only and never opened here. It is the
    /// other choice to <c>--new-key</c>: it can be skipped only when that was answered, and refused when it was
    /// (<see cref="AnswerChecks.NeededWhenSkipped"/>).</summary>
    PublisherKey,
}

/// <summary>One option of a packer command. <see cref="Positional"/> marks <c>genkeys</c>' bare folder argument.</summary>
public sealed record PackerOption(string Name, OptionKind Kind, string Summary, bool Required = false,
    bool Repeatable = false, bool Positional = false, bool SuggestOnlyDll = false)
{
    /// <summary>How the option is written on a command line and in messages.</summary>
    public string Display => Positional ? $"<{Name}>" : $"--{Name}";
}

/// <summary>A packer command and its options, in the order hexide-pack asks for them and writes them.</summary>
public sealed record PackerCommand(string Name, string Summary, IReadOnlyList<PackerOption> Options);

/// <summary>
/// The packer's commands as hexide-pack knows them (#5555). The names are the ones <c>PackerCli.Run</c> reads, and
/// <c>PackerFrontEndBoundaryTests</c> fails when the two disagree, in either direction.
/// </summary>
public static class PackerCommands
{
    /// <summary>The capabilities HexIDE knows (<c>AddinCapabilities.IsKnown</c>), offered as a tick-list.</summary>
    public static readonly IReadOnlyList<string> Capabilities =
        ["project.read", "project.write", "program.run", "ui.contribute", "languageServer.contribute"];

    /// <summary>The public chain files <c>pack --trust</c> reads, by name. Its key is <c>firstparty.key</c> there too,
    /// unless <c>--key</c> names one elsewhere (#5318).</summary>
    public static readonly IReadOnlyList<string> TrustFiles =
        ["hexide-root.pub", "publisher.json", "publisher.sig", "intermediate.json", "intermediate.sig"];

    public static readonly IReadOnlyList<PackerCommand> All =
    [
        new("pack", "Sign an add-in: package a built add-in folder with your publisher record and key.",
        [
            new("src", OptionKind.ExistingFolder, "the folder holding the add-in's built files", Required: true),
            new("entry", OptionKind.FileInSource, "the add-in's main .dll, inside --src", Required: true,
                SuggestOnlyDll: true),
            new("id", OptionKind.PackageId, "the add-in's id, such as com.acme.tools", Required: true),
            new("title", OptionKind.Text, "the add-in's name, as users see it", Required: true),
            new("version", OptionKind.Text, "the add-in's version, such as 1.0.0", Required: true),
            new("trust", OptionKind.TrustFolder,
                "your trust folder: hexide-root.pub, publisher.json/.sig and intermediate.json/.sig", Required: true),
            new("key", OptionKind.SigningKey,
                "your private publisher key; Enter uses firstparty.key in the trust folder"),
            new("out", OptionKind.OutputFolder, "where to write the signed package", Required: true),
            new("description", OptionKind.Text, "a one-line description"),
            new("author", OptionKind.Text, "the author, as users see it"),
            new("capability", OptionKind.Capability, "what the add-in may do", Repeatable: true),
            new("include", OptionKind.FileInSource, "another file from --src to bundle, such as a private dependency",
                Repeatable: true),
            new("logo", OptionKind.FileInSource, "a PNG logo inside --src"),
            new("min-hexide-version", OptionKind.HexideVersion, "the oldest HexIDE the add-in runs on, such as 0.7.0"),
        ]),
        new("pack-package", "Make a package (.hexpkg) of themes and keymaps, signed or not.",
        [
            new("src", OptionKind.ExistingFolder, "the folder the files are in", Required: true),
            new("theme", OptionKind.FileInSource, "a theme inside --src, whose file name becomes its id", Repeatable: true),
            new("keymap", OptionKind.FileInSource, "a keymap inside --src, whose file name becomes its id", Repeatable: true),
            new("id", OptionKind.PackageId, "the package's id, such as com.acme.themes, or local.themes when it's unsigned", Required: true),
            new("title", OptionKind.Text, "the package's name, as users see it", Required: true),
            new("version", OptionKind.Text, "the package's version, such as 1.0.0", Required: true),
            new("min-hexide-version", OptionKind.HexideVersion, "the oldest HexIDE it's for, such as 0.12.0", Required: true),
            new("trust", OptionKind.TrustFolder, "your trust folder, as pack takes it; Enter makes an unsigned package"),
            new("key", OptionKind.SigningKey, "your private publisher key; Enter uses firstparty.key in the trust folder"),
            new("description", OptionKind.Text, "what it is, in a line or two"),
            new("out", OptionKind.PackageFile, "the .hexpkg file to write, which mustn't exist yet", Required: true),
        ]),
        new("request-publisher", "Ask for a publisher record: make or use your key, and write a request signed with it.",
        [
            new("publisher-id", OptionKind.PublisherId, "the id you're asking for, such as acme.tools", Required: true),
            new("display-name", OptionKind.DisplayName, "your name, as users will see it", Required: true),
            new("github", OptionKind.Text, "your GitHub handle, the account that will submit the request", Required: true),
            new("fingerprint-url", OptionKind.Text,
                "an https address on your own site where you'll publish the key's fingerprint", Required: true),
            new("new-key", OptionKind.KeyFolder, "where to write a new private key; Enter to use a key you already have"),
            new("key", OptionKind.PublisherKey, "your existing private key file, when you didn't ask for a new one"),
            new("out", OptionKind.OutputFolder, "where to write request.json and request.sig", Required: true),
            new("namespaces", OptionKind.Namespaces, "the namespaces you're asking for, comma-separated, such as acme."),
            new("previous-key", OptionKind.ExistingFile,
                "for a new key under an id you already hold: the private key it replaces"),
        ]),
        new("verify-request", "Check a publisher request: its form, its signatures and, with a ledger, that it's unique.",
        [
            new("request", OptionKind.ExistingFolder, "the folder holding request.json and request.sig", Required: true),
            new("ledger", OptionKind.ExistingFolder, "the issued records, one folder per publisher id"),
            new("github", OptionKind.Text, "the GitHub handle that submitted the request, to compare with its own"),
            new("root", OptionKind.ExistingFile, "the root public key, to verify every ledger record's chain"),
            new("revocations", OptionKind.ExistingFile, "the signed revocation list (revocations.json), needing --root"),
            new("revocations-sig", OptionKind.ExistingFile, "its signature (revocations.sig)"),
        ]),
        new("issue-publisher", "Issue a publisher record from an approved request, offline, and add it to the ledger.",
        [
            new("request", OptionKind.ExistingFolder, "the folder holding the approved request", Required: true),
            new("approved-sha256", OptionKind.Text, "the request SHA-256 you approved, as verify-request printed it",
                Required: true),
            new("root-public-key", OptionKind.ExistingFile, "the root public key (hexide-root.pub)", Required: true),
            new("intermediate-key", OptionKind.ExistingFile, "the intermediate private key (intermediate.key)",
                Required: true),
            new("intermediate", OptionKind.ExistingFolder, "the folder holding intermediate.json and .sig",
                Required: true),
            new("ledger", OptionKind.ExistingFolder, "the ledger: the issued records, one folder per publisher id",
                Required: true),
            new("out", OptionKind.OutputFolder, "where to write the record for the publisher", Required: true),
            new("revocations", OptionKind.ExistingFile, "the signed revocation list; needed for a rotation"),
            new("revocations-sig", OptionKind.ExistingFile, "its signature (revocations.sig)"),
        ]),
        new("sign-publisher", "Issue a publisher record: sign a publisher's public key with the intermediate key.",
        [
            new("root-public-key", OptionKind.ExistingFile, "the root public key (hexide-root.pub)", Required: true),
            new("intermediate-key", OptionKind.ExistingFile, "the intermediate private key (intermediate.key)",
                Required: true),
            new("intermediate", OptionKind.ExistingFolder, "the folder holding intermediate.json and .sig",
                Required: true),
            new("publisher-id", OptionKind.PublisherId, "the publisher's id, such as acme.tools", Required: true),
            new("display-name", OptionKind.DisplayName, "the publisher's name, as users see it", Required: true),
            new("public-key", OptionKind.ExistingFile, "the publisher's public key file", Required: true),
            new("out", OptionKind.OutputFolder, "where to write publisher.json and .sig", Required: true),
            new("namespaces", OptionKind.Namespaces, "the publisher's namespaces, comma-separated, such as acme."),
        ]),
        new("genkeys-release", "Make a release trust chain: root, intermediate and first-party keys and records.",
        [
            new("root-out", OptionKind.KeyFolder, "where to write the root private key", Required: true),
            new("intermediate-out", OptionKind.KeyFolder, "where to write the intermediate private key",
                Required: true),
            new("firstparty-out", OptionKind.KeyFolder, "where to write the first-party private key", Required: true),
            new("public-out", OptionKind.OutputFolder, "where to write the public keys and records", Required: true),
            new("intermediate-id", OptionKind.PublisherId, "the intermediate's id, such as hexide-marketplace",
                Required: true),
            new("intermediate-name", OptionKind.DisplayName, "the intermediate's name, as users see it",
                Required: true),
            new("firstparty-id", OptionKind.PublisherId, "the first-party publisher's id", Required: true),
            new("firstparty-name", OptionKind.DisplayName, "the first-party publisher's name, as users see it",
                Required: true),
            new("firstparty-namespaces", OptionKind.Namespaces,
                "the first-party record's namespaces, comma-separated, such as vb."),
        ]),
        new("sign-revocations", "Sign a revocation list with the root key.",
        [
            new("in", OptionKind.ExistingFile, "the revocation list to sign (JSON)", Required: true),
            new("root-key", OptionKind.ExistingFile, "the root private key (root.key)", Required: true),
            new("out", OptionKind.OutputFolder, "where to write revocations.json and .sig", Required: true),
        ]),
        new("verify-revocations", "Check a signed revocation list against a root public key.",
        [
            new("json", OptionKind.ExistingFile, "the revocation list (revocations.json)", Required: true),
            new("sig", OptionKind.ExistingFile, "its signature (revocations.sig)", Required: true),
            new("root", OptionKind.ExistingFile, "the root public key (hexide-root.pub)", Required: true),
        ]),
        new("genkeys", "Make a throwaway development trust chain, for testing only.",
        [
            new("outDir", OptionKind.KeyFolder, "the folder to write the chain to", Required: true, Positional: true),
        ]),
    ];

    public static PackerCommand? Find(string name) =>
        All.FirstOrDefault(command => string.Equals(command.Name, name, StringComparison.Ordinal));
}
