namespace HexIDE.Tests.Infrastructure;

public class DirectoryCleanupTests
{
    [Fact]
    public void DeleteWhenReleased_retries_until_the_delete_succeeds()
    {
        const string directory = "workspace";
        var attempts = new List<string>();
        var waits = new List<TimeSpan>();

        DirectoryCleanup.DeleteWhenReleased(directory, path =>
        {
            attempts.Add(path);
            if (attempts.Count <= 2)
                throw new IOException();
        }, waits.Add);

        attempts.Should().Equal(directory, directory, directory);
        waits.Should().Equal(TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250));
    }

    [Fact]
    public void DeleteWhenReleased_gives_up_after_forty_attempts()
    {
        var attempts = 0;
        var waits = 0;
        var cleanup = () => DirectoryCleanup.DeleteWhenReleased("workspace", _ =>
        {
            attempts++;
            throw new UnauthorizedAccessException();
        }, _ => waits++);

        cleanup.Should().NotThrow();
        attempts.Should().Be(40);
        waits.Should().Be(40);
    }

    [Fact]
    public void DeleteWhenReleased_propagates_an_unexpected_exception_on_the_first_attempt()
    {
        var attempts = 0;
        var waits = 0;
        var error = new InvalidOperationException();
        var cleanup = () => DirectoryCleanup.DeleteWhenReleased("workspace", _ =>
        {
            attempts++;
            throw error;
        }, _ => waits++);

        cleanup.Should().Throw<InvalidOperationException>().Which.Should().BeSameAs(error);
        attempts.Should().Be(1);
        waits.Should().Be(0);
    }
}
