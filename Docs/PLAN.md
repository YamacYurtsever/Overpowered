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
| M7 Miley and character select | Done |
| M8 Map design | Future |
| M9 Memo (third agent) | Done |
| M10 Arda (fourth agent, first melee) | Done |
| M11 Marx (fifth agent, builds the map) | Designed, not built |

---

## 3. Technical decisions

- **Netcode:** NGO, server-authoritative, host-client over direct IP (UDP port 7777). Playing alone is hosting alone.
- **Movement:** owner-authoritative. Each client moves its own player and everyone else sees an interpolated copy. It feels instant and needs no prediction code, but a modified client could cheat. That is accepted for now.
- **Events, not objects:** cards, bubbles, thrown bags and bills are never one NetworkObject each. The server sends a small event (origin, direction, start time, owner) and every machine simulates the flight locally. The server alone decides hits.
- **Server owns the state that matters:** health, damage, stun, slow, bag contents, ground cards, hits and match state.
- **Agents are data:** `Resources/Agents` holds each agent's prefab, art, icons, skill text and stats, written by the scene builder. Each skill is a component on the prefab. Shared status effects: stun, slow, untargetable, and immunity to one attacker (Memo's believers).
- **Scene and prefabs are generated:** the menu item `Overpowered > Build M1 Playground` rebuilds everything. It cannot run in Play mode.
- **Test options (development builds and the Editor):** `-host`, `-join <ip>`, `-name <name>`, `-agent <id>` (monopoly, miley, memo, arda), `-port <port>`, `-lag <ms>`, `-loss <percent>`, `-netlog` (prints what each machine sees every 2 seconds).

---

## 4. How a match works

**States:** Lobby, Countdown (3 s), Playing, Ended. The host presses Enter to start or restart.

**Rules**
- A match needs 2 or more players. The last player alive wins. There is no shrinking zone.
- In the lobby you can move, fight dummies and respawn. Hosting alone and not pressing Enter is solo practice. Dummies vanish when a match starts.
- Someone who joins mid-round watches and plays the next round. Players who die stay dead and can watch others (click to switch).
- Names are unique (a number is added to a duplicate). Esc leaves to the menu.
- Players have their agent's health (Mr. Monopoly 150, Miley 120, Memo 130, Arda 140). Dummies have 100.

**Choosing an agent:** on the start screen, or with **C** in the lobby or after a match. The picker shows a card per agent with an animated portrait, stats and the three skills. Changing agent in the lobby swaps your character and keeps your name, color and position.

**Colors and outlines:** each player gets a color (8 in the palette, the lowest free one). It outlines their character, held item, thrown objects and bubbles, and colors their name in the kill feed. The host decides for everyone whether outlines show (start screen switch, or **O** in game).

**Ownership:** cards belong to the player who threw them (including the duplicate from a hit). Only the owner can pick a card up or recall it. A dead or departed player's cards are removed 3 seconds later.

**HUD and audio:** alive count, countdown and winner text, an agent panel in the bottom-left, a kill feed, and the skill bar with cooldowns. **Tab** toggles a stats panel with your agent's base numbers (damage, range, cooldowns, slow, and for Mr. Monopoly the blast at your current money), read live from the skills. 26 sounds and 4 music loops (menu, lobby, fight with drums at 3 or fewer alive). Sound and music sliders are on the start screen and **M** mutes.

---

## 5. Agents

Three skills each: Primary (left click), Secondary (right click), Special (space).

### Mr. Monopoly (health 150, speed 5)

**Weapon:** the bag.

**Passive: the bag**
- Starts with 10 cards: 2× each of $5, $10, $15, $20, $25. Damage is proportional to a card's value: throw `value × 2`, recall `value × 0.5`.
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
- He is bagless afterward: he can move but not throw, recall or pick up cards. The empty bag returns after 6 seconds or when he walks over it, with its **best cards, at most as many as he started with** (10 today: the starter set's cards per value × values, so it follows the starter set). Cards above that are spent in the blast and gone; the blast itself still uses all the money. A bag with fewer cards comes back unchanged, so the bomb can never make cards. The returned cards are ordered ascending, like a fresh bag. That bagless time is the Special's cooldown.
- At $500 or more the bag glows gold, with a small screen shake as it crosses the threshold.

### Miley (health 120, speed 5.5)

Faster and more fragile than Mr. Monopoly, with blonde hair, a pink top and a bubble wand. Her bubbles are her range.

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
| Bubble | every 0.28 s, starts at 14 units/s and slows (range about 4.4), radius 0.32, 9 damage, lives 3.5 s |
| Slow | 55% speed for 1.5 s |
| Bubble dash | 6 s cooldown after landing, 20 units/s, untargetable from start to 0.25 s after the end, 6 damage to each enemy flown through (once per dash), each bubble reached bursts for 10 damage within 1 unit |
| Bubble storm | 12 s cooldown, 20 bubbles in a ring at 7 to 17 units/s, live 5 to 5.6 s |

### Memo (health 130, speed 5.5)

Weapon: the Qur'an. A faceless figure in a white turban and robe, with a soft light where the face would be. His kit disarms one enemy at a time, hides him, and reshapes the arena for a while.

**Primary: verses (hold)**
- A small fan of verses toward the mouse. They fly straight at a fixed speed and stop at walls.
- A player hit 9 times within 6 seconds becomes a **believer**: for 4 seconds they cannot damage Memo (nor stun or slow him). Everyone else can still hurt him, and the believer can still hurt everyone else. Dummies are hurt but never become believers.
- Everyone sees it build: a halo of 9 pieces over the target's head lights one piece per hit, and goes dark if 6 seconds pass without one. When the last piece lights, it closes into a full ring with a flash and glows until the 4 seconds are up. Hits on someone already believing do not count toward the next time.

**Secondary: vanish**
- Invisible for 2 seconds: enemies cannot see him at all (sprite, book, outline and health bar are hidden on their machines). He sees himself faded.
- Attacking (a verse or the mountain) or taking damage ends it. Hiding is done on each enemy's machine, so a modified client could still see him. Accepted.

**Special: the mountain**
- Comes down at the cursor (range 8) after 0.6 s. Where it lands it does area damage and pushes everyone out of it, then stands as a solid obstacle for 8 seconds.
- While standing it blocks everyone's movement and enemy projectiles: cards land on it, bubbles and other Memos' verses pop on it.
- His own verses do not stop at it: a verse that reaches it comes out of the far side **doubled**, with its **range reset**. A verse that has just come out ignores that mountain, so one that only grazed it cannot fall back in. This happens every time (several mountains in a row multiply them), up to 4 doublings per verse.

**Numbers**

| | Value |
|---|---|
| Verses | 3 per shot, a 7° spread, every 0.5 s, 13 units/s, range 8, 5 damage each |
| Believer | 9 hits within 6 s (three full shots), then 4 s of immunity from that player |
| Vanish | 2 s, 8 s cooldown, ends on attacking or taking damage |
| Mountain | range 8, falls in 0.6 s, 40 damage at the center falling to 50% at the edge (radius 2.5), solid radius 1.1, stands 8 s, 25 s cooldown |
| Through the mountain | 2 come out for each that goes in, 9° apart, full range again, up to 4 doublings |

### Arda (health 140, speed 5.5)

The first melee agent: a golfer who hits fast up close, hides underwater and comes back as a shark, and can swap his club for a huge driver.

**Primary: golf swing (hold)**
- Fast swings in an arc toward the mouse. Melee: the server checks who is in the arc the moment he swings, and hits each of them once.
- **Deflects projectiles.** Cards, bubbles and verses in the arc fly off along the swing and become his: they can hit the player who shot them, and they keep their original damage. A deflected bubble still slows; a deflected card does not multiply, and where it lands it is still its thrower's card; a deflected verse makes no believers.
- No wall check (it is not a projectile), so the reach stays short enough not to hit or deflect anything on the far side of a wall or a mountain.

**Secondary: scuba dive**
- He puts on a scuba mask and dives: untargetable but visible to everyone, drawn darker, lying flat and swimming head first toward the pointer, in a pool that turns with him. He does not walk under water: he keeps swimming toward the cursor until he comes up, speeding up the longer he stays down (120% of his speed rising to 220%). He swims through walls, mountains and players (but stays in the arena), and comes up in the nearest open spot. He cannot attack while under.
- Right click again comes up early; otherwise he comes up when the time runs out, as a **shark** that bites everyone around him. Dying under water ends the dive with no bite. The cooldown starts when he comes up.

**Special: the driver**
- For a while his club becomes a thick driver: bigger swings that hit much harder.
- While it is out, **holding Primary** past the first swing spins him in place, hitting everyone around him each turn and deflecting projectiles outward, at 70% speed. Letting go, a stun, a dive or the driver running out ends the spin.

**Numbers**

| | Value |
|---|---|
| Golf swing | every 0.35 s, a 100° arc, reach 1.6, 9 damage |
| Dive | up to 2.5 s, swims after the cursor at 120% speed rising to 220%, 9 s cooldown from when he comes up |
| Shark bite | 25 damage within 1.5 |
| Driver | 7 s, 22 s cooldown, a 140° arc, reach 2.6, 20 damage per swing |
| Driver spin | a turn every 0.4 s, 12 damage to everyone within 2.6, 70% speed |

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
| **M9 Memo** | Third agent: verses and believers, vanish, the mountain, his art and four sounds, a `-port` test option |
| **M7 Miley** | Agent framework, character select, Miley's art, bubbles, dash, storm and slow (below) |

**M3 steps** (all done): 3.0 NetworkManager and Host / Join spike, 3.1 ownership and per-player wiring, 3.2 server-authoritative health, 3.3 bag state and Primary, 3.4 ground cards as a replicated list, 3.5 recall, 3.6 Special, 3.7 robustness (reconnect, a player leaving, late join with cards on the floor).
Verified with the Editor as host and a Mac build as client, including at 120 ms lag and 5% loss, a late join with 40 floor cards, and a reconnect. Remote play with real mouse input on the client was not tested by me.

**M7 steps** (done): 7.0 agent framework (agents as data, the pick travels with the connection request, the skill bar, HUD panel and match reset come from the agent), character select, 7.2 art, 7.3 bubbles, 7.4 dash, 7.5 storm.
Verified with the Editor as host (Miley) and the Mac app as client (Mr. Monopoly): six bubbles took the client from 150 to 96, Storm made 20 bubbles, the dash popped all of them and a 50-damage hit during it did nothing, an agent swap kept name, color and place, and both machines heard the same sounds with no errors. The slow on bubble hits compiles but was not run.

**Skill bar:** a slot is dark not only while cooling down but whenever the skill cannot be used: Mr. Monopoly's recall with no cards out, his throw with an empty bag or no bag, his Special without the bag or money, Miley's dash with no bubbles, and every slot while stunned or dead.

**M9 steps** (done): spec, art, verses and believers, vanish, the mountain and pass-through.
Verified with the Editor as host (Memo) and the Mac app as client (Mr. Monopoly): 5 verse hits made the client a believer (the halo showed, its hits on Memo did nothing, another attacker's did, and after 4 s its hits counted again), the client drew none of Memo's sprites while he was invisible and a shot ended it, the mountain hit the client for 40 and pushed it out, and a shot of 3 verses through his mountain made 9. No errors on either machine. Not tested by hand: how it all feels, and Memo against Memo.

**M10 steps** (done): art, swing and deflection (bubbles, verses and cards can now change sides), dive and shark, driver and spin.
Verified with the Editor as host (Arda) and the Mac app as client: a swing hit for 9 and missed behind him; a bubble, a verse and a card each knocked back into their own thrower (9, 5 and 10 damage); diving blocked a 30-damage hit and his own swing; the shark bit for 25; the driver swing hit for 20; the spin kept hitting and a stun ended it. No errors on either machine. Not tested by hand: how he feels with a real mouse, Arda against Arda, and deflecting a projectile that another Arda already deflected.

### Playtest and tuning (done)
M5 and 7.6 were closed after playtesting: the kit and Miley feel good with real players, so the numbers in section 5 are the current ones. No tuning pass was needed beyond the 150 health bump. The Tab stats panel shows the current base values in game. If later playtests show problems, the knobs are `BagScaling`, damage per dollar, cooldowns, the `BagRecall` and `BagSpecial` settings, and Miley's numbers on her skill components (all listed in the Tab panel).
- Still worth watching: the speed trick of throwing the bag ahead (add a short slow after pickup if it is too strong), snowballing from tripling plus uncapped money, Storm plus dash from full health, and the slow when many bubbles hit.
- Throw lag over real ping is the one known weakness. See client prediction under Future goals.

### Planned

**M8: Map design.** The arena is still the M1 test room: one rectangle with two walls. Give matches real places to fight in. Done when there are at least two maps that play differently, the host can pick one, and both agents work on them.
- 8.1 A map format (a script or a Tilemap) with spawn points and bounds as data.
- 8.2 Two or three maps.
- 8.3 A map choice for the host in the lobby.
- 8.4 Playtest both agents on each map.
- Decide: size per player count (the room is 30 by 20 units), cover that blocks cards and bubbles, chokepoints and open areas, fair spawn points, a look per map, and whether maps have hazards or pickups.
- Watch: Miley's dash flies over walls and her bubbles stop at them, and Mr. Monopoly's cards land at walls, so wall layout changes both kits.

**M11: Marx (the fifth agent).** Weapon: a sickle and a hammer (orak ve çekiç). The first agent who builds the map: crop fields to hide in and train tracks to travel on, which everyone can use, until his Special sets the fields on fire and blows up the tracks. Done when he plays over the network as well as the other four, his tiles are seen the same on every machine (late joiners included), and he shows in the picker and the Tab panel.

*The idea.* Everything he builds is shared but dangerous. Enemies can use his tracks to travel and his fields to hide, but they are at risk whenever his Special is ready: the tracks explode in one burst, and the fields burn for a while, damaging anyone in them over time. With the sickle's pull he drags enemies back into his burning fields; with the hammer's push he knocks them into them.

*Passive: momentum.*
- Each hit gives him a stack of momentum; each stack makes him attack faster, up to a cap.
- Momentum fades when he stops hitting: after a short pause without a hit, he loses a stack at a time.

*Primary: sickle and hammer (hold).*
- His attacks alternate between the two, so every pull is followed by a push. The weapon in his hand shows which one comes next.
- **Sickle:** a melee arc that damages and pulls the enemies it hits toward him (to just in front of him).
- **Hammer:** a melee arc that damages and knocks the enemies it hits away from him.
- Both are melee and checked on the server the moment he swings, like Arda's swing. They do not deflect projectiles (that stays Arda's thing).

*Secondary: tiles (hold).*
- The arena gets a grid of 1 by 1 cells. Holding Secondary lays a tile on each new cell he walks onto: a **crop field** if his next attack is the sickle, a **train track** if it is the hammer. To lay the other kind, he attacks once, even at nothing.
- A cell that already has a tile is skipped: tiles never replace each other. Tiles cannot go inside walls or on a standing mountain. **No limit on tiles**, and they do not expire.
- **Crop fields work like bushes.** Touching field tiles form one bush. Players inside a bush cannot be seen from outside (sprite, held item, outline, health bar and halo are hidden), Marx and his enemies alike, but everyone inside the same bush sees each other. Projectiles and swings stay visible, so attacking from a bush gives away roughly where you are.
- **Train tracks.** A track connects to tracks in the four cells next to it (not diagonally) and draws itself as a straight, a corner, a junction (T or cross) or an end. **No loops:** a track tile that would close a loop is not placed, so every line has ends.
- **Riding.** You board only at the ends of a line: stepping onto an end piece from off the tracks makes a cart appear under you and carries you along the line to another end. At a junction it turns toward your cursor. Anyone can ride, enemies included. The middle of a line is plain ground that anyone can walk across. A hit knocks the rider off where they are; riders cannot use abilities. A cart that reaches a gap (a crushed track, a mountain) stops there and drops the rider.

*Special: the revolution (Space).*
- A short warning flash on every track and field, then:
- **Every track explodes:** damage to every enemy within reach of a track. Each enemy is hit once per Special however many tracks are near them, so a big rail yard does not stack. Riders are thrown off. The tracks are gone.
- **Every crop field burns** for a few seconds, damaging anyone standing in it over time (in small ticks, so staying in hurts more every second), except Marx. Burning fields no longer hide anyone. When the fire is out the fields are gone.
- Afterwards he starts building again from nothing.

*With the other agents.*
- **Memo's mountain** crushes every field and track under it when it lands, and nothing can be built on a standing mountain. A crushed track splits into two lines.
- **Memo's vanish** adds nothing inside a bush (he is already hidden); a believer's halo hides with its player.
- **Arda's dive** goes through bushes like anything else and is hidden in them like anyone else (ripple included). A diving Arda cannot board a cart (he is not walking).
- **Tiles never block anything:** Miley's dash, cards, bubbles and verses all pass over them.
- **Untargetable means untouchable:** a diving Arda or a dashing Miley is not pulled or pushed.

*Starting numbers (proposals, to change freely).*

| | Value |
|---|---|
| Health, speed | 160, 5.0 (the toughest and among the slowest, since his fields and tracks move him) |
| Attacks | every 0.5 s at no momentum, alternating sickle and hammer |
| Sickle | a 100° arc, reach 1.8, 8 damage, pulls the target to 0.9 in front of him |
| Hammer | a 100° arc, reach 1.6, 11 damage, knocks the target 2.5 back |
| Momentum | +8% attack speed per hit, up to 8 stacks (+64%, an attack every 0.3 s); after 1.5 s without a hit, one stack fades every 0.4 s |
| Tiles | 1 by 1 cells, one per new cell walked onto while holding Secondary |
| Carts | 12 units/s, any hit knocks the rider off |
| Special | 28 s cooldown, 0.6 s warning flash |
| Track explosion | 35 damage to enemies within 1 cell of any track, once per enemy |
| Burning fields | 5 s, 6 damage every 0.5 s (60 over the whole burn) to anyone in a field except Marx |

*How it works over the network (fits the existing rules).*
- **Tiles live on the server** as a replicated list of cells (position and kind), so every machine sees the same fields and tracks and late joiners get them all. While Secondary is held, the owner tells the server; the server lays tiles on the cells under Marx's synced position, checking for walls, mountains, overlaps and loops. Each machine draws the tiles itself and works out track pieces and bushes from the list.
- **Bush visibility is per machine,** like Memo's vanish: each machine finds which bush its own player is in and hides the players in other bushes.
- **Rides are run by the rider's own machine** (movement is owner-authoritative): it computes the path along the tracks and moves its player; the server only knows the rider is riding (to block abilities, and to knock them off on a hit).
- **Pull and push** are decided on the server and sent to the target's owner, who moves their own body (like the existing knockback).
- **The Special** is decided on the server (who is near a track, who is in a burning field) and shown on every machine from one message.

*Art and sound.*
- Marx: a large white beard, a dark coat. A sickle and a hammer. Crop field tiles (wheat) with burning and burnt frames; track pieces (straight, corner, T, cross, end); a cart; a fire effect and an explosion; three icons.
- Sounds: sickle swish, hammer thud, tile laid (two kinds), cart rolling, warning, track explosion, fire crackle.

*Steps.*
- 11.1 Spec, art and sounds.
- 11.2 Primary: alternating sickle and hammer, pull and push, momentum.
- 11.3 The tile grid: server list, laying while walking, no overlap, no loops, nothing on walls or mountains, track pieces drawn from neighbours, mountains crushing tiles.
- 11.4 Crop fields as bushes (one bush per connected field, hidden from outside).
- 11.5 Tracks and carts (boarding at the ends, steering at junctions, knocked off on a hit, no abilities while riding).
- 11.6 Special: warning, track explosion, burning fields.
- 11.7 Stats panel, picker entry, network test (late join with tiles on the map), plan update.

*Watch in playtests.* Bushes that cover half the arena (no tile limit); tracks used as escape routes by his enemies; momentum making the hammer a stun lock; the Special cooldown against how fast he can rebuild.

---

## 7. Future goals

Things we know we want but are not scheduled. None of them block playing with friends.

**Online play**
- **Relay.** Lets friends join without port forwarding or a VPN. Uses Unity Relay, which needs a linked Unity Cloud project and a join code instead of a typed IP. Until then, play over the same network, a VPN such as Tailscale, or forward UDP 7777 on the host's router.
- **Client prediction and reconciliation.** Today everything except movement waits for the server, so a client sees its own throw, bubble or special after the round trip. Goal: the owner's machine shows its own actions immediately and corrects itself if the server disagrees.
  - Mr. Monopoly: show your own thrown card at once and reconcile its id and hit result.
  - Miley: show your own bubble at once and reconcile it. The dash already follows the server's route, so decide whether to start the owner's flight early.
  - Also covers known gaps: a recalled card that lands mid-flight can differ slightly per machine, and the old `Time.time` cooldowns are per machine.
  - Do it after playtests with real ping show how much it hurts, measured with `-lag` and `-loss`.
- Windows and Linux builds, a signed and notarized Mac app (so friends do not have to right-click to open it), and a dedicated server so the host is not a player.

**More agents.** Memo was M9, Arda was M10, Marx is planned as M11. No further agents are designed yet.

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
