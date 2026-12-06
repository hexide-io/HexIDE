using System;
using Avalonia;
using Avalonia.Threading;
using HexIDE.Addins;
using HexIDE.Runtime.Components;

namespace HexIDE.Integration.Tests.Addins;

/// <summary>
/// Who may register what draws the designer's controls, and what a registration may take out (#5591). Whatever draws is given
/// a place in the designer's tree, so this is deny by default. Each test reads what the service then holds, not only what
/// the call returned.
/// </summary>
public class RegisterDesignerPicturesTests
{
    private static AddinOrigin Owner(string id) => new(id, "Owner " + id) { IsComposed = true };

    private static RegistrationGrant Grant(string id, bool pictures) => new(id, Composed: true) { DesignerPictures = pictures };

    private static AddinDesignerPictureService Service(object scope, params RegistrationGrant[] grants) =>
        new() { Scope = scope, Grants = grants };

    private sealed class Nothing : IDesignerPictures
    {
        public DesignerPicture Draw(ComponentInstance instance, DesignerDrawRequest request) => throw new NotSupportedException();
    }

    private static Func<IDesignerDrawingSurface, IDesignerPictures> Drawer() => _ => new Nothing();

    [AvaloniaFact]
    public void An_owner_whose_grant_doesnt_say_so_or_with_no_grant_is_refused()
    {
        var scope = new object();
        var service = Service(scope, Grant("themes-only", pictures: false));

        FluentActions.Invoking(() => service.Register(Drawer(), Owner("themes-only")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner themes-only isn't one HexIDE lets draw*");
        FluentActions.Invoking(() => service.Register(Drawer(), Owner("stranger")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner stranger isn't one HexIDE lets draw*");

        AddinDesignerPictureService.For(scope).Should().BeNull();
    }

    [AvaloniaFact]
    public void A_granted_owner_draws_until_its_registration_is_disposed()
    {
        var scope = new object();
        var drawer = Drawer();
        var registration = Service(scope, Grant("a", pictures: true)).Register(drawer, Owner("a"));

        AddinDesignerPictureService.For(scope).Should().BeSameAs(drawer);
        registration.Dispose();
        AddinDesignerPictureService.For(scope).Should().BeNull();
    }

    [AvaloniaFact]
    public void A_second_drawer_is_refused_naming_both_owners_and_the_first_stands()
    {
        var scope = new object();
        var service = Service(scope, Grant("a", pictures: true), Grant("b", pictures: true));
        var first = Drawer();
        using var held = service.Register(first, Owner("a"));

        FluentActions.Invoking(() => service.Register(Drawer(), Owner("b")))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner b can't draw*Owner a (a) draws them already.");

        AddinDesignerPictureService.For(scope).Should().BeSameAs(first);
    }

    [AvaloniaFact]
    public void A_registration_disposed_again_never_takes_out_a_later_one()
    {
        var scope = new object();
        var service = Service(scope, Grant("a", pictures: true), Grant("b", pictures: true));
        var earlier = service.Register(Drawer(), Owner("a"));
        earlier.Dispose();
        var later = Drawer();
        using var current = service.Register(later, Owner("b"));

        earlier.Dispose();

        AddinDesignerPictureService.For(scope).Should().BeSameAs(later);
    }

    [AvaloniaFact]
    public void Disposing_off_the_UI_thread_returns_and_withdraws_the_drawer_before_the_clear_runs()
    {
        var scope = new object();
        var drawer = Drawer();
        using var registration = Service(scope, Grant("a", pictures: true)).Register(drawer, Owner("a"));

        DisposeWhileTheUIThreadWaits(registration);

        AddinDesignerPictureService.For(scope).Should().BeNull();
    }

    [AvaloniaFact]
    public void A_new_drawer_can_register_before_the_disposed_ones_posted_clear_runs()
    {
        var scope = new object();
        var service = Service(scope, Grant("a", pictures: true), Grant("b", pictures: true));
        using var earlier = service.Register(Drawer(), Owner("a"));

        DisposeWhileTheUIThreadWaits(earlier);
        var later = Drawer();
        using var current = service.Register(later, Owner("b"));

        Dispatcher.UIThread.RunJobs();
        AddinDesignerPictureService.For(scope).Should().BeSameAs(later);
    }

    private static void DisposeWhileTheUIThreadWaits(IDisposable registration)
    {
        var finished = Task.Run(registration.Dispose).Wait(TimeSpan.FromSeconds(5));
        if (!finished)
            Dispatcher.UIThread.RunJobs(); // Release the worker even when the regression blocks it.
        finished.Should().BeTrue("disposing the registration should only post to the UI thread");
    }

    [AvaloniaFact]
    public void The_IDEs_own_host_refuses_it_with_no_owner_to_check()
    {
        var host = new HexIdeHost(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService());

        FluentActions.Invoking(() => host.RegisterDesignerPictures(Drawer()))
            .Should().Throw<InvalidOperationException>().WithMessage("*only through the host an add-in is given.");
    }

    // The provider's own path: an add-in's owned host passes its origin to the IDE's host, which checks it.
    [AvaloniaFact]
    public void An_add_ins_owned_host_registers_under_its_own_origin()
    {
        var scope = new object();
        var ide = new HexIdeHost(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!,
            null!, new AddinResourceService(), new AddinLanguagePackService(), new AddinLanguageEditingService())
        {
            DesignerPictures = Service(scope, Grant("granted", pictures: true)),
        };
        var drawer = Drawer();

        FluentActions.Invoking(() => new AddinOwnedHost(ide, null!, Owner("other")).RegisterDesignerPictures(Drawer()))
            .Should().Throw<InvalidOperationException>().WithMessage("Owner other isn't one HexIDE lets draw*");
        AddinDesignerPictureService.For(scope).Should().BeNull();

        using var registration = new AddinOwnedHost(ide, null!, Owner("granted")).RegisterDesignerPictures(drawer);
        AddinDesignerPictureService.For(scope).Should().BeSameAs(drawer);
    }

    [AvaloniaFact]
    public void Each_application_holds_its_own_drawer_and_the_providers_is_the_test_apps()
    {
        // TestApp registers the provider as the IDE does, so its drawer is the application's, and a scope of a test's own
        // holds nothing.
        AddinDesignerPictureService.For(Application.Current)!.Invoke(new Surface()).Should().BeOfType<InProcessDesignerPictures>();
        AddinDesignerPictureService.For(new object()).Should().BeNull();
    }

    private sealed class Surface : IDesignerDrawingSurface
    {
        public void Attach(object visual) { }
        public void Detach(object visual) { }
        public void UpdateLayout() { }
    }
}
