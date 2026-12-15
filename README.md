# Mags

**Know what your play is actually worth.**

Star Citizen shows your balance. It won't tell you whether cargo runs in the Cutlass earn more an hour than bounty hunting in the Vanguard, or whether your favourite ship is quietly spending a third of its profit on fuel and repairs. Mags will.

It runs in the background while you play, keeps a ledger of every session, and turns that into the numbers the game leaves out: earnings per hour, what each ship really costs to run, and how much fuel a trip takes before you set off. Then you can talk to it. Ask it something, give it a command, and it answers in your ear.

It only reads what the game already publishes on your PC: its local telemetry service and `Game.log`. It never touches the game itself.

> **Not released yet.** Mags is a personal project, and for now I'm the only one using it. There's nothing to download. Before I make it available to other players, I want the numbers proven against real sessions and a written answer from Cloud Imperium's support ([#149](https://github.com/NickHolmes-de/mags/issues/149), [#150](https://github.com/NickHolmes-de/mags/issues/150)).

## What It Does

Every feature has to earn its place. It either tells you something the game doesn't, or saves you a step the game makes awkward. If it's already on your HUD, it isn't in Mags.

**The ledger** · *done*
Every session is recorded: each change to your balance, your fuel at every stop, and every contract you take, along with what you were doing at the time. From that you get:
- aUEC per hour by activity, by ship, and by the faction behind each contract
- each ship's running costs over time: fuel, ammunition and repairs
- the fuel each route takes, so you know before you leave whether you'll make it

**Voice** · *in progress*
- Push-to-talk on any button you like, with a private mode that mutes your voice chat while you're speaking to Mags.
- Common commands ("gear down", "lights on") are recognised on your PC, so they're instant and work offline.
- Anything destructive, such as self-destruct, gets confirmed first.
- Callouts when they matter ("twenty minutes of hydrogen at this burn"), and a short debrief when a run or session ends.

**The overlay** · *planned*
A proper report window, plus live readings drawn over the game in a separate window. Nothing is ever drawn inside the game.

**Stream Deck** · *planned*
Live readings and voice controls on your deck.

### Talk Freely With Claude (Optional)

The built-in phrases cover the everyday commands. If you'd like to talk naturally, and ask things like *"what did the Cutlass earn this week?"*, Mags can hand those requests to Claude, Anthropic's AI model.

- **It's entirely optional.** Without it you keep everything else: the ledger, the reports, the built-in commands, the callouts and the debriefs.
- **You pay Anthropic directly.** You'll need your own Anthropic API key, and Anthropic bills you for what you use. Mags doesn't sell, bundle or mark up access. A typical question costs well under a tenth of a cent, the app limits how many requests it can make in an hour, and it reminds you to set a monthly spending cap in your Anthropic account.
- **Claude doesn't do the maths.** It asks the ledger, and the app's own code does the calculating. Claude is told to say each figure as the app gave it; its answer is not checked before you see it.

## Privacy and Security

Mags runs alongside your game, hears your voice and sees your earnings. That calls for trust, so here is how it keeps it:

- **Your data stays on your PC.** Your ledger lives in `%LOCALAPPDATA%\Mags` and nowhere else. No account, no cloud, no analytics.
- **Your voice stays on your PC.** Speech recognition (whisper.cpp) runs locally, on the CPU, leaving your GPU to the game. For now Mags answers in writing, in the overlay, and speaks no answer aloud.
- **Claude sees only what it needs**, and only if you switch it on: your words, today's date, and rounded figures such as the activity, the ship and the route. Never your balance, your handle, your account or character IDs, or your server.
- **Your API key is locked away** in Windows Credential Manager, never in a plain file, a log or the command line.
- **The game is left alone.** No injecting code and no reading its memory, so Easy Anti-Cheat has nothing to object to. Mags never writes into the game's folders, and only ever reads the game's files.
- **You're always in control.** It acts only when you tell it to, and one command is one action, never a macro. It's a voice-command tool, not a bot.
- **Claude can't go rogue.** It can only pick from a fixed set of game actions and ledger questions, and each pick is checked before it runs. A misheard word or a strange line of in-game text can't do anything a spoken command couldn't.
- **Downloads are verified.** The speech model is only downloaded once you agree, straight from its official source, and checked against known fingerprints.
- **The code is scanned** for leaked secrets and personal details before every commit.

The full threat model is in [docs/security/](docs/security/README.md). Found a security problem? Please open an issue, but leave out anything that would help someone exploit it.

## Building It

You'll need Windows, the .NET 11 SDK, and, to publish, Visual Studio's "Desktop development with C++" workload.

```powershell
pwsh scripts/check.ps1     # build, analyse and run the tests
pwsh scripts/publish.ps1   # a single native executable in artifacts/publish/
```

Run the executable on its own to start Mags in the system tray. `mags report` prints your reports, and `mags label` asks about any entries it couldn't sort out by itself. See [docs/app.md](docs/app.md) and [docs/app-commands.md](docs/app-commands.md) for everything else.

## Documentation

Start at [docs/README.md](docs/README.md). The [brief](docs/brief.md) explains what Mags is for and where it's heading. [CLAUDE.md](CLAUDE.md) sets out the rules for working on the code.

## Contributing

It's a personal project, so I'm not taking pull requests for now. Issues are very welcome, whether bugs, ideas or questions.

## Licence and Disclaimer

MIT, as set out in [LICENSE](LICENSE).

Mags is an unofficial fan project, not affiliated with or endorsed by the Cloud Imperium group of companies. Star Citizen® is a registered trademark of Cloud Imperium Rights LLC.
