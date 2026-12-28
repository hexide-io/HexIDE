using System.Linq;
using HexIDE.Automation;
using HexIDE.Debugging;
using HexIDE.IDE;
using HexIDE.Localization;

namespace HexIDE.Desktop.Server;

/// <summary>What a tool that needs a run engine says when none runs the startup project (#3514).</summary>
internal static class NoRunEngine
{
    /// <summary>
    /// That no engine runs the project, and what can: the launches add-ins offer for it, or, with none, a debug adapter.
    /// Written to stand alone or to follow another sentence.
    /// </summary>
    /// <remarks>
    /// The server's own words are English, as it is compiled out of a Release build. The menu paths come from the IDE's
    /// strings, because <c>invoke_menu_item</c> matches what the menu displays in whatever language the IDE is using.
    /// </remarks>
    public static string Explain(NoEngineStartup none, ILocalizationService strings) => Explain(none, strings, listed: false);

    /// <summary>
    /// As <see cref="Explain(NoEngineStartup, ILocalizationService)"/>, to follow a refusal that has just listed the launches in
    /// this order and said to pass one as 'runner', so it only adds each one's menu path (#7705).
    /// </summary>
    internal static string ExplainListed(NoEngineStartup none, ILocalizationService strings) => Explain(none, strings, listed: true);

    private static string Explain(NoEngineStartup none, ILocalizationService strings, bool listed)
    {
        var who = none.Project.ContributorTitle is { } title ? $", which the add-in {title} read" : "";
        var cannot = $"No run engine in this IDE runs '{none.Project.Name}'{who} directly, so the step tools can't start it.";
        var alternatives = none.Launches.Count > 0 ? WithLaunches(none, strings, listed) : WithNoLaunch(strings);
        if (none.MakeAndStartHeaders.Count == 0)
            return $"{cannot} {alternatives}";

        var paths = none.MakeAndStartHeaders.Select(header => $"'{MakeAndStartMenuPath(strings, header)}'");
        return $"{cannot} To make and start it with a toolchain, invoke_menu_item with {string.Join(" or ", paths)}. {alternatives}";
    }

    internal static string MakeAndStartMenuPath(ILocalizationService strings, string header) =>
        $"{MenuPathOf(strings, "Str.Menu.Run", "Str.Menu.Run.StartWith")}/"
        + MenuPath.StripAccessKey(header);

    private static string WithLaunches(NoEngineStartup none, ILocalizationService strings, bool listed)
    {
        var called = none.NamesIn?.Invoke(strings);
        var names = none.Launches.Select(launch => called?[launch] ?? RunnerQuestion.NameOf(launch, strings)).ToArray();
        var menu = MenuPathOf(strings, "Str.Menu.Run", "Str.Menu.Run.StartWith");
        var paths = string.Join(" or ", none.Launches.Select(launch =>
            $"'{menu}/{MenuPath.StripAccessKey(called?.HeaderOf(launch) ?? RunnerQuestion.NameOf(launch, strings))}'"));
        return (listed ? $"invoke_menu_item starts one too, with {paths}."
                : $"Pass {string.Join(" or ", names.Select(name => $"'{name}'"))} as 'runner' to run_project, or call invoke_menu_item with {paths}.")
               + " get_debug_state then follows that session.";
    }

    private static string WithNoLaunch(ILocalizationService strings) =>
        "No add-in offers a launch for it. To run it under a debug adapter, answer_next_file_dialog with the adapter's "
        + $"configuration file, then invoke_menu_item with '{MenuPathOf(strings, "Str.Menu.Run", "Str.Menu.Run.StartExternal")}'.";

    private static string MenuPathOf(ILocalizationService strings, params string[] keys) =>
        string.Join('/', keys.Select(key => WithoutEllipsis(MenuPath.StripAccessKey(strings.GetString(key)))));

    // invoke_menu_item doesn't need the "…" that says an item opens a dialog, and the path reads better without it.
    private static string WithoutEllipsis(string header) => header.TrimEnd('…', '.', ' ');
}
