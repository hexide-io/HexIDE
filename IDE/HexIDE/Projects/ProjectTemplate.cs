using System;
using Avalonia.Media;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;

namespace HexIDE.Projects;

public class ProjectTemplate : IProjectTemplate
{
    private readonly Func<string, IProjectFileFormat?, ProjectDefinition> creator;
    private readonly string iconGeometryKey;
    private IImage? icon;

    public ProjectTemplate(string name,
        string iconName,
        bool supported,
        Func<string, ProjectDefinition> creator,
        string? nameKey = null)
        : this(name, iconName, supported, (projectName, _) => creator(projectName), nameKey)
    {
    }

    /// <summary>
    /// A template whose project depends on the format it's made for (#3411 slice 2.4f-2): <paramref name="creator"/> is
    /// given it, or null when <see cref="Create(string)"/> makes the project with no format named.
    /// </summary>
    public ProjectTemplate(string name,
        string iconName,
        bool supported,
        Func<string, IProjectFileFormat?, ProjectDefinition> creator,
        string? nameKey = null)
    {
        this.creator = creator;
        Supported = supported;
        Name = name;
        NameKey = nameKey;
        iconGeometryKey = iconName switch
        {
            "standard_exe" => "Geo.Standardexe16",
            "activex_exe" => "Geo.Activexexe16",
            "activex_dll" => "Geo.Activexdll16",
            "activex_control" => "Geo.Activexcontrol16",
            "wizard" => "Geo.Wizard",
            _ => "Geo.Generic",
        };
    }

    public string Name { get; set; }

    public string? NameKey { get; }

    public IImage Icon
    {
        get => icon ?? IconFactory.CachedThemed(iconGeometryKey);
        set => icon = value;
    }

    public bool Supported { get; set; }

    public ProjectDefinition Create(string name)
    {
        return creator(name, null);
    }

    public ProjectDefinition Create(string name, IProjectFileFormat format)
    {
        return creator(name, format);
    }
}
