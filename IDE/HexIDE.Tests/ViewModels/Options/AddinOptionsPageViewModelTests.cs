using System;
using HexIDE.Forms.ViewModels.Options;

namespace HexIDE.Tests.ViewModels.Options;

public class AddinOptionsPageViewModelTests
{
    private readonly IAddinRegistry _registry = Substitute.For<IAddinRegistry>();
    private static readonly AddinInfo Info = new("/addins/X.dll", "AI Chat", "Chatbot", "1.0.0", "HexIDE Team");

    [Fact]
    public void Header_PopulatedFromAddinInfo()
    {
        _registry.GetStatus(Info.AssemblyPath).Returns(AddinStatus.Loaded);

        var sut = new AddinOptionsPageViewModel(_registry, Info);

        sut.Title.Should().Be("AI Chat");
        sut.Description.Should().Be("Chatbot");
        sut.Version.Should().Be("1.0.0");
        sut.Author.Should().Be("HexIDE Team");
        sut.StatusText.Should().Be("Loaded");
        sut.IsAddinEnabled.Should().BeTrue();
        sut.ToggleLabel.Should().Be("Deactivate");
        sut.RestartNoteVisible.Should().BeFalse();
        sut.TakenOutNoteVisible.Should().BeFalse();
    }

    [Fact]
    public void EmptyMetadata_FallsBackToPlaceholders()
    {
        _registry.GetStatus(Arg.Any<string>()).Returns(AddinStatus.Loaded);

        var sut = new AddinOptionsPageViewModel(_registry, new AddinInfo("/x.dll", "", "", "", ""));

        sut.Title.Should().Be("(unnamed add-in)");
        sut.Description.Should().Be("(no description provided)");
        sut.Version.Should().Be("—");
        sut.Author.Should().Be("—");
    }

    // Disabling takes out what the add-in registered at once; only its code waits for HexIDE to close (#5661).
    [Fact]
    public void Toggle_FromEnabled_Deactivates_AndSaysWhatIsTakenOutNow()
    {
        _registry.GetStatus(Info.AssemblyPath).Returns(AddinStatus.Loaded);
        var sut = new AddinOptionsPageViewModel(_registry, Info);

        sut.ToggleEnabledCommand.Execute(null);

        _registry.Received(1).SetEnabled(Info.AssemblyPath, false);
        sut.TakenOutNoteVisible.Should().BeTrue();
        sut.RestartNoteVisible.Should().BeFalse();
    }

    // Only code that ran registered anything to take out. Disabling a row that failed, was refused or never asked changes
    // the next start and nothing now, so it keeps the restart note.
    [Theory]
    [InlineData(AddinStatus.Error)]
    [InlineData(AddinStatus.Incompatible)]
    [InlineData(AddinStatus.Untrusted)]
    [InlineData(AddinStatus.AwaitingConsent)]
    [InlineData(AddinStatus.ConsentDenied)]
    public void Deactivating_an_add_in_that_never_ran_says_it_takes_effect_at_the_next_restart(AddinStatus status)
    {
        _registry.GetStatus(Info.AssemblyPath).Returns(status);
        var sut = new AddinOptionsPageViewModel(_registry, Info);

        sut.ToggleEnabledCommand.Execute(null);

        _registry.Received(1).SetEnabled(Info.AssemblyPath, false);
        sut.RestartNoteVisible.Should().BeTrue();
        sut.TakenOutNoteVisible.Should().BeFalse();
    }

    [Fact]
    public void Deactivating_a_developer_build_that_ran_says_what_is_taken_out_now()
    {
        _registry.GetStatus(Info.AssemblyPath).Returns(AddinStatus.DeveloperUnsigned);
        var sut = new AddinOptionsPageViewModel(_registry, Info);

        sut.ToggleEnabledCommand.Execute(null);

        sut.TakenOutNoteVisible.Should().BeTrue();
        sut.RestartNoteVisible.Should().BeFalse();
    }

    [Fact]
    public void Toggle_FromDisabled_Activates_AndSaysItTakesEffectAtTheNextRestart()
    {
        _registry.GetStatus(Info.AssemblyPath).Returns(AddinStatus.Disabled);
        var sut = new AddinOptionsPageViewModel(_registry, Info);

        sut.ToggleEnabledCommand.Execute(null);

        _registry.Received(1).SetEnabled(Info.AssemblyPath, true);
        sut.RestartNoteVisible.Should().BeTrue();
        sut.TakenOutNoteVisible.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Deactivate_asks_first_with_the_add_in_s_id_and_goes_ahead_only_on_yes(bool answer, bool deactivated)
    {
        _registry.GetStatus(Identified.AssemblyPath).Returns(AddinStatus.Loaded);
        var asked = new List<string>();
        var sut = new AddinOptionsPageViewModel(_registry, Identified, confirmWithdrawal: id => { asked.Add(id); return Task.FromResult(answer); });

        await sut.ToggleEnabledCommand.ExecuteAsync(null);

        asked.Should().Equal("the-addin");
        _registry.Received(deactivated ? 1 : 0).SetEnabled(Identified.AssemblyPath, false);
        sut.TakenOutNoteVisible.Should().Be(deactivated);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Revoking_consent_asks_first_and_goes_ahead_only_on_yes(bool answer, bool revoked)
    {
        _registry.GetStatus(Identified.AssemblyPath).Returns(AddinStatus.Loaded);
        var sut = new AddinOptionsPageViewModel(_registry, Identified, confirmWithdrawal: _ => Task.FromResult(answer));

        await sut.RevokeConsentCommand.ExecuteAsync(null);

        _registry.Received(revoked ? 1 : 0).RevokeConsent("the-hash");
        sut.ConsentRevoked.Should().Be(revoked);
    }

    [Fact]
    public async Task Activating_asks_nothing()
    {
        _registry.GetStatus(Identified.AssemblyPath).Returns(AddinStatus.Disabled);
        var asked = false;
        var sut = new AddinOptionsPageViewModel(_registry, Identified, confirmWithdrawal: _ => { asked = true; return Task.FromResult(false); });

        await sut.ToggleEnabledCommand.ExecuteAsync(null);

        asked.Should().BeFalse();
        _registry.Received(1).SetEnabled(Identified.AssemblyPath, true);
    }

    private static readonly AddinInfo Identified =
        new("/addins/Y.dll", "Provider", "Reads forms", "1.0.0", "Someone", Id: "the-addin", ManifestHash: "the-hash");

    [Fact]
    public void Toggle_FromDisabled_Activates()
    {
        _registry.GetStatus(Info.AssemblyPath).Returns(AddinStatus.Disabled);
        var sut = new AddinOptionsPageViewModel(_registry, Info);

        sut.IsAddinEnabled.Should().BeFalse();
        sut.ToggleLabel.Should().Be("Activate");

        sut.ToggleEnabledCommand.Execute(null);

        _registry.Received(1).SetEnabled(Info.AssemblyPath, true);
    }

    // ── Contributed content (Phase 5) ───────────────────────────

    [Fact]
    public void ContributedFactory_BecomesContributedContent()
    {
        _registry.GetStatus(Info.AssemblyPath).Returns(AddinStatus.Loaded);
        object control = new();

        var sut = new AddinOptionsPageViewModel(_registry, Info, () => control);

        sut.HasContributedContent.Should().BeTrue();
        sut.ContributedContent.Should().BeSameAs(control);
    }

    [Fact]
    public void NoFactory_HasNoContributedContent()
    {
        _registry.GetStatus(Info.AssemblyPath).Returns(AddinStatus.Loaded);

        var sut = new AddinOptionsPageViewModel(_registry, Info);

        sut.HasContributedContent.Should().BeFalse();
        sut.ContributedContent.Should().BeNull();
    }

    [Fact]
    public void ThrowingFactory_IsIsolated_NoCrash()
    {
        _registry.GetStatus(Info.AssemblyPath).Returns(AddinStatus.Loaded);

        var sut = new AddinOptionsPageViewModel(_registry, Info, () => throw new InvalidOperationException("boom"));

        sut.HasContributedContent.Should().BeFalse();
    }

    // Taking a running add-in out from its open page drops its own control, so none of it stays usable beside the note
    // saying it's gone (#6049).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Taking_out_a_running_add_in_drops_its_contributed_control(bool revokeConsent)
    {
        _registry.GetStatus(Arg.Any<string>()).Returns(AddinStatus.Loaded);
        var sut = new AddinOptionsPageViewModel(_registry, Signed(), () => new object());
        var changed = new List<string?>();
        sut.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        (revokeConsent ? sut.RevokeConsentCommand : sut.ToggleEnabledCommand).Execute(null);

        sut.TakenOutNoteVisible.Should().BeTrue();
        sut.ContributedContent.Should().BeNull();
        sut.HasContributedContent.Should().BeFalse();
        changed.Should().Contain(nameof(sut.ContributedContent)).And.Contain(nameof(sut.HasContributedContent));
    }

    // ── Trust / consent (Phase 10) ──────────────────────────────

    private static AddinInfo Signed(string hash = "hash1", string publisher = "Example Ltd") =>
        new("/a", "A", "", "1.0", "Auth", publisher, "com.ex.a", hash);

    [Fact]
    public void Verified_ShowsPublisher_AndAllowed_AndCanRevoke()
    {
        _registry.GetStatus(Arg.Any<string>()).Returns(AddinStatus.Loaded);

        var sut = new AddinOptionsPageViewModel(_registry, Signed());

        sut.Publisher.Should().Be("Verified: Example Ltd");
        sut.ConsentText.Should().Be("Allowed");
        sut.CanRevokeConsent.Should().BeTrue();
    }

    [Fact]
    public void Unsigned_ShowsUnsigned()
    {
        _registry.GetStatus(Arg.Any<string>()).Returns(AddinStatus.DeveloperUnsigned);

        var sut = new AddinOptionsPageViewModel(_registry, Signed(publisher: ""));

        sut.Publisher.Should().Be("Unsigned (developer build)");
        sut.ConsentText.Should().Be("Allowed");
    }

    [Fact]
    public void Blocked_ShowsBlocked()
    {
        _registry.GetStatus(Arg.Any<string>()).Returns(AddinStatus.ConsentDenied);

        var sut = new AddinOptionsPageViewModel(_registry, Signed());

        sut.ConsentText.Should().Be("Blocked");
        sut.CanRevokeConsent.Should().BeTrue();
    }

    [Fact]
    public void RevokeConsent_CallsRegistry_WithManifestHash_AndSaysWhatIsTakenOutNow()
    {
        _registry.GetStatus(Arg.Any<string>()).Returns(AddinStatus.Loaded);
        var sut = new AddinOptionsPageViewModel(_registry, Signed("the-hash"));

        sut.RevokeConsentCommand.Execute(null);

        _registry.Received(1).RevokeConsent("the-hash");
        sut.TakenOutNoteVisible.Should().BeTrue();
        sut.RestartNoteVisible.Should().BeFalse();
    }

    [Fact]
    public void Revoking_a_blocked_decision_says_it_takes_effect_at_the_next_restart()
    {
        _registry.GetStatus(Arg.Any<string>()).Returns(AddinStatus.ConsentDenied);
        var sut = new AddinOptionsPageViewModel(_registry, Signed("the-hash"));

        sut.RevokeConsentCommand.Execute(null);

        _registry.Received(1).RevokeConsent("the-hash");
        sut.RestartNoteVisible.Should().BeTrue("nothing of a blocked add-in ran, so nothing is taken out now");
        sut.TakenOutNoteVisible.Should().BeFalse();
    }

    [Fact]
    public void CanRevokeConsent_FalseWithoutManifestHash()
    {
        _registry.GetStatus(Arg.Any<string>()).Returns(AddinStatus.Loaded);

        var sut = new AddinOptionsPageViewModel(_registry, new AddinInfo("/a", "A", "", "1.0", "Auth"));

        sut.CanRevokeConsent.Should().BeFalse();
    }

    [Fact]
    public void RevokeConsent_HidesButton_AfterClick()
    {
        _registry.GetStatus(Arg.Any<string>()).Returns(AddinStatus.Loaded);
        var sut = new AddinOptionsPageViewModel(_registry, Signed());
        sut.CanRevokeConsent.Should().BeTrue();

        sut.RevokeConsentCommand.Execute(null);

        sut.CanRevokeConsent.Should().BeFalse();
    }
}
