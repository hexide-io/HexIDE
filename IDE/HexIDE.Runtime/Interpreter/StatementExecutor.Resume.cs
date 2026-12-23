using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using Antlr4.Runtime;

namespace HexIDE.Runtime.Interpreter;

public partial class StatementExecutor
{
    private sealed class ResumePath(VBRunTimeException error)
    {
        public VBRunTimeException Error { get; } = error;
        public Stack<ResumeFrame> Frames { get; } = new();
        public bool Next { get; set; }
    }

    private abstract record ResumeFrame;
    private sealed record BlockResumeFrame(ParserRuleContext Body, int Index) : ResumeFrame;
    private sealed record HeaderResumeFrame(Func<Task<ControlFlow>> RunBody) : ResumeFrame;
    private sealed record ConstructResumeFrame(Func<Task<ControlFlow>> Run, Func<Task>? Release = null) : ResumeFrame;
    private sealed record UnsupportedResumeFrame(string OwnerRule) : ResumeFrame;

    // All three are per activation. A caller sees its call statement fail and builds its own path.
    private ResumePath? unwindingResume;
    private ResumePath? handlerResume;
    private ResumePath? replayingResume;

    private bool TrapsWithLabel => errorMode == ErrorMode.GoToLabel && !inHandler && !OverriddenByAllErrors();

    private bool HasResumeFrames(VBRunTimeException error) => ReferenceEquals(unwindingResume?.Error, error);

    private async Task RecordResume(VBRunTimeException error, ResumeFrame frame)
    {
        if (!HasResumeFrames(error))
        {
            await ReleaseResume(unwindingResume);
            unwindingResume = new ResumePath(error);
        }
        unwindingResume!.Frames.Push(frame);
    }

    private static async Task ReleaseResume(ResumePath? path)
    {
        if (path is null || path.Frames.Count == 0)
            return;
        // The inner frames left first and their temporaries are released before the outer ones.
        var frames = path.Frames.ToArray();
        path.Frames.Clear();
        ExceptionDispatchInfo? error = null;
        for (var i = frames.Length - 1; i >= 0; i--)
        {
            if (frames[i] is ConstructResumeFrame { Release: { } release })
            {
                try
                {
                    await release();
                }
                catch (Exception ex)
                {
                    error = ExceptionDispatchInfo.Capture(ex);
                }
            }
        }
        error?.Throw();
    }

    /// <summary>Turns the way back to the statement that raised the error into the way to <paramref name="label"/>, where that
    /// is in one of the blocks on it. What was running inside that block has ended, as when a GoTo leaves it.</summary>
    private static async Task<bool> ResumeAt(ResumePath path, string label)
    {
        var frames = path.Frames.ToArray();   // the outermost first
        for (var i = 0; i < frames.Length; i++)
        {
            if (frames[i] is not BlockResumeFrame { Body: VB6Parser.BlockContext block })
                continue;
            int at;
            if (LabelsIn(block).TryGetValue(label, out var index))
                at = index;
            else if (ClosingLabelsOf(OwnerOf(block)).Contains(label))
                at = block.blockStmt().Length;   // the closing line: this block is done
            else
                continue;
            path.Frames.Clear();
            for (var inner = frames.Length - 1; inner > i; inner--)
                path.Frames.Push(frames[inner]);
            try
            {
                await ReleaseResume(path);
            }
            catch
            {
                // A Class_Terminate raised as they ended, so nothing goes back in: the blocks that would have gone on end too.
                KeepTheRest();
                await ReleaseResume(path);
                throw;
            }
            KeepTheRest();
            path.Next = false;
            return true;

            void KeepTheRest()
            {
                path.Frames.Push(new BlockResumeFrame(block, at));
                for (var outer = i - 1; outer >= 0; outer--)
                    path.Frames.Push(frames[outer]);
            }
        }
        return false;
    }

    private ResumeFrame? ResumeFrameAtEntry => replayingResume?.Frames.TryPeek(out var frame) == true ? frame : null;

    private bool ReentersStatement => Reenters(replayingResume);

    private static bool Reenters(ResumePath? path) => path?.Frames.TryPeek(out var frame) == true
        && (path.Next || frame is not HeaderResumeFrame);

    private Task<ControlFlow> ReplayStatement(VB6Parser.BlockStmtContext stmt, ResumePath? path) =>
        path is null ? Visit(stmt) : RunResumedStatement(stmt, path);

    private async Task<ControlFlow> RunResumedStatement(VB6Parser.BlockStmtContext stmt, ResumePath path)
    {
        var previous = replayingResume;
        replayingResume = path;
        try
        {
            if (path.Frames.OfType<UnsupportedResumeFrame>().FirstOrDefault() is { } unsupported)
                throw new InvalidOperationException(
                    $"Cannot resume inside a block whose owner {unsupported.OwnerRule} recorded no way back (#6007).");
            return await VisitResuming(stmt);
        }
        catch (Exception ex) when (interpreter.MarkUnimplementedFault(ex)) { throw; }
        finally
        {
            replayingResume = previous;
            await ReleaseResume(path);
        }
    }

    private int ResumeIndex(ParserRuleContext body)
    {
        if (ResumeFrameAtEntry is not BlockResumeFrame frame || !ReferenceEquals(frame.Body, body))
            return 0;
        var path = replayingResume!;
        path.Frames.Pop();
        return path.Next && path.Frames.Count == 0 ? frame.Index + 1 : frame.Index;
    }

    private VB6Parser.BlockContext? ResumedBlock(ParserRuleContext owner) =>
        ResumeFrameAtEntry is BlockResumeFrame { Body: VB6Parser.BlockContext block }
        && ReferenceEquals(OwnerOf(block), owner) ? block : null;

    private Task<ControlFlow> VisitResuming(VB6Parser.BlockStmtContext stmt)
    {
        if (ResumeFrameAtEntry is ConstructResumeFrame construct)
        {
            replayingResume!.Frames.Pop();
            return construct.Run();
        }
        if (ResumeFrameAtEntry is HeaderResumeFrame header)
        {
            replayingResume!.Frames.Pop();
            if (replayingResume.Next)
                return header.RunBody();
        }
        return Visit(stmt);
    }

    // A suspended With or For Each owns the header's statement temporaries through the handler and the replay.
    // Once replay enters, the normal statement frame owns them again, including if the statement faults a second time.
    private async Task SuspendConstruct(VBRunTimeException error, Func<Task<ControlFlow>> run, Vb6Value held, Action? end = null)
    {
        var frame = stmtFrames.Peek();
        if (held.Value is VbObject or VbCollection or BasicInterpreter.LibraryObject or StatusBarPanel
            && !frame.Exists(value => ReferenceEquals(value.Value, held.Value)))
        {
            interpreter.AddRef(held);
            frame.Add(held);
        }
        var saved = new List<Vb6Value>(frame);
        frame.Clear();
        await RecordResume(error, new ConstructResumeFrame(async () =>
        {
            stmtFrames.Peek().AddRange(saved);
            return await run();
        }, async () =>
        {
            try
            {
                end?.Invoke();
            }
            finally
            {
                await interpreter.FlushFrame(saved);
            }
        }));
    }
}
