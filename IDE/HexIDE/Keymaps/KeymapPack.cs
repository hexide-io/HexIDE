using System.Collections.Generic;
using System.Text.Json.Serialization;
using Avalonia.Input;
using Avalonia.Labs.Input;

namespace HexIDE.Keymaps;

public record KeymapPackRecord(
    string Name,
    string? Description,
    Dictionary<string, string>? Bindings
);

[JsonSerializable(typeof(KeymapPackRecord))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal partial class KeymapJsonContext : JsonSerializerContext { }

/// <summary>
/// Maps JSON command names to their RoutedCommand instances.
/// Covers all commands in ApplicationCommands so packs can assign gestures to any command.
/// Guarded against ApplicationCommands by KeymapServiceTests.
/// </summary>
internal static class CommandKeyMapping
{
    // Retired by #7635, each with the command that opens where its action lives now. A binding to one is dropped, not moved,
    // and named once in the status bar (KeymapService). Remove after the first release that includes #7635 (expected v0.12.0).
    internal static readonly IReadOnlyDictionary<string, string> RetiredNames = new Dictionary<string, string>
    {
        ["MakeWithVb6Command"] = nameof(ApplicationCommands.OpenMakeWithCommand),
        ["RunWithVb6Command"] = nameof(ApplicationCommands.OpenStartOnceWithCommand),
    };

    internal static readonly IReadOnlyDictionary<string, RoutedCommand> Table =
        new Dictionary<string, RoutedCommand>
        {
            ["ReopenClosedDocumentCommand"] = ApplicationCommands.ReopenClosedDocumentCommand,
            // ── File ──────────────────────────────────────────────
            ["NewProjectCommand"]                      = ApplicationCommands.NewProjectCommand,
            ["AddProjectCommand"]                      = ApplicationCommands.AddProjectCommand,
            ["OpenProjectCommand"]                     = ApplicationCommands.OpenProjectCommand,
            ["SaveProjectCommand"]                     = ApplicationCommands.SaveProjectCommand,
            ["SaveProjectAsCommand"]                   = ApplicationCommands.SaveProjectAsCommand,
            ["SaveCommand"]                            = ApplicationCommands.SaveCommand,
            ["SaveAsCommand"]                          = ApplicationCommands.SaveAsCommand,
            ["MakeProjectCommand"]                     = ApplicationCommands.MakeProjectCommand,
            ["MakeProjectGroupCommand"]                = ApplicationCommands.MakeProjectGroupCommand,
            ["OpenMakeWithCommand"]                    = ApplicationCommands.OpenMakeWithCommand,
            ["RemoveProjectCommand"]                   = ApplicationCommands.RemoveProjectCommand,
            ["ExitCommand"]                            = ApplicationCommands.ExitCommand,
            // ── Edit ──────────────────────────────────────────────
            ["UndoCommand"]                            = ApplicationCommands.UndoCommand,
            ["RedoCommand"]                            = ApplicationCommands.RedoCommand,
            ["CutCommand"]                             = ApplicationCommands.CutCommand,
            ["CopyCommand"]                            = ApplicationCommands.CopyCommand,
            ["PasteCommand"]                           = ApplicationCommands.PasteCommand,
            ["PasteAsCommentCommand"]                   = ApplicationCommands.PasteAsCommentCommand,
            ["PasteLinkCommand"]                       = ApplicationCommands.PasteLinkCommand,
            ["RemoveCommand"]                          = ApplicationCommands.RemoveCommand,
            ["DeleteLineCommand"]                      = ApplicationCommands.DeleteLineCommand,
            ["DeleteCommand"]                          = ApplicationCommands.DeleteCommand,
            ["SelectAllCommand"]                       = ApplicationCommands.SelectAllCommand,
            ["FindCommand"]                            = ApplicationCommands.FindCommand,
            ["FindNextCommand"]                        = ApplicationCommands.FindNextCommand,
            ["ReplaceCommand"]                         = ApplicationCommands.ReplaceCommand,
            ["IndentCommand"]                          = ApplicationCommands.IndentCommand,
            ["OutdentCommand"]                         = ApplicationCommands.OutdentCommand,
            ["InsertFileCommand"]                      = ApplicationCommands.InsertFileCommand,
            ["ListPropertiesMethodsCommand"]           = ApplicationCommands.ListPropertiesMethodsCommand,
            ["ListConstantsCommand"]                   = ApplicationCommands.ListConstantsCommand,
            ["QuickInfoCommand"]                       = ApplicationCommands.QuickInfoCommand,
            ["ParameterInfoCommand"]                   = ApplicationCommands.ParameterInfoCommand,
            ["CompleteWordCommand"]                    = ApplicationCommands.CompleteWordCommand,
            ["BookmarksCommand"]                       = ApplicationCommands.BookmarksCommand,
            ["ToggleFoldCommand"]                      = ApplicationCommands.ToggleFoldCommand,
            ["ToggleBookmarkCommand"]                  = ApplicationCommands.ToggleBookmarkCommand,
            ["NextBookmarkCommand"]                    = ApplicationCommands.NextBookmarkCommand,
            ["PreviousBookmarkCommand"]                = ApplicationCommands.PreviousBookmarkCommand,
            ["ClearAllBookmarksCommand"]               = ApplicationCommands.ClearAllBookmarksCommand,
            ["CallHierarchyCommand"]                    = ApplicationCommands.CallHierarchyCommand,
            ["TypeHierarchyCommand"]                    = ApplicationCommands.TypeHierarchyCommand,
            ["RunCodeLensCommand"] = ApplicationCommands.RunCodeLensCommand,
            ["FindReferencesCommand"]                   = ApplicationCommands.FindReferencesCommand,
            ["GoToDefinitionCommand"]                  = ApplicationCommands.GoToDefinitionCommand,
            ["GoToImplementationCommand"]              = ApplicationCommands.GoToImplementationCommand,
            ["GoToTypeDefinitionCommand"]              = ApplicationCommands.GoToTypeDefinitionCommand,
            ["GoToDeclarationCommand"]                 = ApplicationCommands.GoToDeclarationCommand,
            ["RenameSymbolCommand"]                    = ApplicationCommands.RenameSymbolCommand,
            ["QuickFixCommand"]                        = ApplicationCommands.QuickFixCommand,
            ["ExpandSelectionCommand"]                 = ApplicationCommands.ExpandSelectionCommand,
            ["ShrinkSelectionCommand"]                 = ApplicationCommands.ShrinkSelectionCommand,
            ["FormatSelectionCommand"]                 = ApplicationCommands.FormatSelectionCommand,
            ["FormatDocumentCommand"]                  = ApplicationCommands.FormatDocumentCommand,
            // ── View ──────────────────────────────────────────────
            ["LastPositionCommand"] = ApplicationCommands.LastPositionCommand,
            ["ViewCodeCommand"]                        = ApplicationCommands.ViewCodeCommand,
            ["ViewObjectCommand"]                      = ApplicationCommands.ViewObjectCommand,
            ["OpenImmediateCommand"]                   = ApplicationCommands.OpenImmediateCommand,
            ["OpenLocalsCommand"]                      = ApplicationCommands.OpenLocalsCommand,
            ["OpenWatchesCommand"]                     = ApplicationCommands.OpenWatchesCommand,
            ["OpenCallStackCommand"]                   = ApplicationCommands.OpenCallStackCommand,
            ["OpenProjectExplorerCommand"]             = ApplicationCommands.OpenProjectExplorerCommand,
            ["OpenPropertiesCommand"]                  = ApplicationCommands.OpenPropertiesCommand,
            ["OpenFormLayoutCommand"]                  = ApplicationCommands.OpenFormLayoutCommand,
            ["OpenObjectBrowserCommand"]               = ApplicationCommands.OpenObjectBrowserCommand,
            ["OpenToolBoxCommand"]                     = ApplicationCommands.OpenToolBoxCommand,
            ["OpenDataViewCommand"]                    = ApplicationCommands.OpenDataViewCommand,
            ["OpenColorPaletteCommand"]                = ApplicationCommands.OpenColorPaletteCommand,
            ["SplitWindowCommand"]                     = ApplicationCommands.SplitWindowCommand,
            ["ResetWindowLayoutCommand"]               = ApplicationCommands.ResetWindowLayoutCommand,
            // ── Run ───────────────────────────────────────────────
            ["StartDefaultProjectCommand"]             = ApplicationCommands.StartDefaultProjectCommand,
            ["StartDefaultProjectWithFullCompileCommand"] = ApplicationCommands.StartDefaultProjectWithFullCompileCommand,
            ["BreakProjectCommand"]                    = ApplicationCommands.BreakProjectCommand,
            ["EndProjectCommand"]                      = ApplicationCommands.EndProjectCommand,
            ["RestartProjectCommand"]                  = ApplicationCommands.RestartProjectCommand,
            ["OpenStartOnceWithCommand"]               = ApplicationCommands.OpenStartOnceWithCommand,
            // ── Debug ─────────────────────────────────────────────
            ["StepIntoCommand"]                        = ApplicationCommands.StepIntoCommand,
            ["StepOverCommand"]                        = ApplicationCommands.StepOverCommand,
            ["StepOutCommand"]                         = ApplicationCommands.StepOutCommand,
            ["RunToCursorCommand"]                     = ApplicationCommands.RunToCursorCommand,
            ["AddWatchCommand"]                        = ApplicationCommands.AddWatchCommand,
            ["EditWatchCommand"]                       = ApplicationCommands.EditWatchCommand,
            ["QuickWatchCommand"]                      = ApplicationCommands.QuickWatchCommand,
            ["ToggleBreakpointCommand"]                = ApplicationCommands.ToggleBreakpointCommand,
            ["ClearAllBreakpointsCommand"]             = ApplicationCommands.ClearAllBreakpointsCommand,
            ["SetNextStatementCommand"]                = ApplicationCommands.SetNextStatementCommand,
            ["ShowNextStatementCommand"]               = ApplicationCommands.ShowNextStatementCommand,
            // ── Tools / Help ───────────────────────────────────────
            ["EditMenuCommand"]                        = ApplicationCommands.EditMenuCommand,
            ["NYICommand"]                             = ApplicationCommands.NYICommand,
            ["OpenOptionsCommand"]                     = ApplicationCommands.OpenOptionsCommand,
            ["ProcedureAttributesCommand"]             = ApplicationCommands.ProcedureAttributesCommand,
            ["AddProcedureCommand"]                    = ApplicationCommands.AddProcedureCommand,
            ["AboutCommand"]                           = ApplicationCommands.AboutCommand,
            ["ProductOnWebCommand"]                    = ApplicationCommands.ProductOnWebCommand,
            // ── Project ────────────────────────────────────────────
            ["ProjectReferencesCommand"]               = ApplicationCommands.ProjectReferencesCommand,
            ["ProjectComponentsCommand"]               = ApplicationCommands.ProjectComponentsCommand,
            ["ProjectPropertiesCommand"]               = ApplicationCommands.ProjectPropertiesCommand,
            // ── Format (designer) ──────────────────────────────────
            ["BringToFrontCommand"]                    = ApplicationCommands.BringToFrontCommand,
            ["SendToBackCommand"]                      = ApplicationCommands.SendToBackCommand,
            ["CenterHorizontallyCommand"]              = ApplicationCommands.CenterHorizontallyCommand,
            ["CenterVerticallyCommand"]                = ApplicationCommands.CenterVerticallyCommand,
            ["AlignLeftsCommand"]                      = ApplicationCommands.AlignLeftsCommand,
            ["AlignCentersHCommand"]                   = ApplicationCommands.AlignCentersHCommand,
            ["AlignRightsCommand"]                     = ApplicationCommands.AlignRightsCommand,
            ["AlignTopsCommand"]                       = ApplicationCommands.AlignTopsCommand,
            ["AlignCentersVCommand"]                   = ApplicationCommands.AlignCentersVCommand,
            ["AlignBottomsCommand"]                    = ApplicationCommands.AlignBottomsCommand,
            ["MakeSameWidthCommand"]                   = ApplicationCommands.MakeSameWidthCommand,
            ["MakeSameHeightCommand"]                  = ApplicationCommands.MakeSameHeightCommand,
            ["MakeSameSizeCommand"]                    = ApplicationCommands.MakeSameSizeCommand,
            ["MakeHorizontalSpacingEqualCommand"]      = ApplicationCommands.MakeHorizontalSpacingEqualCommand,
            ["IncreaseHorizontalSpacingCommand"]       = ApplicationCommands.IncreaseHorizontalSpacingCommand,
            ["DecreaseHorizontalSpacingCommand"]       = ApplicationCommands.DecreaseHorizontalSpacingCommand,
            ["RemoveHorizontalSpacingCommand"]         = ApplicationCommands.RemoveHorizontalSpacingCommand,
            ["MakeVerticalSpacingEqualCommand"]        = ApplicationCommands.MakeVerticalSpacingEqualCommand,
            ["IncreaseVerticalSpacingCommand"]         = ApplicationCommands.IncreaseVerticalSpacingCommand,
            ["DecreaseVerticalSpacingCommand"]         = ApplicationCommands.DecreaseVerticalSpacingCommand,
            ["RemoveVerticalSpacingCommand"]           = ApplicationCommands.RemoveVerticalSpacingCommand,
            ["SizeToGridCommand"]                      = ApplicationCommands.SizeToGridCommand,
            ["LockControlsCommand"]                    = ApplicationCommands.LockControlsCommand,
        };
}
