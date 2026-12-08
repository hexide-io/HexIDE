using Avalonia.Media;
using HexIDE.Lsp.Messages;
using HexIDE.Utils;
using PropertyChanged.SourceGenerator;

namespace HexIDE.Tools.ObjectBrowser;

public partial class OBMemberViewModel
{
    [Notify] private string name;
    internal string? NameKey { get; init; }
    internal string? DescriptionKey { get; init; }

    /// <summary>The name: what a list of these is read by in automation, which names a row by its item's ToString (#1299).</summary>
    public override string ToString() => Name;
    public OBMemberKind Kind { get; }
    public string Signature { get; }
    [Notify] private string? description;
    public Position? DeclarationPosition { get; }

    public OBMemberViewModel(string name, OBMemberKind kind, string signature, string? description = null,
        Position? declarationPosition = null)
    {
        this.name = name;
        Kind = kind;
        Signature = signature;
        this.description = description;
        DeclarationPosition = declarationPosition;
    }

    public IImage KindIcon => IconFor(Kind);

    // Shared with workspace-search rows, so both lists use the same image for each kind.
    public static IImage IconFor(OBMemberKind kind) => IconFactory.CachedThemed(kind switch
    {
        OBMemberKind.Method     => "Geo.Addprocedure",
        OBMemberKind.Property   => "Geo.Properties",
        OBMemberKind.Event      => "Geo.Event",
        OBMemberKind.Constant
            or OBMemberKind.EnumMember => "Geo.Lockcontrols",
        _                       => "Geo.Generic"
    });

    // Text form retained for completion lists.
    public static string GlyphFor(OBMemberKind kind) => kind switch
    {
        OBMemberKind.Property   => "⊞",
        OBMemberKind.Event      => "⟡",
        OBMemberKind.Constant   => "⊡",
        OBMemberKind.EnumMember => "⊡",
        _                       => "◈"
    };
}
