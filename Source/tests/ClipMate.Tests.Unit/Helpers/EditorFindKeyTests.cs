using System.Windows.Input;
using ClipMate.App.Helpers;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// The text editor's find box gets its own keys, though ClipMate's windows use them too.
/// </summary>
public class EditorFindKeyTests
{
    [Test]
    [Arguments(Key.F, ModifierKeys.Control, false, "actions.find")]
    [Arguments(Key.F, ModifierKeys.Control, true, "actions.find")]
    [Arguments(Key.R, ModifierKeys.Alt, true, "toggleFindRegex")]
    [Arguments(Key.Enter, ModifierKeys.Alt, true, "editor.action.selectAllMatches")]
    public async Task GetAction_KeyOfTheFindBox_RunsItInTheEditor(Key key, ModifierKeys modifiers, bool isFindOpen, string expected) =>
        await Assert.That(EditorFindKey.GetAction(key, modifiers, isFindOpen)).IsEqualTo(expected);

    [Test]
    [Arguments(Key.R, ModifierKeys.Alt, false)] // Reload Collection
    [Arguments(Key.Enter, ModifierKeys.Alt, false)] // Clip Properties
    [Arguments(Key.F, ModifierKeys.None, true)]
    [Arguments(Key.F, ModifierKeys.Control | ModifierKeys.Shift, false)]
    [Arguments(Key.D, ModifierKeys.Control, true)] // PowerPaste Down
    public async Task GetAction_AnyOtherKey_IsLeftToTheWindow(Key key, ModifierKeys modifiers, bool isFindOpen) =>
        await Assert.That(EditorFindKey.GetAction(key, modifiers, isFindOpen)).IsNull();
}
