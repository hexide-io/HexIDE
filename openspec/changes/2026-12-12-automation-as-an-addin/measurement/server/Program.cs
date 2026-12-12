// Prototype for #3658's transport measurement: one MCP server reachable over a current-user-only pipe or over
// loopback HTTP (stateless, as IdeServer is today), with the same three tools either way. Not product code.
using System.IO.Pipes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

var mode = args.Length > 0 ? args[0] : "--pipe";
var name = args.Length > 1 ? args[1] : "hexide-proto";
var extra = args.Contains("--extra");
var png = args.SkipWhile(a => a != "--png").Skip(1).FirstOrDefault();
var started = DateTime.UtcNow;
var log = (string s) => Console.Error.WriteLine($"[server {Environment.ProcessId} {DateTime.UtcNow:HH:mm:ss.fff}] {s}");

List<McpServerTool> Tools()
{
    var tools = new List<McpServerTool>
    {
        McpServerTool.Create(() => $"pid {Environment.ProcessId}, started {started:O}, extra {extra}",
            new McpServerToolCreateOptions { Name = "proto_pid", Description = "The prototype server's process id and start time." }),
        McpServerTool.Create(() => new CallToolResult
            {
                Content = [png is null
                    ? new TextContentBlock { Text = "no --png given" }
                    : ImageContentBlock.FromBytes(File.ReadAllBytes(png), "image/png")]
            },
            new McpServerToolCreateOptions { Name = "proto_big", Description = "Returns one PNG image, inline, as a snapshot tool would." }),
    };
    tools.Add(McpServerTool.Create(async () => { await Task.Delay(1500); Environment.Exit(3); return "unreachable"; },
        new McpServerToolCreateOptions { Name = "proto_die", Description = "Exits the server 1.5 s into the call, as an IDE crash would." }));
    if (extra)
        tools.Add(McpServerTool.Create(() => "proto_added answered",
            new McpServerToolCreateOptions { Name = "proto_added", Description = "Exists only when the server was started with --extra." }));
    return tools;
}

McpServerOptions Options()
{
    var collection = new McpServerPrimitiveCollection<McpServerTool>();
    foreach (var tool in Tools())
        collection.Add(tool);
    return new McpServerOptions
    {
        ServerInfo = new Implementation { Name = "proto", Version = "1.0" },
        Capabilities = new ServerCapabilities { Tools = new ToolsCapability { ListChanged = true } },
        ToolCollection = collection,
    };
}

// --first: claim the name exclusively (FirstPipeInstance on the first instance). --squat: what a hostile process would
// create: no current-user restriction and, on Windows, a descriptor that lets everyone in.
var first = args.Contains("--first");
var squat = args.Contains("--squat");
NamedPipeServerStream CreatePipe()
{
    var options = PipeOptions.Asynchronous | (squat ? PipeOptions.None : PipeOptions.CurrentUserOnly)
        | (first ? PipeOptions.FirstPipeInstance : PipeOptions.None);
    if (squat && OperatingSystem.IsWindows())
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new System.Security.Principal.SecurityIdentifier(
            System.Security.Principal.WellKnownSidType.WorldSid, null), PipeAccessRights.FullControl,
            System.Security.AccessControl.AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, options, 0, 0, security);
    }
    return new NamedPipeServerStream(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
        PipeTransmissionMode.Byte, options);
}

if (mode == "--pipe")
{
    log($"pipe mode on '{name}', extra {extra}");
    while (true)
    {
        NamedPipeServerStream pipe;
        try { pipe = CreatePipe(); }
        catch (Exception e)
        {
            log($"could not create pipe '{name}': {e.GetType().Name}: {e.Message}");
            Environment.Exit(4);
            return;
        }
        first = false;
        if (args.Contains("--print-acl") && OperatingSystem.IsWindows())
        {
            log("SDDL " + System.IO.Pipes.PipesAclExtensions.GetAccessControl(pipe)
                .GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.All));
            return;
        }
        await pipe.WaitForConnectionAsync();
        log("client connected");
        _ = Task.Run(async () =>
        {
            try
            {
                await using var transport = new StreamServerTransport(pipe, pipe, "proto");
                await using var server = McpServer.Create(transport, Options());
                await server.RunAsync();
                log("session ended");
            }
            catch (Exception e)
            {
                log($"session ended: {e.GetType().Name}: {e.Message}");
            }
            finally
            {
                await pipe.DisposeAsync();
            }
        });
    }
}
else
{
    var port = int.Parse(name);
    log($"http mode on 127.0.0.1:{port}, extra {extra}");
    var builder = Microsoft.AspNetCore.Builder.WebApplication.CreateSlimBuilder();
    builder.WebHost.ConfigureKestrel(o => o.ListenLocalhost(port));
    builder.Services.AddMcpServer(o =>
        {
            o.ServerInfo = new Implementation { Name = "proto", Version = "1.0" };
        })
        .WithHttpTransport(o => o.Stateless = true)
        .WithTools(Tools());
    var app = builder.Build();
    app.MapMcp("/mcp");
    await app.RunAsync();
}
