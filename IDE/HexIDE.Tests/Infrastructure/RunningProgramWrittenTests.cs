using HexIDE.IDE;

namespace HexIDE.Tests.Infrastructure;

/// <summary>
/// <see cref="RunningProgram.Written"/> follows whichever program is <see cref="RunningProgram.Current"/> (#5945). A run
/// engine replaces <c>Current</c> as it registers and leaves, and a handler added to <c>Current.Written</c> stayed with the
/// program that was installed when it was added.
/// </summary>
public class RunningProgramWrittenTests
{
    [Fact]
    public void A_handler_hears_the_program_installed_after_it_and_not_the_one_replaced()
    {
        var before = RunningProgram.Current;
        var first = Substitute.For<IRunningProgram>();
        var second = Substitute.For<IRunningProgram>();
        var heard = new List<string>();
        void Hear(string text) => heard.Add(text);
        RunningProgram.Written += Hear;
        try
        {
            RunningProgram.Current = first;
            first.Written += Raise.Event<Action<string>>("one");
            RunningProgram.Current = second;
            first.Written += Raise.Event<Action<string>>("stale");
            second.Written += Raise.Event<Action<string>>("two");

            heard.Should().Equal("one", "two");
        }
        finally
        {
            RunningProgram.Written -= Hear;
            RunningProgram.Current = before;
        }
    }

    [Fact]
    public void Current_refuses_null()
    {
        var act = () => RunningProgram.Current = null!;

        act.Should().Throw<ArgumentNullException>();
    }
}
