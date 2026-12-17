# Quake III mount: manual playtest checklist

Branch `q3-bots` of the fork (last commit when written: `93ad2675`). Mark each line OK / BAD / N/A and note the map.
"Checked" means I saw it work in the editor by script or screenshot. "Not checked" means nobody has seen or heard it work yet: look at those first.

## 0. Setup

- [ ] Open `D:\sbox-addons\sbox-q3mount\IdTech3\.sbproj` in the s&box editor (staging branch) and wait for the compile. The mount in the game's `mounts` folder is stale, do not play through that.
- [ ] Load a map from the mount: `mount://quake3/baseq3/maps/q3dm1.bsp.scene` (then q3dm17, q3dm12, q3ctf1, q3tourney2).
- [ ] Console variables and commands (`q3_skill`, `q3_addbot`, `q3_say`, `q3_model`, ...) are **not registered after a fresh editor start** (they said "Unknown Command" in my tests). If they are missing: rename or move any file under `IdTech3/Code` (for example `Code/Console/Options.cs` to another folder name) to force a recompile, then check again. Note whether this also happens for you.
- [ ] Type `q3_skill` and confirm it prints a value. Type `q3_` and see the list.

## 1. Bots: basic life (checked by script on q3dm1)

- [ ] `q3_addbot sarge`, `q3_addbot xaero 5`: bots appear at spawn points with their model, name tag, run animation.
- [ ] They collect items, pick up weapons, change weapon by distance, fight each other, score frags, respawn after about 3 s.
- [ ] Bots avoid lava, slime and void on their own routes (watch a 5 minute match).
- [ ] No bot stands still for more than 10 s without reason (waiting for a big item or camping is fine).
- [ ] Console: no red errors while this runs.

## 2. Difficulty (skill)

- [ ] `q3_skill 1` then `q3_addbot sarge`; `q3_skill 5` then `q3_addbot sarge`. Checked: skill 5 beat skill 1 in 3 of 3 duels (22 frags to 3). Check by eye: skill 1 reacts slowly and misses, skill 5 snaps to you and hits.
- [ ] `q3_addbot sarge 4` (explicit skill) overrides the default.
- [ ] Not checked: skill 2 and 3 use the nearest skill the character file defines (Sarge has 1, 4, 5).

## 3. Bot behaviours

- [ ] Weapon choice: close range gauntlet/shotgun, long range rail/lightning, rockets when you are at a distance. (not checked by eye)
- [ ] Dodging and strafing in a fight. Chasing you when you leave sight. (not checked by eye)
- [ ] Hearing: fire a weapon far from a bot, it turns towards the noise (checked: near yes, 4000 units away no).
- [ ] Camping (new): a bot with a heavy weapon and good health sometimes stops for 8 to 22 s, leaves when hurt or when it sees you. Checked: 3 episodes in 2 minutes of 4 bots. Look for it, it is not frequent.
- [ ] Gets hurt in lava/slime and leaves the liquid.
- [ ] Drops its weapon when killed (not the machinegun), the drop disappears after 30 s. Checked.
- [ ] Team games: `q3_` mode commands, CTF: take flag, capture, return, guards. Checked: 3 captures in a 6 bot match.
- [ ] Orders (follow / defend / attack) if you use them.

## 4. Falling, void, triggers (new today)

- [ ] Walk or knock a bot into the q3dm17 pit: it falls with the jump pose (legs spread), screams (listen!), dies in the void and **bursts into gibs** (checked: gibs and death, scream not listened to).
- [ ] Do the same yourself (with `q3_model sarge`): falling pose, your scream, death.
- [ ] On a custom map with no pit speakers: a bot dropped from high up (more than 400 units above any floor) screams once while falling, lands with the landing pose, takes 10 damage from a very high fall.
- [ ] A bot standing on a moving platform goes up and down with it and does not slide off (func_bobbing maps: q3dm19, q3dm14, q3wxs3).
- [ ] Teleporters send bots, jump pads throw them (checked on q3dm17).
- [ ] Trap doors / buttons / trigger_multiple: stand a bot on one and see the door act. Only the q3dm17 pit trigger has been seen firing.
- [ ] Bots no longer hover in mid air when the floor under them goes away.

## 5. Gibbing

- [ ] Kill a bot with a rocket at its feet (health below -40): body vanishes, gib pieces fly, splat sound. Checked for the void case.
- [ ] Kill one with a machinegun: it falls with a death animation and lies there, no gibs.
- [ ] You, wearing a Q3 model, die to a rocket: gibs. Die to a machinegun: corpse with a death animation, no ragdoll. (Corpse branch checked by raising the game's dying event; the gib branch for the player is NOT checked.)

## 6. Player model (`q3_model sarge`, `q3_model none`)

- [ ] Body replaces the citizen, in third person; in first person you do not see your own head.
- [ ] Holds the weapon you carry; changes weapon with the inventory.
- [ ] Runs, idles, falls and lands with Q3 animations. Not checked: crouch, strafe-back, swim animations (they use the run/idle ones).
- [ ] The citizen model holding Q3 weapons also looks right (checked for rocket, shotgun, machinegun, rail).

## 7. Weapons, effects (first person)

- [ ] All 9 weapons: fire sound, muzzle flash, smoke, shells (MG/shotgun), rail trail and spiral, lightning beam, plasma balls, rocket and grenade explosion, BFG. Checked by script that the effects are created; **beam textures and the lightning beam were never seen**.
- [ ] Weapon FOV and position look like the game; third person shows the gun in the hand.
- [ ] Impact marks on walls (bullets, explosions, plasma).
- [ ] Bot muzzle flash (new): a flash model at the gun when a bot fires. Seen in a screenshot with the effect held (50 ms in play). Bot gun barrel does not spin (not done).
- [ ] Hum of the gauntlet/lightning gun loop stops when you switch away.
- [ ] Empty weapon auto-switches to the next best (checked).

## 8. Pickups

- [ ] Rest 15 units above the floor, bob and spin like the game (checked on q3dm1: every class 15.0).
- [ ] Weapons are 1.5x size and spin around their middle.
- [ ] Health pickups have the glass bubble; shards the sphere; powerups their rings (health bubble seen in screenshots, shard and powerup rings not).
- [ ] Taking: health, armor, ammo values match the game (checked by script).
- [ ] Respawn timings (weapons 5 s in the game's rules, big items 25 s / 120 s): spot check.

## 9. Water, slime, lava, fog (q3dm12 for water and lava, q3ctf1 for mist)

- [ ] Underwater: the view breathes (the angle across widens while the angle up narrows, once every 2.5 s). Checked: numbers and a screenshot, feel unchecked.
- [ ] Underwater look: dark green on q3dm12 from the map's own textures (no fog on that water).
- [ ] Lava fog on q3dm12 and the ground mist on q3ctf1: the screen and the view model tint with the fog colour inside it (checked).
- [ ] A bot or pickup standing in a fog brush while you look from outside is darkened towards the fog colour (checked numerically, subtle on a thin mist; the red fog on q3tourney2 not looked at).
- [ ] Lighting on bots and items in water and fog looks sensible (not checked beyond screenshots).
- [ ] Swimming, drowning damage, getting out of water.

## 10. Chat

- [ ] Bots speak after kills and deaths (checked: lines appear in the feed and log).
- [ ] `q3_say hello` (new): your line shows and one bot answers from the chat file after 1 to 2.5 s. `q3_say are you afraid`, `q3_say advice`. Typing it is NOT checked (only the code).
- [ ] `q3_bot_chat 0` silences them.

## 11. Options (the `q3_*` variables, built into the mount for now)

Try each, then check the effect in a match:

- [ ] `q3_skill` 1-5, `q3_respawn 0` (corpses stay `q3_corpse_time` s, then go), `q3_respawn_delay`
- [ ] `q3_infinite_ammo 1`, `q3_all_weapons 1`, `q3_friendlyfire 1` (team game), `q3_damage_scale 2`
- [ ] `q3_fraglimit`, `q3_capturelimit`, `q3_item_respawn 0`, `q3_item_respawn_time`
- [ ] `q3_marks 0`, `q3_brass_time`, `q3_rail_time`, `q3_gibs 0`
- [ ] Values survive an editor restart (they are saved variables). They change within half a second.
- [ ] Only skill, respawn, corpse time and infinite ammo were exercised by script.

## 12. Maps and map entities

- [ ] Load q3dm1, 6, 7, 12, 17, 19, q3tourney2, q3ctf1, q3ctf3: geometry, textures, sky, no black or missing surfaces.
- [ ] Doors, buttons, platforms, movers, portals (q3dm0, 7, 11 mirrors/portals), jump pads, teleporters, ladders (none in the base maps).
- [ ] Reload a map twice in a row: no stale models, no errors.
- [ ] A custom map you own: bots navigate on the generated navmesh; fall scream uses the height rule.

## 13. Sound (never listened to yet)

- [ ] Weapon fire, hit, explosion sounds, pickup sounds, footsteps, jump pads, teleporters.
- [ ] Bot voices: pain, death, gloat, the fall scream (`falling1`), `fall1` groan on hard landing, gib splat.
- [ ] Directional and distance falloff sound right.

## 14. Performance and stability

- [ ] 8 bots for 10 minutes: no hitching, memory steady. (Script: 50 bots averaged 4.3 ms, earlier.)
- [ ] Console has no red errors in the whole session; note any yellow warnings that repeat.
- [ ] Editor stays responsive when you start and stop play several times.

## 15. Known gaps (do not report as new)

- Reply chat is keyword matching on the game's chat file only (no match templates).
- Bot gun barrel does not spin; no third-person flash for the player model other than the gun's own.
- Player death animation and gibs for a normal sandbox player depend on the sandbox game's dying event.
- The vertical half of the underwater warp is done through the projection; the FOV slider value stays constant.
- `reach.sh` item-route test: was a test fault (TimeScale 6 outruns the editor, which simulates about 4x real time at most); at scale 4 q3ctf1 43/43, q3dm7 66/66; q3dm17 shows 7 armour items on a sky collider at z -2408 as unreachable (not investigated).
- Models in water are not tinted (the water on q3dm12 has no fog settings).
- No installed map has ladders or lift links, so those are untested.

## 16. When you find something

Write: map, what you did, what you expected, what happened, and the console output. The test scripts I used are in `D:\sbox-addons\tools` and the notes in `Q3_PARITY.md`.
