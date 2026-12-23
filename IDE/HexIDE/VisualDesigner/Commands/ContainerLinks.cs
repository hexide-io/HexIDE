using System.Collections.Generic;
using System.Linq;
using HexIDE.Runtime.Components;

namespace HexIDE.VisualDesigner.Commands;

/// <summary>
/// Where some controls hang in containers that aren't among them, as they were when this was made: what a command that takes the
/// controls off the form has to undo as well, and put back.
/// </summary>
/// <remarks>
/// The designer's own lists aren't enough. A container keeps a list of what it holds, and the writer walks that one, so a control
/// left in it is saved though it's gone from the canvas (#6553, #8009). A control whose container goes with it stays inside it.
/// </remarks>
internal sealed class ContainerLinks
{
    private readonly List<(ComponentInstance Child, ComponentInstance Container, int Index)> _links = [];

    internal ContainerLinks(IEnumerable<ComponentInstance> controls)
    {
        var leaving = controls.ToHashSet();
        foreach (var container in leaving.Select(child => child.Container).OfType<ComponentInstance>().Distinct())
        {
            if (leaving.Contains(container))
                continue;
            for (var i = 0; i < container.ContainedControls.Count; i++)
            {
                var child = container.ContainedControls[i];
                if (leaving.Contains(child))
                    _links.Add((child, container, i));
            }
        }
    }

    internal void Detach()
    {
        foreach (var link in _links)
            link.Child.SetContainer(null);
    }

    /// <summary>Puts each back at its place, lowest first in each container, so every place below it is filled by then.</summary>
    internal void Attach()
    {
        foreach (var link in _links)
            link.Child.SetContainer(link.Container, link.Index);
    }
}
