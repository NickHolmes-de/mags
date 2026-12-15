# Mags.Voice

Voice, both ways: push-to-talk, reading the buttons, capturing the microphone, speech-to-text with `whisper.cpp`, the fixed phrases and carrying out a command, the LLM with its `query` tool over the store, and what the app says, shown in the overlay behind a seam a voice can later fill. It holds voice's native interop, so that it stays out of the ledger and the game's sources. Its folders are below, and the rules of where a part lives `docs/voice.md` "Where the Code Lives".

## Entry Points

- `PushToTalk`: each press, from the button to the recogniser.
- `Commands/CommandRunner`: a matched phrase carried out.
- `Llm/Answers`: an exchange with the LLM, through `Llm/MessagesClient` (ADR 0012), and its line of the developer's transcript, `Llm/TranscriptFile`, which only a build with the transcript makes (`docs/app-files.md` "The Transcript"); `Llm/MagsNotes`, the rules of Mags's notes on the player and their line in the briefing, behind `IMagsNotes` (`docs/crew-member-store.md` "Mags's Notes"); `Llm/FollowUps`, the player's words of the two exchanges before and the last answer of one that ran no query, or a remark made since, sent with a follow-up (`docs/voice-llm.md` "One Exchange"); `Llm/Moments`, a moment's exchange, which gives a remark of Mags's or silence, with `Llm/MomentTable`'s fixed lines (`docs/voice-callouts.md` "Mags's Moments").
- `Speaking/Speaker`: the queue of what is said, on its thread, and `Speaking/ISpeechSynthesis`, the seam a voice stands behind, with `SilentVoice` behind it for now.
- `Native/RawInputReader`: the process's one Raw Input reader, which every reader of a device listens through, since Windows gives a device's input to one window per process.

## Folders

- `Audio/`, `Buttons/`, `Phrases/`, `Recognition/`: from a press to text.
- `Commands/`, `Llm/`: what is done with it.
- `Speaking/`: what the app says (`docs/voice.md` "Shown in Place of Speech", "The Fixed Lines" and "The Speaking Voice").
- `Native/`: Raw Input, WASAPI and `whisper.cpp`.

## Dependencies

- **References**: `Mags.Core`, `Mags.Store` for the LLM's queries (`docs/crew-member-query.md`, ADR 0031), and `Mags.Keys` for the API keys, which the UI shares (DATA-25).
- **Must not reference**: `Mags.Ledger`, `Mags.Places` or the game's sources (`docs/app-wiring.md` "The Projects"). The executable hands it the ledger's figures and the readings through interfaces such as `Llm/IStoreQueries` and `Llm/IGameReadings`.

## Tests

`tests/Mags.Tests/Voice/`.
