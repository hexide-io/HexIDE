namespace HexIDE.Desktop.Server;

/// <summary>The name a caller most likely meant, for a refusal to suggest.</summary>
internal static class NearestName
{
    /// <summary>
    /// The one name that's nearest to <paramref name="wanted"/>, ignoring case: up to one typing slip in a short word and two in a
    /// longer one, with two letters swapped counting as one. Null where none is that near, or two are equally so.
    /// </summary>
    public static string? Of(string wanted, IEnumerable<string> names)
    {
        var limit = wanted.Length < 5 ? 1 : 2;
        // Each letter too many or too few is a slip, so most names are out before their letters are compared.
        var near = names.Where(name => Math.Abs(name.Length - wanted.Length) <= limit).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => (Name: name, Slips: Slips(wanted, name)))
            .Where(candidate => candidate.Slips <= limit).OrderBy(candidate => candidate.Slips).Take(2).ToArray();
        return near.Length == 0 || near.Length == 2 && near[0].Slips == near[1].Slips ? null : near[0].Name;
    }

    private static int Slips(string from, string to)
    {
        var rows = new int[from.Length + 1, to.Length + 1];
        for (var i = 0; i <= from.Length; i++) rows[i, 0] = i;
        for (var j = 0; j <= to.Length; j++) rows[0, j] = j;
        bool Same(int i, int j) => char.ToUpperInvariant(from[i - 1]) == char.ToUpperInvariant(to[j - 1]);
        for (var i = 1; i <= from.Length; i++)
            for (var j = 1; j <= to.Length; j++)
            {
                rows[i, j] = Math.Min(Math.Min(rows[i - 1, j], rows[i, j - 1]) + 1, rows[i - 1, j - 1] + (Same(i, j) ? 0 : 1));
                if (i > 1 && j > 1 && Same(i, j - 1) && Same(i - 1, j))
                    rows[i, j] = Math.Min(rows[i, j], rows[i - 2, j - 2] + 1);
            }
        return rows[from.Length, to.Length];
    }
}
