using System;
using System.Collections.Generic;
using System.IO;
using HexIDE.IDE;
using HexIDE.Pdf;

namespace HexIDE.Runtime.Printing;

/// <summary>
/// Where a running program's printed documents go, when the application supplies a folder (#7107, task 3.5). The IDE's run
/// engine sets these from its program host, and puts back what it set when it's withdrawn, as it does
/// <see cref="Interpreter.HostDialogs"/>. They're set inside the runtime alone, so no add-in can point a running program's
/// documents anywhere. A made program, where no engine sets them, can't save one until it has a folder of its own (task 3.6c).
/// </summary>
internal static class HostPrinting
{
    /// <summary>The host's folder, asked at a run's first <c>EndDoc</c>, or null when there's no host.</summary>
    internal static Func<string?>? Folder { get; set; }

    /// <summary>Told each document saved in that folder.</summary>
    internal static Action<PrintedDocumentReport>? Printed { get; set; }
}

/// <summary>
/// A run's output, where nothing else is set (#7107, task 3.5). It asks <see cref="HostPrinting.Folder"/> once, at the run's
/// first <c>EndDoc</c>, and keeps the answer for the rest of the run. A folder saves each document there through
/// <see cref="FolderPrinterOutput"/> and reports it to the host. No folder, or one that isn't an absolute path, keeps the
/// refusal, so nothing is ever written relative to the working folder. A host that gave none is named in the refusal: the
/// IDE gives none only when it refused the folder, and its notice says why (#7107, task 3.6). Either is 482, which a program
/// can trap: someone who pressed Print has work open that ending the program would lose (#8551).
/// </summary>
internal sealed class HostPrinterOutput : IPrinterOutput
{
    private bool asked;
    private bool hostGaveNone;
    private FolderPrinterOutput? output;

    public void Deliver(string title, IReadOnlyList<PdfPage> pages, int copies = 1)
    {
        if (!asked)
        {
            asked = true;
            var host = HostPrinting.Folder;
            if (host?.Invoke() is { Length: > 0 } folder && Path.IsPathFullyQualified(folder))
            {
                var printed = HostPrinting.Printed;
                output = new FolderPrinterOutput(folder, report => printed?.Invoke(report));
            }
            else
                hostGaveNone = host is not null;
        }
        if (output is null && hostGaveNone)
            throw VbPrinter.Failed("The document isn't saved: the IDE has no printed-documents folder for this run (#7107).");
        (output ?? (IPrinterOutput)UnimplementedPrinterOutput.Instance).Deliver(title, pages, copies);
    }
}
