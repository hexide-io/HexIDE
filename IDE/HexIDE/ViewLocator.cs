using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using HexIDE.Addins;
using HexIDE.Forms.ViewModels;
using HexIDE.Forms.ViewModels.Options;
using HexIDE.Forms.Views;
using HexIDE.Forms.Views.Options;
using HexIDE.IDE;
using HexIDE.Printing;
using HexIDE.Tools;
using HexIDE.Tools.ObjectBrowser;
using HexIDE.Tools.LanguageServers;
using HexIDE.Tools.ProtocolInspector;
using HexIDE.Tools.TranslationEditor;
using HexIDE.VisualDesigner;
using HexIDE.VisualDesigner.Views;
using FormEditViewModel = HexIDE.VisualDesigner.FormEditViewModel;

namespace HexIDE;

public class ViewLocator : IDataTemplate
{
    private static Dictionary<Type, Func<Control>> templates = new();

    /// <summary>What makes each view model's view, for the tests that check every view of a kind.</summary>
    internal static IReadOnlyDictionary<Type, Func<Control>> Registered => templates;

    private static void Register<TViewModel, TView>() where TView : Control, new()
    {
        templates[typeof(TViewModel)] = () => new TView();
    }

    static ViewLocator()
    {
        Register<AddinToolWindowViewModel, AddinToolWindowView>();
        Register<CodeEditorViewModel, CodeEditorView>();
        Register<RelatedDocumentEditorViewModel, RelatedDocumentEditorView>();
        Register<ArchiveDocumentViewModel, ArchiveDocumentView>();
        Register<ProjectDocumentViewModel, ProjectDocumentView>();
        Register<ProjectFileDocumentViewModel, ProjectFileDocumentView>();
        Register<FormEditViewModel, FormEditView>();
        Register<MenuEditorViewModel, MenuEditorView>();
        Register<ToolBoxToolViewModel, ToolBoxToolView>();
        Register<ProjectToolViewModel, ProjectToolView>();
        Register<FormLayoutToolViewModel, FormLayoutToolView>();
        Register<PropertiesToolViewModel, PropertiesToolView>();
        Register<ProcedureAttributesViewModel, ProcedureAttributesView>();
        Register<AddProcedureViewModel, AddProcedureView>();
        Register<LanguageRevertGateViewModel, LanguageRevertGateView>();
        Register<OptionsViewModel, OptionsView>();
        Register<EnvironmentGeneralPageViewModel, EnvironmentGeneralPageView>();
        Register<ThemePageViewModel, ThemePageView>();
        Register<LookPageViewModel, LookPageView>();
        Register<LanguagePageViewModel, LanguagePageView>();
        Register<KeymapPageViewModel, KeymapPageView>();
        Register<ToolbarsPageViewModel, ToolbarsPageView>();
        Register<EditorGeneralPageViewModel, EditorGeneralPageView>();
        Register<EditorFormattingPageViewModel, EditorFormattingPageView>();
        Register<FormDesignerGridPageViewModel, FormDesignerGridPageView>();
        Register<DeveloperPageViewModel, DeveloperPageView>();
        Register<AddinOptionsPageViewModel, AddinOptionsPageView>();
        Register<AddinsOverviewPageViewModel, AddinsOverviewPageView>();
        Register<AddinConsentDialogViewModel, AddinConsentDialog>();
        Register<AddinRevokedNoticeViewModel, AddinRevokedNotice>();
        Register<AddinNotLoadedNoticeViewModel, AddinNotLoadedNotice>();
        Register<LanguageServerLaunchViewModel, LanguageServerLaunchView>();
        Register<ProgramPlacesViewModel, ProgramPlacesView>();
        Register<AdapterLaunchViewModel, AdapterLaunchView>();
        Register<ChooseRunnerViewModel, ChooseRunnerView>();
        Register<WorkspaceArtifactConsentViewModel, WorkspaceArtifactConsentView>();
        Register<WorkspaceArtifactPageViewModel, WorkspaceArtifactPageView>();
        Register<ProjectConsentsPageViewModel, ProjectConsentsPageView>();
        Register<ServerChatToolsPageViewModel, ServerChatToolsPageView>();
        Register<ExportPreviewDialogViewModel, ExportPreviewDialog>();
        Register<AddWatchDialogViewModel, AddWatchDialog>();
        Register<QuickWatchDialogViewModel, QuickWatchDialog>();
        Register<TrustChainViewModel, TrustChainView>();
        Register<RuntimeErrorViewModel, RuntimeErrorView>();
        Register<LocalsToolViewModel, LocalsToolView>();
        Register<OutlineToolViewModel, OutlineToolView>();
        Register<WatchesToolViewModel, WatchesToolView>();
        Register<CallStackToolViewModel, CallStackToolView>();
        Register<RecentEditsToolViewModel, RecentEditsToolView>();
        Register<ImmediateToolViewModel, ImmediateToolView>();
        Register<FindReferencesToolViewModel, FindReferencesToolView>();
        Register<CallHierarchyToolViewModel, CallHierarchyToolView>();
        Register<TypeHierarchyToolViewModel, TypeHierarchyToolView>();
        Register<ColorPaletteToolViewModel, ColorPaletteToolView>();
        Register<ObjectBrowserToolViewModel, ObjectBrowserToolView>();
        Register<TranslationEditorViewModel, TranslationEditorView>();
        Register<LanguageServersToolViewModel, LanguageServersToolView>();
        Register<LanguageServerEditorViewModel, LanguageServerEditorView>();
        Register<ProtocolInspectorToolViewModel, ProtocolInspectorToolView>();
        Register<HexIDE.Tools.Diagnostics.DiagnosticsToolViewModel, HexIDE.Tools.Diagnostics.DiagnosticsToolView>();
        Register<NewProjectViewModel, NewProjectView>();
        Register<FindReplaceViewModel, FindReplaceView>();
        Register<SaveChangesViewModel, SaveChangesView>();
        Register<RecoveryDialogViewModel, RecoveryDialogView>();
        Register<FileConflictViewModel, FileConflictView>();
        Register<ProjectPropertiesViewModel, ProjectPropertiesView>();
        Register<ReferencesViewModel, ReferencesView>();
        Register<MakeProjectGroupViewModel, MakeProjectGroupView>();
        Register<PrintScopeViewModel, PrintScopeView>();
        Register<PrintSetupViewModel, PrintSetupView>();
        Register<ComponentsViewModel, ComponentsView>();
    }

    public Control? Build(object? param)
    {
        if (param != null &&
            templates.TryGetValue(param.GetType(), out var template))
            return template();
        return null;
    }

    public bool Match(object? data)
    {
        return data != null && templates.ContainsKey(data.GetType());
    }
}
