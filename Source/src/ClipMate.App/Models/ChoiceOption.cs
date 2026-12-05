namespace ClipMate.App.Models;

/// <summary>
/// One entry of a drop-down list of fixed choices: the value it stands for and the text the list shows.
/// </summary>
/// <param name="Value">The value chosen.</param>
/// <param name="Label">What the list shows for it.</param>
public sealed record ChoiceOption<T>(T Value, string Label);
