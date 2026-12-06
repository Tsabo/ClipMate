using System.Text.RegularExpressions;
using ClipMate.App.ViewModels;
using ClipMate.Core.Models;
using ClipMate.Core.Services.Abstractions;

namespace ClipMate.Tests.Unit.ViewModels;

public class SpellCheckViewModelTests
{
    private readonly FakeSpellChecker _checker = new();
    private readonly List<(int Start, int Length)> _selected = [];
    private readonly List<(int Start, int Length, string Text)> _replaced = [];

    [Test]
    public async Task Start_NoMisspellings_FinishesAtOnce()
    {
        // Arrange
        var viewModel = Create("all words are fine");

        // Act
        await viewModel.StartAsync();

        // Assert
        await Assert.That(viewModel.IsFinished).IsTrue();
        await Assert.That(_selected).IsEmpty();
    }

    [Test]
    public async Task Start_ShowsTheFirstMisspellingWithSuggestions()
    {
        // Arrange
        var viewModel = Create("one teh two");

        // Act
        await viewModel.StartAsync();

        // Assert
        await Assert.That(viewModel.NotInDictionary).IsEqualTo("teh");
        await Assert.That(viewModel.ChangeTo).IsEqualTo("the");
        await Assert.That(viewModel.Suggestions.ToList()).IsEquivalentTo(new[] { "the", "tea" });
        await Assert.That(_selected.Single()).IsEqualTo((4, 3));
    }

    [Test]
    public async Task Change_ReplacesTheWordAndMovesOn()
    {
        // Arrange
        var viewModel = Create("teh cat and teh dog");
        await viewModel.StartAsync();

        // Act
        await viewModel.ChangeCommand.ExecuteAsync(null);

        // Assert - the first is changed, the second is shown next
        await Assert.That(_replaced.Single()).IsEqualTo((0, 3, "the"));
        await Assert.That(viewModel.Text).IsEqualTo("the cat and teh dog");
        await Assert.That(_selected.Last()).IsEqualTo((12, 3));
        await Assert.That(viewModel.IsFinished).IsFalse();
    }

    [Test]
    public async Task ChangeAll_ChangesEveryOccurrence()
    {
        // Arrange
        var viewModel = Create("teh cat and teh dog");
        await viewModel.StartAsync();

        // Act
        await viewModel.ChangeAllCommand.ExecuteAsync(null);

        // Assert
        await Assert.That(viewModel.Text).IsEqualTo("the cat and the dog");
        await Assert.That(viewModel.ChangedCount).IsEqualTo(2);
        await Assert.That(viewModel.IsFinished).IsTrue();
    }

    [Test]
    public async Task Ignore_SkipsOnlyThisOne()
    {
        // Arrange
        var viewModel = Create("teh cat and teh dog");
        await viewModel.StartAsync();

        // Act
        await viewModel.IgnoreCommand.ExecuteAsync(null);

        // Assert
        await Assert.That(viewModel.NotInDictionary).IsEqualTo("teh");
        await Assert.That(_selected.Last()).IsEqualTo((12, 3));
        await Assert.That(_replaced).IsEmpty();
    }

    [Test]
    public async Task IgnoreAll_SkipsEveryOccurrence()
    {
        // Arrange
        var viewModel = Create("teh cat and teh dog");
        await viewModel.StartAsync();

        // Act
        await viewModel.IgnoreAllCommand.ExecuteAsync(null);

        // Assert
        await Assert.That(viewModel.IsFinished).IsTrue();
        await Assert.That(_checker.Ignored).Contains("teh");
    }

    [Test]
    public async Task AddToDictionary_AddsTheWordAndSkipsIt()
    {
        // Arrange
        var viewModel = Create("teh cat and teh dog");
        await viewModel.StartAsync();

        // Act
        await viewModel.AddToDictionaryCommand.ExecuteAsync(null);

        // Assert
        await Assert.That(_checker.Added).Contains("teh");
        await Assert.That(viewModel.IsFinished).IsTrue();
    }

    [Test]
    public async Task Change_RepeatedWord_DeletesItAndTheSpaceBefore()
    {
        // Arrange
        var viewModel = Create("the the cat");
        await viewModel.StartAsync();

        // Act
        await viewModel.ChangeCommand.ExecuteAsync(null);

        // Assert
        await Assert.That(viewModel.Text).IsEqualTo("the cat");
        await Assert.That(_replaced.Single()).IsEqualTo((3, 4, string.Empty));
    }

    [Test]
    public async Task Context_IsTheLineHoldingTheWord()
    {
        // Arrange
        var viewModel = Create("first line\r\nsecond teh line\r\nthird");

        // Act
        await viewModel.StartAsync();

        // Assert
        await Assert.That(viewModel.Context).IsEqualTo("second teh line");
    }

    private SpellCheckViewModel Create(string text) =>
        new(_checker, text,
            (start, length) =>
            {
                _selected.Add((start, length));
                return Task.CompletedTask;
            },
            (start, length, replacement) =>
            {
                _replaced.Add((start, length, replacement));
                return Task.CompletedTask;
            });

    /// <summary>
    /// Knows one misspelling, "teh", and reports the second of a repeated "the" for deletion, as Windows does.
    /// </summary>
    private sealed class FakeSpellChecker : ISpellCheckService
    {
        public List<string> Added { get; } = [];

        public List<string> Ignored { get; } = [];

        public bool IsAvailable => true;

        public string LanguageTag => "en-US";

        public string? UnavailableReason => null;

        public IReadOnlyList<SpellingError> Check(string text)
        {
            var errors = new List<SpellingError>();
            string? previous = null;
            foreach (Match item in Regex.Matches(text, @"\w+"))
            {
                if (item.Value == "teh" && !Added.Contains("teh") && !Ignored.Contains("teh"))
                    errors.Add(new SpellingError(item.Index, item.Length, item.Value, SpellingAction.GetSuggestions));
                else if (item.Value == previous)
                    errors.Add(new SpellingError(item.Index, item.Length, item.Value, SpellingAction.Delete));

                previous = item.Value;
            }

            return errors;
        }

        public IReadOnlyList<string> Suggest(string word) => word == "teh" ? ["the", "tea"] : [];

        public void AddToDictionary(string word) => Added.Add(word);

        public void Ignore(string word) => Ignored.Add(word);
    }
}
