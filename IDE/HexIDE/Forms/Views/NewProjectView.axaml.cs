using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using HexIDE.Forms.ViewModels;

namespace HexIDE.Forms.Views;

public partial class NewProjectView : UserControl
{
    public NewProjectView()
    {
        InitializeComponent();
        // A list takes Enter for itself, to select its item, and the page's default button never sees it (#8467).
        TemplateList.AddHandler(KeyDownEvent, (_, e) => OnEnter(e, OpenTemplate), RoutingStrategies.Tunnel);
        RecentList.AddHandler(KeyDownEvent, (_, e) => OnEnter(e, OpenRecent), RoutingStrategies.Tunnel);
        FileList.AddHandler(KeyDownEvent, (_, e) => OnEnter(e, () => OpenEntry(EntryAt(e), byKeyboard: true)), RoutingStrategies.Tunnel);
    }

    private static void OnEnter(KeyEventArgs e, Action open)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
            return;
        e.Handled = true;
        open();
    }

    private static FileSystemEntryViewModel? EntryAt(RoutedEventArgs e) =>
        (e.Source as Control)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as FileSystemEntryViewModel;

    private void TemplateDoubleTap(object? sender, TappedEventArgs e) => OpenTemplate();

    private void OpenTemplate()
    {
        if (DataContext is NewProjectViewModel vm)
        {
            if (vm.OkNew.CanExecute(null))
                vm.OkNew.Execute(null);
        }
    }

    private void FileBrowserDoubleTap(object? sender, TappedEventArgs e) =>
        OpenEntry((DataContext as NewProjectViewModel)?.FileBrowser.SelectedEntry, byKeyboard: false);

    private void OpenEntry(FileSystemEntryViewModel? selected, bool byKeyboard)
    {
        if (DataContext is not NewProjectViewModel vm || selected == null)
            return;

        if (selected.IsDirectory)
        {
            vm.FileBrowser.NavigateToDirectory(selected.FullPath);
            if (!byKeyboard)
                return;
            // The item that had the focus is gone with its folder.
            FileList.UpdateLayout();
            (FileList.ContainerFromIndex(0) ?? ProjectFileName).Focus(NavigationMethod.Tab);
        }
        else
        {
            // Double-click a file → open it
            vm.FileBrowser.FileName = selected.Name;
            if (vm.OkExisting.CanExecute(null))
                vm.OkExisting.Execute(null);
        }
    }

    private void RecentProjectDoubleTap(object? sender, TappedEventArgs e) => OpenRecent();

    private void OpenRecent()
    {
        if (DataContext is NewProjectViewModel vm)
        {
            if (vm.OkRecent.CanExecute(null))
                vm.OkRecent.Execute(null);
        }
    }
}