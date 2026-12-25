# Fair Noble Quests

## What it does

Many Royalty quests are asked by a noble, and their honor reward belongs to the faction of that noble. Vanilla picks the asker among **all the existing nobles of the world**, and stops generating new ones once 10 of them fit. The faction with the most nobles then gets nearly all these quests.

Vanilla Factions Expanded - Empire makes this extreme: its hierarchy keeps over a hundred Empire nobles in the world, against one or a few for any other faction with titles.

This mod draws **the faction first, then a noble of that faction** (existing or newly generated, by the vanilla rules).

- The number of quests and their rewards do not change, only who asks for them.
- Factions hostile to the player remain rarer, as in vanilla.
- A faction without any title in the rank range required by the quest is skipped.
- Not affected: quests asked by faction leaders, and quests written for one given faction.

No Defs are changed and nothing is added to saves. Remove the mod at any time.

## Requirements

- **Royalty** DLC, and at least one mod adding a faction with royal titles (no visible effect otherwise)
- **Harmony** (`brrainz.harmony`). Load this mod after both.

## How it works

Harmony patches on `RimWorld.QuestGen.QuestNode_GetPawn` (`Source/FairNobleQuests.cs`), active only while a node that needs a titled asker, and may generate one, is running:

- `RunInt`: draws the faction with the game's own `TryFindFactionForPawnGeneration`.
- `ExistingUsablePawns` and `TryFindFactionForPawnGeneration`: limited to that faction.
- `GeneratePawn` (transpiler): when no `PawnKindDef` has the drawn title, vanilla uses any humanlike kind of the game; a kind of the faction is used instead. If the call is not found (game update), a warning is logged and the vanilla fallback is kept.

## Building from source

**1.7** only: `Source/1.7/FairNobleQuests.csproj` (`net10.0`) → `1.7/Assemblies/`. Edit `<RimWorldPath>` and `<RimWorldModPath>` in the `.csproj` if your paths differ, then `dotnet build -c Release`.

## Deploying

`Deploy-Mod.ps1` mirrors the mod (without sources, pdb, git files) to `<RimWorld>\Mods\FairNobleQuests`. Use `-WhatIf` for a dry run.
