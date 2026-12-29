using HexIDE.IO;
using HexIDE.VbLspServer;

namespace HexIDE.VbLspServer.Tests;

/// <summary>
/// The server looks for a project file in the folders above a document, and listing a folder that is a link to another
/// computer contacts that host with the user's credentials. A member's folder can become such a link after its project
/// loaded, and #6906 measured the listing reaching the host on every edit. Each folder is now judged by the walk first.
/// </summary>
/// <remarks>
/// No test can watch a network contact, so the link here leads to a local folder, and the walk's attribute hook refuses
/// that folder as it can't read a host it won't contact. On main the folder is listed and its project file gives the
/// document its arguments, so the first row fails on main by its value.
/// </remarks>
[Collection(typeof(LinkedDocumentFolderCollection))]
public sealed class LinkedDocumentFolderTests : IDisposable
{
    public static bool CanLink => ShortNameResolveTests.CanLink;

    private readonly Func<string, FileAttributes> attributesOf = LocalPath.Attributes;
    private readonly string dir = Directory.CreateTempSubdirectory("hexide-lsp-6906-").FullName;

    public void Dispose()
    {
        LocalPath.Attributes = attributesOf;
        try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    // A project folder three levels inside the temp folder, so the search stays inside it, holding a link "L" to a folder
    // elsewhere that has a project file listing the document. Returns the document's path through the link.
    private string Layout()
    {
        var elsewhere = Directory.CreateDirectory(Path.Combine(dir, "elsewhere")).FullName;
        File.WriteAllText(Path.Combine(elsewhere, "P.vbp"), "Type=Exe\nModule=Mod1; Mod1.bas\nCondComp=\"ARG = 5\"\n");
        File.WriteAllText(Path.Combine(elsewhere, "Mod1.bas"), "Attribute VB_Name = \"Mod1\"\n");
        var project = Directory.CreateDirectory(Path.Combine(dir, "a", "b", "proj")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(project, "L"), elsewhere);
        return Path.Combine(project, "L", "Mod1.bas");
    }

    [Fact(Skip = "Needs symbolic links", SkipUnless = nameof(CanLink))]
    public void A_documents_folder_that_leads_where_the_walk_wont_go_is_not_listed()
    {
        var document = Layout();
        // By the last two folders of its path: the walk resolves links first, and a Mac's temp folder is behind one (/var is /private/var).
        var elsewhere = Path.Combine(Path.GetFileName(dir), "elsewhere");
        LocalPath.Attributes = path => path.Contains(elsewhere, StringComparison.OrdinalIgnoreCase)
            ? throw new IOException("stands in for a computer the walk won't contact")
            : attributesOf(path);

        new VbProjectArguments().ForPath(document).Should().Be(VbCompilationContext.NoProject);
    }

    // The same folder through a link the walk follows is listed as before, and its project file gives the arguments.
    [Fact(Skip = "Needs symbolic links", SkipUnless = nameof(CanLink))]
    public void A_documents_folder_through_a_local_link_is_listed_as_before()
    {
        new VbProjectArguments().ForPath(Layout()).Should().NotBe(VbCompilationContext.NoProject);
    }
}

// The walk's attribute hook is process-wide, and the server's tests otherwise run in parallel: a class that swaps it runs
// alone (#6906), as the runtime's LocalPathSeamCollection does (#6768).
[CollectionDefinition(DisableParallelization = true)]
public sealed class LinkedDocumentFolderCollection;
