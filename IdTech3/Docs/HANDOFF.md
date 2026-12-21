# Quake III mount for s&box: handout (2026-12-20, 07:40)

## What this is
A Quake III (and idTech 3 family) game mount for s&box with real bots, written license-free: all data is read at runtime from the user's own pk3 files, all code is original (no translation of GPL Lua or id source).

- Repo: fork https://github.com/cucusawdanny/sbox-q3mount of Facepunch/sbox-mounts, branch `q3-bots`. Work lives in `D:\sbox-addons\sbox-q3mount\IdTech3\Code`.
- Reference only, never edit: `gmod-q3npcs/`, `gmod-q3maploader/` (the user's GMod addons, GPL), `sbox-mounts/` (upstream). Working copies in `D:\gmod addons\...` are off limits too.
- Q3 data: `E:\SteamLibrary\steamapps\common\Quake 3 Arena\baseq3`. Never commit game data.
- Notes: `CLAUDE.md`, `Q3_PARITY.md` (dated log of every change and what was verified), `Q3_PLAYTEST_CHECKLIST.md` (manual test list), `Q3_PORTING_PLAN.md`.
- Goal: full Quake III NPC and map-loader parity, bots using the AAS data on Q3 maps and a generated navmesh on custom maps.

## Overnight 2026-12-19/20 (rounds 16-29), all pushed to q3-bots
Commits: 0947b285 team skins, item bob, powerup models, player corpse height; 1f2036dd merge world scale;
9909151e world scale 1.2 default (q3_world_scale convar, GMod feel) + player gravity via PlayerController.Body.GravityScale
(the engine resets PhysicsWorld.Gravity every step); 00c43357 spawn-effect rings (premultiplied mode 4 over alpha-0 picture,
built per call), LG without the invented blue glow, rocket light 24 out along the wall normal; bee58bfd blacksky surfaces
left undrawn + Q3BlackSky clears the camera black (blended items/teleporter glow were hidden by the sky), no shard_sphere;
a2b30c7d bots resume after a pad flight that is not the route's last leg (q3dm17 GoTo 14/14).
Every one verified in game: gate 19/19, q3dm1 13.6-15.0 frags/min, 0 exceptions. FPS test (round 16): ~11 ms avg, 1% low 34-50 fps with 8-32 bots.

## Still open (details in Q3_PARITY.md rounds 24-29)
- Health shells invisible against a farbox sky (q3dm2): same cause as blacksky - sky surfaces draw over blended
  objects in the opaque queue. Fix idea: leave farbox sky surfaces undrawn when SkyBox2D draws the box, but sky
  stages (cloud layers) would be lost: test q3dm2/q3ctf1 look before/after.
- Defend chat still ~half of Q3 (18 vs 33 per 300 s). Guard now re-picked per flag change (pushed, round 30, all 6 bots
  guard); missing: the leader's tell orders and the replies they trigger.
- LG beam slightly wavy (the lightning3 picture itself); rocket sprite cut by the wall at grazing views.
- Rail rings: WeaponFx.RailSpiral unused (cg_oldRail 1 default draws the core alone, unconfirmed).
- Mega health on q3dm17 unreachable for bots (no pad arc within 401 units) - Q3 likely the same; left.
- Test scripts: dm17_goto must use the bot's own _router (BotMap.Router() has no PadThrow).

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

## State (2026-12-18, evening; overnight automated run)
Pushed to `q3-bots`. All checked in game by Sonnet test runs (details in Q3_PARITY.md, dated sections):
- Parity with real Q3, 4 bots skill 3: q3dm1 14.1-14.2 frags/min (Q3 13.6-15.3), q3dm17 8.8-9.2 (Q3 8.9), q3dm13 6.4 (Q3 6.8), CTF captures/chat fine.
- Bot hit box is Q3's 30x30x56 box (turns with the bot); blast damage measured to the nearest point of the box (G_RadiusDamage); Q3's exact aim error.
- No falls through floors (ground ray from feet+18 snaps up/down), no void falls on q3dm1, lava: no routes into or items in lava/slime, a bot in lava routes out, lava trigger drops dead/outside bots; drowning (12 s air, 2..15/s).
- Splash weapons not fired when the aim hits within the blast radius (BotCheckAttack).
- Jump pads: bots are thrown by the pad's real arc; routes use the real arc (q3dm17 platform items taken in natural play); no route cut in mid-air (no more floating/sliding).
- Drawn body: Q3 CG_StepOffset (only real steps smoothed, 0.2 s), no float/sink events. Hops every 100 ms with JUMPER chance, 0.62 s air.
- Lone bot roams (nearby goal kept until reached; Wander when no item goal). Animation warm-swap one frame late (no ghost body, no transparency).
- Player stopped by bots (Bot.Block, ~27 units), bots don't overlap (0.15% of samples < 28).
- Explosions round (no square edge), rail trail 400 ms red, rockets ammo model on q3dm6 (items.c says .dm3), shots and sight pass playerclip.

## Open work
1. Console `q3_*` commands/convars are unknown until the first hot reload after an editor start (engine registration; no public API to force it).
2. q3dm17: GoTo to a platform item reaches the platform but not the item (the final leg after landing); natural play takes them.
3. Weapon looks vs real Q3 (screenshot rounds 13-15, sheets D:\sbox-addons\shots\_cmp1*_*.png): LG beam now white core with blue glow (Q3 is straighter); LG impact glow smaller/dimmer than Q3; rail core thinner than Q3's 10-12 px; explosion light should tint the wall orange; spawn effect (telep.md3 + teleportEffect2 additive) was invisible with the converted shader, fallback material in test. Third-person test harness aim is skewed (Q3PlayerWeapon re-aims at the crosshair trace): fire first person in visual tests.
   Round 15 (21:03, commit after e8e78d06): rail close to Q3 (no muzzle ring, fades sooner); LG has blue bloom but is still a jagged zigzag, Q3 nearly straight and thin; rocket wall not lit orange (light too weak/short); spawn effect still invisible: object, telep.md3 and q3add_teleport material exist and fade, but nothing draws (suspect the F_ID3_BLEND additive path or the teleportEffect2 texture). Fire through tools/r15_fire.cs (Arsenal.Fire, correct aim) for visual tests.
   Rule: effects use mounted Q3 assets only, no generated textures.
4. Defend-role team chat rarer than Q3; player's own corpse height untested.
5. Sound: the user does it at the end.
6. Test-harness quirk: a second `run_csharp` that loads a map in the same play session throws an NRE: `play_stop` and `play_start` before each such script. nav_reach runs bots with Roam off, so pad maps show "late" legs.

## Regression gate before pushing
`combat.cs` 19/19, `match.cs` (CTF, chat, frags), `reach.sh q3dm1 q3ctf1` (all arrive; q3dm17 and q3dm7 skip items in lethal or damaging volumes by design).
- 2026-12-21: the installed copy `mounts\IdTech3\package.local.idtech3.dll` reappeared (dated 12-20 23:38, lacks q3_sfx_volume, q3_world_scale, npc_notarget and every recent string: an old build). Renamed to `.disabled2`. Whatever installs it (an install step, a Steam mount sync) must not run, or the game loads old code next to the project.

## 2026-12-21 night: user fix list (commit 7a3a68e2 and after)
Done and verified in game: player powerups (quad held, q3dm6), pickup sounds wired (not listened to), pad throws (apex dz now -2..+43 before the once-per-visit change; re-measure with tools/pads.cs), Q3Hurt + Crusher (q3dm15 blade killed bot and player; tools/crush.cs), blood marks (q3dm1 screenshot + sandbox count), bots spawn at the aim point (tools/spawnpos.cs: stays where put), roaming on q3dm1 (tools/q3roam.cs: 13000 units/60 s) and on sandbox flatgrass (tools/custom.cs).
Done, syntax/throw only: physics-gun carry of bots (hull Rigidbody; grab itself needs a manual check; the hull uses reflection on the sandbox `Physgun.IsGrabbing`, as IPhysgunEvent is not visible to the mount's compile).
OPEN (agent overnight list): health pickup bubble (the `extra` sphere layer draws as an opaque gold blob, Q3 is a faint additive bubble: compare with real Q3 screenshot); teleporter look vs Q3 (portal sheet + energy); q3tourney6_ctf trap door button missing; bots froze / teleport on moving platforms (check Mover riding code, Bot `Fall`/`_deck`); jump pad re-measure over every pad of q3dm17/q3dm6; weapon/ammo/powerup sounds audible check; gib on the player; gib-on-corpse not wired to the corpse copy; bots stuck on machinegun; 248 vs 320 speed; powerup routing; spawn-menu icons.
Lesson: an old `mounts\IdTech3\package.local.idtech3.dll` keeps returning; the desktop Q3_Playtest.bat now renames it on every start.
