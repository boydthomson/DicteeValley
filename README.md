# Dictée Valley

A SMAPI mod for Stardew Valley 1.6: at the start of every in-game day, a French dictée practice session
(10 correct answers by default) must be completed before play continues. Pierre also offers one optional
dictée mission per in-game day in his shop, paying gold, a gift and friendship.

In multiplayer the practice and missions run for every player whose computer has the mod (`EnableInMultiplayer`);
the game cannot pause there, so the in-game clock keeps running during a quiz.

`GateMode` in `config.json` chooses how often the practice is required: `InGameDay` (default), `RealDay`
(once per real-life day) or `Off`. Mission size and rewards are the `Mission*` settings.

## Layout

| Path | What |
| --- | --- |
| `src/DicteeValley.Core/` | Pure quiz logic (parser, generators, grader, Leitner scheduler, session, gate rules). No game references. |
| `src/DicteeValley/` | The SMAPI mod: `ModEntry`, `PracticeController` (gate, rewards), `PracticeMenu`, config. |
| `src/DicteeValley/words/` | Seed week files, deployed with the mod. |
| `src/DicteeValley/assets/conjugations.json` | Hand-checked conjugations (11 verbs × présent, imparfait, futur simple). |
| `tests/DicteeValley.Core.Tests/` | xUnit tests for the core. |
| `tools/TestHarness/`, `tools/ingame_check.py` | Dev-only in-game checks (never leave the harness installed for play). |
| `spikes/` | The Step 0 risk-spike mod and its results. |

## Build, test, deploy

Needs the .NET SDK (6 or later), Stardew Valley 1.6 and SMAPI 4.x.

```bash
dotnet test                      # unit tests
dotnet build src/DicteeValley    # builds and copies the mod into <game>/Mods/DicteeValley
```

To install on another machine, copy the whole `Mods/DicteeValley` folder into that game's `Mods` folder
(after installing SMAPI there).

## Weekly routine (the only thing the parent does)

Drop one UTF-8 text file into `Mods/DicteeValley/words/`, named after the Monday of the week
(`2026-11-30.txt`). No rebuild or restart: the folder is re-read at the start of every session.

```
# comment lines start with #
dictée: 2026-12-04

mots:
un animateur, local/locaux, un genou/des genoux, dangereuse.

palier 3:
un spectateur, collectif

verbes imparfait:
aller, avoir, être et faire

homophones:
on/ont, a/à
```

- Every section is optional; a file with no headers is just a list of words.
- `x/y` in `mots` is singular/plural; in `homophones` it is a homophone set.
- A word that starts a line or follows a period has its capital lowered ("Des cailloux" → "des cailloux").
- Verify a new file without playing: type `dictee_check` in the SMAPI console.
- A verb or tense missing from `assets/conjugations.json` is skipped with a warning; add it to that file.

## Console commands

| Command | Effect |
| --- | --- |
| `dictee_check` | Re-read the words folder and print the summary (file used, counts, skipped lines). |
| `dictee_start [gate]` | Start a session now; `gate` makes it unskippable. |
| `dictee_mission` | Start one of Pierre's missions now (ignores the daily limit). |
| `dictee_bypass` | Parent escape hatch: close the practice menu (logged as bypassed). |
| `dictee_reset` | Forget that today's practice was done. |

The parent bypass key is `LeftControl + LeftShift + F9` (`ParentBypassKey` in `config.json`).

## Where things are kept

- `Mods/DicteeValley/config.json` — settings (created on first run).
- `Mods/DicteeValley/progress.log` / `progress.json` — the parent log: every session, what was asked, what was missed.
- SMAPI global data (`.smapi/mod-data/boyd.dicteevalley/progress.json` in the game's save folder) — daily gate, streak, Leitner boxes. Not per-save.

## Licence

MIT — see [LICENSE](LICENSE). Stardew Valley is © ConcernedApe; this repository contains no game code or assets.
