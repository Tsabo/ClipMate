using System.IO;
using System.Windows.Controls;
using System.Windows.Interop;
using TUnit.Core.Executors;
using WpfHexaEditor;
using TextBox = System.Windows.Controls.TextBox;

namespace ClipMate.Tests.Unit.Controls;

/// <summary>
/// The hex view shows each clip selected in the list, which must keep the keyboard for its arrow keys and QuickPick.
/// </summary>
[NotInParallel(StaTestIsolationTests.StaKey)]
public class HexEditorFocusTests
{
    [Test]
    [TestExecutor<STAThreadExecutor>]
    public async Task Stream_ShownWhileAnotherControlHasTheKeyboard_LeavesItThere()
    {
        // Arrange
        var list = new TextBox();
        var editor = new HexEditor { Width = 600, Height = 300 };
        var panel = new StackPanel { Children = { list, editor } };
        using var window = new HwndSource(new HwndSourceParameters("Hex view", 700, 400) { WindowStyle = 0 }) { RootVisual = panel };
        panel.UpdateLayout();
        list.Focus();
        var hadKeyboard = list.IsKeyboardFocused;

        // Act
        editor.Stream = new MemoryStream(new byte[64]);

        // Assert
        await Assert.That(hadKeyboard).IsTrue();
        await Assert.That(list.IsKeyboardFocused).IsTrue();
    }
}
