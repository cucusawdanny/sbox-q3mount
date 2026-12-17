# Quake III mount for s&box: handout (2026-12-17, late evening)

## What this is
A Quake III (and idTech 3 family) game mount for s&box with real bots, written license-free: all data is read at runtime from the user's own pk3 files, all code is original (no translation of GPL Lua or id source).

- Repo: fork https://github.com/cucusawdanny/sbox-q3mount of Facepunch/sbox-mounts, branch `q3-bots`. Work lives in `D:\sbox-addons\sbox-q3mount\IdTech3\Code`.
- Reference only, never edit: `gmod-q3npcs/`, `gmod-q3maploader/` (the user's GMod addons, GPL), `sbox-mounts/` (upstream). Working copies in `D:\gmod addons\...` are off limits too.
- Q3 data: `E:\SteamLibrary\steamapps\common\Quake 3 Arena\baseq3`. Never commit game data.
- Notes: `CLAUDE.md`, `Q3_PARITY.md` (dated log of every change and what was verified), `Q3_PLAYTEST_CHECKLIST.md` (manual test list), `Q3_PORTING_PLAN.md`.
- Goal: full Quake III NPC and map-loader parity, bots using the AAS data on Q3 maps and a generated navmesh on custom maps.

## Rules the user set (keep them)
- Never pack or publish to the Workshop without an explicit "pack". Never open a PR (the user will ask).
- After each verified change: commit and push `q3-bots` to the fork, without asking. Commit messages end with `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`.
- Say what was verified in game versus only compiled.
- Graph first: before the first grep or source read for a codebase question run `graphify query "<q>" --graph D:\sbox-addons\graphify-out\graph.json`. After code changes run `powershell -File D:\sbox-addons\graphify_refresh.ps1`. Put this rule in every subagent prompt.
- Stop only processes you started, by PID.
- The user's email is private.

## Tooling
- `sbox-cli` is `D:\SteamLibrary\steamapps\common\sbox\bin\managed\sbox-cli`, run from `IdTech3\`. Calls: `editor_status`, `play_start`, `play_stop`, `run_csharp '{"path":"..."}'`, `read_console '{"minimumLevel":"Warn"}'`, `console_command`, `camera_screenshot`.
- Editor: `sh D:\sbox-addons\tools\editor.sh restart` (from `D:\sbox-addons`; hidden editor, enters play). Stop it with `powershell -NoProfile -Command "Stop-Process -Id $(cat tools/.editor.pid) -Force"; rm -f tools/.editor.pid`.
- Hot reload: `play_stop`, wait about 40 s, check `editor_status` `LastCompileErrors`, `play_start`, wait about 10 s. The first `run_csharp` after `play_start` often fails with an NRE: run it again.
- Test scripts: `D:\sbox-addons\tools\*.cs`. No class declarations or `using` lines in them; use fully qualified `IdTech3.X`; load a map first (`Game.ActiveScene.Load(await ResourceLibrary.LoadAsync<SceneFile>("mount://quake3/baseq3/maps/q3dm1.bsp.scene"))`). Examples: `combat.cs` (19 checks), `match.cs` (CTF), `rate.cs` (fire rate), `lg.cs` (lightning sound), `corpse.cs`, `nt7.cs` (notarget), `reach.sh <map>...` (item-route test).
- The editor simulates at most about 2x real time: use TimeScale 2 in tests.
- Compile check without the editor (a few errors about `Log` and `TypeLibrary` are expected): `SP=C:/Users/danny/AppData/Local/Temp/claude/s/419100539711/scratchpad; dotnet build "$SP/check/check.csproj" 2>&1 | grep -E "error" | grep -v "'Log'\|TypeLibrary"` (empty output is OK).
- Push (from `sbox-q3mount`): `GIT_TERMINAL_PROMPT=0 timeout 100 git -c credential.helper= -c "credential.helper=!gh auth git-credential" push origin q3-bots`.
- Files are CRLF: edit with Python preserving line endings (`py -3`).
- Mount code runs under the s&box API whitelist: no `System.Environment`, no file IO. (This caused a "failed to compile" report once.)
- The user's manual test launcher is `Desktop\Q3_Playtest.bat` (opens the project in the editor with `+npc_notarget 1`, opens the checklist).

## Traps found
- Console commands and variables (`[ConCmd]`, `[ConVar]`) are only registered by the engine after a hot reload that changes them. A fresh editor start can say "Unknown Command". Unregistered variables read as null, so every setting needs a code default.
- An old copy of this mount, `sbox\mounts\IdTech3\package.local.idtech3.dll`, loaded next to the project and caused doubles, flicker and old behaviour. It is renamed `.disabled` (cache `thumbs.old`). If strange old behaviour comes back, check that folder first.
- Scene load resets `Time.Now`: never cache with `Time.Now - stamp < x` without guarding negative values (fixed in `Q3Settings`).
- Overriding `CanPrimaryAttack` on `Q3PlayerWeapon` without a cooldown makes weapons fire every frame (fixed with `_ready`). Do not call the base: it needs ammo containers and throws.
- The first player spawned by a map may be killed by a nearby bot in tests: re-fetch the player, or test with `npc_notarget` on.

## State at hand-off (updated after the Opus subagent finished)
Everything is pushed to `q3-bots`, latest commit `ec4d4eb8`; the working tree is clean. Includes: fall, gibs and trap-door behaviour, item-route fixes, pickup visuals, weapon effects, `q3_volume`, mod directories listing only their own bots and weapons, `npc_notarget` support (the sandbox's own switch), bot spawn icons and map levelshots, incomplete player models skipped, fire-rate fix, lightning gun sounds, Q3 corpse sinking (`Bots/Corpse.cs`: lies 5 s, sinks 10 u/s, gone at 6.5 s), and the subagent's work:
- Animation: body is two models on two renderers (legs; torso+head+weapon on a child "Upper" at the lower's blended tag_torso), `PlayerModelLoader.BuildPart` (`Build` kept for `Q3PlayerModel`), 4 blended poses per md3 frame, per-half frame caches (max 4 builds per update, about 2 ms each), legs turn toward travel and torso toward view at Q3 swing rates, turn-in-place legs, Q3 legs animation choice, speed from `Bot.Velocity`, no error model ever put on a renderer.
- `Bot.Turn` follows the game's bot view code (VIEW_FACTOR and VIEW_MAXCHANGE from the botfile, 100 ms think).
- Sinking into the ground: ledge-drop steps walk on top until the floor ends, then drop; ground traces ignore triggers, bots, players, missiles.
- Weapon choice re-picked every 0.3 s while roaming. On q3dm1 (4 bots, 120 s) bots picked up and switched to shotgun, rocket launcher and plasma gun.
- Gate passed: combat 19/19, match (3 captures, 21 frags), reach q3dm1 18/18, q3ctf1 43/43.

## Open work
1. **Nobody has judged the animation or turning in motion** (only one still screenshot). The user must look, or take screenshots in sequence. Not yet ported: torso pitch from aim, pain twitch, leaning into travel. Off a ledge the bot follows a straight line to the landing, not real gravity.
2. Bot behaviour versus real Quake 3: not compared side by side (quake3.exe never launched by the subagent). Some bots holding a shotgun or plasma gun stayed on the machinegun at times: unexplained (maybe botfile weights, maybe a bug). Bots measured 248 instead of 320 on some stretches (stairs or slopes?). Powerup routing untested in game (q3dm1 has none; try q3dm17/q3dm7 and a custom navmesh map).
3. Spawn menu icons: bot icon quad (`IconModelLoader`) and map levelshots compile and load, but nobody has looked at the spawn menu. Confirm orientation and that `Mounts/quake3/thumbs` regenerated.
4. Corpses: gibbing a lying corpse is not wired to the separate corpse copy.
5. Sound is never listened to: `q3_volume` default 0.25, weapon sounds, lightning loop, fall scream, footsteps.
6. Older gaps: thin playerclip crossing on q3dm7 near (2188,-203,111) (all legs still arrive); HUD armour read "685" once; dark halo on the lightning hit sprite; rail beam from the side, rocket in flight, health/armour/powerup close-ups against the real game; a floor that drops away under a bot (no map has one).
7. Test-harness quirk: a second `run_csharp` that loads a map in the same play session throws an NRE: `play_stop` and `play_start` before each such script.

## Regression gate before pushing
`combat.cs` 19/19, `match.cs` (CTF, chat, frags), `reach.sh q3dm1 q3ctf1` (all arrive; q3dm17 and q3dm7 skip items in lethal or damaging volumes by design).
