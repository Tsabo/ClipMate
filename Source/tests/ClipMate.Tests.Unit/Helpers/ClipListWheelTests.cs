using System.Windows.Input;
using ClipMate.App.Helpers;

namespace ClipMate.Tests.Unit.Helpers;

/// <summary>
/// The mouse wheel over the clip list: scroll, or select the previous or next clip.
/// </summary>
public class ClipListWheelTests
{
    [Test]
    [Arguments(false, ModifierKeys.None, false)]
    [Arguments(true, ModifierKeys.None, true)]
    [Arguments(false, ModifierKeys.Control, true)]
    [Arguments(false, ModifierKeys.Shift, true)]
    [Arguments(true, ModifierKeys.Control, false)]
    [Arguments(true, ModifierKeys.Shift, false)]
    [Arguments(true, ModifierKeys.Alt, true)]
    public async Task SelectsClip_FollowsTheOptionUnlessCtrlOrShiftIsHeld(bool option, ModifierKeys modifiers, bool expected) =>
        await Assert.That(ClipListWheel.SelectsClip(option, modifiers)).IsEqualTo(expected);

    [Test]
    [Arguments(3, 120, 2)]
    [Arguments(3, -120, 4)]
    [Arguments(0, 120, 0)]
    [Arguments(4, -120, 4)]
    public async Task NextRow_StopsAtBothEnds(int current, int delta, int expected) =>
        await Assert.That(ClipListWheel.NextRow(current, delta, 5)).IsEqualTo(expected);
}
