using System.Threading.Tasks;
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
        var vm = new ProcedureAttributesViewModel(Document.Text, BufferPrefixLength, CaretOffset,
            moduleDefinition?.Kind == ModuleKind.ClassModule,
            (text, edits) => ReadOnlySections.WriteMemberAttributes(text, BufferPrefixLength, edits), localization);
        await windowManager.ShowDialog(vm);
    }
}
