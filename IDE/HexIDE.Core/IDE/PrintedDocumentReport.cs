namespace HexIDE.IDE;

/// <summary>
/// A document a running program printed and saved in the printed-documents folder its host offered (#7107): the file's
/// name in that folder, how many pages it has, and how many copies the program asked for. The PDF holds one copy.
/// </summary>
/// <param name="Name">The file's name in the folder. The host checks it before using it, and never takes it as a path.</param>
/// <param name="Pages">How many pages the document has.</param>
/// <param name="Copies">The program's <c>Copies</c> at <c>EndDoc</c>.</param>
public sealed record PrintedDocumentReport(string Name, int Pages, int Copies);
