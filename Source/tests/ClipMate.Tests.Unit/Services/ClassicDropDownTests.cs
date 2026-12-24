using System.Windows;
using System.Windows.Controls;
using ClipMate.App.Services;
using TUnit.Core.Executors;

namespace ClipMate.Tests.Unit.Services;

/// <summary>
/// Classic rolls up to a slim bar and drops down again at the size it had, and stays down while something needs it.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class ClassicDropDownTests
{
    private static readonly TimeSpan _longAgo = TimeSpan.FromMinutes(1);

    [Test]
    public async Task StayDownReason_NothingNeedsIt_RollsUp()
    {
        // Act
        var reason = ClassicDropDown.StayDownReason(false, false, _longAgo, false, false);

        // Assert
        await Assert.That(reason).IsNull();
    }

    [Test]
    [Arguments(true, false, false, false, "it is tacked")]
    [Arguments(false, true, false, false, "QuickPaste GoBack is on")]
    [Arguments(false, false, true, false, "a dialog is open")]
    [Arguments(false, false, false, true, "clips are being dragged")]
    public async Task StayDownReason_SomethingNeedsIt_StaysDown(bool isTacked, bool goBack, bool hasOpenDialog, bool isDragging, string expected)
    {
        // Act
        var reason = ClassicDropDown.StayDownReason(isTacked, goBack, _longAgo, hasOpenDialog, isDragging);

        // Assert
        await Assert.That(reason).IsEqualTo(expected);
    }

    [Test]
    public async Task StayDownReason_JustDroppedDown_StaysDown()
    {
        // Act
        var reason = ClassicDropDown.StayDownReason(false, false, TimeSpan.FromMilliseconds(499), false, false);

        // Assert
        await Assert.That(reason).IsEqualTo("dropped down 499 ms ago");
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task RollUp_LeavesOnlyTheBar_AndDropDownRestoresTheHeight()
    {
        // Arrange
        using var classic = new Classic();

        // Act
        classic.DropDown.RollUp();
        classic.Window.UpdateLayout();
        var rolledUp = (classic.Window.Height, classic.Window.MinHeight, classic.Window.MaxHeight);
        classic.DropDown.DropDown();
        classic.Window.UpdateLayout();

        // Assert: the height can't be changed while it is rolled up
        await Assert.That(rolledUp.Height).IsBetween(60, 120);
        await Assert.That(rolledUp.MinHeight).IsEqualTo(rolledUp.Height);
        await Assert.That(rolledUp.MaxHeight).IsEqualTo(rolledUp.Height);
        await Assert.That(classic.Window.Height).IsEqualTo(500);
        await Assert.That(classic.Body.IsVisible).IsTrue();
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task RollUp_AfterResizing_RemembersTheNewHeight()
    {
        // Arrange
        using var classic = new Classic();
        classic.Window.Height = 620;

        // Act
        classic.DropDown.RollUp();
        classic.DropDown.KeepSize();

        // Assert
        await Assert.That(classic.DropDown.DroppedHeight).IsEqualTo(620);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task RolledUp_ToolbarGrows_BarGrowsWithIt()
    {
        // Arrange
        using var classic = new Classic();
        classic.DropDown.RollUp();
        classic.Window.UpdateLayout();
        var before = classic.Window.Height;

        // Act
        classic.Bar.Height += 30;
        classic.Window.UpdateLayout();

        // Assert
        await Assert.That(classic.Window.Height).IsEqualTo(before + 30);
    }

    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task DropDown_AtTheBottomOfTheScreen_MovesUpUntilItRollsUp()
    {
        // Arrange
        using var classic = new Classic();
        classic.DropDown.RollUp();
        classic.Window.UpdateLayout();
        var bottom = SystemParameters.WorkArea.Bottom;
        var top = bottom - classic.Window.Height;
        classic.Window.Left = 0;
        classic.Window.Top = top;

        // Act
        classic.DropDown.DropDown();
        var droppedTop = classic.Window.Top;
        var savedTop = classic.DropDown.Top;
        classic.DropDown.RollUp();

        // Assert
        await Assert.That(droppedTop + 500).IsBetween(bottom - 1, bottom + 1);
        await Assert.That(savedTop).IsEqualTo(top);
        await Assert.That(classic.Window.Top).IsEqualTo(top);
    }

    private sealed class Classic : IDisposable
    {
        public Classic()
        {
            Grid.SetRow(Body, 1);
            Window = new Window
            {
                Content = new Grid
                {
                    RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition() },
                    Children = { Bar, Body },
                },
                Width = 400,
                Height = 500,
                Left = -20000,
                Top = -20000,
                Opacity = 0,
                AllowsTransparency = true,
                WindowStyle = WindowStyle.None,
                ShowActivated = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };

            Window.Show();
            Window.UpdateLayout();
            DropDown = new ClassicDropDown(Window, Bar, Body);
        }

        public Border Bar { get; } = new() { Height = 60 };

        public Border Body { get; } = new();

        public ClassicDropDown DropDown { get; }

        public Window Window { get; }

        public void Dispose() => Window.Close();
    }
}
