using System;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HexIDE.AIChat.Views;
using HexIDE.Automation;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.IDE;

namespace HexIDE.Integration.Tests.Automation;

/// <summary>
/// A security prompt's answer, and a security grant's widening, are the person's: no automation verb gives either, in
/// any build, while the tools that only look still see them (#6996).
/// </summary>
public class SecurityPromptRefusalTests
{
    private static Window Show(Control content, object? context = null)
    {
        var window = new Window { Title = "Prompt", Content = content, Width = 400, Height = 300 };
        if (context is not null)
            window.DataContext = context;
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    // The stand-ins write their commands out as [RelayCommand] would, a property named for the method with "Command"
    // after: ProviderTestSort compiles this project without its source generators.
    private sealed class ConsentViewModel : ObservableObject, ISecurityPrompt
    {
        public ConsentViewModel() => AllowCommand = new RelayCommand(Allow);

        public int Allowed { get; private set; }

        public IRelayCommand AllowCommand { get; }

        private void Allow() => Allowed++;
    }

    [AvaloniaTheory]
    [InlineData("invoke", null)]
    [InlineData("click", null)]
    [InlineData("invoke_command", "AllowCommand")]
    [InlineData("invoke_command", "Command")]
    [InlineData("close", null)]
    public void No_verb_answers_a_marked_dialog(string action, string? value)
    {
        var consent = new ConsentViewModel();
        var allow = new Button { Content = "Allow", Command = consent.AllowCommand };
        var window = Show(allow, consent);
        try
        {
            var outcome = UiAutomationDriver.Interact(allow, action, value);

            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Contain("is in the security prompt 'Prompt'").And.Contain(OpenDialogs.SecurityPromptNote);
            consent.Allowed.Should().Be(0);
            window.IsVisible.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    // Read off the UI thread, every property of a control throws: the one way the test host has to make the guard's read
    // fail. invoke_command acts on the view model, so no visibility check refuses it first.
    [AvaloniaFact]
    public async Task A_guard_that_cannot_read_the_control_refuses_rather_than_acting()
    {
        var consent = new ConsentViewModel();
        var allow = new Button { Content = "Allow", Command = consent.AllowCommand };
        var window = Show(allow, consent);
        try
        {
            var outcome = await Task.Run(() => UiAutomationDriver.Interact(allow, "invoke_command", "AllowCommand"));

            outcome.Success.Should().BeFalse();
            outcome.Error.Should().Contain("answers a security prompt or widens a security grant could not be read")
                .And.Contain("so it was refused and nothing was done");
            consent.Allowed.Should().Be(0);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Keys_aimed_at_a_marked_dialog_are_refused_too()
    {
        var consent = new ConsentViewModel();
        var allow = new Button { Content = "Allow", Command = consent.AllowCommand };
        var window = Show(allow, consent);
        try
        {
            allow.Focus();
            Dispatcher.UIThread.RunJobs();

            UiAutomationDriver.PressKey(window, "Enter", null).Error.Should().Contain(OpenDialogs.SecurityPromptNote);
            UiAutomationDriver.TypeText(allow, "y").Error.Should().Contain(OpenDialogs.SecurityPromptNote);
            consent.Allowed.Should().Be(0);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Run_s_code_trust_message_box_is_refused_as_well_as_described()
    {
        var box = new HexIDE.Dialogs.MessageBox
        {
            Text = "Code that came from the internet or another computer is about to run.",
            Buttons = MessageBoxButtons.YesNo,
            IsSecurityPrompt = true,
        };
        var window = Show(box);
        try
        {
            var yes = box.GetVisualDescendants().OfType<Button>().First();

            UiAutomationDriver.Interact(yes, "invoke", null).Error.Should().Contain(OpenDialogs.SecurityPromptNote);
            window.IsVisible.Should().BeTrue();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void An_unmarked_dialog_is_answered_as_before()
    {
        var plain = new PlainViewModel();
        var ok = new Button { Content = "OK", Command = plain.OkCommand };
        var window = Show(ok, plain);
        try
        {
            UiAutomationDriver.Interact(ok, "invoke", null).Success.Should().BeTrue();
            plain.Pressed.Should().Be(1);
        }
        finally { window.Close(); }
    }

    private sealed class PlainViewModel : ObservableObject
    {
        public PlainViewModel() => OkCommand = new RelayCommand(Ok);

        public int Pressed { get; private set; }

        public IRelayCommand OkCommand { get; }

        private void Ok() => Pressed++;
    }

    [AvaloniaFact]
    public void An_approval_card_in_AI_Chat_is_a_prompt_and_an_ordinary_message_is_not()
    {
        var card = new ChatMessageViewModel("assistant", "Allow apply_edit on Form1.frm?", isApproval: true);
        var approve = new Button { Content = "Approve" };
        var window = Show(new StackPanel { Children = { new TextBlock { Text = "Chat" }, new Border { DataContext = card, Child = approve } } });
        try
        {
            ((ISecurityPrompt)card).IsSecurityPrompt.Should().BeTrue();
            ((ISecurityPrompt)new ChatMessageViewModel("assistant", "Hello")).IsSecurityPrompt.Should().BeFalse();
            UiAutomationDriver.Interact(approve, "invoke", null).Error.Should().Contain("is in a security prompt");
        }
        finally { window.Close(); }
    }

    // --- grants

    [AvaloniaFact]
    public void A_grant_s_box_is_never_ticked_by_automation_but_may_be_unticked()
    {
        var box = new CheckBox { Content = "Start automation", IsChecked = false };
        AutomationGuard.SetIsSecurityGrant(box, true);
        var window = Show(box);
        try
        {
            foreach (var action in new[] { "toggle", "click", "invoke", "double_click" })
            {
                UiAutomationDriver.Interact(box, action, null).Error.Should().Contain("widens a security grant", action);
                box.IsChecked.Should().BeFalse(action);
            }
            UiAutomationDriver.PressKey(box, "Space", null).Error.Should().Contain("widens a security grant");

            box.IsChecked = true;
            UiAutomationDriver.Interact(box, "toggle", null).Success.Should().BeTrue();
            box.IsChecked.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_grant_s_choice_is_never_changed_but_its_list_may_be_opened()
    {
        var choice = new ComboBox { ItemsSource = new[] { "Off", "Ask before every call", "On" }, SelectedIndex = 0 };
        AutomationGuard.SetIsSecurityGrant(choice, true);
        var window = Show(choice);
        try
        {
            UiAutomationDriver.Interact(choice, "select", "On").Error.Should().Contain("widens a security grant");
            UiAutomationDriver.Interact(choice, "set_value", "On").Error.Should().Contain("widens a security grant");
            choice.SelectedIndex.Should().Be(0);
            UiAutomationDriver.Interact(choice, "expand", null).Success.Should().BeTrue();
        }
        finally { choice.IsDropDownOpen = false; window.Close(); }
    }

    private sealed class AddinRowViewModel : ObservableObject
    {
        public AddinRowViewModel() => ToggleEnabledCommand = new RelayCommand(ToggleEnabled);

        public bool IsAddinEnabled { get; set; }
        private bool WouldEnable => !IsAddinEnabled;

        public IRelayCommand ToggleEnabledCommand { get; }

        [SecurityGrant(WidensWhen = nameof(WouldEnable))]
        private void ToggleEnabled() => IsAddinEnabled = !IsAddinEnabled;
    }

    [AvaloniaFact]
    public void A_command_that_grants_is_refused_while_it_would_widen_and_allowed_when_it_narrows()
    {
        var row = new AddinRowViewModel();
        var toggle = new Button { Content = "Enable", Command = row.ToggleEnabledCommand, DataContext = row };
        AutomationGuard.SetIsSecurityGrant(toggle, true);
        var window = Show(toggle);
        try
        {
            UiAutomationDriver.Interact(toggle, "invoke", null).Error.Should().Contain("widens a security grant");
            UiAutomationDriver.Interact(toggle, "invoke_command", "ToggleEnabledCommand").Error.Should().Contain("widens");
            UiAutomationDriver.Interact(toggle, "invoke_command", "Command").Error.Should().Contain("widens");
            row.IsAddinEnabled.Should().BeFalse();

            row.IsAddinEnabled = true;
            UiAutomationDriver.Interact(toggle, "invoke", null).Success.Should().BeTrue();
            row.IsAddinEnabled.Should().BeFalse();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Start_Automation_is_never_turned_on_through_its_view_model_but_may_be_turned_off()
    {
        var page = new EnvironmentGeneralPageViewModel(Substitute.For<ISettingsService>());
        var holder = new Border { DataContext = page };
        var window = Show(holder);
        try
        {
            UiAutomationDriver.Interact(holder, "set_property", "StartAutomation=true").Error
                .Should().Contain("Setting 'StartAutomation' on EnvironmentGeneralPageViewModel to true widens");
            page.StartAutomation.Should().BeFalse();

            page.StartAutomation = true;
            UiAutomationDriver.Interact(holder, "set_property", "StartAutomation=false").Success.Should().BeTrue();
            page.StartAutomation.Should().BeFalse();
        }
        finally { window.Close(); }
    }
}
