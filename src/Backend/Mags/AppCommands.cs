using System.CommandLine;
using System.CommandLine.Invocation;
using Mags.ConsoleCommands.Telemetry;

namespace Mags;

/// <summary>
/// The executable's command line (docs/app-commands.md): a root command, which will start the background app, and the
/// developer's commands under it. Usage, <c>--help</c> and the parse errors come from System.CommandLine.
/// </summary>
internal static class AppCommands
{
    /// <summary>The exit code for wrong arguments, as every command uses it.</summary>
    public const int WrongArguments = 2;

    public static RootCommand Create()
    {
        var root = new RootCommand("Mags, a companion app for Star Citizen.")
        {
            SchemaCommand.Create(),
            WatchCommand.Create(),
            Recordings.SummariseCommand.Create(),
            Reports.ReportCommand.Create(),
            Labelling.LabelCommand.Create(),
            ConsoleCommands.SendCommand.Create(),
            ConsoleCommands.VoiceCommand.Create(),
            ConsoleCommands.KeyCommand.Create(),
            ConsoleCommands.SetupCommand.Create(),
            ConsoleCommands.GameDataCommand.Create(),
            ConsoleCommands.NotesCommand.Create(),
        };

        // Running with no command starts the background app (docs/app.md "One Executable, Two Faces").
        // Only a start with no arguments reaches it: a command runs its own action, and any other argument is a parse
        // error. So only such a start, finding the app running, asks it to open the settings (docs/app.md "The Process").
        root.SetAction((_, _) => OperatingSystem.IsWindows() ? App.BackgroundApp.StartAsync() : Task.FromResult(1));
        return root;
    }

    /// <summary>
    /// Parses the arguments and runs the command they name. A parse error is printed in the library's
    /// wording, with the command's help, and exits 2 rather than the library's 1, so that the commands keep
    /// their exit codes.
    /// </summary>
    /// <param name="output">Where help goes; the console when null.</param>
    /// <param name="error">Where parse errors go; the console when null.</param>
    public static async Task<int> InvokeAsync(string[] args, TextWriter? output = null, TextWriter? error = null)
    {
        var parse = Create().Parse(args);
        var configuration = new InvocationConfiguration
        {
            // No Ctrl+C handling by the library: telemetry-watch handles it itself, so that it stops
            // cleanly and prints its summary however long that takes.
            ProcessTerminationTimeout = null,
        };
        if (output is not null)
        {
            configuration.Output = output;
        }

        if (error is not null)
        {
            configuration.Error = error;
        }

        var exitCode = await parse.InvokeAsync(configuration);
        return parse.Action is ParseErrorAction ? WrongArguments : exitCode;
    }
}
