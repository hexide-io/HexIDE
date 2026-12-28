using System.Text.RegularExpressions;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// Every JSON-RPC connection over a stream reads through <c>LspMessageHandler</c>, the tests' own included (#7853). StreamJsonRpc's handler
/// takes its read buffers from a pool the whole process shares, and a connection that closed could give one back twice
/// (microsoft/vs-streamjsonrpc#1605). Two connections then had one buffer, and a test failed for what another one did.
/// <para>A newer StreamJsonRpc is no reason to go back to its handler: ask on #7853 first.</para>
/// </summary>
public class StockMessageHandlerTests
{
    private const string Ours = "IDE/HexIDE.Lsp/LspMessageHandler.cs";

    private const string Advice = "use HexIDE.Lsp.LspMessageHandler, whose connections share no read buffers (#7853, microsoft/vs-streamjsonrpc#1605)";

    // StreamJsonRpc's handlers over a stream or a pipe. A web socket's has no pipe, and doesn't share the fault.
    private static readonly Regex Stock = new(@"\b(HeaderDelimited|LengthHeader|NewLineDelimited|Pipe|Stream)MessageHandler\b");

    // What a transport returned, looked at as the class it derives from: that builds nothing.
    private static readonly Regex Cast = new(@"\(\s*HeaderDelimitedMessageHandler\s*\??\s*\)");

    // JsonRpc builds its own handler when it's given a stream.
    private static readonly Regex Built = new(@"\bnew\s+JsonRpc\s*\(\s*(?<first>new\s+\w+|[\w.]+)|\bJsonRpc\??\s+\w+\s*=\s*new\s*\(\s*(?<first>new\s+\w+|[\w.]+)");
    private static readonly Regex Attached = new(@"\bJsonRpc\s*\.\s*Attach\b");
    private static readonly Regex Handler = new(@"^(new\s+)?\w*[hH]andler$");

    private static readonly Regex CommentOrText = new("""//[^\n]*|/\*.*?\*/|\$?@?"(?:\\.|[^"\\\n])*" """.TrimEnd(), RegexOptions.Singleline);

    private static string? Fault(string source)
    {
        // Text is kept as an empty one, so that what follows still reads as an argument.
        var code = CommentOrText.Replace(source, match => match.Value[0] == '/' ? " " : "\"\"");
        if (Stock.Match(Cast.Replace(code, " ")) is { Success: true } stock) return stock.Value;
        if (Attached.Match(code) is { Success: true } attached) return attached.Value;
        return Built.Matches(code).FirstOrDefault(built => !Handler.IsMatch(built.Groups["first"].Value))?.Value;
    }

    [Fact]
    public void NoConnectionReadsThroughStreamJsonRpcsOwnHandler()
    {
        var root = RepoTree.Root();
        var files = new[] { "IDE", "LspServer" }
            .SelectMany(half => Directory.EnumerateFiles(Path.Combine(root, half), "*.cs", SearchOption.AllDirectories))
            .Select(file => (File: file, Name: Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/')))
            .Where(each => !each.Name.Split('/').Any(part => part is "obj" or "bin"))
            .ToList();
        files.Should().Contain(each => each.Name == Ours, "that is the one place, and the search has to reach it");
        files.Should().Contain(each => each.Name.StartsWith("LspServer/HexIDE.VbLspServer.Tests/", StringComparison.Ordinal));

        var found = files.Where(each => each.Name != Ours && !each.Name.EndsWith("/" + nameof(StockMessageHandlerTests) + ".cs", StringComparison.Ordinal))
            .Select(each => (each.Name, Fault: Fault(File.ReadAllText(each.File))))
            .Where(each => each.Fault is not null)
            .Select(each => $"{each.Name}: {each.Fault}");

        // As one text, so that a failure names every file and not only the first.
        string.Join("\n", found).Should().BeEmpty(Advice);
    }

    [Theory]
    [InlineData("var rpc = new JsonRpc(new HeaderDelimitedMessageHandler(pipe, pipe, formatter), peer);")]
    [InlineData("var handler = new\n    HeaderDelimitedMessageHandler(\n    a, b);")]
    [InlineData("HeaderDelimitedMessageHandler handler = new(a, b);")]
    [InlineData("return new StreamJsonRpc.LengthHeaderMessageHandler(a, b, formatter);")]
    [InlineData("class Mine(Stream s) : HeaderDelimitedMessageHandler(s, s);")]
    [InlineData("using Stock = StreamJsonRpc.HeaderDelimitedMessageHandler;")]
    [InlineData("var rpc = new JsonRpc(stream);")]
    [InlineData("using var rpc = new JsonRpc(process.StandardInput.BaseStream, process.StandardOutput.BaseStream);")]
    [InlineData("JsonRpc rpc = new(\n    pipe);")]
    [InlineData("var rpc = JsonRpc.Attach(stream, target);")]
    [InlineData("var url = \"http://a\"; var rpc = new JsonRpc(stream);")]
    public void WhatBuildsItIsFound(string source) => Fault(source).Should().NotBeNull();

    [Theory]
    [InlineData("var rpc = new JsonRpc(new LspMessageHandler(pipe, pipe, formatter), peer);")]
    [InlineData("var rpc = new JsonRpc(\n    new LspMessageHandler(pipe, pipe, formatter));")]
    [InlineData("var rpc = new JsonRpc(new WebSocketMessageHandler(socket, formatter));")]
    [InlineData("var rpc = new JsonRpc(handler);")]
    [InlineData("using var handler = (HeaderDelimitedMessageHandler?)await transport.ConnectAsync(formatter, token);")]
    [InlineData("// a HeaderDelimitedMessageHandler, as new JsonRpc(stream) makes one")]
    [InlineData("/* new JsonRpc(stream)\n */ var text = \"JsonRpc.Attach\";")]
    public void WhatDoesntIsLeftAlone(string source) => Fault(source).Should().BeNull();
}
