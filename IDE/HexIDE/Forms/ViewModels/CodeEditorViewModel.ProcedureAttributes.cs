using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Utils;

namespace HexIDE.Forms.ViewModels;

public partial class CodeEditorViewModel
{
    public DelegateCommand ProcedureAttributesDialogCommand => procedureAttributesDialogCommand ??=
        new DelegateCommand(ShowProcedureAttributesAsync, () => !IsReadOnly);

    private DelegateCommand? procedureAttributesDialogCommand;

    private async Task ShowProcedureAttributesAsync()
    {
        if (RefuseWholeFileWrite()) return;
        var propertyPages = Identity.Project.Modules.Where(module => module.Kind == ModuleKind.PropertyPage)
            .Select(module => module.Name);
        ProcedureAttributesViewModel? vm = null;
        vm = new ProcedureAttributesViewModel(Document.Text, BufferPrefixLength, CaretOffset,
            (text, edits) => ReadOnlySections.WriteMemberAttributes(text, BufferPrefixLength, edits), localization,
            propertyPages, ConfirmMove)
        {
            IsPropertyPageModule = ModuleDefinition?.Kind == ModuleKind.PropertyPage
        };
        await windowManager.ShowDialog(vm);

        async Task<bool> ConfirmMove(string message)
        {
            var desktop = Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime;
            var owner = desktop?.Windows.OfType<DialogWindow>()
                .FirstOrDefault(window => window.IsVisible && ReferenceEquals(window.DataContext, vm));
            return await windowManager.MessageBox(message, buttons: MessageBoxButtons.OkCancel,
                icon: MessageBoxIcon.Warning, owner: owner) == MessageBoxResult.Ok;
        }
    }
}
