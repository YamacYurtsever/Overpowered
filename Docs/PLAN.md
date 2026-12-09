# Overpowered: Game Plan

A top-down multiplayer battle royale. Players pick an agent, get dropped onto a battleground, and fight until one is left.

## Contents
1. [Pitch](#1-pitch)
2. [Status](#2-status)
3. [Technical decisions](#3-technical-decisions)
4. [How a match works](#4-how-a-match-works)
5. [Agents](#5-agents)
6. [Milestones](#6-milestones)
7. [Future goals](#7-future-goals)
8. [Risks and open questions](#8-risks-and-open-questions)

---

## 1. Pitch

- Select a character
- Get dropped onto a playground
- Fight until death

**Why it's fun:** simple goal, juicy mechanics, interesting abilities, skill expression, dumb moments, cool tricks to learn, and overpowered skills that break the game.

**Design pillars**
1. **Simple goal, deep kit.** Pick an agent, drop in, fight until one is left.
2. **Overpowered on purpose.** Each agent has one move that feels broken.
3. **Readable chaos.** Projectiles and effects stay legible with many players on screen.

**Art:** pixel art, one sprite per character flipped for facing, and weapons that rotate around the player.

**References:** Diep.io, Surviv.io, Archvale, Enter the Gungeon, Realm of the Mad God

**Tools:** Unity 6 (6000.6.12f1), Visual Studio Code + GitHub Copilot, Aseprite + PixelLab, Netcode for GameObjects (NGO), Git + GitHub

---

## 2. Status

| Milestone | State |
|---|---|
| M0 Project setup | Done |
| M1 Core feel (offline) | Done |
| M2 Mr. Monopoly | Done (numbers tuned in M5) |
| M3 Networking | Done |
| M4 Match loop and HUD | Done |
| M5 Playtest and tune | Done |
| M6 Sound effects | Done |
| M7 Miyako and character select | Done |
| M8 Map design | In progress: the Kaaba map is built and is the only map; a second map and a map choice are still to do |
| M9 Memo (third agent) | Done |
| M10 Arda (fourth agent, first melee) | Done |
| M11 Marx (fifth agent, builds the map) | Done (not playtested by hand) |
| M12 Browser play and lobbies | Built; playtest left |
| M13 Gölge (seventh agent, splits in two) | Built on branch `m13-golge` (first version; tested in the Editor as host, not with a client or by hand) |
| M14 Living dummies (moving and shooting dummies for solo practice) | Built (tested in the Editor as host, not with a client or by hand) |
| M15 Ada (eighth agent, dogs and tennis balls) | First version built on branch `m15-ada`; every skill tested in the Editor as solo host; not yet tested with a client |

---

## 3. Technical decisions

- **Netcode:** NGO, server-authoritative, host-client. Players host and join lobbies from the menu (`OnlineLobby`, Unity's sessions with Relay), so nobody types an IP or opens a port; browsers connect to Relay over secure WebSockets and the desktop apps over DTLS, and they play together. Direct IP (UDP port 7777) stays for LAN tests. Playing alone is hosting alone. The project is linked to the Unity Cloud project Overpowered.
- **Movement:** owner-authoritative. Each client moves its own player and everyone else sees an interpolated copy. It feels instant and needs no prediction code, but a modified client could cheat. That is accepted for now.
- **Events, not objects:** cards, bubbles, thrown bags and bills are never one NetworkObject each. The server sends a small event (origin, direction, start time, owner) and every machine simulates the flight locally. The server alone decides hits.
- **Server owns the state that matters:** health, damage, stun, slow, bag contents, ground cards, hits and match state.
- **Agents are data:** `Resources/Agents` holds each agent's prefab, art, icons, skill text and stats, written by the scene builder. Each skill is a component on the prefab. Shared status effects: stun, slow, untargetable, immunity to one attacker (Memo's believers), and riding (no abilities). Every agent can also be hidden (`Concealment`: Marx's bushes), pulled or pushed (`Displacement`) and ride carts (`CartRider`).
- **Scene and prefabs are generated:** the menu item `Overpowered > Build M1 Playground` rebuilds everything. It cannot run in Play mode. A rebuild keeps the numbers already tuned by hand in the prefabs; code defaults only fill new fields and new prefabs.
- **Test options (development builds and the Editor):** `-host`, `-join <ip>`, `-name <name>`, `-agent <id>` (monopoly, miyako, memo, arda, marx, mcgregor), `-port <port>`, `-lobbyhost <name>` and `-lobbyjoin <part of a name>` (with `-password <password>`; once per launch), `-lag <ms>`, `-loss <percent>`, `-netlog` (prints what each machine sees every 2 seconds).

---

## 4. How a match works

**States:** Lobby, Countdown (3 s), Playing, Ended. The host presses Enter to start or restart.

**Rules**
- A match needs 2 or more players. The last player alive wins. There is no shrinking zone.
- In the lobby you can move, fight dummies (some walk, shoot or charge: M14) and respawn. Hosting alone and not pressing Enter is solo practice. Dummies vanish when a match starts.
- Someone who joins mid-round watches and plays the next round. Players who die stay dead and can watch others (click to switch).
- Names are unique (a number is added to a duplicate). Esc leaves to the menu.
- Players have their agent's health (Mr. Monopoly 150, Miyako 120, Memo 130, Arda 140, Marx 160). Dummies have 100. A new match also clears Marx's tiles.

**Choosing an agent:** on the start screen, or with **C** in the lobby or after a match. The picker shows a card per agent with an animated portrait, stats and the three skills. Changing agent in the lobby swaps your character and keeps your name, color and position.

**Colors and outlines:** each player gets a color (8 in the palette, the lowest free one). It outlines their character, held item, thrown objects and bubbles, and colors their name in the kill feed. The host decides for everyone whether outlines show (start screen switch, or **O** in game).

**Ownership:** cards belong to the player who threw them (including the duplicate from a hit). Only the owner can pick a card up or recall it. A dead or departed player's cards are removed 3 seconds later.

**Starting a match** (Enter, host only) gives everyone full health, their starting kit and **every skill off cooldown**, on every machine.

**HUD and audio:** alive count, countdown and winner text, an agent panel in the bottom-left (Editor and development builds only), a kill feed, and the skill bar with cooldowns. **Tab** toggles a stats panel with your agent's base numbers (damage, range, cooldowns, slow, and for Mr. Monopoly the blast at your current money), read live from the skills. 26 sounds and 4 music loops (menu, lobby, fight with drums at 3 or fewer alive). Sound and music sliders are on the start screen and **M** mutes.

---

## 5. Agents

Three skills each: Primary (left click), Secondary (right click), Special (space).

Every agent's health was raised 30% after playtests (fights ended too fast), then set by role: agents who must walk into a fight or cannot escape get more, agents with safe range or an untargetable escape get less. Marx 195 (short reach, slow to set up, no escape but his tracks), Arda 190 and McGregor 185 (melee, but each has a way in and out: the dive, the dolly; the gorilla also takes 30% less), Mr. Monopoly 175 (ranged; a little more than the others because he is the slowest and has no escape), Memo 165 and Miyako 165 (ranged: his believers shield him from whoever he focuses; she slows what she hits and has an untargetable dash). Training dummies have 200 (were 100).

### Mr. Monopoly (health 175, speed 5.5)

**Weapon:** the bag.

**Passive: the bag**
- Starts with 10 cards: 2× each of $5, $10, $15, $20, $25. Damage is a flat part plus a small part for the card's value, so values stay close: throw and recall both `10 + value × 0.5` (12.5 for $5, 17.5 for $15, 22.5 for $25). Tuning lives on `BagThrower` and `BagRecall` (`baseDamage`, `damagePerDollar`).
- The bag's size grows with its money, uncapped: `scale = 0.4 + 0.0367 × sqrt(money)`.
- Movement slows with money, uncapped: `speed = baseSpeed / (1 + (money / 500) ^ 1.3)`, with a 3% floor. About 83% at the starting $150, 50% at $500, 29% at $1,000, 14% at $2,000.
- No cap on the bag or its effects, except that a money bomb sends it back with at most its starting number of cards (see Special). Tuning lives on `BagScaling` (`slowdownScale`, `slowdownSharpness`, `sizeGrowth`).

**Primary: throw cards**
- Throws the next card from the bag, which is a queue: it starts ascending ($5, $5, $10, ...), thrown cards leave from the front, picked-up cards join the back.
- A card lands when it hits an enemy, hits a wall or reaches max range. A hit drops two more cards of the same value next to the enemy, so a hit triples the card. Every card stays on the ground, with no cap on duplication.

**Secondary: recall**
- Passive: walking over your own card puts it back in the bag.
- Active: every one of your cards on the ground flies back to you, damaging and stunning enemies in its path. Cards still in the air drop where they are and come back too.

**Special: money bomb**
- Lobs the whole bag at the cursor (range 1.5 to 9). It flies over everything and explodes where it lands. It always lands on the nearest walkable spot, so it can be picked up again.
- Blast radius `0.12 × sqrt(money)`, damage `5 × sqrt(money)` falling to 50% at the edge. The owner is not hurt.
- He is bagless afterward: he can move but not throw, recall or pick up cards. The empty bag returns after 6 seconds or when he walks over it, with its **best cards, at most as many as he started with** (10 today: the starter set's cards per value × values, so it follows the starter set). Cards above that are spent in the blast and gone; the blast itself still uses all the money. A bag with fewer cards comes back unchanged, so the bomb can never make cards. **If the blast kills anyone, the bag comes back with everything it held**, not just the best cards (an execution keeps the stack). The returned cards are ordered ascending, like a fresh bag. That bagless time is the Special's cooldown.
- At $500 or more the bag glows gold, with a small screen shake as it crosses the threshold.

### Miyako (health 165, speed 5.5)

Faster and more fragile than Mr. Monopoly, and styled after Miyako from Powerpuff Girls Z, with blonde twin tails, red bows, blue eyes, a blue top and a bubble wand. Her bubbles are her range.

**Passive:** none.

**Primary: bubbles (hold)**
- A bubble starts fast, slows down, lingers, then fades. It stops at walls. There is no cap on bubbles, only their lifetime.
- It pops when it hits an enemy, who takes the damage. Bubbles hurt while lingering too, with no reduction, and enemies can walk into one to pop it and take the damage.
- Any bubble hit also **slows** the enemy to 55% speed for 1.5 s, refreshed by each hit.

**Secondary: bubble dash**
- Needs at least one bubble. She flies to the nearest remaining bubble, re-chosen at every step, popping each one when she reaches it, and ends at the last one. If a bubble pops or fades while she flies toward it, she still goes to where it was.
- She is untargetable for the whole dash (no damage, no stun or slow, cards pass through her). She flies over walls between bubbles.
- No cap on hits. Each bubble that connects does its damage.
- The server runs the route on its own copy of her position, so the dash and its damage do not depend on lag. The owner flies the same stops.

**Special: bubble storm**
- Needs no resource, only a cooldown. Bubbles burst out in every direction, and the dash can then go through all of them. That combo is meant to be her strongest play.

**Numbers (current, playtested and kept)**

| | Value |
|---|---|
| Bubble | every 0.3 s (tuned from 0.28), starts at 14 units/s and slows (range about 4.4), radius 0.32, 10 damage (tuned from 9), lives 3.5 s |
| Slow | 55% speed for 1.5 s |
| Bubble dash | 6 s cooldown after landing, 20 units/s, untargetable from start to 0.25 s after the end, 30 damage to each enemy flown through (once per dash; tuned from 6), each bubble reached bursts for 20 damage within 1 unit (tuned from 10) |
| Bubble storm | 12 s cooldown, 20 bubbles in a ring at 7 to 17 units/s, live 5 to 5.6 s |

### Memo (health 165, speed 5.5)

Weapon: the Qur'an. A faceless figure in a white turban and robe, with a soft light where the face would be. His kit disarms one enemy at a time, powers up his verses, and reshapes the arena for a while.

**Primary: verses (hold)**
- A small fan of verses toward the mouse. They fly straight at a fixed speed and stop at walls.
- A player hit 9 times within 6 seconds becomes a **believer**: for 2.5 seconds they cannot damage Memo (nor stun or slow him). Everyone else can still hurt him, and the believer can still hurt everyone else. Training dummies become believers too (the halo and the pause in counting; they never attack, so the immunity means nothing for them).
- Everyone sees it build: a halo of 9 pieces over the target's head lights one piece per hit, and goes dark if 6 seconds pass without one. When the last piece lights, it closes into a full ring with a flash and glows until the 2.5 seconds are up. Hits on someone already believing do not count toward the next time.

**Secondary: fervor** (replaced vanish, which was too weak and short to matter; his believers already protect him)
- For 2 seconds his verses come every 0.15 s instead of 0.5 s, do twice the damage (10 instead of 5) and are red and a little bigger. He moves at 80% speed while it lasts, so it is a commitment. His book glows red, so everyone can see it is on.
- It stacks with the mountain: red verses that go through a mountain keep their strength and double. That is meant to be his strongest play. Faster fire also earns believers sooner (9 hits is a little over two volleys at 3 verses).
- Cooldown 12 s from when it is cast. Ends early if he dies.

**Special: the mountain**
- Comes down at the cursor (range 8) after 0.6 s. Where it lands it does area damage and pushes everyone out of it, then stands as a solid obstacle for 8 seconds.
- While standing it blocks everyone's movement and enemy projectiles: cards land on it, bubbles and other Memos' verses pop on it.
- His own verses do not stop at it: a verse that reaches it comes out of the far side **doubled**, with its **range reset**. A verse that has just come out ignores that mountain, so one that only grazed it cannot fall back in. This happens every time (several mountains in a row multiply them), up to 4 doublings per verse.

**Numbers**

| | Value |
|---|---|
| Verses | 3 per shot, a 7° spread, every 0.5 s, 13 units/s, range 8, 5 damage each |
| Believer | 9 hits within 6 s (three full shots), then 2.5 s of immunity from that player |
| Fervor | 2 s, 12 s cooldown, a volley every 0.15 s, 10 damage per verse (x2), 80% speed (tuned by hand after playing; first guess was 4 s, 0.35 s, x1.4, 85%, 16 s) |
| Mountain | range 8, falls in 0.6 s, 40 damage at the center falling to 50% at the edge (radius 2.5), solid radius 1.1, stands 8 s, 25 s cooldown |
| Through the mountain | 2 come out for each that goes in, 9° apart, full range again, up to 4 doublings |

### Arda (health 190, speed 5.5)

The first melee agent: a golfer who hits fast up close, hides underwater and comes back as a shark, and can swap his club for a huge driver.

**Primary: golf swing (hold)**
- Fast swings in an arc toward the mouse. Melee: the server checks who is in the arc the moment he swings, and hits each of them once.
- Does not deflect projectiles on its own: only with the driver out (see Special).
- **With the driver: deflects projectiles.** Cards, bubbles, verses and Gölge's fireballs in the arc fly off along the swing and become his: they can hit the player who shot them, and they keep their original damage. A deflected bubble still slows; a deflected card does not multiply, and where it lands it is still its thrower's card; a deflected verse makes no believers; a deflected fireball sets no one on fire.
- No wall check (it is not a projectile), so the reach stays short enough not to hit or deflect anything on the far side of a wall or a mountain.

**Secondary: scuba dive**
- He puts on a scuba mask and dives: untargetable but visible to everyone, drawn darker, lying flat and swimming head first toward the pointer, in a pool that turns with him. He does not walk under water: he keeps swimming toward the cursor until he comes up, speeding up the longer he stays down (125% of his speed rising to 250%). He swims through walls, mountains and players (but stays in the arena), and comes up in the nearest open spot. He cannot attack while under.
- Right click again comes up early; otherwise he comes up when the time runs out, as a **shark** that bites everyone around him. Dying under water ends the dive with no bite. The cooldown starts when he comes up.
- **A kill resets it.** Any kill he makes (a player or a training dummy, with any attack, the shark bite included) makes the dive ready again at once. A kill while he is still under means no cooldown when he comes up. So a bite that kills lets him dive straight back down.

**Special: the driver**
- For a while his club becomes a thick driver: bigger swings that hit much harder and **deflect projectiles** (see Primary). Only the driver deflects; the plain swing does not.
- While it is out, **holding Primary** past the first swing spins him in place, hitting everyone around him each turn and deflecting projectiles outward, at 70% speed. Letting go, a stun, a dive or the driver running out ends the spin.

**Numbers**

| | Value |
|---|---|
| Golf swing | every 0.35 s, a 100° arc, reach 1.6, 9 damage |
| Dive | up to 2.5 s, swims after the cursor at 125% speed rising to 250%, 10 s cooldown from when he comes up (tuned by hand from 120%, 220%, 9 s); a kill makes it ready again |
| Shark bite | 25 damage within 1.5 |
| Driver | 6 s (was 7), 22 s cooldown, a 140° arc, reach 2.6, 20 damage per swing |
| Driver spin | a turn every 0.4 s, 12 damage to everyone within 2.6, 70% speed |

### Marx (health 195, speed 5.5)

Weapon: a sickle and a hammer. The first agent who builds the map: crop fields to hide in and train tracks to ride, which everyone can use, until his Special burns the fields and blows up the tracks.

**Passive: momentum.** Each attack that hits gives a stack; each stack makes him attack faster, up to a cap. After a short pause without a hit, the stacks fade one at a time.

**Primary: sickle and hammer (hold).** His attacks alternate, so every pull is followed by a push. The weapon in his hand is the one that comes next. Both are checked on the server the moment he attacks, and neither deflects projectiles.
- **Sickle:** a thrust straight forward and back. Everyone along it is hit and dragged in with the sickle to just in front of him. It does not reach through walls or mountains.
- **Hammer:** a melee arc that hits and knocks everyone in it away.

**Secondary: tiles (hold).** The arena is a grid of 1 by 1 cells. Holding it lays a tile on each new cell he walks onto: a **crop field** if his next attack is the sickle, a **train track** if it is the hammer (attack once, even at nothing, to switch). Each tile uses a **charge**: 5 charges, one comes back every 3 s, so an empty set takes 5 rounds to refill. Tiles do not expire.
- Never on a cell that has a tile, outside the arena, in a wall or on a standing mountain. A track that would close a loop is not placed, so every line has ends.
- **Crop fields are bushes.** Touching fields (4 directions) form one bush. Players in a bush are hidden from everyone outside it (sprite, held item, outline, health bar, halo, dive pool); everyone in the same bush sees each other. Swings and projectiles stay visible. Dead players and spectators see everyone.
- **Tracks** draw themselves from their neighbours (straight, corner, T, cross, end). **Riding:** stepping onto an end from off the tracks puts a cart under you and carries you along the line to another end; at a junction it turns toward your cursor. Anyone can ride, enemies included; the middle of a line is plain ground. A hit, a pull or a push knocks you off, a gap stops the cart, and so does anything that blocks it for a moment (a player, a dummy, a wall or a mountain in the way: you get off where you stopped, instead of being stuck). Riders cannot use abilities. A diving Arda or a dashing Miyako cannot board.
- **Tiles never block anything.**

**Special: the revolution.** His fields catch fire at once (no warning). His tracks flash a 0.6 s warning, then every one explodes: each enemy within 1 cell of any track is hit once. Burning fields hurt and slow everyone in them except him, and no longer hide anyone. Then the tracks and fields are gone and he builds again from nothing. Usable only with something built.

**With the other agents.** Memo's mountain crushes every tile under it when it lands (a crushed track splits its line), and nothing can be built on a standing mountain. The bushes are the only hiding there is now (`Concealment`). Untargetable players (diving Arda, dashing Miyako) are not pulled or pushed.

**Numbers**

| | Value |
|---|---|
| Attacks | every 0.5 s at no momentum, alternating sickle and hammer |
| Sickle | a thrust 3.2 long and 1.1 wide, 8 damage, drags everyone on it to 0.8 in front of him |
| Hammer | a 100° arc, reach 1.6, 11 damage, knocks the target 1.5 back (they land inside the sickle's reach, so the pull and push keep going) |
| Momentum | +8% attack speed per hit, up to 8 stacks (an attack every 0.3 s); after 2.5 s without a hit, one stack fades every 0.4 s |
| Tiles | 5 charges, one back every 3 s |
| Carts | 12 units/s |
| Special | 15 s cooldown, tracks warn for 0.6 s, fields burn at once |
| Track explosion | 50 damage (tuned from 35) to enemies within 1 cell of any track, once per enemy |
| Burning fields | 5 s, 15 damage every 0.5 s (150 over the whole burn; tuned from 6) and a slow to 60% speed, to anyone in them except Marx |
| Breaking terrain | the hammer breaks inner wall blocks and Memo's mountains, 3 hammer hits each; these hits give no momentum |

**Breakable walls.** The inner walls are built from 1 by 1 blocks on the tile grid; the border walls never break. A block shows cracks after one and two hammer hits and breaks on the third. A broken block is plain floor: anyone walks and shoots through it, and Marx can build on it. Broken blocks stay broken until the next match starts. The server keeps the list of damaged blocks (BreakableWalls) and every machine applies it, so late joiners see the same holes. Track explosions do not break walls.

**Breaking a mountain.** Three hammer hits on a standing mountain make it crumble at once on every machine (the server counts the hits and tells everyone, naming the mountain by its id). Each hit before that shows on it: it cracks (two crack stages), shakes, flashes and sheds stones. Verified: three hammers on a mountain with 6.5 s left broke it, and a late-joining client saw 3 broken wall blocks.

---

## 6. Milestones

### Done

| Milestone | What it delivered |
|---|---|
| **M0 Project setup** | 2D URP, NGO, folder structure, assembly definitions |
| **M1 Core feel** | Top-down movement, mouse aim, training dummy, hit feedback (flash, knockback, screenshake), world-space health bars, death and respawn |
| **M2 Mr. Monopoly** | The full kit built offline: bag and Primary (2.1), dynamic bag scaling (2.2), Secondary and skill bar (2.3), Special (2.4) |
| **M3 Networking** | The kit over NGO, in steps 3.0 to 3.7 (below) |
| **M4 Match loop** | `MatchManager`, win and restart, lobby practice, late joiners watch, `MatchHud` with kill feed and spectator camera, names, pixel-font start screen |
| **M6 Sound** | `AudioManager` (pooled one-shots, pitch wobble, distance falloff, pan, a minimum gap per sound, at most 20 at once), 26 generated retro sounds, 4 music loops, volume sliders, mute key. Levels are my best guesses and were not tuned by ear |
| **M5 Playtest and tune** | Real two-window playtests, 150 health, and a Tab stats panel with the base values |
| **M10 Arda** | Fourth agent and first melee one: golf swing that deflects projectiles, scuba dive and shark bite, the driver and its spin, his art and six sounds. The agent picker shrinks its cards to fit |
| **M11 Marx** | Fifth agent and the first who builds the map: sickle and hammer with pull, push and momentum; fields (bushes) and tracks (carts) as a server-owned tile list; the revolution; his art and eight sounds. Shared systems added for every agent: hiding (`Concealment`), pull and push (`Displacement`), riding (`CartRider`), and skill charges on the skill bar |
| **M9 Memo** | Third agent: verses and believers, vanish (later replaced by fervor), the mountain, his art and four sounds, a `-port` test option |
| **M7 Miyako** | Agent framework, character select, Miyako's art, bubbles, dash, storm and slow (below) |

**M3 steps** (all done): 3.0 NetworkManager and Host / Join spike, 3.1 ownership and per-player wiring, 3.2 server-authoritative health, 3.3 bag state and Primary, 3.4 ground cards as a replicated list, 3.5 recall, 3.6 Special, 3.7 robustness (reconnect, a player leaving, late join with cards on the floor).
Verified with the Editor as host and a Mac build as client, including at 120 ms lag and 5% loss, a late join with 40 floor cards, and a reconnect. Remote play with real mouse input on the client was not tested by me.

**M7 steps** (done): 7.0 agent framework (agents as data, the pick travels with the connection request, the skill bar, HUD panel and match reset come from the agent), character select, 7.2 art, 7.3 bubbles, 7.4 dash, 7.5 storm.
Verified with the Editor as host (Miyako) and the Mac app as client (Mr. Monopoly): six bubbles took the client from 150 to 96, Storm made 20 bubbles, the dash popped all of them and a 50-damage hit during it did nothing, an agent swap kept name, color and place, and both machines heard the same sounds with no errors. The slow on bubble hits compiles but was not run.

**Skill bar:** a skill with charges (Marx's tiles) shows how many are left in the slot's corner, and is only on cooldown at 0. A slot is dark not only while cooling down but whenever the skill cannot be used: Mr. Monopoly's recall with no cards out, his throw with an empty bag or no bag, his Special without the bag or money, Miyako's dash with no bubbles, and every slot while stunned or dead.

**M9 steps** (done): spec, art, verses and believers, vanish (since replaced by fervor), the mountain and pass-through.
After playtests, vanish was replaced: it was too short to matter on the bigger map and ended on his first shot. Fervor (above) is checked in the Editor as host: the shooter's interval read 0.35 s while it was on (0.5 s before), and one volley of three verses took 21 off a dummy (7 each), at the first numbers; the current ones were set by hand and feel good in play. The faster rate itself was not timed. Not tested by hand: how it feels, fervor with the mountain, and the red look against the sand floor.
Verified with the Editor as host (Memo) and the Mac app as client (Mr. Monopoly): 5 verse hits made the client a believer (the halo showed, its hits on Memo did nothing, another attacker's did, and after 4 s its hits counted again), the client drew none of Memo's sprites while he was invisible and a shot ended it, the mountain hit the client for 40 and pushed it out, and a shot of 3 verses through his mountain made 9. No errors on either machine. Not tested by hand: how it all feels, and Memo against Memo.

**M10 steps** (done): art, swing and deflection (bubbles, verses and cards can now change sides), dive and shark, driver and spin.
Verified with the Editor as host (Arda) and the Mac app as client: a swing hit for 9 and missed behind him; a bubble, a verse and a card each knocked back into their own thrower (9, 5 and 10 damage); diving blocked a 30-damage hit and his own swing; the shark bit for 25; the driver swing hit for 20; the spin kept hitting and a stun ended it. No errors on either machine. Not tested by hand: how he feels with a real mouse, Arda against Arda, and deflecting a projectile that another Arda already deflected.

**M11 steps** (done): spec, art and sounds, the Primary and momentum, the tile grid, bushes, tracks and carts, the Special, the stats panel and picker entry.
Changed after the first design, from playtest notes: the sickle became a long thrust that drags everyone along it (the arc did not pull far enough for the hammer to follow), tiles use 5 charges, fields burn at once without the warning flash, and the Special cooldown is 15 s. A first buff after that, because he was the weakest agent on paper (his hammer pushed enemies out of the sickle's reach, so the combo and momentum broke): hammer push 2.5 to 1.5, momentum lasts 2.5 s after a hit instead of 1.5, a charge comes back every 3 s instead of 5. Then burning fields slow enemies to 60%, and his speed went from 5.0 to 5.5.
Verified with the Editor as host (Marx) and the Mac app as client (Memo): a client joining late saw all 27 tiles; Marx in a bush was hidden from the client and visible once the client entered the same bush, and the reverse; the client rode a 29-cell line end to end and a hit knocked it off mid-ride; the hammer did 11 and pushed 2.5 (now 1.5), the sickle did 8 and pulled to just in front; the Special hit the client for 35 (tracks) plus 60 (burn) while Marx took none; Memo's mountain crushed 3 cells of a line and split it, and nothing could be built on it; Memo's vanish still hid him through the new hiding system; charges ran out after 5 tiles and refilled; the sickle thrust did not reach through a wall. No errors on either machine. Not tested by hand: how he feels with a real mouse, Marx against Marx, and steering at a junction.
- Watch in playtests: bushes that cover a lot of the arena, tracks used as escape routes by his enemies, momentum making the sickle and hammer a lock, and the 15 s Special against how fast 5 charges rebuild.

### Playtest and tuning (done)
M5 and 7.6 were closed after playtesting: the kit and Miyako feel good with real players, so the numbers in section 5 are the current ones. No tuning pass was needed beyond the 150 health bump. The Tab stats panel shows the current base values in game. If later playtests show problems, the knobs are `BagScaling`, damage per dollar, cooldowns, the `BagRecall` and `BagSpecial` settings, and Miyako's numbers on her skill components (all listed in the Tab panel).
- Still worth watching: the speed trick of throwing the bag ahead (add a short slow after pickup if it is too strong), snowballing from tripling plus uncapped money, Storm plus dash from full health, and the slow when many bubbles hit.
- Throw lag over real ping is the one known weakness. See client prediction under Future goals.

### Planned

**M8: Map design.** The arena was the M1 test room (one rectangle with two walls); the Kaaba map below replaced it and is the only map for now. Give matches real places to fight in. Done when there are at least two maps that play differently, the host can pick one, and both agents work on them.
- 8.1 A map format (a script or a Tilemap) with spawn points and bounds as data.
- 8.2 Two or three maps.
- 8.3 A map choice for the host in the lobby.
- 8.4 Playtest both agents on each map.
- Decide: size per player count (the Kaaba arena is a circle of radius 19), cover that blocks cards and bubbles, chokepoints and open areas, fair spawn points, a look per map, and whether maps have hazards or pickups.
- Watch: Miyako's dash flies over walls and her bubbles stop at them, and Mr. Monopoly's cards land at walls, so wall layout changes both kits.

**M12: Browser play, with player-hosted lobbies** (built; playtest left). The game runs in a web browser, and matches stay player-hosted: one player's game is the server, as it is today. No dedicated server for now. Done when a player in a browser can host a lobby, friends in browsers or the desktop apps can join it with a code, and a full match plays with no browser-only problems.
- 12.1 A test browser (WebGL) build, early, to find what breaks only there: right click opens the browser's menu (it must be blocked on the page, every agent's Secondary uses it), sound cannot start before the first click, the mouse and keyboard when the page loses focus, a single thread, download size and frame rate.
- 12.2 Unity Gaming Services: link a Unity Cloud project and sign every player in anonymously.
- 12.3 Relay over secure WebSockets. A browser cannot accept connections, so the host's game asks Unity Relay for a spot and a join code, and every player connects through Relay (Unity Transport with WebSockets). The desktop apps use the same path, so there is one way to connect. Direct IP stays for LAN tests, desktop only.
- 12.4 Lobbies (Unity Lobby), all of them in a list. The menu shows every open lobby (name, host, players and max, and whether a match is on), refreshed every few seconds and with a refresh button, and a Host button beside it so an empty list is not a dead end. Clicking one joins it: the lobby hands over the host's Relay join code behind the scenes, so nobody types an IP or a code.
  - **Passwords:** the host can set one. A locked lobby is still listed, with a lock, and joining it asks for the password (Unity Lobby checks it; its passwords are at least 8 characters).
  - Full lobbies are greyed out. Lobbies with a match on can be joined (late joining already works).
  - The host's game tells Lobby every few seconds that it is still there, so a lobby whose host closed the game drops off the list by itself.
  - Lobby limits how often the list can be asked for: refresh on a timer of a few seconds, never every frame.
- 12.5 Hosting from a browser tab: check a full match with the host in a browser. Browsers slow down hidden tabs, so a host who switches tabs could stall the match for everyone: warn the host, and decide what happens. No host migration: if the host leaves, the match ends.
- 12.6 Putting it online: a static web host or itch.io, with compressed files served correctly.
- 12.7 Playtest browsers and desktop apps mixed, with `-lag` and `-loss` (the test options become URL settings in a browser).
- **Built and checked (2026-12-07):** the services package, anonymous sign-in with a fresh profile per launch (two copies on one computer, or two tabs, are two players), lobbies of up to 8, the lobby list (newest first, refreshed every 5 s, Refresh and Host beside it; name, host, players, LOCKED, FULL, IN MATCH and OTHER VERSION), the host form (lobby name, optional password of 8+ characters), the password prompt for locked lobbies, clear error messages (wrong password, full, gone, too fast, no internet), the host deleting its lobby on leaving (everyone returns to the menu), right click blocked in the browser, and the game running on when the tab loses focus. A web build (development, 132 MB, Brotli with a fallback for any static host) ran in Chrome: it listed the Editor's lobby and joined it, played a match start, and also hosted a lobby the Editor joined. A Mac app joined the Editor's lobby, with and without a password.
- Not done yet: 12.5 what happens when a browser host hides its tab (only a note on the host form for now), 12.6 putting it online, 12.7 a real playtest with several people; a release web build and its size.
- Decide: players per lobby, Relay's free limits and what it costs past them, and whether the desktop apps stay as a second way to play.

**M13: Gölge, the seventh agent** (built on branch `m13-golge`, first version). A hooded dark mage in purple with the face of a black toy poodle, who sets enemies on fire and splits in two. Gölge is Turkish for "shadow". Burning is the thread through the kit: his abilities hit harder on someone already burning.
- **Done when:** Gölge can be picked, all his skills work in a networked match (host and a client over `-lag` and `-loss`), switching between his halves feels instant to the player doing it, and he has his art, sounds, stats panel and picker entry.
- **Steps:**
  - 13.1 Spec: first numbers for everything under Decide.
  - 13.2 Art and sounds: the poodle face and hood (idle and running), the fireball, the burning look on a target, the zone's marker and blast, the skill icons, and his sounds.
  - 13.3 The burn: his own status on a target (not Marx's), restarting on a new hit, damage over time, shown on every machine.
  - 13.4 Primary: the fireball, with the bonus damage and slow on a burning target.
  - 13.5 Secondary: the fire zone, its charge-up, the blast and the stun on a burning target.
  - 13.6 Special: the split. The second mage on the server with its own health, position and cooldowns; the health split; instant switching on the owner's screen; the camera, HUD and skill bar following the half he plays; one half dying (he carries on as the other with his full max health back but the same current health, the Special goes on cooldown, kill rewards fire, no kill feed line); match reset and death.
  - 13.7 Stats panel (Tab), HUD panel and the agent picker entry.
  - 13.8 Playtest with real players, then tune (the one-mage form is meant to be weak).
- **Look:** a black toy poodle's face (curly black fur, floppy ears) peeking out of a dark hood, a dark robe, purple colors, purple fire.
- **Name on screen:** "GOLGE", without the dots: the pixel font only has plain letters.
- **Passive: burn.** His attacks (the fireball and the fire zone) set enemies on fire. The burn lingers for a while and deals damage over time. It does not stack: a new hit only starts the burn over. It is his own burn, separate from Marx's burning fields (being in a field does not count as burning for his abilities).
- **Primary: fireball.** Throws a fireball toward the cursor. On an enemy who is already burning it does extra damage and slows them.
- **Secondary: fire zone.** Marks a circle on the ground; after a short charge-up it blasts everyone inside for area damage. Enemies who were already burning are stunned.
- **Special: split.** He splits into two mages, each with their own cooldowns. The new half starts with its Primary and Secondary ready, whatever the first half's cooldowns are. Splitting takes half a second (`splitTime`, 0.5): he stands still and cannot use skills while purple copies of him pull out of each side, then the other half slides out of him to its spot. Each half's max health is half his max health, and its current health is half of what he had when he used the Special (at 100 of 180, each half is 50 of 90). Pressing Special again switches control to the other one. When one dies the player carries on as the other, and the Special goes on cooldown. The survivor's max health goes back to his full max (doubles), but its current health stays where it was (a half at 40 of 90 becomes 40 of 180).
  - The split does not end on its own: it lasts until one of the two dies.
  - The mage he is not playing does nothing: it stands where he left it.
  - There is no real one: both are the same, so there is nothing for enemies to tell apart.
  - Killing one counts as a kill for the abilities that reward kills (Arda's dive coming back, McGregor's gorilla), but it does not show in the kill feed.
  - Switching is instant, with no cooldown, and shows on the player's own screen at once (not after the server answers), so fast switching feels right over a real connection.
- **The fantasy: two mages working together.** He is strong only when the player coordinates both halves, often close together so one sets enemies on fire and the other cashes in on the burn, switching quickly between them. Playing one mage alone is meant to feel weak. Tune his numbers for a skilled player using both: one mage on its own (before the split, or after a half dies) should be below the other agents.
- **Numbers** (your hand-tuned values from the prefab; the code defaults match):

| | Value |
|---|---|
| Gölge | health 180, speed 5.5 |
| Burn | 2.5 damage every 0.5 s for 2 s (10 in all); a new hit starts it over |
| Fireball | every 1 s, 10 damage, 10 units/s, range 9, radius 0.25; on a burning target +6 (16) and slowed to 75% for 1 s |
| Fire zone | range 8, radius 1.5, blasts 0.7 s after the cast, 35 damage, a 1.4 s stun on a burning target, 8 s cooldown |
| Split | the other half appears 1.2 behind him; 25 s cooldown from when a half dies |

- **Fire zone look:** a rune circle turns on the ground while purple fire fills it from the middle and flames rise around the rim; when the fire reaches the rim it blasts in a white flash, a shockwave and a burst of flames, and the rune stays scorched on the ground for a moment.
| Split | the other half appears 1.2 behind him; 12 s cooldown from when a half dies |

- **How it is built** (`Scripts/Agents/Golge/`):
  - `GolgeBurn` keeps the burns on the server and deals the damage; `PurpleFlame` draws the flame on every machine. `GolgeBurn.IsBurning` is what the fireball and the zone ask.
  - `Fireballs` works like Memo's verses (one launch message, every machine draws the flight, the server decides hits) and checks every point a fireball passed since the last frame, so a slow frame cannot let it skip a target.
  - `FireZone` marks the circle on every machine and blasts on the server when the charge-up ends.
  - `Split` and `GolgeShade`: the half he is not playing is a server-owned body (like a training dummy, so every ability already hits it), with his look and outline color. Switching moves his own body to it at once on his screen, then the server moves the other half to where he was and trades health, burns, stun, slow and the cooldowns (`IHalfCooldown`). A killing hit on the half he plays is caught (`Health.SpareLethal`): he carries on where the other half stood, and that half dies where he was, credited to the attacker. Health can now change its max while playing (`Health.SetHealth`).
  - Art drawn in code to match the others (the poodle in a hood, the orb, the fireball, purple flames recolored from Marx's, four icons). Sounds reuse existing ones at other pitches (throw, fire, warning, explosion, vanish, dash).
- **Verified in the Editor as host, against training dummies:** a fireball did 8 and set the dummy on fire; the next did 12 while it burned; the burn ticked for 3; the zone did 25 and stunned a burning dummy for 1 s, and did not stun one that was not burning; splitting at 130 gave each half 65 of 85; switching swapped the two bodies' places and health; his own fireball passed through his other half; an enemy killing the other half left him at 65 of 170, started the 12 s cooldown, counted as a kill for kill rewards and put nothing in the kill feed; a killing hit on the half he played moved him to the other half's spot with its health (55 of 170) and killed that half instead; dying unsplit and respawning in the lobby still worked; no errors.
- **Not tested:** a client playing Gölge (switching over real lag, `-lag` and `-loss`), a second player seeing him split, a real match start while split, real mouse and keyboard, two Gölges at once, Arda knocking a fireball back, and how any of it feels.
- **Known gaps:** fountains heal players only, so his other half cannot heal at one; bushes hide players only, so his other half is not hidden in one.
- Watch in playtests:
  - A stun on top of the fireball's slow can lock someone down (a slowed enemy cannot walk out of the zone in time).
  - A still, unplayed half is an easy kill that feeds kill rewards.
  - Hiding one half somewhere safe as a backup instead of playing both. If that turns out easier and nearly as strong, it beats the intended style; possible fixes are a half left alone too long becoming visible, or rewards for the halves fighting near each other.
  - With both halves' cooldowns, a skilled player has double the fire zones and stuns, so a stun lock across the two halves is possible.
  - How long he spends as one mage: before the first split and after a half dies he is in his weak form, so the Special's cooldown decides how much of a match he spends weak.

**M14: Living dummies** (built, first version). Playing alone was dull because the training dummies only stood there. Now some of them have a small brain on the server, so solo practice has something to aim at, dodge and run from. They stay lobby-only and vanish when a match starts, as before, and stay on the Kaaba map (no practice map: you practice where you fight, and M8's maps get them for free).
- **Done when:** the lobby has dummies that move and shoot, each kind tests a different skill, every agent's abilities still work on them (kill rewards, believers, burns, pulls and pushes), and a client sees them move and shoot as smoothly as the host.
- **The kinds** (each its own prefab and hat, drawn in `Art/Dummy/Hats`; all have 200 health, respawn after 1.5 s where they were placed, and stop while stunned, pulled or pushed):
  - **Training Dummy** (no hat): stands still, for trying combos and reading damage numbers.
  - **Strafer** (beanie with a pompom, `DummyMover`): walks to random spots inside its patch, pauses, and sometimes turns early so it cannot be read. Staggers for a moment when hit, so knockback shows. Tests aim and skillshots.
  - **Shooter** (cowboy hat, `DummyMover` + `DummyShooter`): walks its patch; when a player it can see is in range it stops, shows a red lane toward them that fills up, then fires one slow shot along it. Step out of the lane and it misses. Teaches dodging, and gives Miyako's dash, Arda's dive and his deflection something to do.
  - **Turret** (army helmet, `DummyShooter` only): the same shooter without legs, shooting more often. Not its own kind in code: just a prefab with different numbers.
  - **Brawler** (red headband, `DummyBrawler`): walks after the nearest player it can see at 3.2 (slower than every agent, so it can be kited), never farther than its leash from home. Within reach it punches straight away, with no wind-up: damage and knockback to every player in front of it, not through walls (it first had a wind-up wedge, which made it feel like a second charger). Hitting it staggers it. Practice for spacing and close-range trades.
  - **Charger** (horned helmet, `DummyCharger`): when a player it can see comes near, it plants its feet, shows an orange lane, then rushes along it and stops on the first player it hits. A charge that ends in a wall dazes it (stunned 1.5 s): bait it into one. Only a stun, pull or push stops it mid-charge. Between charges it walks back home and never starts a charge farther than its leash.
- **Sounds:** kept quiet on purpose, and no beeps: the lanes are the warning. The brawler sounds like a quieter McGregor jab (a whoosh, and a thump only when it lands); the charger has a soft dash and a thump when it hits a wall; the shooter a quiet whoosh.
- **Shots** (`DummyShooter`, built like Gölge's fireballs; a quiet whoosh when fired): one launch message, every machine draws the flight, the server decides hits. They bounce off the center mirror, stop at walls and mountains, pass through other dummies and hurt players (and Gölge's other half) only. Arda's driver knocks them back; then they hurt anyone but him. Damage from a dummy has no attacker, so a death shows as "DIED" in the kill feed.
- **Sight:** shooters and the charger only pick a living player with no wall in between who is not hidden in a bush.
- **Placement** (`PlaygroundBuilder.DummySpots`): one of each, spread out. The four that attack stand on the diagonals, 6.7 out on each axis (about 10 from every spawn, out of their reach): brawler northeast, charger northwest, walking shooter southwest, turret southeast. The two harmless ones stand on the axes, 10.5 out: the still dummy west (by the first spawn), the strafer east.
- First tried with tints per kind; replaced by hats, which read better and keep the dummies' own colors.
- **Rebuilding:** `Overpowered > Rebuild Dummies Only` remakes the six dummy prefabs and re-places them in the scene without rebuilding the rest of it. The full build does the same. Hand-tuned prefab numbers are kept either way.
- **Numbers** (code defaults; tune them on the prefabs):

| | Value |
|---|---|
| Strafer | speed 2.6, patch radius 3, pauses 0.15 to 0.7 s, turns early 0.6 times a second, staggers 0.25 s when hit |
| Shooter | walks at 1.8 in a patch of radius 2; range 6.5, a shot every 1.8 s, lane shows 0.55 s, 10 damage, shot speed 7, flies 9, radius 0.2 |
| Turret | as the shooter but does not walk, range 7, a shot every 1.1 s |
| Brawler | sight 6, leash 6, speed 3.2, reach 1.4, arc 110, 8 damage, 0.8 s between punches, staggers 0.3 s when hit |
| Charger | sight 6, leash 4, lane shows 0.7 s, speed 13 for up to 5.5, 18 damage, rests 1 s after, dazed 1.5 s by a wall, 1.5 s before the next, walks home at 2.2, mass 3 |

- **Verified in the Editor as host (McGregor):** the strafers and the walking shooter moved around their patches; the turret hit a player standing still for 10 at about every 1.1 s, and the lane and the shot drew as intended; the charger hit for 18 and stopped on the player; baited into the west border wall, it stopped there stunned and then walked home; the crescent wall in front of a fountain blocked the charger's sight; the brawler punched a player standing next to it for 8 about every 0.8 s. No errors.
- Ranges were shortened after the first look (shooter 9 to 6.5, turret 10 to 7, shots fly 9 instead of 12): they reached too far. The charger's run went from 9 to 5.5 (sight 7 to 6) for the same reason.
- **Not tested:** a client (smoothness over `-lag`), real mouse and keyboard, Arda knocking a dummy shot back, a match start removing the new dummies (same code path as before), and how the numbers feel.
- **Decided:** dummies shoot players only (their shots pass through other dummies), and a dead dummy comes back as the same kind in the same place.
- **Watch in playtests:** whether 10 per shot is too much when you are trying to practice on something else, whether the turret inside the pillars makes the middle annoying, and whether the charger's lane is long enough to read.
- **Later, not planned:** a wave mode (more dummies each wave, best time saved), small challenges ("kill 5 strafers in 30 s"), and real bots that play agents (see Future goals).

**M15: Ada, the eighth agent** (first version built on branch `m15-ada`). A girl with black hair, black eyes and a red dress who throws tennis balls and fights with her dogs. Ranged, health 165, speed 5.5 (like the other ranged agents). Build it on its own branch, `m15-ada`, as with Gölge.
- **Done when:** Ada can be picked, all her skills work in a networked match (host and a client over `-lag` and `-loss`), her dogs fight on their own and follow her balls, riding into the big labrador feels instant to the player doing it, and she has art, sounds, a stats panel and a picker entry.
- **Steps:**
  - 15.1 Spec: confirm the numbers below (all first guesses).
  - 15.2 Art and sounds: Ada (idle and running), the tennis ball (and its red look before exploding), the brown toy poodle, the white and yellow labrador (small as a mount, big for the Special), the skill icons, and her sounds. First versions drawn in code like Gölge's; the user may replace them with Aseprite or PixelLab art.
  - 15.3 Primary: the tennis ball (the roll, wall bounces, the explosion).
  - 15.4 Passive: the mount.
  - 15.5 Secondary: the poodles, their brain (stay, chase, follow the ball) and her channel.
  - 15.6 Special: the big labrador (the drop, its brain, riding into it and coming back out).
  - 15.7 Stats panel (Tab), HUD panel and the agent picker entry.
  - 15.8 Playtest with real players, then tune.
- **Primary: tennis ball** (left click). Rolled toward the cursor along the floor, slowing down, and stops at the cursor. No hops (they were dropped: in top-down play a ball that hops over some players and not others is hard to read). It bounces off walls and the center mirror, and **every bounce adds to its range**, so a bank shot rolls past where it would have stopped. When it stops it turns red, then explodes for area damage. If it touches anyone before that, it explodes at once. Several balls can be out at the same time.
- **Passive: the mount.** Standing still for 3 s (not moving; throwing is fine) brings her labrador, a white and yellow lab, and she rides it: faster movement, and she can still use all her skills. The first hit of any kind (any damage, a burn tick or splash included) is taken by the dog instead of her, and the dog leaves. After that, standing still for 3 s brings it back.
- **Secondary: poodles** (hold right click). She stands still and calls brown toy poodles, one at a time on a loop, until she lets go or the hold runs out. While holding she takes less damage but cannot move or do anything else. Letting go early cancels it. The cooldown starts when the hold ends. Holding it does not take her off her mount.
  - **The poodles** are bodies the server runs, like the training dummies, so every ability can hit them. They stay until killed. Each one stays where it is, until an enemy comes in range: then it runs at them and keeps following and biting as long as they stay close. If the enemy gets away, the poodle stays where it lost them.
  - **Following the ball:** when she throws a ball, every poodle that is not fighting runs after it and stays where it exploded. With several balls out, they follow the latest one. An enemy in range always comes first. This is her tool for getting poodles that are already out near an enemy.
  - Her own explosions do not hurt her poodles.
- **Special: the big labrador** (Space). The labrador drops from the sky onto the cursor: area damage where it lands, and everyone in range is thrown up (stunned for a moment), like the gorilla's leap. Then it stays as a big, tanky dog that follows enemies and bites them until it dies or its time runs out. Left alone it only follows and bites; it never leaps. With no enemy near, it runs after her latest ball like the poodles. If she is riding her mount when she presses Special, the mount goes away.
  - **Riding into it:** while it is alive and she is close to it, pressing Special again puts her inside it: she disappears from the map and cannot be hit, and the player controls the labrador. Left click bites: the dog holds a short crouch, then lunges forward with its jaws wide and snaps shut, hurting everyone in the wedge in front of it (no slow). Right click leaps, like the tiger's pounce. When it dies or its time runs out she comes back out where it was, with the health she had before going in.
  - The cooldown starts when the labrador is gone. Coming out also restarts the 3 s wait for her mount.
- **Numbers** (first guesses, to be tuned in play):

| | Value |
|---|---|
| Ada | health 165, speed 5.5 |
| Tennis ball | rolls to the cursor up to 8, slowing to a stop; each wall bounce adds 2 more (at most 4 bounces); red for 0.5 s after it stops, then explodes for 15 in radius 1.5; a throw every 0.8 s |
| Mount | she starts every match and every life on it; after that it comes back after standing still 3 s; x1.4 speed, takes one hit of anything then leaves |
| Poodles | the first 0.6 s into the hold, then one every 0.6 s; a full hold (2.4 s) calls 4 and ends on the last; at most 4 at once, named M, A, R and S on their collars (the oldest goes when a fifth comes, and the new one takes its letter); 25 health, bite 5, range to start a chase about 4; she takes 50% less damage while holding |
| Poodle call cooldown | 8 s, from when the call ends; none if she let go before the first poodle came |
| Big labrador | drops on the cursor up to 7 away (0.6 s fall), landing damage 25 and a throw-up (0.8 s) in radius 2, 1.8x size, 250 health, 12 s, bites for 14 while she is not inside; she rides in from up to 2.5 away; cooldown 30 s from when it is gone |
| Bite (inside it) | wedge 80 degrees in front, reach 2, 22 damage to everyone in it, no slow, 0.18 s crouch first, lunges 1.1 forward, every 0.7 s |
| Leap (inside it) | up to 6 away over 0.7 s (a high hop), 22 damage in radius 1.8, every 4 s |

- **How it was built** (scripts in `Scripts/Agents/Ada/`; `Overpowered > Build Ada Only` builds her, her dogs, her picker entry and adds them to the agent list without rebuilding the scene):
  - A ball that has bounced off the center mirror keeps its shooter like every other shot the mirror sends back, so from then on it can hurt Ada too (touching her, or her standing in the blast). Her dogs are never hurt, and a ball that only bounced off walls still never hurts her.
  - `AdaBalls` (Primary): the whole route is worked out at launch (straight legs, reflected off every wall and the mirror, +2 range per bounce), so every machine draws it from one message; the ball slows evenly to a stop, blinks red, then explodes. The server checks touches along the route and decides hits.
  - `AdaMount` (passive): her own machine counts the 3 s standing still; a new `Health.BlockHit` hook lets the server hand the first hit to the dog. `AdaLab` draws the dog under her.
  - `AdaDog`: one server-run brain for the poodles and the big labrador (wait, chase and bite, follow the latest ball and settle where it went off; both follow balls). Damage it does counts as hers; her attacks pass her dogs by; dummies can hit them.
  - `AdaPoodles` (Secondary): the hold, the channel (frozen, half damage) and the spawning.
  - `AdaLab` (Special): the drop, the big dog, and riding in like McGregor's forms: she takes the dog's look, size, health and remaining time, left click licks and right click leaps; `SpareLethal` brings her out with her saved health. The skill icons switch to the lick and the leap while she is inside.
  - The mount does not come while the big labrador is out (it is the same dog).
  - Art (`Docs/Tools/ada_dogs.py`, drawn in code): Ada redrawn (a black bob with bangs and a shine, a red bow, a red dress with a white collar and frills), her calling frames (a whistle and a wave), and both dogs with idle (tail wag, breathing, the lab panting), walk and bite frames; the poodle has a big curly head lighter than its body. The ridden lab licks with the bite frames.
  - The big labrador is drawn at 48x30 pixels (not the small mount scaled up) and shown at full size: a trot walk (the diagonal leg pairs alternate and lift), a collar with a gold tag, a floppy ear, shading. Its lick is a crouch, the mouth open for as long as the tongue is out, then a settle.
  - The poodles' collar letters are their own sprites (`Art/Ada/Tags`, drawn at 40 pixels per unit with a 5x7 letter, a ring, a shine) hung on a child object from the collar of whichever frame is showing; a generated table (`AdaDogAnchors.cs`, written by `ada_dogs.py`) says where each frame's collar is, so the tag follows the gallop and the bite, and the letter never mirrors.
  - The bite coils first: the dog holds its crouch pose for 0.18 s (`lickWindup`, no squash), and only then does the hit land, so it can't be spammed instantly; the lunge is a real 1.1 unit slide forward (`lickLunge`) and she stays there.
  - The lick is a bite (no tongue): the dog crouches, lunges at the aim with its jaws wide open (teeth showing), then snaps shut; a chomp burst and dust where it lands, a chomp and a woof. The hit is an 80 degree wedge.
  - The leap (inside the big labrador) is animated like McGregor's gorilla leap: legs stretched out in the air, a high hop that rises for most of the flight, hangs, then slams down; the body stretches going up and squashes into a crouch on landing; a shadow grows where it will land; dust kicks up at take-off and flies out on landing; a woof, a thud and a screen shake.
  - Riding the mount she holds her lower idle frame (the dress covers her shoes) and bobs with the dog's stride; the dog does the running.
  - The dogs run with a gallop (stretched, landing, gathered). Movement for the animations is "moved in the last 0.12 s", since physics moves bodies less often than frames are drawn.
  - The poodle call shows her calling animation, music notes beside her and a charge bar over her head (a tick where each poodle comes); her ball is hidden meanwhile.
  - Sounds (`Docs/Tools/ada_sounds.py`, synthesized): her whistle, a poodle yip, a lab woof, a bite chomp, a lick slurp, the big lab's falling whistle and landing thud, and a poof when she comes out. The mount woofs when it comes and yelps when it takes the hit.
- **Decide:**
  - Do the poodles and the big labrador count for kill rewards (Arda's dive, McGregor's gorilla) when they are killed? (Kills by her dogs already count as hers.)
  - Is the ball exploding on touch right, or should it only explode when it stops? (Built: on touch.)
- **Tested** (Editor, solo host, driven by script): a ball bounces off the outer wall with the extra range and blows up early on touching a dummy; standing still brings the mount and it takes a 20 damage hit whole; while calling she takes half damage, five poodles come, wait, then chase and bite a dummy in range; the big lab lands, bites, and she rides in (250/250 health), bites (since changed to 22 damage, no slow), leaps 5, and on a killing blow comes out with her 155/165. **Not tested:** a client, real mouse play, sounds.
- **Watch in playtests:** five poodles plus the big labrador could crowd the screen and the server; a mount that comes back every time she stands still 3 s might make her too hard to poke; the poodle channel locks her in place, so she should feel exposed while calling them.

**Map 1: the Kaaba (built, the only map).** Themed on a place tied to Memo. A round courtyard.
- **Shape and look.** A circle of radius 19 (`Arena`, with a radius), walled by a ring of 64 border pieces that never break. Warm sandstone: pale marble slab floor (`KaabaFloor.png`) cut to a circle, umber stone block walls (`KaabaWall.png`). Marx's tile grid, Memo's mountain, Mr. Monopoly's bag landing and Arda's dive follow the circle. Spawn points are on the four compass points, 14 from the middle.
- **The center** (`CenterMirror`): a black 4 by 4 block with a gold edge. It is not a wall block, so nothing breaks it. It is a mirror: **cards, bubbles, verses and fireballs bounce off it** and keep their shooter, so a bounced shot can hurt whoever fired it (unlike Arda's deflection, which changes sides). Melee (Marx, Arda) does not bounce. Verses and bubbles work out their whole route when launched (`ProjectilePath`: straight legs, a reflection at the block, up to 4 bounces, the rest of the range kept), so every machine draws the same bounce and nothing extra is sent; cards bounce in physics on each machine, as they already flew. A card that comes back to its thrower hurts them but does not triple. A small flash and a ping show each bounce.
- **Four fountains** (`ZamzamWells`) against the border wall, at the corners of the square whose corners touch the rim (45 degrees, 18 from the middle). Each is pixel art in the game's style (dark outline, cream stone basin, blue water, a spout set into the wall and a stream running down the wall into it; two stream frames flicker while it is ready). Standing within 1.5 heals **60** (raised from 40 after the 30% health raise; only if hurt, the nearest hurt player), then that fountain rests **20 s** for everyone (server-owned, so late joiners see it): the stream stops and the basin is empty (dry stone), then a little water returns at 30% of the rest and it is full again at 65%, with the stream back when it is ready. A new match makes every fountain ready. Nothing can be built on one, and a mountain cannot land on one or on the center.
- **Breakable walls** (3 hammer hits each, like all inner walls): eight single pillars around the middle (radius 7.5, wide gaps, so the center stays open) and a stepped zigzag arc of 13 blocks, one thick, about 5 in front of each fountain and facing the middle, with open ends so it can be walked around.
- Numbers are first guesses, not playtested: heal 60, cooldown 20 s, use radius 1.5, radius 19.
- Verified in the Editor as host with Memo, Mr. Monopoly and Miyako (the bounces on the first, smaller version of the map; the heal again on this one): a fountain healed 70 to 110; a verse fired at the center came back and hit Memo for 5; a $5 card came back for 10 and the bag stayed at 10 cards (no tripling); a bubble came back and popped on Miyako for 9. The bigger layout was only looked at, not re-run. Not tested: Marx on this map, Arda's dive near the center, a client over `-lag` and `-loss`, and the feel of the fountains and the bigger size.
- Ideas for later, not planned: a counterclockwise current around the center, a fast strip across the map, a low wall that blocks projectiles but not movement, minarets for ambush cover.
- Decide: whether a fountain needs a cap so one player cannot camp it, and whether 19 is the right size for the player counts we play.

---

## 7. Future goals

Things we know we want but are not scheduled. None of them block playing with friends.

**Online play**
- **Relay** (now part of M12). Lets friends join without port forwarding or a VPN. Uses Unity Relay, which needs a linked Unity Cloud project and a join code instead of a typed IP. Until then, play over the same network, a VPN such as Tailscale, or forward UDP 7777 on the host's router.
- **Client prediction and reconciliation.** Today everything except movement waits for the server, so a client sees its own throw, bubble or special after the round trip. Goal: the owner's machine shows its own actions immediately and corrects itself if the server disagrees.
  - Mr. Monopoly: show your own thrown card at once and reconcile its id and hit result.
  - Miyako: show your own bubble at once and reconcile it. The dash already follows the server's route, so decide whether to start the owner's flight early.
  - Also covers known gaps: a recalled card that lands mid-flight can differ slightly per machine, and the old `Time.time` cooldowns are per machine.
  - Do it after playtests with real ping show how much it hurts, measured with `-lag` and `-loss`.
- Windows and Linux builds, a signed and notarized Mac app (so friends do not have to right-click to open it), and a dedicated server so the host is not a player.

**Game modes.** Today there is one mode: free-for-all, last player alive wins. Teams and objective modes (capture points, escort) are wanted later, after map design (M8), since walls and layouts decide how they play.
- Teams need a team field on every player, and everything that targets "enemies" must respect it: Marx's explosion, burn, pull and push, Mr. Monopoly's cards and bomb, Miyako's bubbles, Arda's swing and deflection, Memo's believers and mountain. One change across all five agents.
- Marx fits team play best: allies could use his tracks to rotate and escape, share his bushes as ambush spots, and use the walls and mountains his hammer breaks. In free-for-all those same tools also help his enemies.
- Decide: whether the Special spares allies, friendly fire, team size, and how a round is won in each mode.

**Bots that play agents.** After M14: bots that pick an agent and use its real kit, so one player can play a whole match. Every skill reads the mouse and keyboard directly today (28 scripts), so this first needs an input layer: one source of move, aim and skill presses that skills read, backed by the devices for a player and by a bot brain for a bot. Then the brain (pick a target, keep the right range for the agent, dodge shots, use the Special) and letting `MatchManager` count bots as players.

**More agents.** Memo was M9, Arda was M10, Marx was M11. McGregor is agent 6 (below). Gölge, agent 7, is milestone M13; Ada, agent 8, is M15 (under Planned, built on its branch).

**McGregor (built, first version; a real person: rename before any public release).** A brawler who throws a dolly and swaps places with the wreckage, and whose tattoos come alive (tiger, then gorilla). Health 185, speed 5.5.
- **Primary: punches.** Hold to punch every 0.28 s: jab, jab, cross. Jabs do 8, the cross does 14 and knocks back 1.5; a pause over 0.9 s starts the combo again. Reach 1.3, arc 80, no wall check (short on purpose).
- **Passive: the gloves.** After 5 punches that hit he puts on red MMA gloves: x1.5 punch damage (jab 12, cross 21). 4 s without a punch that hits and they come off; the count toward them resets after the same pause.
- **Secondary: the dolly.** Right click lobs it to the cursor, over walls, up to 8 away (0.6 s in the air, with a shadow). Where it lands: 20 damage in radius 1.6 and knockback 1.5, then wreckage for 5 s, placed where he can stand. Right click while the wreckage is there: he and the wreckage change places in smoke (a true swap, so he can swap back), every 2 s. Cooldown 15 s from the throw (tuned by hand from 6 s, 0.8 s, 10 s).
- **Verified on a host with dummies:** the combo (8, 8, 14, 8, 8, then a gloved 21), the gloves after the 5th hit, the throw (20 damage, wreckage), and the swap both ways. **Not tested:** a second player, a client over lag, real input, the swap smoke seen in motion.
- **Special: the tattoos (Space).** He becomes the **tiger** for 8 s: x1.35 speed, claw swipes 11, 11, 15 (reach 1.4, arc 120, every 0.22 s). Right click pounces up to 6 (0.35 s): 22 damage all around where it lands (radius 1.8), cooldown 4 s. A **kill** as the tiger (players and training dummies) unlocks the **gorilla**: press Special again before the tiger runs out to become it. If the tiger ends first the chance is gone and the cooldown starts. The gorilla, 8 s: 1.3x size, x0.85 speed, takes 30% less damage, punches 25, 25 (knockback 1.5, reach 1.7, arc 120, every 0.5 s), then a two-fist ground slam: 40 to everyone within 1.6 of where it lands, pushed away and thrown up 0.5 s. Heavy effects on every hit (thump, dust, shockwave, shake for everyone near; the slam cracks the floor). Each kill as the gorilla starts his 8 s over. Right click leaps up to 6 (0.55 s): 15 damage and everyone in radius 2.2 is thrown up (stunned 0.8 s), cooldown 6 s. Both leaps fly over walls and land on the nearest spot he fits. Becoming the tiger or the gorilla starts the new form with its primary and its leap ready, even if they were on cooldown. The dolly is off while he is an animal (any wreckage stays). Cooldown 30 s from when he is McGregor again.
- **The 5-hit passive in each form:** gloves (McGregor), silver claws (tiger), gold fists (gorilla). Changing form starts it over.
- **Verified on a host with dummies:** tiger form, the pounce (22), banking (forced), the gorilla (x0.7 damage taken), the leap (15 and a launch with the hop). **Not tested:** a real kill banking the gorilla in play, a client over lag, real input.

**Tried and dropped: Hasbullah** (a grappler whose size followed his max health: bite, charged lunge onto a back to drain, a shrink, a jump into a giant form). Built and removed in full: it was not fun to play (long waits between lunges, a special that was weak without a drain first) and the shrink felt out of theme. If a grappler comes back, start from a grab or throw, not a shrink.

**Not planned for now:** protection against cheating (each player controls their own movement).

---

## 8. Risks and open questions

- **Unbounded duplication:** ground cards can grow without limit. Decision: no cap, ever. Optimize replication instead (a delta-updating network list, watched in playtests).
- **Recall desync:** the owner keeps moving while cards fly, so client animation differs slightly from the server. Acceptable, since only the server's hits and arrivals count.
- **Throw and bubble latency:** without prediction a client's own action lags by the round trip. See client prediction under Future goals.
- **Storm plus dash:** the intended strongest combo must stay beatable. Playtested and felt fine.
- **Owner-authoritative movement** allows cheating by a modified client. Accepted for friend playtests, and to be revisited before any public release.
- **Open design items:** match size and length, map pickups, and how Specials charge.
- **Version risk:** NGO 2.14.0 on Unity 6.6 is new. APIs we rely on were confirmed in M3.
