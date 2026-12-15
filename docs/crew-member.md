# The Crew Member

What the crew member is for. It is the aim that the milestone Interactions and Knowledge designs from, so that the design starts from what play needs and not from what the sources happen to send. It describes the aim and the design of the store, not the code. The crew member speaks as Mags today (`docs/voice-llm.md` "The Crew Member"). This document is about what Mags knows and does, and, in `docs/crew-member-speech.md` "How the Crew Member Speaks", how Mags sounds.

Its parts are documents of their own, so that a task reads only what it needs; `docs/README.md` lists them.

## The Purpose

**The vision, in the developer's words:** a virtual crew member who knows the Star Citizen universe, the player, their ships and the current mission, answers the questions MMO players typically have, and helps them solve problems. It needs an extensive data source, a live feed that keeps it up to date, and something much better than the current collection of tools on top of it. It should feel a little more alive: its answers take a tone that fits the situation, and it never repeats lists of what it can do.

**The test** is the brief's (`docs/brief.md` "The Test for a Feature"). The crew member says what the game doesn't, or saves the player a step the game makes hard. Who offers a blueprint, where a material is mined and what a goal still lacks all pass the test: the game shows none of them in one place. A reading the HUD already shows fails it, and so does a button the player's hands are already on.

**Why it is designed afresh.** The pieces are well engineered, but they don't add up to a better whole:

- **The ledger is shaped by the telemetry API.** The context's fields are the stream's, and the ledger takes little from the log, though the log holds more. A survey of the developer's 4.10 logs (#363, #366) found contracts, shop purchases with the item and a price, ships destroyed with their killers, blueprints received and crew voice channels (`docs/game-log.md` "The Crew Member's Lines" and "Lines Found, Not Parsed"). The ledger has no place for most of them.
- **What the app knows now is spread out.** It is held across the game-state layer, `CurrentTrip`, `LogContext`, `ContractsNow` and the frames' times, and no document lists it whole.
- **The LLM's tools can't be combined.** Each one answers one fixed question on one dimension, and the LLM may not work out a number. So "what do bounties in the Cutlass earn per hour" (faction by ship) can't be answered. The crew member can only answer the questions someone wrote a query for ahead of time.

## The Five Kinds of Knowledge

"Crafting a Power Plant" ("The Scenarios") uses all five. Each kind has its own sources and its own freshness, so each is listed apart:

- **The universe**: what is true for every player in this build. Examples: blueprints and their recipes, who gives a blueprint and at what standing, where a resource is found, ships, items, prices and places. "Faction ABC offers it to pilots of Senior Contractor standing, and their missions are available from Levski."
- **What the player has**: their blueprints, materials, inventory, ships, cargo, refinery jobs and reputation. "You don't have a blueprint for that", "You already have some."
- **What the player wants**: their goals, their shopping and collecting lists, and their reminders. "I've added the rest to the collecting list."
- **What is happening now**, from the live feed: where the player is, their ship and its state, the contracts they are on, and a refinery job that has just finished. "You can now craft the XYZ power plant", said once the refining is done.
- **The history**, which is the ledger: what play earned, cost and used. "What did that run make", "how much fuel does this route take".

## The Three Abilities

- **Asking questions across all five kinds.** One question can join several kinds. "What do I still need for the power plant" is the recipe (the universe) minus what the player has, and the answer is "need minus have". The LLM writes the question as a query, and the app runs it, so that every figure comes from the app and none from the model's own arithmetic (`docs/crew-member-query.md` "The Query").
- **Changing the player's own data** through typed actions, such as adding to a list, setting a goal or recording what the player says they have. These never touch the game. Acting in the game is unchanged: only on the player's command, and each command one game action. One utterance may hold up to three commands, each carried out as its own, so that it is never a macro (`docs/brief.md` "Voice", GAME-15, GAME-17).
- **Watching the player's goals** against the live state, so that it speaks unasked when one is met. Examples: "you can now craft it", "the refinery job is done", "you've reached Senior Contractor". The code checks the condition as events arrive, not the LLM, so that rules still decide when the app speaks (`docs/voice-callouts.md` "Proactive Statements").

**What Phase 2 answers stays.** Every request the player can make by voice today stays one the crew member carries out or answers, whatever form the tools take: the fixed phrases, the game's actions, and the questions the ledger's views, the game's readings and the places answer (`docs/voice-commands.md` "The Fixed Phrases", `docs/voice-llm-views.md` "The Ledger's Views", `docs/voice-llm-readings.md` "The Game's Readings as Views", `docs/voice-llm-views.md` "The Places' Views and Functions", "The Game's Actions as Tools"). "Where is", "how far is it from here", "how far between" and "do I have enough fuel" are among them. So the redesign adds to what the player can ask, and takes nothing away.

## When It Doesn't Know

What the player has is the weakest kind of knowledge. The game says little of it. A blueprint received shows in the log (#363), but the app can't know what was held before it ran. So the crew member asks ("do you have that blueprint?"), keeps the answer, and builds on it from then on. It never guesses what the player has, and it never takes "not recorded" for "not had".

The same holds for every kind. A fact or figure no source gives is said not to be known, and is never filled in from the model's memory, so that what the crew member says matches the build the player plays. Lore and opinion, said as such and with no figure, may still follow (`docs/brief.md` "The LLM's Place").

## The Scenarios

Each scenario is a short dialogue across part of a session, as the developer wants it to go, whether or not the data exists yet. What the crew member says unasked is marked as such, and a situation line sets the scene and marks time passing. The scenarios are examples, not the focus: together they show what the crew member is for. Their figures, places and prices are illustrative, not checked. "Faction ABC" stands for a faction, and "XYZ" and "UVW" for two items.

### Avoiding an Empty Run

> **Situation:** The player is at Levski, not in a ship.
>
> **Player:** I'm going to Lorville now. I'll be taking the Asgard, and it would be a shame to fly empty...
>
> **Crew member:** Buying some commodities here and selling them in Lorville might cover your fuel costs, but check what contracts Covalex have at the moment. They certainly pay better, and you're in good standing with them. Remember, the Asgard has only 96 SCU of cargo space.
>
> **Situation:** Later, at Lorville, having turned in a cargo mission.
>
> **Player:** How did that last contract do?
>
> **Crew member:** You haven't refuelled here yet, but you used 20% of your fuel, so about 750 aUEC, and the contract was for 40,000 aUEC. Better than flying empty, but it took too long and is far below your average.

### Getting Around

> **Situation:** The player is at Everus Harbor in the Cutlass.
>
> **Player:** Where's Seraphim Station?
>
> **Crew member:** In orbit around Crusader.
>
> **Player:** How far is that from here?
>
> **Crew member:** About 36 million kilometres.
>
> **Player:** And from there to Port Tressler?
>
> **Crew member:** About 42 million.
>
> **Player:** Have I got the fuel for both?
>
> **Crew member:** Yes. From here to Seraphim usually takes about a quarter of the Cutlass's quantum fuel, and about the same again to Port Tressler, so you'd arrive with around half.

These are Phase 2's questions about places and fuel, which stay, as every voice request of Phase 2 does ("The Three Abilities").

### Running Low

> **Situation:** The player arrives in Pyro from Stanton.
>
> **Crew member:** *Unasked* Your quantum fuel is below 50%. That's enough to reach Ruin Station, but not to get back to Stanton. You can refuel here, at Stanton Gateway.

### The Shopping List

> **Player:** I need 6 Omniskys for my Asgard. Add them to the shopping list.
>
> **Crew member:** I've added them. They're available at New Babbage, where you can also get the radar on your shopping list. You don't have enough fuel to get there, so I'd recommend a stop at Nyx Gateway.

### A Combat Loop

> **Situation:** The player has taken a combat mission and is approaching it.
>
> **Player:** Ship status.
>
> **Crew member:** All systems nominal, ammo at 100%.
>
> **Situation:** The fight ensues.
>
> **Crew member:** *Unasked* Shields are down, armour is taking damage.
>
> **Crew member:** *Later, Unasked* Armour is depleted, hull taking damage.
>
> **Situation:** The player's ship is destroyed. After they respawn:
>
> **Player:** What did that cost me?
>
> **Crew member:** The claim is 18,000 and you lose the 9,000 bounty you were on. You'd made 64,000 in bounties tonight before that, so you're still ahead. The one who got you was flying a Vanguard.

The HUD shows the shields but not the armour, the hull or the components' state, which take a walk to an engineering terminal, so the status and the callouts pass the test. The shields are named only alongside them.

### Something Is Wrong

> **Player:** The quantum drive isn't working. What's its status?
>
> **Crew member:** It's on fire.
>
> **Situation:** Later, on foot, after a crash on Daymar.
>
> **Player:** I'm bleeding out! Medpen!
>
> **Situation:** The crew member sends the medpen command.
>
> **Crew member:** I've stabilised you for now. The ship is wrecked. You have friends online: try contacting them for a pick-up.

### Where to Mine

> **Player:** I need Quantanium. Where should I go?
>
> **Crew member:** The best spots are in the Aaron Halo. Your Prospector is at Everus Harbor, which is the closest station to it. Remember it degrades: you'll have about 15 minutes once you've got it in the hold.
>
> **Situation:** After the player has dropped it at the refinery.
>
> **Player:** What's the best refining option for this? I want a good yield and don't mind waiting.
>
> **Crew member:** Gas Chromatography. It will be about two hours. I'll tell you when it's ready.
>
> **Situation:** Two hours later.
>
> **Crew member:** *Unasked* The Quantanium at Everus Harbor is ready to collect.

### Crafting a Power Plant

> **Player:** I'd like to craft an XYZ power plant.
>
> **Crew member:** You don't have a blueprint for that, but faction ABC offers it to pilots of Senior Contractor standing, and their missions are available from Levski.
>
> **Situation:** Later.
>
> **Player:** Now let's craft the XYZ power plant.
>
> **Crew member:** That needs x of A and y of B. You already have some, but I've added the rest to the collecting list. A can be mined in the Glaciem Ring.
>
> **Situation:** Later, after refining.
>
> **Crew member:** *Unasked* You can now craft the XYZ power plant.

### A Better Power Plant

> **Player:** My Super Hornet is underpowered. What are my options?
>
> **Crew member:** An A-rated military power plant would be the best choice, but you can't buy those: they're crafted from a blueprint. Do you have one?
>
> **Player:** No.
>
> **Crew member:** Noted. Then the alternatives are A-rated industrial or civilian power plants. Remember, you told me you'd stored a B-rated military power plant at New Babbage.
>
> **Player:** I sold that power plant. Where can I get the blueprint?
>
> **Crew member:** Noted about the power plant. Faction ABC offers it, but only at Senior Contractor. When you last told me, you were an Applicant with them, so you're looking at at least 60 missions.

The crew member asks what it can't know, keeps the answer, builds on what the player told it before, and takes a correction without arguing. "The best choice" is the build model's, for the goal of power: worked out in code from the ship's whole configuration, never judged by the LLM from one part's stats (`docs/voice-llm-views.md` "The Ship's Build").

Until the build model exists, the first line is declined: Mags says the books can't weigh a build yet, and names no part and no figure, through the stub of the build model's tool, `ship_build` (`docs/voice-llm-views.md` "The Ship's Build"). It is declined rather than answered from one part's stats, since a part better on its own may be worse in the ship's build, and the model, judging one part at a time, named a part by rules it doesn't know and worked out its gain, a figure no result held (#503, #513). "Where can I get the blueprint" is answered as ever, by `query`, and so is a comparison of two parts the player names (`docs/crew-member-query.md` "The Universe's Views").

### Ship Stats

> **Situation:** The player is at a station, about to join an Idris's crew.
>
> **Player:** How are the shields on a stock Idris?
>
> **Crew member:** Stock, it carries two size-3 UVW shield generators: about 50,000 in all, regenerating at about 2,000 a second. A Polaris carries about twice that.
>
> **Player:** And the XYZ power plant, what are its stats?
>
> **Crew member:** Size 2, grade A, military. It puts out 9,000, which is 1,500 more than the one your Super Hornet came with, but it runs hotter.

The game shows almost none of these stats, so a player looks them up outside it. The figures are the game's own, from the build the player plays, and a comparison is worked out in code. A ship is said as it comes stock, since what the player has fitted is known only when they say so ("When It Doesn't Know").

### Something Stored

> **Player:** Please remember I've stored an XYZ shield generator at this station.
>
> **Crew member:** Noted.

The player tells the crew member what they've stored, though getting it from the game would be better.

### A Promotion

> **Player:** Woohoo! I'm now a Senior Contractor with Covalex.
>
> **Crew member:** Congratulations. You've now got access to the PQR contract, which pays well, and the STU contract, which gives blueprints for Corbel armour.

The player tells the crew member their standing with a faction, though getting it from the game would be better.

### Game Actions

> **Situation:** The player is coming in to land.
>
> **Player:** Gear down and switch to VTOL.
>
> **Crew member:** Roger.
>
> **Situation:** The crew member sends the commands.

These are two commands in one utterance, each carried out as its own game action, within the three an utterance may hold (GAME-15, GAME-17). It is not a macro, which would be one command leading to several actions.

### Missing Knowledge

> **Player:** Where is Long Stand?
>
> **Crew member:** I've never heard of that place.

A place no source gives is said not to be known, even if the model has heard of it, so that what the crew member says matches the build the player plays.

### Unknown Action

> **Player:** Set the coffee machine to stun.
>
> **Crew member:** Captain, please check your oxygen supply. You appear to be hallucinating again.

The crew member turns down what it can't do in character, without listing what it can.

### End of a Session

> **Player:** That's me done for tonight.
>
> **Crew member:** You made 212,000 in three hours, most of it from the bounties in the Cutlass. The cargo run from Area18 paid least. You're still short of 12 Agricium for the power plant.
>
> **Player:** What should I do next time?
>
> **Crew member:** Bounties paid best tonight, but the Agricium is at Hurston, and you have two hauling contracts there waiting.
