using System;
using System.Collections.Generic;
using System.Linq;
using SkiaSharp;

namespace HexIDE.Startup;

internal static class SkiaDefaultFont
{
    internal static string? AgreedName(Func<string>? read, out string? readShapes, int attempts = 10)
    {
        read ??= () => SKTypeface.Default.FamilyName;
        var reads = new List<string>();
        string? previous = null;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var name = read();
            if (name == previous && name.Length > 0 && !name.Contains('\0') && !name.Contains('\uFFFD'))
            {
                readShapes = null;
                return name;
            }

            reads.Add(name);
            previous = name;
        }

        // Each read's shape, never its code units: a garbled read is decoded from freed native memory, and this
        // message reaches public CI logs, so it describes the read rather than echoing what that memory held.
        var shapes = reads.Select(name =>
            $"[length {name.Length}: {name.Count(unit => unit == '\0')} NUL, {name.Count(unit => unit == '�')} U+FFFD, " +
            $"{name.Count(unit => char.IsControl(unit) && unit != '\0')} other control]");
        readShapes = string.Join(", ", shapes);
        return null;
    }
}
