using HexIDE.IDE;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using HexIDE.Runtime.Components;

namespace HexIDE.Runtime.ProjectElements;

public partial class ModuleDefinition : INotifyPropertyChanged
{
    /// <summary>Source encoding retained through saves and path changes.</summary>
    public Vb6TextEncoding TextEncoding { get; set; } = Vb6TextEncoding.Source;

    /// <summary>Whether the source read fell back to byte for byte, or null when unknown.</summary>
    public bool? ReadByteForByte { get; set; }

    /// <summary>
    /// Whether this module is plain text rather than a VB6 file, so it has no header and nothing is added as it's saved (#7797).
    /// </summary>
    /// <remarks>
    /// Decided as the module is read from its file, and kept until it's next read: an edit that makes the text look like a VB6 file's
    /// changes nothing. Only a project an add-in's type opened has any.
    /// </remarks>
    internal bool IsPlainText { get; set; }

    public string? UnfaithfulSaveReason { get; private set; }
    public UnfaithfulSaveCause UnfaithfulSaveCauses { get; private set; }

    public void MarkUnfaithfulToSave(UnfaithfulSaveCause cause, string developerReason)
    {
        UnfaithfulSaveCauses |= cause;
        UnfaithfulSaveReason ??= developerReason;
    }

    /// <summary>Takes back what an earlier read of the file refused, as its new text is read (#7797).</summary>
    internal void ForgetRefusalByFormat()
    {
        UnfaithfulSaveCauses &= ~UnfaithfulSaveCause.RefusedByFormat;
        if (CanSaveFaithfully) UnfaithfulSaveReason = null;
    }

    public bool CanSaveFaithfully => UnfaithfulSaveCauses == UnfaithfulSaveCause.None;

    public ProjectDefinition Owner { get; }
    public ModuleKind Kind { get; }

    private string? absolutePath;
    private string name;

    /// <summary>
    /// The module's code section: the file minus what its kind splits off at load.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For a <c>.bas</c> or <c>.cls</c> that is the body below the header, which is held apart in
    /// <see cref="OriginalHeader"/>. For a <c>.ctl</c> or <c>.pag</c> it is everything after the designer block's
    /// root <c>End</c>, the leading <c>Attribute</c> run included, with the designer block on the
    /// <see cref="FormPart"/>. Where the load recognised no header, or could not parse the designer block, nothing
    /// was split off and this is the whole file.
    /// </para>
    /// <para>
    /// <b>This used to say it was the full file, shown as-is in the code editor.</b> It was neither, for any kind
    /// that split something off. Since hexide-io/HexIDE#273 the code window shows the whole file, but as a prefix
    /// composed in front of this (<c>FormCodeText.Prefix</c>), split off again on every flush, so this still never
    /// holds the header the window shows.
    /// </para>
    /// </remarks>
    public string Code { get; private set; }

    public FormDefinition? FormPart { get; private set; }

    /// <summary>
    /// Attaches (or detaches) the designer half of a UserControl or PropertyPage.
    /// </summary>
    /// <remarks>
    /// The link is recorded on the form as well, because the answer is needed in both directions and only
    /// one of them can be reached by looking. Going the other way means scanning the project's modules for
    /// one holding this form, which is wrong during construction: a UserControl's module and its form part
    /// are joined here several statements before the module is added to the project, and anything asking
    /// in that window would conclude the form stands alone.
    /// </remarks>
    public void UpdateFormPart(FormDefinition? formPart)
    {
        FormPart?.SetOwningModule(null);
        FormPart = formPart;
        formPart?.SetOwningModule(this);
    }

    public string? AbsolutePath
    {
        get => absolutePath;
        set => SetField(ref absolutePath, value);
    }

    /// <summary>The project-line name before the loader adopted VB_Name; used to migrate personal state.</summary>
    public string? ProjectLineName { get; set; }

    public string Name
    {
        get => name;
        set => SetField(ref name, value);
    }

    public ModuleDefinition(ProjectDefinition owner, string name, ModuleKind kind)
    {
        Owner = owner;
        this.name = name;
        Kind = kind;
        // .bas/.cls keep their VB6 file header OUT of Code: ModuleFileFormat writes it in front on save, as
        // FormSerializer writes a form's designer block. The code window shows it all the same, as a greyed,
        // read-only prefix that the flush splits off again (#273), so typing in the window cannot reach the
        // header and Code stays the body. .ctl/.pag carry a FormPart through FormSerializer, which expects
        // the Attribute line to live in Code, so their new Code opens with it.
        Code = kind is ModuleKind.StandardModule or ModuleKind.ClassModule
            ? ""
            : $"Attribute VB_Name = \"{name}\"\r\n";
    }

    public void UpdateCode(string newCode)
    {
        if (Code == newCode) return;
        Code = newCode;
        OnPropertyChanged(nameof(Code));
    }

    /// <summary>
    /// A new UserControl or PropertyPage, joined to its designer half, as VB6's Add User Control and Add Property Page
    /// make one (#1538, measured): its code is the five <c>Attribute</c> lines VB6 writes, and nothing else.
    /// </summary>
    /// <remarks>
    /// A UserControl is <c>VB_Creatable = True</c> and a PropertyPage <c>False</c>; both are <c>VB_PredeclaredId =
    /// False</c>, unlike a form. <c>VB_Exposed = False</c> is what a Standard EXE project gets; an ActiveX Control
    /// project has not been measured.
    /// </remarks>
    public static ModuleDefinition NewDesigner(ProjectDefinition owner, string name, ModuleKind kind,
        IComponentClass rootClass)
    {
        var module = new ModuleDefinition(owner, name, kind);
        module.UpdateCode($"Attribute VB_Name = \"{name}\"\r\n"
                        + "Attribute VB_GlobalNameSpace = False\r\n"
                        + $"Attribute VB_Creatable = {(kind == ModuleKind.UserControl ? "True" : "False")}\r\n"
                        + "Attribute VB_PredeclaredId = False\r\n"
                        + "Attribute VB_Exposed = False\r\n");
        module.UpdateFormPart(FormDefinition.NewDesignerHalf(owner, rootClass, name,
            kind == ModuleKind.UserControl ? "VB.UserControl" : "VB.PropertyPage"));
        return module;
    }

    /// <summary>
    /// A <c>.bas</c> or <c>.cls</c> module's VB6 header exactly as it was read from disk, re-emitted verbatim on
    /// save with only its <c>Attribute VB_Name</c> retargeted, and shown as the code window's read-only header.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Regenerating a class header from the literal resets VB_Exposed, VB_Creatable, MultiUse and the
    /// data-binding keys — how VB6 encodes Instancing — on every save, including for files the user never
    /// opened. Preserving the original text is both safer and simpler than modelling those settings.
    /// </para>
    /// <para>
    /// <b>Null and empty mean different things, and this used to say a created module's was empty.</b>
    /// </para>
    /// <list type="bullet">
    /// <item><description><c>null</c> — never read from disk: a module HexIDE created. Its file will say the
    /// canonical literal, and the code window shows that.</description></item>
    /// <item><description><c>""</c> — read, and no header recognised, so <see cref="Code"/> holds the whole
    /// file. The code window adds nothing in front of it, and a save adds nothing either, unless the file has no
    /// <c>VB_Name</c> at all (hexide-io/HexIDE#472).</description></item>
    /// <item><description>anything else — the header as read.</description></item>
    /// </list>
    /// <para>
    /// <c>ModuleFileFormat.BufferHeader</c> tells the first two apart by this; <c>ModuleFileFormat.ToFileContent</c>
    /// by whether the body carries a <c>VB_Name</c>.
    /// </para>
    /// </remarks>
    public string? OriginalHeader { get; private set; }

    /// <summary>Load-time file-line permutation for migrating historical sidecar marks; null when no lines moved.</summary>
    public int[]? LoadedLineMap { get; set; }
    public int LoadedOldHeaderLines { get; set; }

    public void RecordOriginalHeader(string? header) => OriginalHeader = header;

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    protected bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }
}
