using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HexIDE.Addins;
using HexIDE.Dap;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Debugging;

namespace HexIDE.Debugging;

public sealed partial class ExternalDebugService
{
    private ErrorTrapping errorTrapping = SettingsDefaults.ErrorTrapping;
    // The session's own, from its launch.
    private AddinExceptionFilters? exceptionFilters;
    // What the adapter was told last; null when that isn't known. Only once its start is through can it be told anew.
    private IReadOnlyList<string>? filtersSent;
    private bool filtersReady;

    /// <summary>
    /// The Error Trapping choice in Options. A session gets the filters its launch names for it, at its start and at each change
    /// (#8925). Break in Class Module gets those for unhandled errors, as DAP has nothing nearer.
    /// </summary>
    public ErrorTrapping ErrorTrapping
    {
        get => errorTrapping;
        set
        {
            if (errorTrapping == value) return;
            errorTrapping = value;
            if (filtersReady && session is { } current) _ = ApplyErrorTrappingAsync(current);
        }
    }

    private IReadOnlyList<string>? FiltersFor(ErrorTrapping choice) =>
        choice == ErrorTrapping.BreakOnAllErrors ? exceptionFilters?.All : exceptionFilters?.Unhandled;

    /// <summary>Goes on from what the start sent, as the choice can have changed while it was under way.</summary>
    private void FollowErrorTrapping(DapSession current, ErrorTrapping startedWith)
    {
        filtersSent = DapExceptionFilters.Choose(current.Capabilities, FiltersFor(startedWith)).Send;
        filtersReady = true;
        _ = ApplyErrorTrappingAsync(current);
    }

    private async Task ApplyErrorTrappingAsync(DapSession current)
    {
        var chosen = DapExceptionFilters.Choose(current.Capabilities, FiltersFor(errorTrapping));
        if (chosen.Unknown.Count > 0)
            Serilog.Log.Information("Debug adapter {Adapter} doesn't offer the exception filters {Filters}, which its launch names",
                Connection?.DisplayName, chosen.Unknown);
        // Somebody who chose it would otherwise wait for a stop that never comes. The filter that makes the difference can be missing too,
        // as after a new version of the debugger, while another one named with it is there.
        var makesNoDifference = chosen.Unknown.Count > 0 && chosen.Send?.Except(
            DapExceptionFilters.Choose(current.Capabilities, exceptionFilters?.Unhandled).Send ?? []).Any() == false;
        if (errorTrapping == ErrorTrapping.BreakOnAllErrors && (!chosen.HasNamed || makesNoDifference))
        {
            var strings = localization ?? new LocalizationService();
            Output?.Invoke(string.Format(strings.GetString("Str.Debug.External.NoFilterForAllErrors"),
                Automation.MenuPath.StripAccessKey(strings.GetString("Str.Options.Environment.ErrorTrapping.BreakOnAllErrors")),
                DebuggerName(strings)) + "\n");
        }
        if (chosen.Send is not { } filters || filtersSent?.SequenceEqual(filters) == true) return;
        filtersSent = filters;
        try { await current.SetExceptionFiltersAsync(filters, cancellation?.Token ?? CancellationToken.None); }
        catch (Exception exception)
        {
            if (session != current || current.Snapshot.State is not (DapSessionState.Running or DapSessionState.Stopped)) return;
            filtersSent = null;
            Failed?.Invoke(exception.Message);
        }
    }
}
