using System.Windows;
using System.Windows.Media;
using ClipMate.App.ViewModels;
using ClipMate.App.Views.Options;
using ClipMate.Core.Models.Configuration;
using ClipMate.Core.Services.Abstractions;
using DevExpress.Xpf.Editors;
using FakeItEasy;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Unit.Views;

/// <summary>
/// The Fonts tab's size boxes write the chosen size back, since a SpinEdit's Value binds one way by default.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class FontsOptionsControlTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task SizeBoxes_SpunUp_SetTheViewModelSizes()
    {
        // Arrange: a chosen font for each, so their size boxes are enabled
        var configuration = new ClipMateConfiguration();
        configuration.Appearance.ClipListFontFamily = "Arial";
        configuration.Appearance.ControlsFontFamily = "Arial";
        var configurationService = A.Fake<IConfigurationService>();
        A.CallTo(() => configurationService.Configuration).Returns(configuration);
        var viewModel = new FontsOptionsViewModel(configurationService, ["Arial"]);
        viewModel.LoadAsync();
        var window = new Window
        {
            Content = new FontsOptionsControl { DataContext = viewModel },
            Left = -20000,
            Top = -20000,
            Width = 700,
            Height = 400,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        window.Show();

        try
        {
            var sizeBoxes = DescendantsOf<SpinEdit>(window).ToList();

            // Act
            sizeBoxes[0].SpinUp();
            sizeBoxes[1].SpinUp();
            sizeBoxes[1].SpinUp();

            // Assert
            await Assert.That(sizeBoxes.Count).IsEqualTo(2);
            await Assert.That(viewModel.ClipListFontSize).IsEqualTo(FontsOptionsViewModel.DefaultSize + 1);
            await Assert.That(viewModel.ControlsFontSize).IsEqualTo(FontsOptionsViewModel.DefaultSize + 2);
        }
        finally
        {
            window.Close();
        }
    }

    private static IEnumerable<T> DescendantsOf<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
                yield return match;

            foreach (var descendant in DescendantsOf<T>(child))
                yield return descendant;
        }
    }
}
