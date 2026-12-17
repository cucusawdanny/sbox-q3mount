# Parity with the GMod addons

Source of the list: the step names in `q3npc_autotest.lua` and `q3map_autotest.lua`.
Rule: a segment is closed only when its own test in `tools/` passes in the engine. Never run everything at once.
Code is written from behaviour and game data, not translated from the GPL Lua.

Status: `-` not started, `~` partial, `OK` passes its test.

| # | Segment | GMod steps | Status |
|---|---|---|---|
| 1 | Navigation: AAS routes, jumps, pads, teleports, stuck recovery | zq3map*, zpads, zstuck, ztele, zq3ai route/jump, zp move * | OK on stock maps (see log) |
| 1b | Navigation: water, lifts, doors, ladders, crushers, void | zq3water, zq3swimstuck, zq3void, zq3ai door/platform/crusher, zladder, zqfall | ~ doors, void, lava, slime pass; no swimming, ladder or lift-riding test |
| 1c | Custom maps: bundled .aas, else generated s&box navmesh | zq3map | OK on the extra maps tried (see log) |
| 2 | Items: pickup, respawn, health/armor rules, powerups, drops | pickups, new powerups, powerup hud, drops and respawn | OK for bots and players; no weapon drops or powerup HUD |
| 3 | Weapons: all nine, projectiles, splash, knockback, gibs | give weapons, fire, grenade arc, muzzle check, gib tests, zlg, zheadshot, zhitbox | OK (no headshots, as in the addon) |
| 4 | AI: skill levels, weapon choice, aim, sight/hearing, powerup timing, camping | zai *, zq3ai camp, zberserk, zengage, fight, bot duel | ~ dodging, chasing, turning on shooters, per-weapon aim; no hearing, camping or powerup timing |
| 5 | Match: FFA, TDM, CTF, scores, rewards, team orders, chat | zctf, zq3ai ctf, zp team *, rewards, zp chat *, zchat *, zflagdrop | ~ modes, flags, chat, rewards, orders; no chat replies |
| 6 | Presentation: all characters, animations, deaths, sounds, effects | death anims, zchar audit, zfootstep *, zplyvoice*, rail glow, texture audit | ~ animations, sounds, beams, explosions, gibs; no weapon impact marks |
| 7 | Performance: 10 to 100 bots | profile *, perf * | OK to 50 bots (tools/perf.cs) |
| 8 | Player side: playing as a Q3 model with Q3 weapons and movement | zplymodel*, zplyswim, zsit, zheld, zfullquake | ~ weapons, ammo, health, armor, character model; no Q3 movement or death animation |

## Results log
- 2026-12-17 03:06: 30 stock maps load, bot spawns and moves; items shown on all but 3 maps missing one model each.
  q3ctf4 bot moved only 302 units (investigate).
- 2026-12-17 04:20: `tools/reach.sh` on all 30 stock maps: bots walk to about 97% of the items that have floor under them;
  no late arrivals, no walking through doors. Left: a few items with no route in the .aas data
  (q3dm0, q3dm10, q3ctf2 upper floor, q3ctf3). Floating items (grabbed mid-jump) are not counted.
- Dev note: recompiling the mount while the editor runs leaves map models as the error model (no collision)
  until the editor restarts. `tools/editor.sh restart` does that.
- Navmesh fallback (`NAVMESH=true tools/reach.sh`, stock maps with their .aas ignored): q3dm1 18/18,
  q3dm13 39/39, q3dm7 64/66, q3dm17 17/21, q3dm14 25/58. Open: q3dm14 and high platforms.
- Items and weapons (`tools/combat.cs`, q3dm1): 10 item kinds taken, all 9 weapons damage a target.
- Match (`tools/match.cs`, q3ctf1, 6 bots, 4 game minutes): 30 frags, 6 flag takes, 2 captures, 5 returns, chat.
- Perf (`tools/perf.cs`, q3dm7, unfocused editor): 50 bots avg 4.0 ms, 99th 9.4 ms per frame.
- Player weapons (`tools/player.cs`): all 9 can be taken and held, rocket fired, launcher picked up off the floor.
- Portals: `alphaGen portal` now fades with distance. The see-through view (misc_portal_camera) is still missing,
  so the middle of a teleporter on q3dm7 stays a grey swirl.
- 2026-12-17 ~04:50: beams, muzzle light and the game's own explosion frames; knockback and rocket jumping (349 u/s up);
  excellent/impressive/humiliation. combat.cs 19 OK, match.cs 36 frags, 6 flag takes, 3 captures, no console errors.
- ~05:20: fixed a map-loader bug that is also on upstream main: after a few map changes, loading an earlier map gave
  error models for the world and triggers. 20 loads in one session are clean. Branch q3-map-reload-fix (off main).
  Lava and slime hurt bots (30/s checked on q3dm7, q3dm13); q3dm17's void kills.
- ~06:30: rocket jumps (q3wc1 92 -> 107 of 113), stuck bots respawn, dodging/chasing (4 checks), health and armor for
  players, gibs, team orders (follow/defend/attack/free) passed twice. The q3_addbot, q3_mode and q3_order console
  commands are registered; scripts may not run them, so typing them in the console is unverified.
- Extra maps, with .aas: coralctf 79/82, q3wcp1 128/129, q3w1 110/114. Ignoring .aas: coralctf 81/82, q3w1 114/114.
- ~07:00: 30-map sweep clean: all load, the bot moves on each, every waiting item has a model. 32/32 roster characters
  spawn, animate and are player sized. Chat expands the phrase lists from rnd.c. Reach test now requires the right
  floor: q3dm1 18/18, q3dm7 66/66, q3dm17 21/21, q3tourney2 29/31, q3ctf1 43/43.
- ~07:20: q3_model dresses the player as a roster character. q3-map-reload-fix tested alone on main: clean, while
  q3-speaker-fixes (no fix) breaks q3dm17 and q3dm7 on reload. perf: 50 bots 4.3 ms avg, 13 ms 99th. player.cs all OK.
- ~08:00: portal views (q3dm0/7/11); bots ride func_bobbing (6/6 legs arrive, some fall back to floating);
  swim and water jump 15/15; weapon drops; hearing. combat/match/player all OK. reach q3dm19 27/27, q3dm14 58/58,
  q3tourney6 19/20. No installed map has ladder or lift links.
- ~08:10: impact marks. combat 19/19, player 9/9, match 36 frags 2 captures, no console errors.

## 2026-12-17 follow-up
- Console commands: `q3_*` and even upstream `hl1_skill` cannot be run through `ConsoleSystem.Run` from the editor script ("Can't run"), so typed use is still unverified. Calling the same methods directly works: AddBot (skill 4 and 2 applied, unknown name warns), SetMode ctf, Order attack. SetModel not checked (no local player in the scene).
- Powerup timing: bots now go to mega health, body armour, quad, haste, regen, invis and flight that return soon, and wait there. Checked on q3dm17: bot reached the armour 5 s early, waited, took it at respawn, then left.
- Still not done: camping, chat replies, Q3 movement/death animation, platform floating.
- Platform floating fixed: bots took the first platform within 128 units of the start, which was often the wrong lift, or none (q3wxs3's is 166 away). Now reach is 200 and a vertical lift must also come within 224 of the step's end. tools/bob_float.cs counts give-ups (Bot.GaveUp): q3dm19 6/6, q3dm14 4/4, q3wxs3 6/6, q3tourney6 2/2, none gave up (before: 4 of 6 and 4 of 6 gave up on the first two).
- Player weapons: view model now has the muzzle flash model and the spinning barrel (read from the md3 tags), recoil kick, walking sway, raise on switch with change.wav, idle hum (lightning, railgun, gauntlet, BFG), empty-gun click. Shots leave bullet sparks, ricochets, lightning zaps, rail rings and a spiral, brass from the machinegun and shotgun. Rockets and grenades trail smoke, rockets/plasma/BFG carry a light, plasma is a spinning glow, rocket and plasma fly sounds follow the missile, grenades make bounce sounds, explosions add smoke. Checked in game: all 9 weapons fire with flash, one view model each, combat 19/19, player 9/9, match runs; screenshots of rocket, machinegun (flash + casing), railgun, plasma looked right. Sounds never listened to. Not done: weapon auto-switch when empty, beam textures (beams are plain colour).
- Code: Registry<T> keeps bots and item spots in arrays instead of scanning the scene, FindEnemy no longer allocates, sprites cached per picture, shotgun makes fewer effects. perf.cs before/after were the same within noise (50 bots 11.5-11.9 ms vs 11.9-12.0 ms), so no speed gain is claimed.
- Weapon view fixed to the game's: gun is placed from the weapon's `_hand.md3` tag_weapon (as Q3 does) and scaled by tan(fov/2) so a 70.5 degree view (this project's camera) shows it the size Q3 shows at 90. Flash model shows 50 ms. Third person: bot holding checked by screenshot for rocket launcher and gauntlet (on the torso weapon tag, looks right); the player model uses the same path. Auto-switch when empty: railgun at 0 rounds -> BFG (best with ammo), checked in game. Third-person has no barrel spin or flash model.

## Mount vs standalone add-on (decision)
- Other mounts (Quake, Doom, GoldSrc) ship weapons, pickups, monsters and a few console variables; none ships a match
  layer, a settings menu or player-model replacement.
- In the mount: weapons (framework view/held models), items, effects, bots as NPCs, match modes. Their options are
  read by name from `q3_*` console variables through `Q3Settings`, with defaults, so the mount needs no menu.
- Standalone, optional: `sbox-q3options/` defines and saves those variables (skill, respawn, ammo, chat, limits,
  item respawn, marks, brass, rail time). Not packed or published. Only syntax-level checked: it was not loaded in the editor.
- Verified in game: `Q3Settings` overrides drive bot skill, respawn off + corpse removal; defaults restore.
- Citizen holds all weapons (hold types rifle/shotgun/shoulder/pistol for gauntlet); Q3 character body shows its own gun.
- Not done: menu UI for the options; GMod-only settings (HL2 NPC mode, chat file reply, team orders chat) are not ported.

## Pickups, bubbles, fog and underwater view
- Items settle to the floor at map start (box trace, rest 15 units up, as Quake III). Checked on q3dm1: every item type 15.0 above floor.
- Items follow cg_ents: bob 4+cos*4 (period ~1.26 s), spin 175.8 deg/s, weapons 1.5x and turned about their middle.
- Health bubbles, shard sphere and powerup rings are back (second model per class). Screenshot checked for health.
- New ViewVolumes component: inside water/slime/lava the field of view wobbles 1 degree at 0.4 Hz (Quake III's underwater warp); inside a fog brush the scene is fogged with that brush's colour and depth (models and the view model too).
  Verified on q3dm12: FOV swung 69.5-71.5 under water, fog volume enabled and red fog visible on the view model.
- Not done: models seen from outside a fog volume are not fogged by it; the wobble is horizontal only (Q3 also moves vertical fov the opposite way); bots/items under water were not screenshotted.

## Fog test note (q3dm12)
The only fog volume on q3dm12 is red because it is the lava pit (floor -704). Bots placed there die to lava damage (30 per tick), so a live bot cannot be screenshotted in that fog. Test live bots in fog on a map with a non-liquid fog brush instead. This is test setup, not a mount bug (inferred from the red colour and the damage code; not confirmed by reading the brush contents).

## Models seen from outside a fog brush
`ViewVolumes.TintModels` darkens bots, pickups and the Q3 player body towards a fog brush's colour by how much of the camera ray runs through the brush (distance / opaque depth), because the scene fog cannot fog them from outside. Checked in game on q3ctf1 (grey ground mist, depth 464): the bot standing in the mist gets tint 0.99, which is what a few units of a 464-deep fog should give; a stronger case (q3tourney2, depth 225, red) was not looked at. An approximation, not the engine's per-pixel fog.
Non-lava fog maps found by scanning: q3dm14, q3dm15, q3tourney2/3/5, q3ctf1/3.

## Bot behaviour and skill check (2026-12-17, q3dm1 unless noted, in game)
- Skill: traits come from the character's own skill table (Sarge defines 1, 4, 5; 2 and 3 use the nearest). Aim accuracy 0.25 -> 0.55, reaction time 2 -> 0.1 s, attack skill 0.5 -> 0.95 from skill 1 to 5. Duel, same character, 90 s, 3 rounds: skill 5 beat skill 1 by 7-2, 5-0, 10-1.
- Passed: combat 19/19 (pickups, 9 weapons), match (CTF 3 captures, 35 frags, chat), hearing (near: turns and notes, 4000 away: ignores), weapon drop (launcher dropped, picked up, expires after 30 s, machinegun not dropped), auto-switch when empty, 3-bot free-for-all (scores, no stuck), item routes 18/18.
- Not clean: travel.cs func_bobbing legs q3dm19 1/3, q3dm14 1/3, q3tourney6 2/2, q3wxs3 3/3. Run alone, all four q3dm14 legs arrive, so the failures depend on the order/timing of the test and are not explained yet.
- Not tested this round: ladders, elevators (no installed map has them), camping, console commands typed.

## Lift-riding result corrected
The func_bobbing "failures" in travel.cs were a test race: the bot's route flag clears a frame before it is placed on the ledge. With a 300 ms wait before measuring, every leg passes: q3dm19 3/3, q3dm14 3/3, q3tourney6 2/2, q3wxs3 3/3. A single q3dm19 lift leg traced by hand arrives exactly at the target (563.99, 527.44, 389).

## Camping, bot muzzle flash, fog unit check (2026-12-17 afternoon)
- Camping: a bot with CHARACTERISTIC_CAMPER, a heavy weapon (rail, rocket, lightning, plasma, BFG) and 70+ health sometimes stops where it stands for 8 + 14 x camper seconds. It leaves when hurt, when it has an enemy, or when the time is up. Health rot above 100 is ignored. In game: 4 bots for 2 min gave 3 camp episodes and scores kept moving; forced decisions ended after 11.5 s and on damage. Reached from the idle branch only, so a bot that always has a route does not camp.
- Bot muzzle flash: bots spawn the weapon's `_flash` model at the muzzle for 50 ms (their guns are baked into the body, so the player's flash/barrel parts cannot be used). In game the flash objects appear when a bot fires; not seen in a screenshot (50 ms). The spinning barrel is still not done for bots.
- Fog tint geometry: `ViewVolumes.Through` checked on a 200-wide box: 100 in from outside, 200 across, 0 when missing, 0 when entirely outside.
- Still open: reply chat (needs match.c templates), the Q3 player body in fog (the tint code includes it but it was not shown in game), lighting in water, vertical FOV warp, bot barrel spin.

## Underwater warp, now with the vertical half
`ViewVolumes` no longer touches `FieldOfView`. Under water it puts a custom projection on the camera: the angle across grows by `sin(0.4 Hz)` degrees while the angle up shrinks by the same, as in the game (the earlier version moved only one angle). In game on q3dm12: across 100.97..102.97 degrees, up 69.53..71.53, 70/70 samples underwater, the custom projection is cleared on leaving the water, `FieldOfView` stays 70.53, and the underwater screenshot renders normally. The sign (opposite directions) comes from the code, not from comparing sampled pairs. The first-person gun is drawn by the same camera so it warps with the world.
The Q3 body worn by the player is tinted in a fog brush like bots (q3ctf1 mist: 0.99, 0.99, 1.00) when the camera is outside it. combat 19/19, player 9/9 still pass after these changes.

## Reply chat
`q3_say <text>` (console) shows the player's line and lets one bot answer after 1 to 2.5 s, using the keyword rules, priorities and lines of the game's own `botfiles/rchat.c` (read at runtime, the bot is picked by name if the message names it, otherwise at random; phrase lists from rnd.c fill the blanks). Checked in game by calling the same code: "that hurt" -> "Do you need a doctor?", "advice please" -> "I don't take advice and I don't hand it out.", nonsense -> no answer. Not like the game: no match.c templates (message structure), no reply-synonym swapping of I/you in the filled values, no per-line recent-use memory. The console command itself cannot be run from the editor script tool, and s&box's sandbox mode here has no chat box to hook, so typing is only possible through `q3_say`.

## Falling, gibbing, triggers for bots and the Q3-model player (2026-12-17 evening)
- Fall animation: the body model plays the legs' jump animation once and holds it while dropping faster than 250 u/s, the landing animation for a quarter second after. Bots and the player's Q3 body (BotAnimator). In game: bot jump frames f145..f150 while falling from 1500, landing f152; player body f142..f150 then f175 on landing.
- Bots now fall: they had no gravity (a bot teleported into the air hovered). `Bot.Fall` applies gravity 800, sweeps for the floor, carries the bot on a moving platform it stands on, and hurts on hard landings (the game's rule: impact squared times 0.0001, over 60 is 10 damage and a groan, over 40 is 5). Only in the idle branch, so bots on a route are unchanged.
- Fall scream: on the game's own maps the pit speakers ("*falling1.wav") now play the scream of whoever set them off (bot's own character), and the height rule stays quiet there. On any map without such speakers a bot or Q3-model player screams once per fall when dropping faster than 300 u/s with no floor within 400 below (the GMod add-on's rule). In game on q3dm1 (no speakers): scream flag set at ~0.5 s of falling. Not listened to.
- Triggers: bots (and not only players) now set off trigger_multiple/once, teleporters and jump pads; trigger_hurt already hit them. In game on q3dm17: a bot dropped over the pit fired the trigger_multiple, died to trigger_hurt (health -9876) and burst into 10 gibs; a bot placed on the teleporter arrived at its destination; a bot on a jump pad rose to 796 (pad apex 768) and came down.
- Gibbing: health -40 or lower on death hides the body and throws the gib models with the gib sound, for bots (as before) and for the player's Q3 body. For the player this hangs on the sandbox game's dying event (`OnDying`): in game the corpse path was run by raising that event on a Q3-model player (corpse with the death animation frames f40..f59, framework ragdoll suppressed); the gib branch for a player was not run (needs the sandbox Player's Health, which a plain test scene lacks).
- Regression note: `reach.sh` on q3ctf1 and q3dm7 gives 38/43 and 53/66 at this commit, at the pickup commit and at the earlier settings commit, so it is not from today's changes (the notes above recorded 43/43 and 66/66 earlier in the day; not explained). Lift travel.cs legs where the target hangs over a platform that has moved now end below it, because the bot is no longer held in the air.

## Item-route test drop explained (2026-12-17)
- The 38/43 (q3ctf1) and 53/66 (q3dm7) results came from the test, not the bots: `nav_reach.cs` ran at TimeScale 6, but the editor simulates at most about 4x real time (measured: the same 2.4 s real for scales 4, 6 and 8, while Time.Now keeps running 6 or 8x). The deadline is in Time.Now, so slow-simulated bots looked late. At scale 4: q3ctf1 43/43, q3dm7 66/66, q3tourney2 29/31 (2 with no route, as before). The test now uses 4.
- q3dm17 is 21/28: the 7 misses are armour at z -2408 that sit on a sky-textured collider ("sky" object, tags world) in the void; the test's floor ray now hits it, so they count as legs rather than airborne. Not looked into further; they are not reachable on a normal route.

## q3dm17 armour at z -2408 (2026-12-17)
- Those 7 items (combat armour, 6 shards) lie inside the map's trigger_hurt volume (z -2434 to -1730, damage 9999), on a sky-textured floor. The AAS has a route to them, so a bot planned a walk off the ledge and died to the void at z -1748 (checked in game: GoTo planned 14 s, bot dead 9 s later).
- Fix: the item planner skips items inside a damaging trigger_hurt volume (`Bot.InHurtVolume`). In game: a free-roaming bot on q3dm17 for 240 s (scale 4) had 0 deaths and never went below z 0; `reach.sh q3dm17` is 21/21 with the 8 deadly or airborne items skipped. Explicit `GoTo` to such an item still walks to its death (only the planner changed).

## Player gib branch and typed commands (2026-12-17)
- The test scene's player does carry the sandbox `Player` (Health property), so the player's death was exercised properly: raising the dying event with Health -100 gave 10 gibs and no corpse; Health -10 gave a corpse (death animation) and no gibs. The Q3 body was left drawn after death, so it now hides while the player's Health is 0 or less and returns when it is above 0 (checked: body hidden in both cases).
- `q3_skill 3` and `q3_say hello` typed through the console worked in this editor session (skill reads back; the chat line printed). They only failed on a fresh editor before any recompile, so the earlier note stands: if they say Unknown Command, touch any file under Code to recompile.

## Trigger-driven doors with a bot (2026-12-17)
- q3dm7: a bot placed in the trigger_multiple (target t1) made a func_door move (checked by door position). 
- q3dm12 (10 relays) and q3tourney2 (4) fired without moving any mover; their targets are not doors (probably speakers or relays to them; not traced). q3dm1, q3dm6, q3ctf1 have no trigger_multiple. No map here has a true floor-drop trap door, so that case remains unseen.

## Lightning beam seen on screen (2026-12-17)
- First screenshot of the lightning gun showed a flat solid-blue wedge (a plain coloured line from the muzzle). It now lays the game's own picture (gfx/misc/lightning3) along the beam with black made clear: second screenshot shows a crackling electric bolt, background see-through. Looks thin and a little sparse next to the game; width 3-5 units, not tuned further. Rail beam and spiral still not looked at on screen.

## Rail ring black disc (2026-12-17)
- Screenshot of a rail shot showed a dark-blue ring with a black filled centre blocking the view: the rail ring picture and the plasma ball picture (both additive in the game) were drawn with their black opaque. They now use the clear-black version of the picture. Second screenshot: no black disc. The rail beam line itself is seen end-on from the eye so it is not visible in a straight shot; not seen from the side.

## Side by side with the real Quake III (2026-12-17 evening)
- Ran the game itself (quake3.exe, windowed, q3dm1, cheats, a cfg firing each weapon and taking `screenshot`s; cfg removed afterwards). What it shows that ours differed on:
  - Rail: the default beam and the wall glow are RED; ours was green. Now red core (1, .1, .05). The wall glow (dynamic light) is not done.
  - Lightning: a wide soft glowing beam with a big bright cyan flash where it hits; ours was a thin crackle. The impact flash (and all additive sprites: plasma boom, explosions) now draw black as clear and glow; the beam is wider (8-11 units) but still thinner and less glowing than the game's.
  - Finding: the engine line renderer ignores `Additive`, so any plain line is solid (a 16-unit dim-blue companion beam rendered as an opaque dark wedge and was removed). A soft glow beam needs a glow texture on the line; not done.
- NOT identical yet: lightning/rail beam softness, rail wall light, plasma ball and rocket trail not compared side by side. The weapon models and the hit flash look the same in type.

## Soft glowing beams and rail light (2026-12-17 18:45)
- Lines ignore Additive, so beams get a generated soft-edged texture (bright middle, clear sides) for the glow: lightning has a blue glow under the crackle, the rail a red glow under its core, and the rail shot lights the wall at its end with a red point light (0.4 s). Screenshot of the lightning now shows a tapered translucent beam like the game's. Not measured against the game pixel for pixel; width and brightness were set by eye. The dark halo round the lightning hit sprite remains.

## Pickup and projectile comparison attempt (2026-12-17 18:55)
- Ran the real game again with `setviewpos` at our item coordinates. Only the rocket launcher view lined up (our map coordinates are not the game's for most of the other positions: the views landed in lava and the sky). The rocket launcher pickup sits at the same place on the floor in front of the same statue in both; in ours it is half hidden by the sandbox hands/tool viewmodel at the bottom of the screen, so size could not be compared.
- The plasma and rocket shots fired in the real game hit nearby walls before a projectile was in frame, so no projectile comparison was made. Health bubble, shard, armour and powerup visuals: not compared against the real game.

## Bot muzzle flash seen (2026-12-17 19:37)
- Held the flash object (its expiry removed) after a bot fired the machinegun and took a screenshot: the orange flash burst sits at the bot's gun with the tracer line, in the right place. In normal play it lives 50 ms, so it flickers; not compared to the game's timing.

## Full re-run attempt (2026-12-17 20:05)
- Could not re-verify: from about 19:40 the editor runs at about 4 frames a second (0.26 s a frame) on a plain q3dm1 with no bots, also on the older commit 93ad2675, with CPU 3% and GPU idle, so it is the machine or editor being throttled (probably unattended/locked screen), not the code. In that state bots barely move: `combat.cs` items 11 OK / 8 FAIL and `reach.sh q3dm1` 0/18, which are slow-simulation artefacts. `match.cs` still passed (CTF 5 frags, chat) and nothing errored in the console. The passes recorded earlier today at normal speed (11 ms frames) stand; re-run `tools/reach.sh` and `combat.cs` when the editor is at full speed.
- combat.cs and drop.cs now use TimeScale 4 (6 and 8 outran the simulation).

## Scale coherence (2026-12-17 20:25)
- Maps load 1:1 in Quake III units. Bots: capsule 30x30x56 (the game's player hull) and body models about 57 tall: matches. Sandbox player: 72 tall, 32 wide, eyes 64 up, runs 475, jumps 300, ducks to 36: not coherent with the maps or the bots (the camera sat above a Q3 body's head).
- With a Q3 body on (`Q3PlayerModel.Wear`) the player now takes the game's measures: 56 tall, 30 wide, crouch 40, eyes 50 up, run 320, walk 160, crouch speed 80, jump 270; `Remove` restores the sandbox values. In game: before 72/16/36, eye 64, 475/275/110/300; worn 56/15/40, eye 50, 320/160/80/270; removed: the original values again.
- The sandbox player with no Q3 body keeps its own size (72 tall) in Q3 maps. Doors and halls in the maps are 128 high or more so it fits; low gaps (under 72) need a duck.
- Re-verified at normal speed after the screen was unlocked (editor simulates about 2x real time now, so the tests run at scale 2): reach q3dm1 18/18, q3ctf1 43/43, q3dm17 21/21 (8 deadly or airborne skipped), q3dm7 58/58 (8 skipped as inside damaging volumes); combat 19/19. q3dm7 reported 'playerclip' clip lines on its walking steps; not looked into.

## q3dm7 playerclip crossing (2026-12-17 20:37)
- Repeatable: one walking step of the item route test crosses a playerclip at about (2188, -203, 111) (two hits, one place), on q3dm7. Plain traces around that point at chest height hit nothing, and the nearest jump pad is 167 away, so it is a thin clip surface the bot's step slips through, not a launch. It is one crossing in 58 legs, all of which arrive; whether the game's bots cross it is not known. Not changed.

## Plasma and rocket vs the real game (2026-12-17 20:55)
- Real game (q3dm1 from 440,2096,1 facing the statue): plasma ball = small cyan glowing ball; rocket hit = red-orange fireball with a glow disc on the launcher pickup and the wall. Ours from the same spot, time frozen right after firing: plasma impact = small cyan dot at the statue base (same kind); rocket = a small orange glow at the statue base. The real explosion is much larger on the frame I caught; ours may simply have been caught on its first frame (the sprite grows through 8 frames up to 96 units), so size is not confirmed either way. The rocket body in flight was not seen in either.
- The camera framing differs (statue at the screen's right in the game, centred in ours), so sizes of the launcher pickup cannot be compared exactly: about 17 % of the screen width in the game's 4:3 view, about 9 % in ours.

## Rocket explosion over time (2026-12-17 21:03)
- Fired in slow motion (time scale 0.15) and shot four frames: the explosion is a bright orange-white fireball about as wide as the statue pedestal (roughly 100 units) at its biggest, then dark smoke over the base, then it clears. That matches the size and look of the game's fireball in the earlier screenshots; the earlier small glow was the first frame. Rocket body in flight still not seen.

## Pickup visuals vs the game, partial (2026-12-17 21:10)
- Earlier viewpoints were wrong because `setviewpos` takes the origin 24 above the floor, not the feet. Redone: the real game's armour shard is a glass sphere with a gold shard inside, a bubble also round health; ours show the same gold-in-a-bubble pair from a distance (seen in the earlier screenshots). Close-ups of ours were blocked by the pedestal and the player picked the shard up, so size and shine are not compared; armour/health/powerup close-ups not done. Side note: the HUD armour read "685" after one shard in that shot; not investigated.

## Sound, duplicates, notarget, bot animation (2026-12-17 22:30)
- Sound: new `q3_volume` (default 0.25) scales every positional sound (weapons, voices, gibs, map speakers, doors); range is Q3's 1250. Syntax-checked and compiled; **not listened to**.
- "2 spawnable": a mod directory (missionpack) listed the base game's bots and weapons again. Now each directory lists only what it provides. Verified in game: before, `missionpack_sarge` and `missionpack_weapon_rocketlauncher` existed; after, they do not.
- `notarget` console command (toggles a tag on the player); bots skip tagged players when looking and hearing. Verified in game: enemy found normally, none for 6 s with notarget on.
- Animation: frames are blended (3 poses per md3 frame, like Q3's lerp), bots turn at a body's pace instead of snapping, legs-direction offset for strafing, backward and walk cycles, speed measured over 0.1 s (it flickered between run and stand). Verified in game: offsets and sub-frame models appear; **feel not judged by eye**. The body is one mesh, so legs and torso share the turn (half the legs' offset); a split lower/upper model would be exact.
- Cost: frame models are built on demand (~3.7 ms each, at most 3 per update); first seconds of a new model/weapon hitch more.

## Stale mount, icons, notarget default (2026-12-17 22:50)
- Root cause of doubles/flicker/old behaviour in the user's game: an old copy of this mount (`sbox\mounts\IdTech3\package.local.idtech3.dll`, dated Dec 17 02:40) was loaded next to the project. Renamed to `.disabled`; the thumbnail cache beside it moved to `thumbs.old`.
- Bots whose model lacks lower, upper or head (Team Arena janet/james) are no longer listed: they spawned as error models.
- Spawn-menu icon of a bot is the game's `icon_<skin>.tga` drawn on a flat quad (`IconModelLoader`); maps use their `levelshots/<map>` as thumbnail. Compiled and the icon model loads; **the menu itself not looked at**.
- notarget is on by default while testing (`q3_notarget` true; `notarget` toggles it). Console commands are registered by the engine only after a hot reload that changes them; a fresh editor start can say "Unknown Command" until a file under Code is edited.

## Fire rate, notarget (2026-12-17 23:30)
- Player weapons ignored their fire rate (the override of CanPrimaryAttack skipped the base cooldown): held fire emptied all ammo at once, which is also why the sound was so loud. Now shotgun 2 shots in 2 s, machinegun 20, rocket launcher 3 (verified in game).
- Settings read from the console were cached by a timestamp that goes backwards when a scene loads, so they could stay stale; fixed.
- notarget uses the sandbox's own `npc_notarget` (my own command removed). Verified in game: bot sees the player with it off, loses them with it on, sees them again after.
- Lightning gun: its firing sound (lg_fire, a long sample) was restarted every 0.4 s, so only its opening was heard. Now one sound plays and is kept going while fire is held, cut 0.15 s after the last shot. Verified in game: one sound handle across 2 s of fire, released after. **Not listened to.**
- Lightning gun sounds as in the GMod addon: ready hum is melee/fsthum (it was lg_hum, which is why the firing sound played when drawn), lg_fire plays once as the beam starts, lg_hum loops while fire is held. In game: two hum handles over 2 s of fire, none after release. **Not listened to.**


## 2026-12-17 - bot animation split, view turning, ledges, weapon switching
- BotAnimator now does what cg_players.c does. Legs and torso are two models on two renderers: the torso (with head and weapon) sits on the legs' lerped tag_torso. CG_RunLerpFrame runs each half at the animation.cfg fps from that animation's start, and the first frame blends in from the last one shown. There are 4 sub-frame steps per md3 frame. CG_SwingAngles is ported: legs yaw = view + movementOffsets[dir] (swing 40/clamp 90), torso = view + 0.25*offset (25/90), both at 0.3 deg/ms. LEGS_TURN plays while the legs swing in place. JUMP/JUMPB/LAND/LANDB and BACK, WALK and RUN are chosen as PM_Footsteps does. Speed comes from Bot.Velocity, so a route at 320 plays the run at its md3 fps.
- Frame caches are per half (L + T instead of L * T). 4 builds per update across all bodies, about 2 ms each, down from 3.7. The assembled model stays until both halves are ready. The skin group is the one the body started with, never read back. A null or error model is never assigned.
- Bot.Turn is now BotChangeViewAngles: VIEW_FACTOR of the gap per 100 ms think, capped at max(240, VIEW_MAXCHANGE) deg/s, from the botfile.
- Walk-off-ledge steps no longer take the straight line from top to bottom through the edge (bots sank into the floor). The bot walks on the top until it ends, then drops. Ground traces ignore triggers, npcs, players and missiles.
- ChooseWeapon also runs every 0.3 s look while roaming (as the seek nodes call BotChooseWeapon), at 400 units. Verified in game on q3dm1 with 4 roaming bots: they pick up shotgun, rocket and plasma and switch to them. Some keep the machinegun because the botfile weights rate it higher at that range and ammo. Powerups were not seen: q3dm1 has none, so they are not verified in game.
- Not done: torso pitch from aim, the pain twitch, and lean towards travel (the GMod addon has them).
