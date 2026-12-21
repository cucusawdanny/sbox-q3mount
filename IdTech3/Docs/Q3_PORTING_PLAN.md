# Quake III in s&box: gaps and porting plan

From reading the code and scanning the retail maps. Nothing was built or run in s&box.

## What the mount does today (`sbox-q3mount/IdTech3`)
Loads maps, shader materials, MD3 models, assembled player models (idle pose only), sounds,
spawn points, doors, plats, trains, jump pads, teleporters, hurt triggers.

## Map gaps
| Gap | Finding (`Code/Resource/MapLoader.Entities.cs` unless noted) |
|---|---|
| Items, weapons, ammo | Never spawned: `SpawnEntity` has no case for `item_*`, `weapon_*`, `ammo_*`, and they have no `model` key. |
| Triggered speakers | 166 speakers have spawnflags 0. No component lets a trigger play them, and `PlayOnStart` is not set for the one-shot ones. |
| Repeating speakers (`wait`) | `SpawnSpeaker` adds two `SoundPointComponent`s to the same object. |
| Player sounds (`*name.wav`) | `BuildSoundEvent` drops them (35 speakers). |
| Looped ambience | 989 speakers. The code path looks right; needs an in-game test to see why it is silent. |
| Portals and mirrors | `portal` is parsed (`ShaderScript.cs`) but `IsPortal` is never used; `misc_portal_surface` / `misc_portal_camera` are ignored. |
| Teleporter look | The pads use additive scripted shaders under `models/mapobjects/teleporter/`. Cause unknown: needs a screenshot and map name. |

## Weapons
- Source of numbers and behaviour: `gmod-q3npcs/lua/q3npc/sh_weapons.lua`, `sv_combat.lua`,
  `q3npc_missile.lua`, `weapon_q3a_base.lua`.
- Pattern to follow: `GoldSrc/Code/HalfLife/Mount.Weapons.cs` with `StudioWeapon : BaseCombatWeapon`.
  Register each weapon as `entities/items/<classname>.prefab`, then have `MapLoader` clone it.
- View and world models: join the weapon MD3s at their tags (`ModelData.FindTag`, as `PlayerModelLoader` does).
- Order: rocket launcher (projectile, splash, knockback), railgun (hitscan, effect), then the rest.

## NPCs (bots)
- Registration template: `IdTech3/Code/WolfET/WolfETMount.cs`, `SoldierPrefab.cs`, `Soldier.cs`.
- Animation is the main new work: `PlayerModelLoader` bakes one frame. It needs all MD3 frames plus
  `animation.cfg` clips (legs and torso separately) and an animation graph.
- AI: see the license-free route below. Do not translate `ai.lua` or `sv_q3route.lua`.
- `animation.cfg` parsing already exists (`Formats/Models.cs`, `PlayerAnimations`).

## What carries over
- `gmod-q3npcs`: behaviour, numbers, shader and effect logic. Lua must be rewritten in C#.
- `tools/port_q3_assets.py`: not needed at runtime; the mount reads the pk3 files itself.
  It is still a map of which files each weapon and bot uses.
- `gmod-q3maploader`: `sh_speakers.lua` (speaker behaviour), `cl_mirror.lua` (portals),
  `q3map_mover.lua`, `sh_water.lua`.

## License: settle before writing gameplay code
Both addons are GPL v2+ and derived from id's Quake III source. The mounts repo has no license file.
C# translated from that code stays GPL, even though the Lua port is yours, so Facepunch may refuse it
in a pull request. Options:
1. Keep the upstream PR to clean asset loading and map fixes; put weapons and bots in a separate GPL project.
2. Ask Facepunch whether GPL code is acceptable.

## License-free bot AI
Read the data from the player's own pk3 files at runtime; write the decision code from scratch.

| Source in baseq3 | Gives | Work |
|---|---|---|
| `botfiles/bots/*` (174 files) | Each bot's skill traits, item and weapon preferences, chat lines | Text parser |
| `botfiles/items.c`, `weapons.c`, `fw_*.c` | Item and weapon tables, preference weights | Same parser |
| `maps/*.aas` (63, one per map, version 5) | Walkable areas and jump / pad / teleport links | Binary reader and our own route search |

Rules while writing it: no `ai.lua`, no `sv_q3route.lua`, no id source open. Describe behaviour from
watching the game. An AI assistant may have seen id's source in training, so this is not a formal
clean room, and none of this is legal advice.

Alternative, not recommended: run `vm/qagame.qvm` (pak8.pk3, 146,672 instructions) in our own
interpreter. It is the original behaviour with nothing translated, but the engine side it calls
(routing, goal choice, chat) is not in the qvm and would still have to be written, along with the
whole game interface it expects.

## Build status (2026-12-17)
- Speaker fixes are on branch `q3-speaker-fixes`, uncommitted, untested in game.
- Compile check against the installed s&box (26.12.15b): two errors, both in `GameData.cs`
  (`WithPixelSource`, `WithMipSource` missing). The repo README says to use the staging branch.
- `BuildMounts.bat` needs an s&box source checkout; `FACEPUNCH_ENGINE` currently points at the Steam install.

## Readers (written 2026-12-17, not used by the game yet)
`IdTech3/Code/Formats/`: `Aas.cs` (navigation file), `AasRoute.cs` (route search), `BotFiles.cs`
(characters, preference weights, item and weapon tables, chat lines). Not read: `match.c`, `syn.c`,
`rnd.c`, `rchat.c`. Weights step between `case` values; check bot choices in game.
Layouts came from the assistant's knowledge of the formats and were checked against the retail files.

## First bot (2026-12-17, never run in s&box)
`IdTech3/Code/Bots/`: `Bot.cs`, `BotPlanner.cs`, `BotPrefab.cs`. Roams between item spots over the
`.aas` links. No fighting, no animation, no platform riding; item spots are invisible in Quake 3 maps.
In-game testing needs s&box on staging; there is no automated in-game test for s&box yet.

## In-engine result (s&box 26.12.16 staging)
The mount compiles. A Sarge bot moved about 5,500 units on q3dm1 and 7,600 on q3dm17 in 20 s.
Not verified: visuals. Screenshots were blank, and the editor logged that `idtech3.shader` "compiled,
but doesn't load here: Resource header version 9, expected 12". Cause of the blank images unconfirmed.

## Order of work
1. Switch s&box to staging, open `IdTech3/.sbproj`, load a map, check the speaker fixes.
2. Teleporter look.
3. Item and weapon pickups with models.
4. Weapons.
5. Player-model animation, then bots.
