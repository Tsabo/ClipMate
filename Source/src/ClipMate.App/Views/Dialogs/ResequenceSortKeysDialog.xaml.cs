using ClipMate.App.Helpers;
using ClipMate.Core.Models;

namespace ClipMate.App.Views.Dialogs;

/// <summary>
/// Asks for the start and step of Resequence Sort Keys, and shows the sort keys they give.
/// </summary>
public partial class ResequenceSortKeysDialog
{
    private readonly int _clipCount;

    /// <param name="clips">The clips to renumber.</param>
    /// <param name="isSelection">Whether they are the selected clips, rather than the whole list.</param>
    /// <param name="start">The start to offer.</param>
    /// <param name="step">The step to offer.</param>
    public ResequenceSortKeysDialog(IReadOnlyList<Clip> clips, bool isSelection, int start, int step)
    {
        ArgumentNullException.ThrowIfNull(clips);

        InitializeComponent();
        _clipCount = clips.Count;
        ClipsText.Text = $"Gives {(isSelection ? "the selected clips" : "all the clips in this list")} ({clips.Count:N0}) new sort keys, " +
                         $"from top to bottom. The highest one now is {clips.Max(p => p.SortKey)}.";

        StartEdit.EditValue = (decimal)start;
        StepEdit.EditValue = (decimal)step;
        Loaded += (_, _) =>
        {
            StartEdit.Focus();
            StartEdit.SelectAll();
        };
    }

    /// <summary>Gets the first clip's sort key.</summary>
    public int Start => (int)StartEdit.Value;

    /// <summary>Gets what to add from one clip to the next.</summary>
    public int Step => (int)StepEdit.Value;

    private void OnValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        var last = ResequencedSortKeys.Last(StartEdit.Value, StepEdit.Value, _clipCount);
        OkButton.IsEnabled = last != null;
        ResultText.Text = last == null
            ? "These values don't work: the step can't be 0, and every sort key must be between -2,147,483,648 and 2,147,483,647."
            : $"The first clip gets {Start} and the last one {last}.";
    }
}
