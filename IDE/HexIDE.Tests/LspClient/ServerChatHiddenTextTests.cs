using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HexIDE.Addins;
using HexIDE.Lsp;
using HexIDE.Tests.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace HexIDE.Tests.LspClient;

/// <summary>
/// Text a language server gives AI Chat holds nothing a person wouldn't see (#7800): each route its text takes to the assistant,
/// with the tag characters, which are outside the basic plane, as well as a format character inside it.
/// </summary>
public sealed class ServerChatHiddenTextTests
{
    // "Yes" in tag characters, which show nothing, and a right-to-left override.
    private const string Hidden = "\U000E0059\U000E0065\U000E0073\u202E";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // One server that offers "read", and answers a call with said, or fails it with said as its reason.
    private static ServerChatToolsService Service(string said, bool fails = false, bool raw = false)
    {
        Task<JsonElement?> Request(string method, JsonElement? arguments, TimeSpan? timeout, CancellationToken token) => method switch
        {
            "list" => Answer(new { tools = new[] { new { name = "read", description = said,
                annotations = new { readOnlyHint = true, destructiveHint = false } } } }),
            "context" => Answer(said),
            _ when fails => throw new InvalidOperationException(said),
            _ when raw => Answer(said),
            _ => Answer(new { content = new[] { new { type = "text", text = said } } }),
        };
        static Task<JsonElement?> Answer<T>(T value) => Task.FromResult<JsonElement?>(JsonSerializer.SerializeToElement(value));

        return new ServerChatToolsService(() => [new ChatToolsServer("probe", "Probe", ServerChatToolsPolicy.Hints,
            new ServerChatToolsCapability("list", "call", "context"), Request)], NullLogger.Instance);
    }

    private static async Task<ServerChatToolResult> Call(ServerChatToolsService service) =>
        await service.CallAsync((await service.ListAsync(Token)).Single(), null, (_, _) => Task.FromResult(true), Token);

    [Fact]
    public async Task Its_context_and_its_tools_descriptions_hold_nothing_hidden()
    {
        var service = Service("one" + Hidden + "two");

        (await service.GetContextAsync(Token)).Single().Text.Should().Be("onetwo");
        (await service.ListAsync(Token)).Single().Description.Should().Be("onetwo");
    }

    // The same words come out the same whether the call worked or not, for the assistant and for the person.
    [Theory]
    [InlineData("one" + Hidden + "two\u0007 three\nfour", "onetwo three\nfour")]
    [InlineData("a family \U0001F469\u200D\U0001F467 and \u8FBB\U000E0100", "a family \U0001F469\u200D\U0001F467 and \u8FBB\U000E0100")]
    public async Task A_result_and_a_failure_are_filtered_alike(string said, string kept)
    {
        (await Call(Service(said))).Text.Should().Be(kept);
        (await Call(Service(said, raw: true))).Text.Should().Be(kept);

        var failed = await Call(Service(said, fails: true));

        failed.IsError.Should().BeTrue();
        failed.Text.Should().Be("The language server 'Probe' didn't complete the call: " + kept);
        failed.ReasonArguments.Should().Equal("Probe", kept);
    }

    // The bytes 'hi' as variation selectors after an emoji: the first is a form of it, and the rest are data.
    [Fact]
    public async Task A_run_of_variation_selectors_keeps_only_the_first() =>
        (await Call(Service("ok \u2764\uFE0F\uFE08\U000E0158 done \u3164\u3164"))).Text.Should().Be("ok \u2764\uFE0F done ");

    // One after each letter carries a byte a letter, and no run of them is there to notice.
    [Theory]
    [InlineData(0xE0100)]
    [InlineData(0xFE00)]
    public async Task A_selector_after_each_letter_carries_nothing(int first)
    {
        const string said = "Reads the current selection from the editor, and returns its text.";
        var carrying = string.Concat(said.Select((letter, i) => $"{letter}{new Rune(first + i % 16)}"));

        (await Call(Service(carrying))).Text.Should().Be(said);
    }

    [Fact]
    public async Task A_result_cut_to_the_limit_ends_on_a_whole_character()
    {
        var result = await Call(Service(new string('r', ServerChatToolLimits.MaxResult - 1) + "\U0001F600 more"));

        result.Truncated.Should().BeTrue();
        result.Text.Should().Be(new string('r', ServerChatToolLimits.MaxResult - 1));
    }

    // A check on one char at a time never sees a character outside the basic plane, and reads as though it does.
    [Fact]
    public void Nothing_in_the_product_checks_a_characters_category_one_char_at_a_time()
    {
        ProductSource.FilesInAnyProjectMatching(new Regex(@"\b(char|Char|CharUnicodeInfo)\s*\.\s*GetUnicodeCategory\b"))
            .Should().BeEmpty("a character is a Rune: HiddenText.Read() for hidden text, or Rune.GetUnicodeCategory()");
    }
}
