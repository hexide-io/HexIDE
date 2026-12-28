using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using HexIDE.Forms.ViewModels;
using HexIDE.Lsp;

namespace HexIDE.Forms.Views;

/// <summary>What the code window's lists of a server's actions are made of.</summary>
internal static class CodeActionMenu
{
    /// <summary>One action: its title as the server sent it, and why it can't be chosen where it can't.</summary>
    internal static MenuItem Item(CodeEditorViewModel vm, OfferedCodeAction action)
    {
        var item = new MenuItem
        {
            // A menu takes the first underscore for an access key, and a title can name a variable that has one.
            Header = (action.DisabledReason is { } reason ? $"{action.Title} — {reason}" : action.Title).Replace("_", "__"),
            IsEnabled = action.DisabledReason is null
        };
        item.Click += async (_, _) =>
        {
            try
            {
                if (await vm.ApplyCodeActionAsync(action) is { } refusal) await vm.ShowRefusalAsync(refusal);
            }
            catch (Exception ex) { await vm.ShowRefusalAsync(ex.Message); }
        };
        return item;
    }

    /// <summary>
    /// The fixes in one list, with nothing to open first: under the server's name where there is more than one, and that name can't
    /// be chosen. <c>First</c> is the one to start at, which is the first that its server prefers, or else the first there is.
    /// </summary>
    internal static (IReadOnlyList<MenuItem> Items, MenuItem? First) Fixes(CodeEditorViewModel vm, IReadOnlyList<OfferedCodeAction> actions)
    {
        List<MenuItem> items = [];
        MenuItem? first = null, preferred = null;
        var servers = actions.GroupBy(action => action.Server).ToList();
        foreach (var server in servers)
        {
            if (servers.Count > 1)
                items.Add(new MenuItem { Header = (server.First().ServerDisplayName ?? server.Key).Replace("_", "__"), IsEnabled = false });
            foreach (var action in server)
            {
                var item = Item(vm, action);
                items.Add(item);
                if (action.DisabledReason is not null) continue;
                first ??= item;
                if (action.IsPreferred) preferred ??= item;
            }
        }
        return (items, preferred ?? first);
    }
}
