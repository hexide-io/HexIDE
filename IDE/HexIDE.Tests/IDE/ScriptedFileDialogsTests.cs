using HexIDE.IDE;
using HexIDE.Tests.Infrastructure;
using System.Text.RegularExpressions;

namespace HexIDE.Tests.IDE;

/// <summary>
/// The seam that lets automation drive a flow ending in a native file dialog.
/// </summary>
/// <remarks>
/// <b>Single-shot is the property that matters, and it is the one worth a test.</b> A sticky answer would
/// silently redirect the next unrelated save — a script that arms a path and then takes a different branch
/// would leave a live override behind it, and the damage would show up somewhere else entirely. Everything
/// else here is a queue.
/// </remarks>
public class ScriptedFileDialogsTests : IDisposable
{
    public ScriptedFileDialogsTests()
    {
        ScriptedFileDialogs.Clear();
        // A refusal another test left unreported would otherwise be told here.
        ScriptedFileDialogs.TakeUnreportedRefusal();
    }

    // The answers are process-wide, so one left armed is taken by the next test that opens a picker (#3745).
    public void Dispose()
    {
        ScriptedFileDialogs.Clear();
        ScriptedFileDialogs.TakeUnreportedRefusal();
    }

    [Fact]
    public void NothingArmedMeansTheRealDialogIsShown()
    {
        ScriptedFileDialogs.TryTake(out _).Should().BeFalse(
            "the seam must be inert until something arms it, or a shipped-looking build behaves oddly");
    }

    [Fact]
    public void AnArmedAnswerIsSpentByOneDialogAndNoMore()
    {
        ScriptedFileDialogs.AnswerNextWith(@"C:\x\y.jsonl");

        ScriptedFileDialogs.TryTake(out var first).Should().BeTrue();
        first.Should().Be(@"C:\x\y.jsonl");

        ScriptedFileDialogs.TryTake(out _).Should().BeFalse(
            "a standing override would redirect a later save nobody armed it for");
    }

    [Fact]
    public void AnEmptyPathAnswersAsACancelledDialog()
    {
        // A distinct path through every save flow, and the one least likely to have been exercised by
        // hand — so it has to be expressible.
        ScriptedFileDialogs.AnswerNextWith("   ");

        ScriptedFileDialogs.TryTake(out var answer).Should().BeTrue();
        answer.Should().BeNull();
    }

    [Fact]
    public void AnswersAreSpentInTheOrderTheyWereArmed()
    {
        ScriptedFileDialogs.AnswerNextWith("first");
        ScriptedFileDialogs.AnswerNextWith("second");

        ScriptedFileDialogs.Pending.Should().Be(2);
        ScriptedFileDialogs.TryTake(out var a);
        ScriptedFileDialogs.TryTake(out var b);

        a.Should().Be("first");
        b.Should().Be("second");
    }

    [Fact]
    public void ClearingSaysHowMuchWasStillArmed()
    {
        // How a script finds out that a step it believed opened a picker did not. Silence there is how a
        // leftover answer reaches an unrelated dialog.
        ScriptedFileDialogs.AnswerNextWith("one");
        ScriptedFileDialogs.AnswerNextWith("two");

        ScriptedFileDialogs.Clear().Should().Be(2);
        ScriptedFileDialogs.Pending.Should().Be(0);
    }

    [Fact]
    public void ADocumentWithNoFileAndNothingArmedWouldShowThePicker()
    {
        ScriptedFileDialogs.WouldShowPicker(null).Should().BeTrue(
            "that save opens a modal native picker, which stops the automation server answering (#514)");
    }

    [Fact]
    public void ADocumentWithAFileNeverShowsThePicker()
    {
        ScriptedFileDialogs.WouldShowPicker(@"C:\p\Form1.frm").Should().BeFalse();
    }

    [Fact]
    public void AnArmedAnswerMakesTheSaveSafeToAttemptWithoutSpendingIt()
    {
        // An armed cancel counts, because answering the picker as cancelled is how a caller keeps a
        // document without a file while testing that state.
        ScriptedFileDialogs.AnswerNextWith(null);

        ScriptedFileDialogs.WouldShowPicker(null).Should().BeFalse();
        ScriptedFileDialogs.Pending.Should().Be(1, "asking must not spend the answer the save is about to take");
    }

    // ── Whether a save was the armed cancel the tools offer (#755) ─────────────────────────────────────────

    [Fact]
    public void A_save_of_a_document_without_a_file_that_takes_the_armed_cancel_was_cancelled()
    {
        ScriptedFileDialogs.AnswerNextWith(null);
        var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);
        watch.Cancelled.Should().BeFalse("nothing has taken the answer yet");

        ScriptedFileDialogs.TryTake(out _);   // the save's picker

        watch.Cancelled.Should().BeTrue();
    }

    [Fact]
    public void A_save_refused_before_its_picker_was_not_cancelled()
    {
        // A save can stop before it asks for a path, for a document HexIDE cannot reproduce. It takes no answer,
        // so the armed cancel is still waiting, and the save failed for another reason.
        ScriptedFileDialogs.AnswerNextWith(null);
        var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);

        watch.Cancelled.Should().BeFalse();
        ScriptedFileDialogs.Pending.Should().Be(1, "watching must not spend the answer either");
    }

    [Fact]
    public void A_save_answered_with_an_armed_path_was_not_cancelled()
    {
        ScriptedFileDialogs.AnswerNextWith(@"C:\x\Form1.frm");
        var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);

        ScriptedFileDialogs.TryTake(out _);

        watch.Cancelled.Should().BeFalse("an armed path is a save, and a failure after it is a real failure");
    }

    [Fact]
    public void A_document_with_a_file_was_not_cancelled_even_if_a_cancel_was_armed_and_taken()
    {
        // It saves without a picker. A cancel something else takes in the meantime is not its outcome.
        ScriptedFileDialogs.AnswerNextWith(null);
        var watch = ScriptedFileDialogs.WatchForCancel(@"C:\x\Form1.frm");

        ScriptedFileDialogs.TryTake(out _);

        watch.Cancelled.Should().BeFalse();
    }

    [Fact]
    public void With_nothing_armed_a_save_was_not_cancelled()
    {
        var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);

        ScriptedFileDialogs.TryTake(out _).Should().BeFalse();

        watch.Cancelled.Should().BeFalse();
    }

    // ── An answer a save left armed (#810) ──────────────────────────────────────────────────────────────

    [Fact]
    public void A_save_that_opened_no_picker_says_the_answer_armed_before_it_is_still_pending()
    {
        ScriptedFileDialogs.AnswerNextWith(null);
        var watch = ScriptedFileDialogs.WatchForCancel(@"C:\x\Form2.frm");

        watch.StillArmed.Should().Be(" 1 file-dialog answer armed before this call is still pending: this save opened no "
            + "picker, because the document already has a file. The next file dialog to open will take it, whatever it "
            + "is for; if it was armed for this save, clear_file_dialog_answers discards it, with any armed since.");
        ScriptedFileDialogs.Pending.Should().Be(1, "saying so must not spend it");
    }

    [Fact]
    public void A_save_that_stopped_before_its_picker_says_why_the_answers_are_still_pending()
    {
        ScriptedFileDialogs.AnswerNextWith(@"C:\x\Form2.frm");
        ScriptedFileDialogs.AnswerNextWith(null);
        var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);

        watch.StillArmed.Should().Be(" 2 file-dialog answers armed before this call are still pending: this save "
            + "stopped before its picker opened. The next file dialogs to open will take them in turn, whatever they are "
            + "for; if they were armed for this save, clear_file_dialog_answers discards them, with any armed since.");
    }

    [Fact]
    public void A_save_that_took_its_answer_says_nothing_of_the_ones_queued_behind_it()
    {
        // Two armed for two saves: the first save took its own, and the second answer is the next save's.
        ScriptedFileDialogs.AnswerNextWith(@"C:\x\Form2.frm");
        ScriptedFileDialogs.AnswerNextWith(@"C:\x\Form3.frm");
        var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);

        ScriptedFileDialogs.TryTake(out _);

        watch.StillArmed.Should().BeEmpty();
    }

    [Fact]
    public void An_answer_armed_while_the_save_ran_is_not_put_down_to_it()
    {
        var watch = ScriptedFileDialogs.WatchForCancel(@"C:\x\Form2.frm");

        ScriptedFileDialogs.AnswerNextWith(@"C:\x\Later.frm");

        watch.StillArmed.Should().BeEmpty("it was armed for something after this call");
    }

    [Fact]
    public void An_answer_cleared_and_armed_again_while_the_save_ran_is_not_put_down_to_it()
    {
        ScriptedFileDialogs.AnswerNextWith(null);
        var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);

        ScriptedFileDialogs.Clear();
        ScriptedFileDialogs.AnswerNextWith(@"C:\x\Later.frm");

        watch.StillArmed.Should().BeEmpty();
    }

    [Fact]
    public void A_save_that_opened_no_picker_still_says_so_when_a_dialog_elsewhere_took_an_answer_meanwhile()
    {
        // As a running program's CommonDialog can, while a save of a document that has a file runs.
        ScriptedFileDialogs.AnswerNextWith(@"C:\x\Program.txt");
        ScriptedFileDialogs.AnswerNextWith(null);
        var watch = ScriptedFileDialogs.WatchForCancel(@"C:\x\Form2.frm");

        ScriptedFileDialogs.TryTake(out _);

        watch.StillArmed.Should().StartWith(" 1 file-dialog answer armed before this call is still pending: this save "
            + "opened no picker");
    }

    [Fact]
    public void With_nothing_armed_a_save_says_nothing_of_answers()
    {
        ScriptedFileDialogs.WatchForCancel(@"C:\x\Form2.frm").StillArmed.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Wrote Form2.", "Wrote Form2. 1 file-dialog")]
    [InlineData("Access to the path is denied", "Access to the path is denied. 1 file-dialog")]
    [InlineData("Wrote Form2.  ", "Wrote Form2. 1 file-dialog")]
    [InlineData(null, "1 file-dialog")]
    [InlineData("", "1 file-dialog")]
    public void The_sentence_follows_a_reply_as_a_sentence_of_its_own(string? text, string starts)
    {
        ScriptedFileDialogs.AnswerNextWith(null);

        ScriptedFileDialogs.WatchForCancel(@"C:\x\Form2.frm").After(text).Should().StartWith(starts);
    }

    [Theory]
    [InlineData("Wrote Form2.")]
    [InlineData(null)]
    public void With_nothing_to_say_a_reply_is_left_as_it_was(string? text)
    {
        ScriptedFileDialogs.WatchForCancel(@"C:\x\Form2.frm").After(text).Should().Be(text);
    }

    [Fact]
    public void Every_reply_a_saving_tool_gives_once_its_save_has_run_says_when_it_left_an_answer()
    {
        // The save's own outcomes, past WatchForCancel: every failure and the success go through After. A refusal before
        // the save leaves the answer for the retry and says nothing; the cancelled outcome took the answer.
        var saving = ToolSource.Tools.Where(t => t.Body.Contains("WatchForCancel")).ToList();
        saving.Select(t => t.Name).Should().BeEquivalentTo(["set_file_content", "set_control_property", "add_control"]);

        foreach (var tool in saving)
        {
            var afterWatch = tool.Body[tool.Body.IndexOf("WatchForCancel", StringComparison.Ordinal)..];
            Unsaid(afterWatch, @"MutateResult\(false,(?!\s*cancel\.After\()").Should().BeEmpty(tool.Name);
            Unsaid(afterWatch, @"\bError\s*=(?!\s*cancel\.After\()").Should().BeEmpty(tool.Name);
            Regex.IsMatch(afterWatch, @"MutateResult\(true,\s*null,\s*cancel\.After\(|Note\s*=\s*cancel\.After\(")
                .Should().BeTrue($"{tool.Name}'s success says it too");
        }
    }

    // ── Several files, for an Open that allows them (#2408) ───────────────────────────────────────────────────

    [Fact]
    public void An_Open_that_allows_several_takes_every_path_armed_together_in_order()
    {
        ScriptedFileDialogs.AnswerNextWithMany([@"C:\x\b.bas", @"C:\x\a.bas"]);

        ScriptedFileDialogs.TryTake(takesSeveral: true, out var paths, "an Open picker").Should().BeTrue();

        paths.Should().Equal([@"C:\x\b.bas", @"C:\x\a.bas"], "in the order armed, as a person's selection order");
        ScriptedFileDialogs.Pending.Should().Be(0, "several files are one answer, spent by one dialog");
    }

    [Fact]
    public void A_picker_that_takes_one_file_answers_several_as_cancelled_not_with_the_first()
    {
        ScriptedFileDialogs.AnswerNextWithMany([@"C:\x\a.bas", @"C:\x\b.bas"]);

        ScriptedFileDialogs.TryTake(takesSeveral: false, out var paths, "a save picker").Should().BeTrue();

        paths.Should().BeNull("the first path is a choice no person could have made in that picker");
        ScriptedFileDialogs.Pending.Should().Be(0, "it is spent, so it cannot redirect a later dialog");
    }

    [Fact]
    public void The_one_file_take_answers_several_as_cancelled_too()
    {
        ScriptedFileDialogs.AnswerNextWithMany(["a", "b"]);

        ScriptedFileDialogs.TryTake(out var path).Should().BeTrue();

        path.Should().BeNull();
    }

    [Fact]
    public void One_path_armed_as_several_is_the_same_answer_as_a_path()
    {
        ScriptedFileDialogs.AnswerNextWithMany([@"C:\x\a.bas"]);

        ScriptedFileDialogs.TryTake(takesSeveral: false, out var paths, "a save picker");

        paths.Should().Equal([@"C:\x\a.bas"]);
        ScriptedFileDialogs.TakeUnreportedRefusal().Should().BeEmpty();
    }

    [Fact]
    public void A_path_armed_alone_reaches_an_Open_that_allows_several_as_one_file()
    {
        ScriptedFileDialogs.AnswerNextWith(@"C:\x\a.bas");

        ScriptedFileDialogs.TryTake(takesSeveral: true, out var paths, "an Open picker");

        paths.Should().Equal([@"C:\x\a.bas"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("a| ")]
    public void Several_must_name_at_least_one_file_and_none_blank(string joined)
    {
        var paths = joined.Length == 0 ? [] : joined.Split('|');
        var arm = () => ScriptedFileDialogs.AnswerNextWithMany(paths);

        arm.Should().Throw<ArgumentException>();
        ScriptedFileDialogs.Pending.Should().Be(0);
    }

    [Fact]
    public void A_save_answered_with_several_paths_was_refused_not_cancelled_and_says_why_once()
    {
        ScriptedFileDialogs.AnswerNextWithMany(["a", "b"]);
        var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);

        ScriptedFileDialogs.TryTake(takesSeveral: false, out _, "a save picker");

        watch.Cancelled.Should().BeFalse("the reply for an armed cancel would say the caller asked for one");
        watch.Refused.Should().BeTrue();
        watch.HowAnswered.Should().StartWith("the save picker answered as cancelled, because the armed answer named "
            + "several files and it takes one");
        watch.After("Kept.").Should().Be("Kept.", "HowAnswered has said it in the same reply");
        ScriptedFileDialogs.TakeUnreportedRefusal().Should().BeEmpty("the save's reply reported it");
    }

    [Fact]
    public void A_refusal_a_save_reply_did_not_explain_is_added_to_it()
    {
        ScriptedFileDialogs.AnswerNextWithMany(["a", "b"]);
        var watch = ScriptedFileDialogs.WatchForUiProjectSave();

        ScriptedFileDialogs.TryTake(takesSeveral: false, out _, "a save picker");

        watch.After("Saved.").Should().Be(
            "Saved. A save picker took an answer of 2 paths, which it cannot take, so it answered as cancelled.");
        ScriptedFileDialogs.TakeUnreportedRefusal().Should().BeEmpty();
    }

    [Fact]
    public void A_refusal_with_no_reply_of_its_own_is_reported_once_by_the_next_that_asks()
    {
        // Add File or a running program's Open: nothing replies for the dialog itself.
        ScriptedFileDialogs.AnswerNextWithMany(["a", "b", "c"]);
        ScriptedFileDialogs.TryTake(takesSeveral: false, out _, "an Open picker that takes one file");

        ScriptedFileDialogs.TakeUnreportedRefusal().Should().Be(" Earlier, an Open picker that takes one file took an "
            + "answer of 3 paths, which it cannot take, so it answered as cancelled.");
        ScriptedFileDialogs.TakeUnreportedRefusal().Should().BeEmpty();
    }

    [Fact]
    public void Several_refusals_of_different_kinds_are_counted_as_armed_answers()
    {
        ScriptedFileDialogs.AnswerNextWithMany(["a", "b"]);
        ScriptedFileDialogs.AnswerNextWith(Path.Combine(Path.GetTempPath(), $"hexide-picker-{Guid.NewGuid():N}"));

        ScriptedFileDialogs.TryTake(takesSeveral: false, out _, "a save picker");
        ScriptedFileDialogs.TryTakeFolder(out _);

        ScriptedFileDialogs.TakeUnreportedRefusal().Should().StartWith(" Earlier, 2 armed answers were refused by "
            + "pickers that couldn't take them; the last time, a folder picker took ")
            .And.NotContain("of several paths were refused");
    }

    [Fact]
    public void A_refusal_taken_since_a_reading_is_reported_without_earlier()
    {
        var before = ScriptedFileDialogs.RefusalsTaken;
        ScriptedFileDialogs.AnswerNextWith(Path.Combine(Path.GetTempPath(), $"hexide-picker-{Guid.NewGuid():N}"));

        ScriptedFileDialogs.TryTakeFolder(out _);

        ScriptedFileDialogs.TakeUnreportedRefusal(before).Should().StartWith(" A folder picker took ");
        ScriptedFileDialogs.TakeUnreportedRefusal(before).Should().BeEmpty();
    }

    [Fact]
    public void A_save_does_not_claim_a_refusal_from_before_it()
    {
        ScriptedFileDialogs.AnswerNextWithMany(["a", "b"]);
        ScriptedFileDialogs.TryTake(takesSeveral: false, out _, "a save picker");

        var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);

        watch.Refused.Should().BeFalse();
        watch.After("Kept.").Should().Be("Kept.");
    }

    // #7107, task 3.6b: a path answers only the kind of picker it names, so an answer meant for a later Save As can't become
    // a folder setting, and a folder meant for Options can't become a file.
    [Fact]
    public void A_folder_picker_takes_one_existing_folder_in_the_order_armed()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-picker-").FullName;
        try
        {
            ScriptedFileDialogs.AnswerNextWith(@"C:\x\a.frm");
            ScriptedFileDialogs.AnswerNextWith(folder);

            ScriptedFileDialogs.TryTake(out var file).Should().BeTrue();
            ScriptedFileDialogs.TryTakeFolder(out var taken).Should().BeTrue();

            file.Should().Be(@"C:\x\a.frm");
            taken.Should().Be(folder);
            ScriptedFileDialogs.TakeUnreportedRefusal().Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    [Theory]
    [InlineData("file", "which isn't an existing folder")]
    [InlineData("missing", "which isn't an existing folder")]
    [InlineData("several", "an answer of 2 paths, which it cannot take")]
    public void A_folder_picker_answers_anything_but_one_existing_folder_as_cancelled_and_says_so_once(string armed,
        string says)
    {
        var folder = Directory.CreateTempSubdirectory("hexide-picker-").FullName;
        try
        {
            var file = Path.Combine(folder, "a.frm");
            File.WriteAllText(file, "");
            if (armed == "several")
                ScriptedFileDialogs.AnswerNextWithMany([folder, folder]);
            else
                ScriptedFileDialogs.AnswerNextWith(armed == "file" ? file : Path.Combine(folder, "missing"));

            ScriptedFileDialogs.TryTakeFolder(out var taken).Should().BeTrue();

            taken.Should().BeNull("an answer it can't take is spent and answers as cancelled");
            ScriptedFileDialogs.Pending.Should().Be(0);
            ScriptedFileDialogs.TakeUnreportedRefusal().Should().StartWith(" Earlier, a folder picker took ")
                .And.Contain(says).And.EndWith(", so it answered as cancelled.");
            ScriptedFileDialogs.TakeUnreportedRefusal().Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_file_picker_answers_an_existing_folder_as_cancelled_and_says_so_once()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-picker-").FullName;
        try
        {
            ScriptedFileDialogs.AnswerNextWith(folder);

            ScriptedFileDialogs.TryTake(out var taken).Should().BeTrue();

            taken.Should().BeNull();
            ScriptedFileDialogs.TakeUnreportedRefusal().Should().Contain("which a file picker cannot return");
            ScriptedFileDialogs.TakeUnreportedRefusal().Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    [Fact]
    public void A_save_answered_with_a_folder_says_so_rather_than_several_files()
    {
        var folder = Directory.CreateTempSubdirectory("hexide-picker-").FullName;
        try
        {
            ScriptedFileDialogs.AnswerNextWith(folder);
            var watch = ScriptedFileDialogs.WatchForCancel(absolutePath: null);

            ScriptedFileDialogs.TryTake(takesSeveral: false, out _, "a save picker");

            watch.Refused.Should().BeTrue();
            watch.HowAnswered.Should().Be("the save picker answered as cancelled, because the armed answer named a folder, "
                + "which a file picker cannot return");
        }
        finally
        {
            Directory.Delete(folder);
        }
    }

    [Fact]
    public void A_cancel_armed_for_a_folder_picker_is_a_cancel()
    {
        ScriptedFileDialogs.AnswerNextWith(null);

        ScriptedFileDialogs.TryTakeFolder(out var taken).Should().BeTrue();

        taken.Should().BeNull();
        ScriptedFileDialogs.TakeUnreportedRefusal().Should().BeEmpty("a cancel is an answer, not a refusal");
    }

    /// <summary>Each reply that does not go through After, with the code that builds it.</summary>
    private static IEnumerable<string> Unsaid(string body, string pattern) =>
        Regex.Matches(body, pattern).Select(m => body.Substring(m.Index, Math.Min(120, body.Length - m.Index)));
}
