using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace HexIDE.Desktop.Server;

/// <summary>Asks a client attached before a relaunch to refresh its tool list (#7324).</summary>
/// <remarks>
/// An attached client may still have the previous build's tools. Send the notice on a call's response
/// until this server has answered a listing, so a client that already has the current list gets no notice.
/// Any caller can list tools, so only a listing that agrees with the session guard counts.
/// The capability stays unset because SDK 2.4.0 drops it on a stateless server without a
/// <c>subscriptions/listen</c> handler, which is the conforming route #7336 tracks. Claude Code 2.1.346
/// refreshed its list on the response notice (measured 2026-12-17). The probe it was measured against had set
/// the flag, which SDK 2.4.0 drops; that probe's own <c>initialize</c> reply wasn't read back.
/// </remarks>
internal static class ToolListNotice
{
    public static IMcpServerBuilder Register(IMcpServerBuilder builder, string? session)
    {
        var listed = 0;
        return builder.WithRequestFilters(filters => filters
            .AddListToolsFilter(next => async (request, ct) =>
            {
                var result = await next(request, ct);
                var caller = request.Services?.GetService<IHttpContextAccessor>()?.HttpContext?.Request.Headers[SessionGuard.Header].ToString();
                if (SessionGuard.Refusal(session, caller) is null)
                    Volatile.Write(ref listed, 1);
                return result;
            })
            .AddCallToolFilter(next => async (request, ct) =>
            {
                if (Volatile.Read(ref listed) == 0)
                    await request.Server.SendNotificationAsync(NotificationMethods.ToolListChangedNotification, cancellationToken: ct);
                return await next(request, ct);
            }));
    }
}
