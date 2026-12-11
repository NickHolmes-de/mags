using System.CommandLine;
using Mags.App;
using Mags.Reports;
using Mags.Voice.Llm;

namespace Mags.ConsoleCommands;

/// <summary>
/// <c>Mags.exe notes list</c> and <c>notes erase &lt;letter|all&gt;</c>: lists Mags's notes on the player, each after
/// its letter as the briefing names it, or erases one or all of them (docs/app-commands.md, docs/crew-member-store.md
/// "Mags's Notes"). Each note is cleaned before it is printed (GAME-13), since it is the LLM's text. The background app
/// reads the file again at its next exchange, so an erased note is never sent again.
/// </summary>
internal static class NotesCommand
{
    public const string Name = "notes";

    /// <summary>The argument that erases every note.</summary>
    public const string All = "all";

    public static Command Create()
    {
        var list = new Command("list", "List Mags's notes on the player, each after its letter.");
        list.SetAction(_ =>
        {
            using var log = ConsoleSession.Log(Console.Error);
            return List(Notes(log), Console.Out);
        });

        var which = new Argument<string>("which") { Description = "The letter of the note to erase, as list gives it, or all." };
        which.AcceptOnlyFromAmong([.. NoteRules.Letters, All]);
        var erase = new Command("erase", "Erase one of Mags's notes on the player, by its letter, or all of them.") { which };
        erase.SetAction(parse =>
        {
            using var log = ConsoleSession.Log(Console.Error);
            return Erase(parse.GetValue(which)!, Notes(log), Console.Out);
        });

        return new Command(Name, "List or erase Mags's notes on the player.") { list, erase };
    }

    private static NotesFile Notes(Logging.AppLog log) => new(Path.Combine(AppFolder.Path, NotesFile.FileName), log);

    /// <summary>Prints each note after its letter, or that there are none. Exits 0.</summary>
    internal static int List(NotesFile notes, TextWriter output)
    {
        var kept = notes.Read();
        if (kept.Count == 0)
        {
            output.WriteLine("Mags keeps no notes on you.");
            return 0;
        }

        for (var i = 0; i < kept.Count; i++)
        {
            output.WriteLine($"({NoteRules.Letters[i]}) {ConsoleText.Clean(kept[i])}");
        }

        return 0;
    }

    /// <summary>
    /// Erases the note of the letter given, or every note for <see cref="All"/>. Exits 0 when erased, 1 when the file
    /// can't be written, and 2 for a letter with no note.
    /// </summary>
    internal static int Erase(string which, NotesFile notes, TextWriter output)
    {
        if (which == All)
        {
            if (!notes.EraseAll())
            {
                output.WriteLine("The notes can't be erased now; try again.");
                return 1;
            }

            output.WriteLine("Every note was erased.");
            return 0;
        }

        switch (notes.Erase(NoteRules.Letters.ToList().IndexOf(which)))
        {
            case true:
                output.WriteLine($"Note ({which}) was erased; the notes after it move up a letter.");
                return 0;
            case false:
                output.WriteLine($"There is no note ({which}).");
                return AppCommands.WrongArguments;
            default:
                output.WriteLine("The notes can't be erased now; try again.");
                return 1;
        }
    }
}
