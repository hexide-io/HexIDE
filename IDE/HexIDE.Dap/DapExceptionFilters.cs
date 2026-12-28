using System.Text.Json;

namespace HexIDE.Dap;

/// <summary>What to send an adapter in <c>setExceptionBreakpoints</c>, out of the filters named for the person's choice (#8925).</summary>
/// <param name="Send">The filters, none among them for none; null for an adapter that has no filters, which gets no request.</param>
/// <param name="Unknown">The names the adapter doesn't list, which are left out.</param>
/// <param name="HasNamed">Whether <paramref name="Send"/> has a filter that was named, and not the adapter's defaults.</param>
public sealed record DapExceptionFilters(IReadOnlyList<string>? Send, IReadOnlyList<string> Unknown, bool HasNamed)
{
    /// <param name="capabilities">The adapter's answer to <c>initialize</c>.</param>
    /// <param name="named">The filters named for the choice; null when none are, and the adapter's defaults are sent.</param>
    public static DapExceptionFilters Choose(JsonElement capabilities, IReadOnlyList<string>? named)
    {
        if (capabilities.ValueKind != JsonValueKind.Object || !capabilities.TryGetProperty("exceptionBreakpointFilters", out var advertised))
            return new(null, named ?? [], false);
        // One without a name can't be asked for, and is no reason to stop the start.
        var offered = advertised.EnumerateArray()
            .Where(filter => filter.TryGetProperty("filter", out var name) && name.ValueKind == JsonValueKind.String)
            .Select(filter => (Name: filter.GetProperty("filter").GetString()!,
                IsDefault: filter.TryGetProperty("default", out var enabled) && enabled.ValueKind == JsonValueKind.True)).ToArray();
        var known = (named ?? []).Where(name => offered.Any(filter => filter.Name == name)).Distinct().ToArray();
        return new(known.Length > 0 || named is { Count: 0 } ? known : [.. offered.Where(filter => filter.IsDefault).Select(filter => filter.Name)],
            [.. (named ?? []).Except(known)], known.Length > 0);
    }
}
