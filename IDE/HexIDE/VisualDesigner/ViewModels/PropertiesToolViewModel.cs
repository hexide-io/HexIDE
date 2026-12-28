using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using HexIDE.Runtime.Serialization;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data;
using HexIDE.Runtime.BuiltinTypes;
using HexIDE.Runtime.Components;
using HexIDE.Utils;
using HexIDE.VisualDesigner.Commands;
using HexIDE.IDE;
using HexIDE.Events;
using HexIDE.Forms.ViewModels;
using HexIDE.Runtime.ProjectElements;
using HexIDE.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using Dock.Model.Mvvm.Controls;
using PropertyChanged.SourceGenerator;
using R3;
using Serilog;
using HexIDE.Imaging;

namespace HexIDE.VisualDesigner;

public partial class PropertiesToolViewModel : Tool
{
    private sealed class PositionOverflowException(string message) : Exception(message);

    internal Func<(PixelSize Bounds, double Scaling)?> PrimaryScreen { get; init; } = DesignerClassCalls.PrimaryScreen;

    public IEventBus EventBus { get; }
    private readonly IWindowManager windowManager;
    private readonly ILocalizationService localization;
    private ModuleDefinition? currentModule;

    /// <summary>
    /// Localized property-grid description (key <c>Str.PropDesc.{name}</c>) with the English text
    /// embedded in <c>HexIDE.Core</c> as the fallback. Property names stay English (VB6 API identifiers).
    /// </summary>
    internal string ResolvePropertyDescription(PropertyClass propertyClass) =>
        localization.GetPropertyDescription(propertyClass.Name) ?? propertyClass.Description;

    /// <summary>Localized property-grid category header (key <c>Str.PropCategory.{category}</c>),
    /// falling back to the English enum name.</summary>
    internal string ResolveCategoryHeader(PropertyCategory category)
    {
        var key = $"Str.PropCategory.{category}";
        var value = localization.GetString(key);
        return string.IsNullOrEmpty(value) || value == key ? category.ToString() : value;
    }
    public ObservableCollection<ComponentInstanceViewModel>? ComponentsProxy => currentDocument?.SelectableComponents;
    public ObservableCollection<BasePropertyViewModel> Properties { get; } = new();
    public ObservableCollection<BasePropertyViewModel> CategorizedProperties { get; } = new();
    [Notify] private BasePropertyViewModel? selectedProperty;
    [Notify] private string filterText = "";
    private BasePropertyViewModel[] allProperties = [];
    private BasePropertyViewModel[] allCategorizedProperties = [];

    private void CaptureProperties()
    {
        allProperties = Properties.ToArray();
        allCategorizedProperties = CategorizedProperties.ToArray();
        OnFilterTextChanged();
    }

    private void OnFilterTextChanged()
    {
        var matches = allProperties.Where(p => p.Name.Contains(FilterText ?? "", StringComparison.OrdinalIgnoreCase)).ToHashSet();
        // Emptying the lists below makes the view's list drop its selection, which its binding writes back here (#7855).
        var selected = SelectedProperty;
        foreach (var category in allCategorizedProperties.OfType<PropertyCategoryViewModel>())
            foreach (var property in allProperties.Where(p => p.ModelledProperty?.Category == category.Category))
                property.IsVisible = category.IsExpanded;
        Properties.Clear();
        foreach (var property in allProperties.Where(matches.Contains))
            Properties.Add(property);
        CategorizedProperties.Clear();
        foreach (var row in allCategorizedProperties)
        {
            if (row is not PropertyCategoryViewModel && matches.Contains(row) ||
                row is PropertyCategoryViewModel category && matches.Any(p => p.ModelledProperty?.Category == category.Category))
                CategorizedProperties.Add(row);
        }
        SelectedProperty = selected != null && matches.Contains(selected) ? selected : null;
    }

    // By name, since a form's BorderStyle and a label's are two properties of one name, and a row the designer can't read has none
    // of its own. Missing either would select Caption, and the next key typed would replace it (#7855).
    private string? lastSelectedName;

    public ComponentInstanceViewModel? SelectedComponentProxy
    {
        get => currentDocument?.SelectedComponent;
        set
        {
            if (currentDocument != null)
                currentDocument.SelectedComponent = value;
        }
    }

    private System.IDisposable? currentDocumentSub;
    private FormEditViewModel? currentDocument;
    private ComponentInstanceViewModel? currentComponent;

    public PropertiesToolViewModel(IDocumentDockService documentDockService,
        IEventBus eventBus,
        IWindowManager windowManager,
        ILocalizationService localization)
    {
        EventBus = eventBus;
        this.windowManager = windowManager;
        this.localization = localization;
        localization.BindTitle(this, "Str.Tool.Properties.Title");
        localization.LanguageChanged += () =>
        {
            foreach (var property in allProperties.Concat(Properties).Distinct())
                property.RefreshLocalization();
            foreach (var category in allCategorizedProperties.Concat(CategorizedProperties).OfType<PropertyCategoryViewModel>().Distinct())
                category.RefreshHeader();
        };
        CanPin = false;
        CanClose = true;

        documentDockService
            .ObservePropertyChanged(x => x.ActiveDocument)
            .Subscribe(ShowDocument);
        eventBus.Subscribe<ModulePropertiesSelectedEvent>(e =>
        {
            if (e.Module != null)
                ShowModule(e.Module);
            else if (currentModule != null)
                ShowDocument(documentDockService.ActiveDocument);
        });
    }

    private void ShowDocument(BaseEditorWindowViewModel? document)
    {
        if (document is CodeEditorViewModel { ModuleDefinition: { } module })
        {
            ShowModule(module);
            return;
        }
        // The document service announces the active document at every change of focus. Rebuilding the rows of the one already
        // shown would take them from under the click that moved the focus here (#7855).
        if (document is FormEditViewModel && ReferenceEquals(document, currentDocument))
            return;
        currentModule = null;
        allProperties = [];
        allCategorizedProperties = [];
        SelectedProperty = null;
        Properties.Clear();
        CategorizedProperties.Clear();
        currentDocumentSub?.Dispose();
        currentDocument = null;
        OnPropertyChanged(nameof(ComponentsProxy));
        if (currentComponent != null)
        {
            currentComponent.Instance.OnComponentPropertyChanged -= OnComponentValueChanged;
            currentComponent = null;
        }
        if (document is FormEditViewModel formEditViewModel)
        {
            currentDocument = formEditViewModel;
            OnPropertyChanged(nameof(ComponentsProxy));
            currentDocumentSub = formEditViewModel.ObservePropertyChanged(y => y.SelectedComponent)
                .Subscribe(component =>
                {
                    Properties.Clear();
                    CategorizedProperties.Clear();

                    if (currentComponent != null)
                    {
                        currentComponent.Instance.OnComponentPropertyChanged -= OnComponentValueChanged;
                        currentComponent = null;
                    }

                    if (component != null)
                    {
                        currentComponent = component;
                        var project = formEditViewModel.FormDefinition?.Owner;
                        // A raw line is read by the format of the project the form is in; a designer showing no form has none.
                        var rawFormat = project is null ? null : ProjectFormats.Find(project);
                        var unreadable = ((project?.FormFormat ?? rawFormat) as IUnreadableDesignerProperties)?
                            .UnreadableProperties(component.Instance).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
                        Dictionary<PropertyClass, BasePropertyViewModel> properties = new();
                        foreach (var propertyClass in PropertyText.InWindowOrder(component.Instance.BaseClass))
                        {
                            var prop = properties[propertyClass] = unreadable.Contains(propertyClass.Name)
                                ? new UnreadablePropertyViewModel(this, propertyClass, localization)
                                : new PropertyViewModel(this, propertyClass, Displayed(component.Instance, propertyClass));
                            Properties.Add(prop);
                        }
                        foreach (var categoryGroup in PropertyText.InWindowOrder(component.Instance.BaseClass).GroupBy(p => p.Category))
                        {
                            CategorizedProperties.Add(new PropertyCategoryViewModel(this, categoryGroup.Key));
                            foreach (var propertyClass in categoryGroup.OrderBy(prop => prop.Name))
                            {
                                var prop = properties[propertyClass];
                                CategorizedProperties.Add(prop);
                            }
                        }

                        foreach (var raw in rawFormat is null ? [] : component.Instance.UnknownRawProperties.Where(raw =>
                                     !unreadable.Contains(raw.Name) &&
                                     (!properties.ContainsKey(VBProperties.DesignIndexProperty)
                                      || !raw.Name.Equals("Index", StringComparison.OrdinalIgnoreCase))))
                        {
                            var row = new RawPropertyViewModel(raw, localization, rawFormat!);
                            Properties.Add(row);
                            CategorizedProperties.Add(row);
                        }

                        SelectedProperty = Properties.FirstOrDefault(row => row.Name.Equals(lastSelectedName, StringComparison.OrdinalIgnoreCase)) ??
                                           /* hardcoded default properties */
                                           properties.GetValueOrDefault(VBProperties.CaptionProperty) ??
                                           properties.GetValueOrDefault(VBProperties.IntervalProperty) ??
                                           properties.GetValueOrDefault(VBProperties.ShapeProperty) ??
                                           properties.GetValueOrDefault(VBProperties.NameProperty);

                        currentComponent.Instance.OnComponentPropertyChanged += OnComponentValueChanged;
                    }

                    CaptureProperties();
                    OnPropertyChanged(nameof(SelectedComponentProxy));
                });
        }
    }

    private void ShowModule(ModuleDefinition? module)
    {
        // Announced again at a change of focus, as a designer is: the row stays, for the click that moved the focus here.
        if (module != null && ReferenceEquals(module, currentModule) && allProperties is [PropertyViewModel shown])
        {
            shown.UpdateValueNoRaise(module.Name);
            return;
        }
        currentDocumentSub?.Dispose();
        currentDocumentSub = null;
        currentDocument = null;
        if (currentComponent != null)
            currentComponent.Instance.OnComponentPropertyChanged -= OnComponentValueChanged;
        currentComponent = null;
        currentModule = module;
        Properties.Clear();
        CategorizedProperties.Clear();
        SelectedProperty = null;
        OnPropertyChanged(nameof(ComponentsProxy));
        OnPropertyChanged(nameof(SelectedComponentProxy));
        allProperties = [];
        allCategorizedProperties = [];
        if (module == null)
            return;
        var row = new PropertyViewModel(this, VBProperties.NameProperty, module.Name);
        Properties.Add(row);
        CategorizedProperties.Add(row);
        SelectedProperty = row;
        CaptureProperties();
    }

    private void RenameModule(object? value)
    {
        var module = currentModule!;
        var proposed = value as string;
        // Nothing in a plain file says its name, so there's nothing for a rename to change (#7797).
        var refusal = module.IsPlainText && proposed != module.Name
            ? string.Format(localization.GetString("Str.ContributedProject.PlainModuleRename"), module.Name)
            : !ProjectNaming.IsValidName(proposed)
            ? string.Format(localization.GetString("Str.Naming.Msg.NotAVb6Name"), proposed)
            : ProjectNaming.IsNameTaken(module.Owner, proposed!, DocumentIdentity.For(module))
                ? string.Format(localization.GetString("Str.Naming.Msg.DocumentNameTaken"), proposed)
                : null;
        try
        {
            if (refusal != null)
                throw new DataValidationException(refusal);
            if (module.Name == proposed)
                return;
            if (module.FormPart is { } form)
            {
                form.Components[0].SetProperty(VBProperties.NameProperty, proposed!);
                form.NotifyRootPropertiesChanged();
            }
            module.Name = proposed!;
            if (module.FormPart is { } designer)
                EventBus.Publish(new FormLayoutChangedEvent(designer));
            EventBus.Publish(new DocumentNameChangedEvent(DocumentIdentity.For(module)));
        }
        catch (DataValidationException e)
        {
            windowManager.MessageBox(e.Message, icon: MessageBoxIcon.Error).ListenErrors();
            var row = (PropertyViewModel)Properties[0];
            Avalonia.Threading.Dispatcher.UIThread.Post(() => row.UpdateValueNoRaise(module.Name));
        }
    }

    private void OnComponentValueChanged(ComponentInstance instance, PropertyClass property)
    {
        // A position is shown with what decides its units and the frame round a form, which another property can change.
        foreach (var prop in allProperties.OfType<PropertyViewModel>())
        {
            if (prop.PropertyClass == property || DesignerClassCalls.IsPosition(prop.PropertyClass))
                prop.UpdateValueNoRaise(Displayed(instance, prop.PropertyClass));
        }
    }

    /// <summary>
    /// The value a row shows: the object's own, except a position, which is shown as VB6's window shows it, in its
    /// container's ScaleMode, and a form's own size with its frame, in twips (#1636). The model holds pixels. The units come
    /// from the positions service the provider registered (#5758), and where it can't say, the row shows the model's value.
    /// So does the spelling, such as VB6's exponent form for a large whole twip, which the provider gives as text (#6414).
    /// </summary>
    private object? Displayed(ComponentInstance instance, PropertyClass property)
    {
        var current = instance.GetBoxedPropertyOrDefault(property);
        if (current is not double pixels || !DesignerClassCalls.IsPosition(property)
            || currentDocument?.FormDefinition is not { } form
            || DesignerClassCalls.ShownPosition(form, instance, property, pixels) is not { } shown)
            return current;
        return shown.Text ?? (object)shown.Value;
    }

    private void OnSelectedPropertyChanged()
    {
        if (selectedProperty is { } property and not PropertyCategoryViewModel)
            lastSelectedName = property.Name;
    }

    internal static bool IsPicture(PropertyClass property) =>
        property == VBProperties.PictureProperty || property == VBProperties.IconProperty
        || property == VBProperties.MouseIconProperty || property == VBProperties.DragIconProperty;

    internal static string? FormatPictureValue(object? value)
    {
        if (value == null) return "(None)";
        if (FrxImageHelper.PicturePayload(value as byte[]) is not { } payload) return value.ToString();

        if (payload.Length >= 44 && BinaryPrimitives.ReadUInt32LittleEndian(payload) == 1
            && payload.AsSpan(40).StartsWith(" EMF"u8))
            return "(Metafile)";
        if (payload.AsSpan().StartsWith("GIF8"u8))
            return "(Bitmap)";

        return FrxImageHelper.DetectKind(payload) switch
        {
            FrxImageHelper.FrxBlobKind.Icon => "(Icon)",
            FrxImageHelper.FrxBlobKind.Bitmap or FrxImageHelper.FrxBlobKind.Jpeg => "(Bitmap)",
            _ => value.ToString(),
        };
    }

    internal async Task LoadPictureAsync(PropertyClass property)
    {
        if (!IsPicture(property) || currentDocument is not { } document
            || document.SelectedComponent is not { } component) return;
        string? path = null;
        try
        {
            var paths = await windowManager.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = localization.GetString("Str.Tool.Properties.LoadPicture"),
                AllowMultiple = false,
            });
            if (paths == null || paths.Count == 0) return;
            path = paths[0];
            var bytes = await File.ReadAllBytesAsync(path);
            var payload = FrxImageHelper.PicturePayload(bytes) ?? bytes;
            // A picture too large to preview is still a picture, as it is to VB6: it's set, and the designer shows a
            // placeholder in its place (#5461).
            var outcome = FrxImageHelper.Decode(payload, PictureLimits.Preview, out var bitmap);
            bitmap?.Dispose();
            if (outcome == PictureDecodeOutcome.Undecodable) throw new InvalidDataException();

            // The framing is measured in docs/vb6-fidelity-oracle/serialization--file-format-fidelity.md.
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(payload.Length + 8);
            writer.Write(0x746c);
            writer.Write(payload.Length);
            writer.Write(payload);
            var record = stream.ToArray();
            var instance = component.Instance;
            var before = instance.GetBoxedPropertyOrUnset(property);
            instance.SetUntypedProperty(property, record);
            document.PushSetPropertyCommand(instance, property, before, record);
        }
        catch (NotImplementedException e)
        {
            await windowManager.MessageBox(string.Format(localization.GetString("Str.ProjectRunner.NotImplementedYet"),
                e.Message), icon: MessageBoxIcon.Error);
        }
        catch (Exception)
        {
            await windowManager.MessageBox(string.Format(localization.GetString("Str.Tool.Properties.LoadPictureFailed"),
                path), icon: MessageBoxIcon.Error);
        }
    }

    internal static byte[]? ExportablePicture(PropertyClass property, object? value) =>
        property == VBProperties.PictureProperty || property == VBProperties.IconProperty
        || property == VBProperties.MouseIconProperty || property == VBProperties.DragIconProperty
            ? FrxImageHelper.PicturePayload(value as byte[]) : null;

    internal async Task ExportPictureAsync(PropertyClass property, object? value)
    {
        if (ExportablePicture(property, value) is not { } payload) return;
        try
        {
            var extension = FrxImageHelper.DetectKind(payload) switch
            {
                FrxImageHelper.FrxBlobKind.Bitmap => "bmp",
                FrxImageHelper.FrxBlobKind.Icon => "ico",
                FrxImageHelper.FrxBlobKind.Cursor => "cur",
                FrxImageHelper.FrxBlobKind.Jpeg => "jpg",
                FrxImageHelper.FrxBlobKind.Gif => "gif",
                FrxImageHelper.FrxBlobKind.Png => "png",
                _ => "bin",
            };
            var path = await windowManager.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = localization.GetString("Str.Tool.Properties.ExportPicture"),
                SuggestedFileName = property.Name + "." + extension,
                ShowOverwritePrompt = false,
                DefaultExtension = extension,
            });
            if (path == null) return;
            var existing = File.Exists(path);
            if (existing && await windowManager.MessageBox(
                    string.Format(localization.GetString("Str.Tool.Properties.ReplacePicture"), path),
                    localization.GetString("Str.Tool.Properties.ExportPictureTitle"),
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    layout: MessageBoxLayout.SecondButtonDefault) != MessageBoxResult.Yes)
                return;

            if (existing) AtomicFileWriter.WriteAllBytes(path, payload);
            else
            {
                // A file arriving after the check was not included in the user's consent.
                using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.Write(payload);
                stream.Flush(flushToDisk: true);
            }
        }
        catch (Exception e)
        {
            await windowManager.MessageBox(string.Format(localization.GetString("Str.Tool.ProtocolInspector.ExportFailed"),
                e.Message), icon: MessageBoxIcon.Error);
        }
    }

    public void UpdateValue(PropertyClass propertyClass, object? value)
    {
        if (currentModule != null && propertyClass == VBProperties.NameProperty)
        {
            RenameModule(value);
            return;
        }
        if (currentDocument == null || currentDocument.SelectedComponent == null)
            return;

        var instance = currentDocument.SelectedComponent.Instance;
        if (propertyClass == VBProperties.NameProperty && value is string proposed
            && ComponentNaming.ArrayCreationHolder(instance, proposed,
                currentDocument.AllComponents.Select(c => c.Instance)) is { } holder)
        {
            ConfirmControlArray(currentDocument, holder, instance, proposed).ListenErrors();
            return;
        }
        var before = instance.GetBoxedPropertyOrUnset(propertyClass);
        object? after = before;
        bool committed = false;
        bool clamped = false;

        try
        {
            if (DesignerSizeValidation.Refuses(propertyClass, value))
                throw new DataValidationException(localization.GetString("Str.Tool.Properties.InvalidValue"));

            // A position is typed in the units its row shows, and kept in pixels (#1636).
            if (DesignerClassCalls.IsPosition(propertyClass) && currentDocument.FormDefinition is { } form)
                value = ModelPosition(form, instance, propertyClass, value, out clamped);
            if (value is string stringValue)
            {
                if (propertyClass.TryParseString(stringValue, out var typedValue))
                {
                    instance.SetUntypedProperty(propertyClass, typedValue);
                    after = typedValue;
                    committed = true;
                }
                else throw new Exception();
            }
            else if (value == null)
            {
                instance.SetUntypedProperty(propertyClass, null);
                after = null;
                committed = true;
            }
            else if (value.GetType() == propertyClass.PropertyType)
            {
                instance.SetUntypedProperty(propertyClass, value);
                after = value;
                committed = true;
            }
            else throw new Exception();
        }
        catch (PositionOverflowException e)
        {
            windowManager.MessageBox(e.Message, icon: MessageBoxIcon.Warning).ListenErrors();
        }
        catch (DataValidationException e)
        {
            windowManager.MessageBox(e.Message, icon: MessageBoxIcon.Error).ListenErrors();
        }
        catch (Exception e)
        {
            Log.Error(e, "Invalid property value");
            windowManager.MessageBox(localization.GetString("Str.Tool.Properties.InvalidValue"), icon: MessageBoxIcon.Error).ListenErrors();
        }

        if (committed)
        {
            try
            {
                currentDocument.PushSetPropertyCommand(instance, propertyClass, before, after);
            }
            catch (NotImplementedException)
            {
                committed = false;
                windowManager.MessageBox(localization.GetString("Str.Shell.NotImplemented"), icon: MessageBoxIcon.Error).ListenErrors();
            }
        }

        // A refused value goes back to what the object holds. The row kept showing it, so after the refusal the
        // grid displayed a value the control did not have, and a caller reading the row back saw the change it
        // had just been refused (#625). POSTED, and measured to need it: this runs inside the row's binding
        // writing to its source, and a change raised during that write is not carried back to the text box.
        // A clamp needs the same posted update, even if the model already held the bound (#5762).
        if ((!committed || clamped) && Properties.OfType<PropertyViewModel>().FirstOrDefault(p => p.PropertyClass == propertyClass) is { } row)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => row.UpdateValueNoRaise(Displayed(instance, propertyClass)));
    }

    private async Task ConfirmControlArray(FormEditViewModel document, ComponentInstance holder,
        ComponentInstance target, string name)
    {
        if (await windowManager.MessageBox(string.Format(localization.GetString("Str.Naming.Msg.CreateControlArray"), name),
                buttons: MessageBoxButtons.YesNo, icon: MessageBoxIcon.Warning) == MessageBoxResult.Yes
            && ComponentNaming.ArrayCreationHolder(target, name, document.AllComponents.Select(c => c.Instance)) == holder)
            document.CreateControlArray(holder, target, name);
        // The binding is still writing when an already-answered dialog completes synchronously.
        if (currentDocument == document && document.SelectedComponent?.Instance == target
            && Properties.OfType<PropertyViewModel>().FirstOrDefault(p => p.PropertyClass == VBProperties.NameProperty) is { } row)
            Avalonia.Threading.Dispatcher.UIThread.Post(() => row.UpdateValueNoRaise(Displayed(target, VBProperties.NameProperty)));
    }

    // The model's pixels for a position typed into its row, or the value as it came when it is not a number, which the
    // rest of UpdateValue refuses. A number with no pixels, or one the positions service can't convert (#5758), is refused
    // there too, so nothing changes.
    private object? ModelPosition(FormDefinition form, ComponentInstance instance, PropertyClass property, object? value,
        out bool clamped)
    {
        clamped = false;
        var units = value switch
        {
            double d => (double?)d,
            string text when PropertyText.TryParse(property, text.Trim(), out var parsed) && parsed is double d => d,
            _ => null,
        };
        if (units is not { } shown)
            return value;
        var (pixels, refusal, bounded) = DesignerClassCalls.BoundedPositionPixels(form, instance, property, shown, PrimaryScreen);
        clamped = bounded.HasValue;
        return refusal switch
        {
            DesignerClassCalls.PositionRefusal.Overflow =>
                throw new PositionOverflowException(localization.GetString("Str.Tool.Properties.Overflow")),
            DesignerClassCalls.PositionRefusal.InvalidValue =>
                throw new DataValidationException(localization.GetString("Str.Tool.Properties.InvalidValue")),
            _ => pixels ?? throw new ArgumentOutOfRangeException(nameof(value)),
        };
    }
}

public abstract partial class BasePropertyViewModel : ObservableObject
{
    /// <summary>
    /// What a row is called to anything that cannot see it: a screen reader, or automation addressing the row by
    /// name. Without it each row was named after its view model's type, every row alike. (#526)
    /// </summary>
    public abstract string AccessibleName { get; }

    public virtual string Name => AccessibleName;
    public virtual string Description => "";

    internal virtual PropertyClass? ModelledProperty => null;

    internal void RefreshLocalization()
    {
        if (ModelledProperty != null)
            OnPropertyChanged(nameof(Description));
        if (this is IReadOnlyPropertyRow)
            OnPropertyChanged(nameof(IReadOnlyPropertyRow.Value));
    }

    [Notify] private bool isVisible = true;
}

public partial class PropertyCategoryViewModel : BasePropertyViewModel
{
    private readonly PropertiesToolViewModel parent;
    private readonly PropertyCategory category;
    [Notify] private bool isExpanded = true;

    public PropertyCategoryViewModel(PropertiesToolViewModel parent, PropertyCategory category)
    {
        this.parent = parent;
        this.category = category;
    }

    private void OnIsExpandedChanged()
    {
        foreach (var property in parent.Properties)
        {
            if (property.ModelledProperty?.Category == category)
                property.IsVisible = IsExpanded;
        }
    }

    public string Header => parent.ResolveCategoryHeader(category);

    internal void RefreshHeader()
    {
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(AccessibleName));
    }

    internal PropertyCategory Category => category;

    public override string AccessibleName => Header;
}

public partial class PropertyViewModel : BasePropertyViewModel
{
    private readonly PropertiesToolViewModel parent;

    public PropertyViewModel(PropertiesToolViewModel parent,
        PropertyClass propertyClass,
        object? value)
    {
        this.parent = parent;
        PropertyClass = propertyClass;
        Name = propertyClass.Name;
        this.value = value;
        LoadPictureCommand = new AsyncRelayCommand(() => parent.LoadPictureAsync(PropertyClass));
        ExportPictureCommand = new AsyncRelayCommand(() => parent.ExportPictureAsync(PropertyClass, Value), () => CanExportPicture);
    }

    public void OnValueChanged()
    {
        parent.UpdateValue(PropertyClass, Value);
        OnPropertyChanged(nameof(CanExportPicture));
        ExportPictureCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(Value));
    }

    internal void ClearPicture()
    {
        if (CanLoadPicture && Value != null)
            parent.UpdateValue(PropertyClass, null);
    }

    public bool CanLoadPicture => PropertiesToolViewModel.IsPicture(PropertyClass);

    public IAsyncRelayCommand LoadPictureCommand { get; }

    public bool CanExportPicture => PropertiesToolViewModel.ExportablePicture(PropertyClass, Value) != null;

    public IAsyncRelayCommand ExportPictureCommand { get; }

    public override string Name { get; }

    public override string AccessibleName => Name;
    [Notify] private object? value;
    public override string Description => parent.ResolvePropertyDescription(PropertyClass);

    public PropertyClass PropertyClass { get; }
    internal override PropertyClass ModelledProperty => PropertyClass;

    public void UpdateValueNoRaise(object? newValue)
    {
        this.value = newValue;
        OnPropertyChanged(nameof(Value));
        OnPropertyChanged(nameof(CanExportPicture));
        ExportPictureCommand.NotifyCanExecuteChanged();
    }
}

internal interface IReadOnlyPropertyRow
{
    string Name { get; }
    string Value { get; }
}

internal sealed class UnreadablePropertyViewModel(PropertiesToolViewModel parent, PropertyClass property, ILocalizationService localization)
    : BasePropertyViewModel, IReadOnlyPropertyRow
{
    internal override PropertyClass ModelledProperty => property;
    public override string AccessibleName => property.Name;
    public override string Description => parent.ResolvePropertyDescription(property);
    public string Value => localization.GetString("Str.Tool.Properties.Binary");
}

public sealed class RawPropertyViewModel : BasePropertyViewModel, IReadOnlyPropertyRow
{
    private readonly ComponentInstance.UnknownRawProperty raw;
    private readonly IProjectFileFormat format;
    private readonly ILocalizationService localization;

    public RawPropertyViewModel(ComponentInstance.UnknownRawProperty raw, ILocalizationService localization, IProjectFileFormat format)
    {
        this.format = format;
        this.raw = raw;
        this.localization = localization;
    }

    public override string Name => raw.Name;
    public override string AccessibleName => Name;
    public string Value => raw.Records is { Count: > 0 } || raw.Lines.Any(format.IsCompanionCitation)
        ? localization.GetString("Str.Tool.Properties.Binary")
        : string.Join(Environment.NewLine, raw.Lines.Select((line, index) =>
            index == 0 && line.IndexOf('=') is var split && split >= 0 ? line[(split + 1)..].Trim() : line));
}
