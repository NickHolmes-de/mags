using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>
/// The state note of docs/voice-llm-briefing.md "The State Note": its order, its limit and its cut, and that it holds
/// no number.
/// </summary>
public sealed class StateNoteTests
{
    [Fact]
    public void AllWell_GivesNoNote() => Assert.Null(LlmAllowList.StateNote([]));

    [Fact]
    public void ANote_IsOneSentence_OfItsItems()
    {
        var note = LlmAllowList.StateNote([new(StateNoteField.HeartRate, StateNoteBand.High), new(StateNoteField.ShieldsWarning, StateNoteBand.Major)]);

        Assert.Equal("Not well now: heart rate high, shields warning (major).", note);
    }

    [Fact]
    public void TheItems_AreInTheNotesOrder_WhateverOrderTheyCameIn()
    {
        var note = LlmAllowList.StateNote(
        [
            new(StateNoteField.CoolersWarning, StateNoteBand.Minor),
            new(StateNoteField.Food, StateNoteBand.Low),
            new(StateNoteField.ShieldsWarning, StateNoteBand.Major),
            new(StateNoteField.Hull, StateNoteBand.Low),
            new(StateNoteField.HeartRate, StateNoteBand.High),
            new(StateNoteField.Health, StateNoteBand.Low),
        ]);

        Assert.Equal("Not well now: health low, heart rate high, hull low, shields warning (major), food low, coolers warning (minor).", note);
    }

    [Fact]
    public void ANoteTooLong_IsCutAtTwoHundred_AndEndsAndMore_DroppingWhatMattersLeast()
    {
        List<StateNoteItem> items =
        [
            new(StateNoteField.Health, StateNoteBand.Low),
            new(StateNoteField.Oxygen, StateNoteBand.Low),
            new(StateNoteField.BodyTemperature, StateNoteBand.Hot),
            new(StateNoteField.HeartRate, StateNoteBand.High),
            new(StateNoteField.Hull, StateNoteBand.Low),
            new(StateNoteField.Shields, StateNoteBand.Low),
            new(StateNoteField.Food, StateNoteBand.Low),
            new(StateNoteField.Drink, StateNoteBand.Low),
        ];
        items.AddRange(StateNoteTable.Warnings.Values.Select(field => new StateNoteItem(field, StateNoteBand.Major)));
        items.AddRange(StateNoteTable.Warnings.Values.Select(field => new StateNoteItem(field, StateNoteBand.Minor)));

        var note = LlmAllowList.StateNote(items)!;

        Assert.True(note.Length <= StateNoteTable.Longest, note);
        Assert.StartsWith("Not well now: health low, oxygen low, body temperature hot, heart rate high, hull low, shields low, power warning (major), ", note, StringComparison.Ordinal);
        Assert.EndsWith(", and more.", note, StringComparison.Ordinal);
        Assert.DoesNotContain("(minor)", note, StringComparison.Ordinal);
        Assert.DoesNotContain("food", note, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCut_KeepsEveryItemThatFits_BeforeTheFirstThatDoesNot()
    {
        List<StateNoteItem> items = [.. StateNoteTable.Warnings.Values.Select(field => new StateNoteItem(field, StateNoteBand.Major))];
        items.AddRange(StateNoteTable.Warnings.Values.Select(field => new StateNoteItem(field, StateNoteBand.Minor)));

        var note = LlmAllowList.StateNote(items)!;

        // One more item would not fit with ", and more.".
        var kept = note[StateNoteTable.Start.Length..^StateNoteTable.AndMore.Length].Split(", ");
        var next = StateNoteTable.Phrases[items[kept.Length]];
        Assert.True(note.Length + 2 + next.Length > StateNoteTable.Longest, note);
        Assert.Equal(items.Take(kept.Length).Select(i => i.Phrase), kept);
    }

    [Fact]
    public void ANoteThatFits_IsWhole_EvenNearTheLimit()
    {
        List<StateNoteItem> items = [.. StateNoteTable.Warnings.Values.Select(field => new StateNoteItem(field, StateNoteBand.Major))];

        var note = LlmAllowList.StateNote(items)!;

        Assert.EndsWith("radar warning (major).", note, StringComparison.Ordinal);
        Assert.True(note.Length <= StateNoteTable.Longest);
    }

    [Fact]
    public void EveryItem_HoldsNoNumber_AndEveryNoteOfThemAll_NeitherDoes()
    {
        Assert.All(StateNoteTable.Phrases.Values, phrase => Assert.DoesNotMatch("[0-9]", phrase));
        var check = new NumberCheck();
        Assert.True(check.Passes(LlmAllowList.StateNote(StateNoteTable.Phrases.Keys)!));
    }

    [Fact]
    public void TheSituation_IsOneSentenceOfItsFixedWords_AndNoneGivesNone()
    {
        Assert.Equal("Now: under fire.", LlmAllowList.Situation(Situation.UnderFire));
        Assert.Null(LlmAllowList.Situation(null));
        Assert.Equal(
            ["under fire", "just died", "fuel low", "just paid", "in port", "in flight", "on foot"],
            Enum.GetValues<Situation>().Select(s => SituationTable.Words[s]));
        var check = new NumberCheck();
        Assert.All(Enum.GetValues<Situation>(), s => Assert.True(check.Passes(LlmAllowList.Situation(s)!)));
    }

    [Fact]
    public void APairingTheNoteNeverHolds_IsRefused() =>
        Assert.Throws<ArgumentException>(() => LlmAllowList.StateNote([new(StateNoteField.Health, StateNoteBand.Major)]));

    [Fact]
    public void TheNotesWarnings_AreTheSystemsWithTheirWords_LeavingOutProximityHitAndMissile()
    {
        Assert.Equal(["pwr", "wpn", "thr", "shld", "cool", "qdrv", "radr"], StateNoteTable.Warnings.Keys);
        Assert.All(
            StateNoteTable.Warnings,
            warning => Assert.Equal($"{StatusBands.WarningWords[warning.Key]} warning (major)", new StateNoteItem(warning.Value, StateNoteBand.Major).Phrase));
    }
}
