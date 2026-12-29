using System.Threading.Tasks;
using Avalonia.Controls;
using HexIDE.Projects;

namespace HexIDE.Desktop;

internal sealed class StartupProjectOpen
{
    private readonly TaskCompletionSource<ContributedProjects> _discovered = new();
    private readonly TaskCompletionSource _consented = new();

    public async Task Open(IProjectService projects, string path)
    {
        var types = await _discovered.Task;
        var extension = Path.GetExtension(path);
        if (!extension.Equals(".vbp", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".vbg", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".twinproj", StringComparison.OrdinalIgnoreCase) && types.Find(path) is null)
            await _consented.Task;

        // The shared route looks up the type again, including anything loaded during consent, and names an unclaimed file.
        await projects.OpenProject(path);
    }

    /// <summary>
    /// <paramref name="path"/> if it's named as a project Open Project offers, or null for any other argument, which stays
    /// without a word as before (#8545). An add-in's project types count too. A new add-in brings them once it's allowed, so a
    /// name that nothing offers yet waits for that answer.
    /// </summary>
    public async Task<string?> ProjectNotThere(string path)
    {
        var types = await _discovered.Task;
        var fileName = Path.GetFileName(path);
        if (!Offered())
            await _consented.Task;
        return Offered() ? path : null;

        bool Offered() => types.OpenablePatterns.Any(pattern => ContributedProjects.Matches(pattern, fileName));
    }

    /// <param name="notLoaded">What to say once the questions are answered. A project waiting for them doesn't wait for it.</param>
    public void Attach(Window window, ContributedProjects types, Func<Task> consent, Func<Task>? notLoaded = null)
    {
        // First-load consent needs the shown window as its owner, in Release as well as Debug, and that window at its place (#8514).
        window.Opened += async (_, _) =>
        {
            try
            {
                if (window is MainWindow main && !await main.Placed)
                    return;
                await consent();
            }
            catch (Exception ex) { Serilog.Log.Error(ex, "Add-in consent pass failed"); }
            finally { _consented.TrySetResult(); }
            if (notLoaded is null)
                return;
            try { await notLoaded(); }
            catch (Exception ex) { Serilog.Log.Error(ex, "Couldn't say which add-ins weren't loaded"); }
        };
        _discovered.SetResult(types);
    }
}
