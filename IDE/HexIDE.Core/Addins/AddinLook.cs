namespace HexIDE.Addins;

/// <summary>
/// A look an add-in offers: control themes that restyle the IDE's chrome beyond what a colour theme can change (#7491).
/// Registered with <see cref="IHexIdeHost.RegisterLook"/>.
/// </summary>
/// <param name="Id">The look's id, its owner's id and a name of its own, as <c>hexide.basic/retro</c>. HexIDE's grant names it.</param>
/// <param name="NameKey">The text key of the name a person picks it by, a <c>Str.Look.</c> key the owner's language packs supply.</param>
/// <param name="Dictionary">An <c>avares://</c> address in the add-in's own assembly, whose root is a <c>ResourceDictionary</c>
/// of control themes keyed by the types they style.</param>
public sealed record AddinLook(string Id, string NameKey, Uri Dictionary);
