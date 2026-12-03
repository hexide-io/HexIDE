using System.Linq;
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
        var propertyPages = Identity.Project.Modules.Where(module => module.Kind == ModuleKind.PropertyPage)
            .Select(module => module.Name);
        var vm = new ProcedureAttributesViewModel(Document.Text, BufferPrefixLength, CaretOffset,
            (text, edits) => ReadOnlySections.WriteMemberAttributes(text, BufferPrefixLength, edits), localization,
            propertyPages);
        await windowManager.ShowDialog(vm);
    }
}
