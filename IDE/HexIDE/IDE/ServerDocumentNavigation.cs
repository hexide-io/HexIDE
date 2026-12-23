using System;
using System.Threading;
using System.Threading.Tasks;
using HexIDE.Localization;
using HexIDE.Lsp.Messages;
using Serilog;

namespace HexIDE.IDE;

internal sealed class ServerDocumentNavigation(ServerMessagePrompt prompts, ILocalizationService localization,
    Func<Uri, CancellationToken, Task<bool>> launch)
{
    // A server may hand the system launcher a web or mail link only. Anything else, such as file: naming a program,
    // is refused without asking: the launcher would run it, and a Yes to a long URI is not informed consent to that.
    private static readonly string[] LaunchableSchemes = ["http", "https", "mailto"];

    internal async Task<bool> ShowExternalAsync(string title, string uri, CancellationToken token)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var target)
            || Array.IndexOf(LaunchableSchemes, target.Scheme.ToLowerInvariant()) < 0)
        {
            Log.Warning("Refused a server's request to launch {Uri}: only http, https and mailto links are launched", uri);
            return false;
        }
        if (!HasValidHost(target))
        {
            Log.Warning("Refused a server's request to launch {Uri}: its host isn't a valid name", uri);
            return false;
        }
        var yes = new MessageActionItem(localization.GetString("Str.Dialog.MessageBox.Button.Yes"));
        var no = new MessageActionItem(localization.GetString("Str.Dialog.MessageBox.Button.No"));
        var answer = await prompts.ShowAsync(title, new(3,
            // The address as it's launched, not as the server wrote it: a line break or a character that hides or reorders
            // text is an escape in this one (#7807).
            string.Format(localization.GetString("Str.Lsp.OpenExternalUri"), Shown(target)), [yes, no]), token, defaultAction: 1);
        if (answer != yes) return false;
        token.ThrowIfCancellationRequested();
        try { return await launch(target, token); }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            Log.Warning(error, "Could not launch a server-requested URI");
            return false;
        }
    }

    // The address with its host in ASCII, as a browser looks it up. A name in letters that look like others reads as the
    // name it imitates otherwise, and nothing else in the question would say so (#7917).
    private static string Shown(Uri target) =>
        target.HostNameType == UriHostNameType.Dns && !target.IdnHost.Equals(target.Host, StringComparison.OrdinalIgnoreCase)
            ? new UriBuilder(target) { Host = target.IdnHost }.Uri.AbsoluteUri
            : target.AbsoluteUri;

    // A host is the one part of an address that isn't escaped, and .NET accepts one that no name can be, such as one
    // holding a character that shows nothing. Asking for its ASCII form is what finds that out.
    private static bool HasValidHost(Uri target)
    {
        try { return target.IdnHost is not null; }
        catch (UriFormatException) { return false; }
    }
}
