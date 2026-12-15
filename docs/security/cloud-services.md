# Cloud Services

How the app calls cloud services from `[Voice]`: where a request goes, which services may be chosen, the bounds on how many requests it makes and how long it waits, how it treats what comes back, and how it downloads the voice's model files. From `[Crew]`, also UEX's terms and the daily download of its prices ("The Price Download"). Requirements are written as `docs/security/README.md` "How a Requirement Is Written" says; this document's prefix is `CLOUD`. What a request may carry is `docs/security/player-data.md` "What Leaves the PC", and acting on the LLM's choice is `docs/security/the-game.md` "Acting in the Game". The threats these answer are T26, T29, T35, T38, T40, T41 and T42, from `[Crew]` T43 to T48, and from `[Overlay]` T62, in `docs/security/threats-by-boundary.md`.

The services are speech-to-text, the LLM and text-to-speech, each called with a key the player holds (`docs/security/player-data.md` "The Keys"). Speech-to-text runs on the PC (ADR 0013), and the app has no text-to-speech for now (`docs/voice.md` "The Speaking Voice"); a requirement here holds only for the services that are cloud ones, so that what it says of speech-to-text and text-to-speech holds only if a cloud one is ever chosen. An **exchange** is all the requests made for one utterance of the player's, for one debrief, or for one moment at which Mags may speak unasked (`docs/voice-callouts.md` "Mags's Moments").

## Where a Request Goes

> **CLOUD-1** `[Voice]` Each cloud service MUST be called only over HTTPS, at the host the code names for it, never one taken from the settings, with Windows' certificate checks left on and no redirect followed, so that its key goes to that service alone (T35). .NET's `HttpClient` drops the `Authorization` header on a redirect but keeps a custom one such as `x-api-key`.

> **CLOUD-2** `[Voice]` A cloud service that trains its models on what its API is sent by default MUST NOT be used until the player has agreed to a plain statement that it trains on what it is sent, and of what it keeps and for how long. The statement MUST be shown, and the agreement given, wherever its key is set (`mags key set` or the settings window), before the key is kept; the agreement MUST be kept with the statement it was given to, so that a changed statement is agreed to again before the next request. Where its API can turn training or retention off (a request flag, a header, or an account setting the API can set), the setup MUST offer it, turned on by default, so that the player agrees only to what is left. Whatever the service, the ADR that chooses it MUST name whether it trains on what it is sent, and what it keeps of a request and for how long (T26, R12).

Whether a service may train on what the player sends is the player's to agree to, not the app's to prevent, so that a player may choose a cloud voice with a key of their own. No feature needs a service that trains: without one, each answer and debrief is shown on the overlay, as everything the app says is (`docs/voice.md` "Shown in Place of Speech"). A service that does not train by default, such as Anthropic's Messages API (ADR 0012), asks no agreement beyond the key the player sets.

## The Bounds on Requests

What a cloud service costs, and how long the player waits, are bounded in the code, so that a model that keeps calling tools, a request that hangs or a loop can't run up a bill or hold an exchange open (T29). Everything works without them (`docs/brief.md` "The LLM's Place"), so a bound reached costs only that exchange.

> **CLOUD-3** `[Voice]` The app MUST NOT retry a cloud request on its own, and MUST switch off the retries of any library it calls through: a request that fails ends its exchange, and the player is told (T29). An answer seconds late is worth nothing in flight, the player repeats a command that still matters, and every retry is a request the player did not make.

> **CLOUD-4** `[Voice]` A cloud request MUST be cancelled if it has not completed within 15 seconds, and an exchange if it has not ended within 30 seconds (T29). A spoken command's round trip takes a few seconds and a 1,024-token answer from a slow model well under 15; an answer later than 30 seconds no longer answers what was asked.

> **CLOUD-5** `[Voice]` One exchange MUST make at most one speech-to-text request, at most four requests to the LLM, its rounds of tool use included, and at most one text-to-speech request for each answer it speaks (T29, T41). A command takes one round, a question two (a query, then the answer), a question across reports three; the fourth bounds a model that keeps calling tools.

> **CLOUD-6** `[Voice]` Each request to the LLM MUST cap its output at 1,024 tokens (T29). A spoken answer or debrief is under 200 words, about 300 tokens, the longest a story of Mags's past the player asked for, at most eight sentences (`docs/crew-member-speech.md` "How the Prompts Are Built"), so the cap bounds only a runaway answer's cost and length.

> **CLOUD-7** `[Voice]` The app MUST start at most 60 exchanges with cloud services in any 60 minutes. Once the count is reached, the player is shown a fixed line saying so, the fixed phrases go on working on the PC, and the count falls as the hour rolls on (T29). One exchange a minute, held for an hour, is far above the pace of commands no fixed phrase matches; a count that reaches it is a loop.

> **CLOUD-8** `[Voice]` When the player sets a key, the app MUST tell them to set a monthly spending limit at its service, since only the service can enforce a cap on the bill (T27, T29). The bounds above keep the app's own requests in check; the service's limit also bounds a key that was taken.

Together, CLOUD-5 to CLOUD-7 bound the worst hour at 60 speech-to-text requests, 240 requests to the LLM of at most 1,024 output tokens each, and 60 answers spoken. Mags's moments change none of it: each is an exchange of one request, counted among the 60, and the code opens at most four an hour and none while fewer than ten of the 60 remain, so that unasked speech never costs the player an answer (`docs/voice-callouts.md` "Mags's Moments"). `docs/voice-llm-checking.md` "The Cost of the Worst Hour" states that hour's cost from the models' prices and the largest request the app builds, so that the bound is a sum the player can read.

## What Comes Back

What the LLM returns is untrusted input (`docs/security/README.md` "Principles"), and so is any response.

> **CLOUD-9** `[Voice]` The app MUST refuse a cloud response larger than a bound it names, set well above the largest it expects, and a refused or unreadable response MUST end only its exchange, never the app (T40).

> **CLOUD-10** Withdrawn (`docs/voice-llm-checking.md` "Checking the Answer"). It required every number of an answer to be one a query of the exchange returned, and an answer with any other to be cut. The app now speaks an answer and a debrief without checking their numbers, and `measure-llm` keeps the check, its rule on a query's own numbers included, as a measure that cuts nothing (`docs/voice-llm-checking.md` "Checking the Answer").

> **CLOUD-11** `[Voice]` Text sent to text-to-speech MUST be sent as plain text, never inside markup such as SSML, with the characters GAME-13 replaces replaced, so that text from the game can't change what is spoken or how (T38).

## The Model Downloads

`mags setup` fetches voice's model files from their upstream hosts on the player's consent, and from the milestone The Settings the settings window's Voice Files page does too, through the same code in the background app (ADR 0052, `docs/voice.md` "Setting Voice Up"). A download carries no key and nothing of the player's, so it is not a cloud service's call, and CLOUD-1 does not hold for it; this requirement does. Its redirects are followed because both hosts serve their files through another host (Hugging Face's CDN, GitHub's `objects.githubusercontent.com`), and the pin, not the host, vouches for the file; every call that carries a key still follows none.

> **CLOUD-12** `[Voice]` A model file MUST be downloaded only after the player has seen each download's size and host and consented: in `mags setup`, by answering yes in the console, never from redirected input; or, from `[Overlay]`, in the settings window, by an offer's ID that the background app gave the connected window with each file's name, size and host, the app then downloading exactly what it offered and refusing an ID it did not give that window or an offer that no longer matches what is missing (T62). A model file MUST be downloaded only from the address the code names beside the file's pin, over HTTPS with Windows' certificate checks left on. Redirects MAY be followed, and only for these downloads. Each MUST be written to a temporary file of no more than its pinned size, checked against its SHA-256 pin, and moved into place only on a match; one that fails, and any download cut short or cancelled, MUST be deleted (T42).

## UEX's Terms

What UEX publishes about an app that uses its API, as read on 3 December 2026 from its Terms of Use and Privacy ("Updated: Jul 2, 2026", `uexcorp.space/about/terms`) and its API 2.0 documentation (`uexcorp.space/api/documentation/`). A change to either is a reason to read them again.

What they say that bears on the app:

- **The grant.** The documentation says "You're welcome to use the UEX API in any project, open source or closed, free or paid." A token comes from an app the user creates on UEX's "My Apps" page. The quota is 172,800 requests a day, or 120 a minute.
- **The API's terms** (section 5, "UEX API Terms of Service") bind whoever uses the API. The API is a work in progress (5.2), and UEX may change or remove an endpoint at any time, with "reasonable efforts" to say so in advance by email (5.4). Users keep their applications compatible (5.5). UEX does not guarantee the data's accuracy (5.6), and may "terminate or restrict access to the API for any reason" (5.7). Nothing is said of storing a table, passing it on, attribution or commercial use.
- **The website** is for "personal, non-commercial purposes only" (1.4). The clause names the website, not the API.
- **What UEX keeps.** It collects "IP addresses, browser type, and device information" (2.1), and runs cookies, Google Analytics and Microsoft Clarity on its website (2.2, 2.5). No period is given, and nothing is said of a log of API requests or of tokens. The website's cookie banner says no personal data is collected, which 2.1 contradicts. Questions go to UEX's support address or its contact form (5.10).
- **The whole tables.** `commodities_prices_all`, `items_prices_all` and `fuel_prices_all` each return every terminal's prices at once, take no parameter, and list no authorisation. UEX updates them hourly. The API is served from `api.uexcorp.uk`, not `uexcorp.space`.

What it means for the app:

- **The use is the grant's.** Each player downloads the whole tables with their own token and keeps them on their own PC, for their own questions, passing nothing on. The grant allows that, and no clause forbids it, so the developer found that the terms allow the download (#398).
- **CLOUD-2 is not met for UEX yet.** Its terms say nothing of training on what it is sent, and name the IP address and device information it collects, but not for how long. UEX was chosen before its terms were read, so this section names what UEX keeps, once UEX has said. The developer asks UEX, with the question in #398, which also asks whether the use is allowed, how UEX wants to be named as the source, and whether it wants the token sent. The download is not built until the answer meets CLOUD-2 and is written here. What UEX then keeps is accepted as R16.
- **What #400 waits for is the period.** CLOUD-2 asks the player's agreement to a service that trains, rather than ruling it out, so an answer that UEX trains on what it is sent would not end UEX's choice: the token would then be kept only once the player agreed to UEX's statement, and #400 writes that statement. An answer that names no period still fails CLOUD-2.
- **The token is sent** although the whole tables list none, as the developer decided and kept (#398): the player's token is their consent, and it ties the download to an app UEX knows, so that its quota and its notice of changes reach the player. The cost is that each request names the player's UEX account.

## The Price Download

From `[Crew]`, once UEX's answer meets CLOUD-2, the app downloads UEX's whole price tables on its own, at most once a day. It is the first request that the player did not make at that moment; the token they gave is their consent. Its threats are T43 to T48.

- **Only what the archive lacks**: the commodities' buy and sell prices at each terminal, which shop sells an item and at what price, and fuel prices where UEX lists them. Everything else the crew member knows of the universe is read from the player's own archive (`docs/game-data.md`), so that no service is asked for a fact the archive holds, and what it says matches the player's build.
- **No service for refining**: a refining method's yield and time stay unknown, and the crew member says so, since no scenario needs more than a job's time, which the player gives.
- **UEX is the provider**, the one service found that gives prices. These requirements and threats govern whichever provider is used, so that changing it is an edit here, with its terms read as "UEX's Terms" reads UEX's.
- **On the app's own timer, not the player's command**, so that prices don't go stale without the player noticing; giving the token is already their consent. Without a token there is no download, and the crew member says prices and shops are not known.
- **Kept stamped**: the tables are kept with the time they were downloaded, and an answer from them says the price is as players reported it, and how old the table is (T49).

> **CLOUD-13** `[Crew]` The price download MUST call only `https://api.uexcorp.uk/2.0/`, at the fixed path of each whole table the code names, never a host or path taken from the settings or a response, with Windows' certificate checks left on and no redirect followed (T43, T44).

> **CLOUD-14** `[Crew]` The UEX token MUST be kept as DATA-15 says and set as DATA-22 says, and sent only with the requests CLOUD-13 names. Without a token, the app MUST make no download (T43). The secret scan finds a token of its shape as DEV-14 says, checked with a made-up one when the download is built.

> **CLOUD-15** `[Crew]` Each request of the price download MUST be a GET of a whole table's fixed path with no query string or parameter, carrying no header but `Authorization` with the token, `Accept` and `Accept-Encoding`, with cookies switched off. The download MUST be started only by the app's own daily timer, never by the game starting, a session or anything else of play, and never sooner than a random delay of one to three hours after the app starts (T47). So what is asked says nothing of what the player plans, and when it is asked says little of when they play, even when a download is overdue at the start. It is DATA-16's rule, held for this download from `[Crew]`.

> **CLOUD-16** `[Crew]` The app MUST start the price download at most once in any 24 hours, counted from the start of the last attempt whether it succeeded or not, and kept on disk so that a restart starts no other; a time kept that is later than now counts as none, so that a clock set wrong and put right does not stop the download for good. An attempt MUST make at most one request for each table, and a request that fails MUST NOT be retried, by the app or a library it calls through; the last tables stay in use until the next day's attempt (T48). A day-old price is what the download accepts, and a retry is a request the player did not consent to.

> **CLOUD-17** `[Crew]` Each request of the price download MUST be cancelled if it has not completed within 120 seconds (T48). A table of a few megabytes takes seconds on a slow line, and a request that hangs would otherwise hold its connection open for good.

> **CLOUD-18** `[Crew]` Each response of the price download MUST be read as a stream and refused once it passes a bound the code names for its table, counted in the bytes after any decompression, and set at four times the table's size measured when the download is built (T45). So the tables can grow with the game, while an endless body, or one that decompresses to many times its size, can't fill memory.

> **CLOUD-19** `[Crew]` A table MUST replace the one kept only once its response was read whole and its `status` was `ok`. Each row MUST be checked: its IDs as whole numbers, its prices as numbers of zero or more and below a bound the code names, and its names as at most 80 characters; a row that fails is dropped and counted, as GAME-10 does. A response refused or unreadable MUST end only that day's download, never the app, and the last tables stay in use (T45).

> **CLOUD-20** `[Crew]` Every name a UEX table holds (a terminal's, a commodity's, an item's) MUST be treated as text from the game: GAME-13's characters replaced before it is printed or spoken (CLOUD-11), and no action the LLM chose carried out from an exchange it has entered (GAME-16) (T46). UEX and its contributors write the names, not the game, so they are no more trusted than a contract's title.
