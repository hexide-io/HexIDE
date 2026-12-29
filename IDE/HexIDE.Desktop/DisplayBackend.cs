using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Wayland;
using Serilog;

namespace HexIDE.Startup;

internal static class DisplayBackend
{
    internal static string Select(string? argument, string? environment) =>
        (argument ?? environment)?.ToLowerInvariant() switch
        {
            "auto" => "auto",
            "wayland" => "wayland",
            _ => "x11"
        };

    internal static int Run(string selection, Func<int> start, Func<string, string> formatFailure, Action<string> logFailure)
    {
        try
        {
            return HexIDE.IDE.UiThread.Run(start);
        }
        catch (AvaloniaWaylandException ex) when (OperatingSystem.IsLinux() && selection == "wayland")
        {
            var message = formatFailure(ex.Message);
            Console.Error.WriteLine(message);
            logFailure(message);
            return 2;
        }
    }

    internal static AppBuilder UseDisplayBackend(this AppBuilder builder, string? argument = null, ILogger? logger = null,
        Func<string>? readDefaultFontFamily = null)
    {
        OwnHarfBuzz.LoadFirst(logger ?? Log.Logger);
        var selection = Select(argument, Environment.GetEnvironmentVariable("HEXIDE_PLATFORM"));
        builder.UsePlatformDetect();
        if (OperatingSystem.IsLinux())
        {
            if (selection == "auto")
                builder.UseWaylandWithFallback();
            else if (selection == "wayland")
                builder.UseWayland();
        }

        // Work around AvaloniaUI/Avalonia#23023 (#6706). Remove once Avalonia's Skia backend
        // uses a SkiaSharp release with mono/SkiaSharp#4080.
        var defaultFamilyName = SkiaDefaultFont.AgreedName(readDefaultFontFamily, out var readShapes);
        if (defaultFamilyName != null)
            builder.With(new FontManagerOptions { DefaultFamilyName = defaultFamilyName });
        else
            (logger ?? Log.Logger).Warning(
                "Startup found no consecutive matching valid default font family names (#6706). " +
                "Avalonia will select the default family. Reads {ReadShapes:l}.", readShapes);

        return builder.AfterSetup(_ =>
        {
            // The first window identifies the actual backend after auto's fallback, and the IDE's
            // logger is configured by then (AfterSetup itself precedes app initialization).
            IDisposable? subscription = null;
            subscription = Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
            {
                (logger ?? Log.Logger).Information("Display backend started: {Backend} (requested {Selection})",
                    window.PlatformImpl?.GetType().FullName, selection);
                subscription?.Dispose();
            });
        });
    }
}
