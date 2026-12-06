using HexIDE.Addins;
using HexIDE.Projects;

namespace HexIDE.Addins;

public sealed class AddinProjectTemplateService
{
    private readonly List<IAddinProjectTemplate> _templates = [];
    private readonly List<(string Id, HexIDE.Projects.IProjectTemplate Template)> _firstParty = [];
    private readonly ContributedProjects? _projectTypes;

    public AddinProjectTemplateService() { }

    internal AddinProjectTemplateService(ContributedProjects projectTypes) => _projectTypes = projectTypes;

    /// <summary>The templates add-ins contributed, which the New Project dialog lists after the profile's.</summary>
    public IReadOnlyList<IAddinProjectTemplate> Templates => _templates;

    public bool HasTemplates => FirstParty.Count > 0 || _templates.Count > 0;

    /// <summary>
    /// The templates HexIDE's own project types offer, each with the id a profile names it by, in the order they were
    /// registered (#3411 slice 10b). A profile chooses from these.
    /// </summary>
    /// <remarks>
    /// Only VB6's type registers first-party templates, so all of them are offered only while it is registered (#5733).
    /// A second first-party type with templates would need its own gate.
    /// </remarks>
    public IReadOnlyList<(string Id, HexIDE.Projects.IProjectTemplate Template)> FirstParty =>
        _projectTypes is { Vb6Type: null } ? [] : _firstParty;

    /// <summary>The first first-party template with this id, or null when none is registered.</summary>
    public HexIDE.Projects.IProjectTemplate? FirstPartyTemplate(string id) =>
        FirstParty.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.Ordinal)).Template;

    /// <summary>Adds a template a first-party project type offers.</summary>
    public void RegisterFirstParty(string id, HexIDE.Projects.IProjectTemplate template) => _firstParty.Add((id, template));

    public IDisposable Register(IAddinProjectTemplate template)
    {
        _templates.Add(template);
        var handle = new ActionDisposable(() => _templates.RemoveAt(_templates.LastIndexOf(template)));
        AddinInitializationScope.Record(handle.Dispose);
        return handle;
    }
}
