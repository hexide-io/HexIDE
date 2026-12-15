using AwesomeAssertions.Execution;
using HexIDE.IDE;
using HexIDE.Localization;
using HexIDE.Runtime.Components;
using HexIDE.Runtime.Serialization;
using HexIDE.VisualDesigner;

namespace HexIDE.Tests.ViewModels;

public class ComponentInstanceViewModelTests
{
    [AvaloniaFact]
    public void Setting_current_geometry_leaves_omitted_positions_unset_and_the_form_clean()
    {
        var source = """
            VERSION 5.00
            Begin VB.Form Form1
               ClientHeight = 4500
               ClientWidth = 6000
               Begin VB.CommandButton Command1
                  Width = 600
                  Height = 300
               End
            End
            """.ReplaceLineEndings("\r\n");
        var form = new FormDeserializer().Deserialize(TestHelpers.CreateProject(), source,
            Substitute.For<IDeserializeErrorSink>())!;
        var serializer = new FormSerializer();
        var saved = serializer.Serialize(form, "Form1.frm").frmText;
        var service = Substitute.For<IProjectService>();
        service.HasUnsavedChanges(form).Returns(_ => serializer.Serialize(form, "Form1.frm").frmText != saved);
        using var designer = new FormEditViewModel(null!, Substitute.For<IEventBus>(), service, null!, null!,
            Substitute.For<ISettingsService>(), Substitute.For<ILocalizationService>()).Initialize(form);
        var control = designer.Components.Single();
        var writes = new List<PropertyClass>();
        control.Instance.OnComponentPropertyChanged += (_, property) => writes.Add(property);
        var (left, top, width, height) = (control.Left, control.Top, control.Width, control.Height);

        control.Left = left;
        control.Top = top;
        control.Width = width;
        control.Height = height;
        designer.CommitLayout();

        using var assertions = new AssertionScope();
        writes.Should().BeEmpty();
        control.Instance.TryGetProperty(VBProperties.LeftProperty, out _).Should().BeFalse();
        control.Instance.TryGetProperty(VBProperties.TopProperty, out _).Should().BeFalse();
        designer.IsModified.Should().BeFalse();
    }
}
