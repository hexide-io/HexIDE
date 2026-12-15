using System.Globalization;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using Avalonia.Platform.Storage;
using HexIDE.Localization;
using HexIDE.Pdf;

namespace HexIDE.Printing;

internal sealed class PrintCodeService(IWindowManager windows, IEditorService editors, ISettingsService settings,
    ILocalizationService localization, CultureInfo? region, IPdfFontSource? fontSource = null)
{
    private readonly PrintSnapshotCapture capture = new(editors);
    private PrintPageSetup? sessionSetup;
    private bool printing;

    private string EditorFamily => string.IsNullOrWhiteSpace(settings.EditorFontFamily)
        ? SettingsDefaults.EditorFontFamily : settings.EditorFontFamily;
    private int TabWidth => settings.TabWidth is >= 1 and <= 32 ? settings.TabWidth : SettingsDefaults.TabWidth;
    private PrintPageSetup CurrentSetup => sessionSetup ?? PrintPageSetup.Defaults(region,
        EditorFamily.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()
            ?? SettingsDefaults.EditorFontFamily.Split(',')[0],
        settings.EditorFontSize > 0 ? settings.EditorFontSize : SettingsDefaults.EditorFontSize);

    internal DelegateCommand CreatePrintCommand(Func<PrintContext> context) =>
        new(() => Print(context()), () => context().CanPrint);

    internal Task ShowSetup() => EditSetup(CurrentSetup);

    private async Task<bool?> EditSetup(PrintPageSetup initial)
    {
        var dialog = new PrintSetupViewModel(initial, region ?? CultureInfo.InvariantCulture, localization, FitsPage);
        if (!await windows.ShowDialog(dialog) || dialog.Accepted is not { } accepted)
            return null;
        sessionSetup = accepted;
        return accepted.LineNumbers;
    }

    private bool FitsPage(PrintPageSetup setup)
    {
        var layout = setup.Layout(TabWidth);
        try
        {
            if (layout.FontSize > PrintLayout.Body(layout).Height)
                return false;

            var sample = new PrintSnapshot([new PrintModuleSnapshot("M", [new PrintSourceLine("M", 1, 0)])]);
            using var text = new PrintText(sample, layout, setup.FontFamily, EditorFamily, fontSource ?? new PdfFontSource());
            return PrintLayout.Pages(sample, layout, text).Any();
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (PdfFontException)
        {
            // Setup stores the requested family. The actual job reports refusals and any glyph substitutions.
            return true;
        }
    }

    private async Task Print(PrintContext context)
    {
        if (printing || !context.CanPrint)
            return;

        printing = true;
        try
        {
            // Opening the scope dialog can change focus and selection. Take the selected text and offsets first.
            var selection = context.CaptureSelection(capture);
            var scope = new PrintScopeViewModel(context, selection is not null, CurrentSetup.LineNumbers, localization,
                lineNumbers => EditSetup(CurrentSetup with { LineNumbers = lineNumbers }));
            if (!await windows.ShowDialog(scope))
                return;

            var snapshot = scope.Range switch
            {
                PrintRange.Selection when selection is not null => selection,
                PrintRange.Module when scope.CanPrintModule => capture.Module(context.Module),
                PrintRange.Project when scope.CanPrintProject => capture.Project(context.Project),
                _ => null
            };
            if (snapshot is null)
                return;
            var name = scope.Range == PrintRange.Project ? context.Project!.Name : snapshot.Modules[0].Name;
            await SavePdf(snapshot, name, CurrentSetup with { LineNumbers = scope.LineNumbers });
        }
        finally
        {
            printing = false;
        }
    }

    private async Task SavePdf(PrintSnapshot snapshot, string name, PrintPageSetup setup)
    {
        string? path = null;
        try
        {
            using var job = new PrintPdfJob(snapshot, setup.Layout(TabWidth), setup.FontFamily, EditorFamily, fontSource);
            if (!job.Substitutions.IsEmpty)
            {
                var notice = string.Join(Environment.NewLine, job.Substitutions.Select(SubstitutionNotice));
                var answer = await windows.MessageBox(notice, localization.GetString("Str.Print.Title"),
                    MessageBoxButtons.OkCancel, MessageBoxIcon.Information);
                if (answer != MessageBoxResult.Ok)
                    return;
            }

            var invalid = Path.GetInvalidFileNameChars();
            var fileName = new string([.. name.Select(ch => invalid.Contains(ch) ? '_' : ch)]);
            path = await windows.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = localization.GetString("Str.Print.SavePdf"),
                SuggestedFileName = fileName + ".pdf",
                DefaultExtension = "pdf",
                FileTypeChoices = [new FilePickerFileType(localization.GetString("Str.Print.Pdf"))
                {
                    Patterns = ["*.pdf"], MimeTypes = ["application/pdf"], AppleUniformTypeIdentifiers = ["com.adobe.pdf"]
                }],
                ShowOverwritePrompt = true
            });
            if (path is not null)
                WritePdf(path, stream => job.Write(stream));
        }
        catch (PdfFontException e)
        {
            var reason = string.Format(localization.GetString("Str.Print.FontRefusal"), e.Requested);
            var rejections = e.Rejections.Distinct().Select(rejection =>
                string.Format(localization.GetString("Str.Print.FontRejection"), rejection.Family, FontReason(rejection.Reason)));
            await ShowError(string.Join(Environment.NewLine, rejections.Prepend(reason)));
        }
        catch (Exception e) when (path is not null && e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            await ShowError(string.Format(localization.GetString("Str.Print.WriteFailed"), path));
        }
        catch (ArgumentException)
        {
            await ShowError(localization.GetString("Str.Print.InvalidLayout"));
        }
    }

    private Task ShowError(string message) =>
        windows.MessageBox(message, localization.GetString("Str.Print.Title"), icon: MessageBoxIcon.Error);

    private string SubstitutionNotice(PdfFontSubstitution substitution) =>
        substitution.Reason == PdfFontFailure.MissingGlyphs
            ? string.Format(localization.GetString("Str.Print.GlyphFallback"), substitution.Requested, substitution.Used)
            : string.Format(localization.GetString("Str.Print.FontReplacement"), substitution.Requested, substitution.Used,
                FontReason(substitution.Reason));

    private string FontReason(PdfFontFailure reason) => reason switch
    {
        PdfFontFailure.UnreadableFile => localization.GetString("Str.Print.FontFailure.UnreadableFile"),
        PdfFontFailure.MissingEmbeddingRights => localization.GetString("Str.Print.FontFailure.MissingEmbeddingRights"),
        PdfFontFailure.RestrictedEmbedding => localization.GetString("Str.Print.FontFailure.RestrictedEmbedding"),
        PdfFontFailure.NoSubsetting => localization.GetString("Str.Print.FontFailure.NoSubsetting"),
        PdfFontFailure.BitmapOnly => localization.GetString("Str.Print.FontFailure.BitmapOnly"),
        PdfFontFailure.VariableFace => localization.GetString("Str.Print.FontFailure.VariableFace"),
        PdfFontFailure.CollectionCompanion => localization.GetString("Str.Print.FontFailure.CollectionCompanion"),
        PdfFontFailure.SyntheticFace => localization.GetString("Str.Print.FontFailure.SyntheticFace"),
        PdfFontFailure.MissingGlyphs => localization.GetString("Str.Print.FontFailure.MissingGlyphs"),
        _ => localization.GetString("Str.Print.FontFailure.Unavailable")
    };

    internal static void WritePdf(string path, Action<Stream> write)
    {
        path = Path.GetFullPath(path);
        if (!path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(path).IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new IOException();

        AtomicFileWriter.Write(path, write, OpenPrivateFile);
    }

    private static FileStream OpenPrivateFile(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            using var identity = WindowsIdentity.GetCurrent();
            var owner = identity.User ?? throw new IOException();
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(owner, FileSystemRights.FullControl, AccessControlType.Allow));
            return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None,
                4096, FileOptions.None, security);
        }

        return new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
        });
    }
}
