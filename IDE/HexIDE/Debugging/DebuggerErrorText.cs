using System;
using System.Linq;
using System.Text.Json;
using HexIDE.Dap;
using HexIDE.IDE;
using HexIDE.Shared;

namespace HexIDE.Debugging;

/// <summary>
/// What a debugger from outside says of the error it stopped on, put together for a person to read (#8922). Each debugger spreads
/// it differently, as measured with one division by zero: debugpy's stop has the error's name as its text and the message as its
/// description, netcoredbg's has no message at all, and only the answer to <c>exceptionInfo</c> has both parts for each.
/// </summary>
internal static class DebuggerErrorText
{
    /// <summary>The most characters shown, as it's a program from outside that says how long the text is.</summary>
    internal const int Longest = 1000;

    /// <param name="stop">The stop, for a debugger that has no more to say of it, or is late with it.</param>
    /// <param name="info">The body of the answer to <c>exceptionInfo</c>.</param>
    /// <returns>The error's name and message, or null when the debugger gave neither.</returns>
    internal static string? Of(DapStop stop, JsonElement? info)
    {
        var message = Member(Property(info, "details"), "message") ?? Member(info, "description")
            ?? Join(Clean(stop.Text), Clean(stop.Description));
        return Join(Member(info, "exceptionId"), message);
    }

    /// <summary>The name, then the message; the one that holds the other, when it does.</summary>
    private static string? Join(string? name, string? message) =>
        name is null || message?.Contains(name, StringComparison.OrdinalIgnoreCase) == true ? message
        : message is null || name.Contains(message, StringComparison.OrdinalIgnoreCase) ? name
        : Cut(name + ": " + message);

    private static JsonElement? Property(JsonElement? owner, string name) =>
        owner is { ValueKind: JsonValueKind.Object } from && from.TryGetProperty(name, out var value) ? value : null;

    private static string? Member(JsonElement? owner, string name) =>
        Property(owner, name) is { ValueKind: JsonValueKind.String } value ? Clean(value.GetString()) : null;

    // Its lines stay, as a debugger can have a hint after the message. Nothing else that isn't plain text does.
    private static string? Clean(string? text)
    {
        if (text is null) return null;
        if (text.Length > Longest * 4) text = HiddenText.Cut(text, Longest * 4);
        var lines = text.ReplaceLineEndings("\n").Split('\n').Select(line => CodeTrust.Shown(line, Longest).Trim())
            .Where(line => line.Length > 0);
        return string.Join("\n", lines) is { Length: > 0 } shown ? Cut(shown) : null;
    }

    private static string Cut(string text) => text.Length <= Longest ? text : HiddenText.Cut(text, Longest - 1) + "…";
}
