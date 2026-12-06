using System.Collections.ObjectModel;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ClipMate.App.ViewModels;

/// <summary>
/// Runs a Check Spelling pass over some text, one misspelling at a time, as ClipMate 7's spelling dialog does:
/// Change, Change All, Ignore, Ignore All and Add to Dictionary. Each misspelling is shown in the editor through
/// <c>select</c>, and each change is made there through <c>replace</c>, so the editor's undo can take it back.
/// </summary>
public partial class SpellCheckViewModel : ObservableObject
{
    private readonly Dictionary<string, string> _changeAll = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ignoreAll = new(StringComparer.Ordinal);
    private readonly Func<int, int, string, Task> _replace;
    private readonly Func<int, int, Task> _select;
    private readonly ISpellCheckService _spellCheckService;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChangeCommand), nameof(ChangeAllCommand))]
    private string _changeTo = string.Empty;

    [ObservableProperty]
    private string _context = string.Empty;

    private SpellingError? _current;

    [ObservableProperty]
    private bool _isFinished;

    [ObservableProperty]
    private string _notInDictionary = string.Empty;

    [ObservableProperty]
    private string? _selectedSuggestion;

    /// <param name="spellCheckService">The spell checker.</param>
    /// <param name="text">The text to check, as the editor holds it.</param>
    /// <param name="select">Shows a misspelling in the editor: start and length.</param>
    /// <param name="replace">Changes the editor's text: start, length and the new text.</param>
    public SpellCheckViewModel(ISpellCheckService spellCheckService, string text, Func<int, int, Task> select, Func<int, int, string, Task> replace)
    {
        _spellCheckService = spellCheckService ?? throw new ArgumentNullException(nameof(spellCheckService));
        Text = text ?? string.Empty;
        _select = select ?? throw new ArgumentNullException(nameof(select));
        _replace = replace ?? throw new ArgumentNullException(nameof(replace));
    }

    /// <summary>The text as it is now, with the changes made so far.</summary>
    public string Text { get; private set; }

    /// <summary>How many words were changed.</summary>
    public int ChangedCount { get; private set; }

    /// <summary>The spell checker's suggestions for the current misspelling, best first.</summary>
    public ObservableCollection<string> Suggestions { get; } = [];

    /// <summary>Raised when there are no more misspellings, so the dialog can close.</summary>
    public event EventHandler? Finished;

    partial void OnSelectedSuggestionChanged(string? value)
    {
        if (value != null)
            ChangeTo = value;
    }

    /// <summary>
    /// Finds the first misspelling.
    /// </summary>
    public Task StartAsync() => MoveNextAsync(0);

    [RelayCommand]
    private Task IgnoreAsync() => _current == null ? Task.CompletedTask : MoveNextAsync(_current.Start + _current.Length);

    [RelayCommand]
    private Task IgnoreAllAsync()
    {
        if (_current == null)
            return Task.CompletedTask;

        _ignoreAll.Add(_current.Word);
        _spellCheckService.Ignore(_current.Word);
        return MoveNextAsync(_current.Start + _current.Length);
    }

    [RelayCommand]
    private Task AddToDictionaryAsync()
    {
        if (_current == null)
            return Task.CompletedTask;

        _ignoreAll.Add(_current.Word);
        _spellCheckService.AddToDictionary(_current.Word);
        return MoveNextAsync(_current.Start + _current.Length);
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ChangeAsync()
    {
        if (_current == null)
            return;

        var next = await ReplaceAsync(_current, ChangeTo);
        await MoveNextAsync(next);
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ChangeAllAsync()
    {
        if (_current == null)
            return;

        _changeAll[_current.Word] = ChangeTo;
        var next = await ReplaceAsync(_current, ChangeTo);
        await MoveNextAsync(next);
    }

    // Change needs a word to change to, unless the checker says to delete the word (a repeated word)
    private bool CanChange() => _current != null && (ChangeTo.Length > 0 || _current.Action == SpellingAction.Delete);

    /// <summary>
    /// Shows the next misspelling at or after <paramref name="from" />, applying Change All and skipping Ignore All on
    /// the way, or finishes.
    /// </summary>
    private async Task MoveNextAsync(int from)
    {
        while (true)
        {
            var error = _spellCheckService.Check(Text).FirstOrDefault(p => p.Start >= from && !_ignoreAll.Contains(p.Word));
            if (error == null)
            {
                Finish();
                return;
            }

            if (_changeAll.TryGetValue(error.Word, out var replacement))
            {
                from = await ReplaceAsync(error, replacement);
                continue;
            }

            await ShowAsync(error);
            return;
        }
    }

    private async Task ShowAsync(SpellingError error)
    {
        _current = error;
        NotInDictionary = error.Word;
        Context = LineAround(Text, error.Start);

        Suggestions.Clear();
        if (error.Action == SpellingAction.Replace && !string.IsNullOrEmpty(error.Replacement))
            Suggestions.Add(error.Replacement);

        if (error.Action != SpellingAction.Delete)
        {
            foreach (var item in _spellCheckService.Suggest(error.Word).Where(p => !Suggestions.Contains(p)))
                Suggestions.Add(item);
        }

        // A repeated word is changed to nothing, which deletes it
        SelectedSuggestion = null;
        ChangeTo = error.Action == SpellingAction.Delete ? string.Empty : Suggestions.FirstOrDefault() ?? error.Word;
        ChangeCommand.NotifyCanExecuteChanged();
        ChangeAllCommand.NotifyCanExecuteChanged();

        await _select(error.Start, error.Length);
    }

    /// <summary>
    /// Replaces a misspelling, deleting a space before it when it is deleted, and returns where checking goes on.
    /// </summary>
    private async Task<int> ReplaceAsync(SpellingError error, string replacement)
    {
        var start = error.Start;
        var length = error.Length;

        // Deleting a repeated word also deletes the space between it and the first one
        if (replacement.Length == 0 && start > 0 && Text[start - 1] == ' ')
        {
            start--;
            length++;
        }

        await _replace(start, length, replacement);
        Text = string.Concat(Text.AsSpan(0, start), replacement, Text.AsSpan(start + length));
        ChangedCount++;
        return start + replacement.Length;
    }

    private void Finish()
    {
        _current = null;
        IsFinished = true;
        Finished?.Invoke(this, EventArgs.Empty);
    }

    // The line holding the misspelling, to show it in context
    private static string LineAround(string text, int index)
    {
        var start = text.LastIndexOfAny(['\r', '\n'], Math.Max(0, index - 1)) + 1;
        if (index == 0)
            start = 0;

        var end = text.IndexOfAny(['\r', '\n'], index);
        if (end < 0)
            end = text.Length;

        return text[start..end].Trim();
    }
}
