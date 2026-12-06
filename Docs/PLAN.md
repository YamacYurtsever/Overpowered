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
| M5 Playtest and tune | Ongoing |
| M6 Sound effects | Done |
| M7 Miley and character select | Built, balance pending (7.6) |
| M8 Map design | Future |

---

## 3. Technical decisions

- **Netcode:** NGO, server-authoritative, host-client over direct IP (UDP port 7777). Playing alone is hosting alone.
- **Movement:** owner-authoritative. Each client moves its own player and everyone else sees an interpolated copy. It feels instant and needs no prediction code, but a modified client could cheat. That is accepted for now.
- **Events, not objects:** cards, bubbles, thrown bags and bills are never one NetworkObject each. The server sends a small event (origin, direction, start time, owner) and every machine simulates the flight locally. The server alone decides hits.
- **Server owns the state that matters:** health, damage, stun, slow, bag contents, ground cards, hits and match state.
- **Agents are data:** `Resources/Agents` holds each agent's prefab, art, icons, skill text and stats, written by the scene builder. Each skill is a component on the prefab. Shared status effects: stun, slow, untargetable.
- **Scene and prefabs are generated:** the menu item `Overpowered > Build M1 Playground` rebuilds everything. It cannot run in Play mode.
- **Test options (development builds and the Editor):** `-host`, `-join <ip>`, `-name <name>`, `-agent <id>`, `-lag <ms>`, `-loss <percent>`, `-netlog` (prints what each machine sees every 2 seconds).

---

## 4. How a match works

**States:** Lobby, Countdown (3 s), Playing, Ended. The host presses Enter to start or restart.

**Rules**
- A match needs 2 or more players. The last player alive wins. There is no shrinking zone.
- In the lobby you can move, fight dummies and respawn. Hosting alone and not pressing Enter is solo practice. Dummies vanish when a match starts.
- Someone who joins mid-round watches and plays the next round. Players who die stay dead and can watch others (click to switch).
- Names are unique (a number is added to a duplicate). Esc leaves to the menu.
- Players have their agent's health (Mr. Monopoly 150, Miley 120). Dummies have 100.

**Choosing an agent:** on the start screen, or with **C** in the lobby or after a match. The picker shows a card per agent with an animated portrait, stats and the three skills. Changing agent in the lobby swaps your character and keeps your name, color and position.

**Colors and outlines:** each player gets a color (8 in the palette, the lowest free one). It outlines their character, held item, thrown objects and bubbles, and colors their name in the kill feed. The host decides for everyone whether outlines show (start screen switch, or **O** in game).

**Ownership:** cards belong to the player who threw them (including the duplicate from a hit). Only the owner can pick a card up or recall it. A dead or departed player's cards are removed 3 seconds later.

**HUD and audio:** alive count, countdown and winner text, an agent panel in the bottom-left, a kill feed, and the skill bar with cooldowns. 26 sounds and 4 music loops (menu, lobby, fight with drums at 3 or fewer alive). Sound and music sliders are on the start screen and **M** mutes.

---

## 5. Agents

Three skills each: Primary (left click), Secondary (right click), Special (space).

### Mr. Monopoly (health 150, speed 5)

**Weapon:** the bag.

**Passive: the bag**
- Starts with 10 cards: 2× each of $5, $10, $15, $20, $25. Damage is proportional to a card's value: throw `value × 2`, recall `value × 0.5`.
- The bag's size grows with its money, uncapped: `scale = 0.4 + 0.0367 × sqrt(money)`.
- Movement slows with money, uncapped: `speed = baseSpeed / (1 + (money / 500) ^ 1.3)`, with a 3% floor. About 83% at the starting $150, 50% at $500, 29% at $1,000, 14% at $2,000.
- No cap on the bag or its effects. Tuning lives on `BagScaling` (`slowdownScale`, `slowdownSharpness`, `sizeGrowth`).

**Primary: throw cards**
- Throws the next card from the bag, which is a queue: it starts ascending ($5, $5, $10, ...), thrown cards leave from the front, picked-up cards join the back.
- A card lands when it hits an enemy, hits a wall or reaches max range. A hit drops one more card of the same value next to the enemy, so a hit doubles the card. Every card stays on the ground, with no cap on duplication.

**Secondary: recall**
- Passive: walking over your own card puts it back in the bag.
- Active: every one of your cards on the ground flies back to you, damaging and stunning enemies in its path. Cards already in flight are not recalled.

**Special: money bomb**
- Lobs the whole bag at the cursor (range 1.5 to 9). It flies over everything and explodes where it lands. It always lands on the nearest walkable spot, so it can be picked up again.
- Blast radius `0.12 × sqrt(money)`, damage `5 × sqrt(money)` falling to 50% at the edge. The owner is not hurt.
- He is bagless afterward: he can move but not throw, recall or pick up cards. The empty bag returns after 6 seconds or when he walks over it, with exactly the cards it held. That bagless time is the Special's cooldown.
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

**Numbers (version 0.1, to be tuned in 7.6)**

| | Value |
|---|---|
| Bubble | every 0.28 s, starts at 14 units/s and slows (range about 4.4), radius 0.32, 9 damage, lives 3.5 s |
| Slow | 55% speed for 1.5 s |
| Bubble dash | 6 s cooldown after landing, 20 units/s, untargetable from start to 0.25 s after the end, 6 damage to each enemy flown through (once per dash), each bubble reached bursts for 10 damage within 1 unit |
| Bubble storm | 12 s cooldown, 20 bubbles in a ring at 7 to 17 units/s, live 5 to 5.6 s |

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
| **M7 (7.0 to 7.5)** | Agent framework, character select, Miley's art, bubbles, dash and storm (below) |

**M3 steps** (all done): 3.0 NetworkManager and Host / Join spike, 3.1 ownership and per-player wiring, 3.2 server-authoritative health, 3.3 bag state and Primary, 3.4 ground cards as a replicated list, 3.5 recall, 3.6 Special, 3.7 robustness (reconnect, a player leaving, late join with cards on the floor).
Verified with the Editor as host and a Mac build as client, including at 120 ms lag and 5% loss, a late join with 40 floor cards, and a reconnect. Remote play with real mouse input on the client was not tested by me.

**M7 steps** (done): 7.0 agent framework (agents as data, the pick travels with the connection request, the skill bar, HUD panel and match reset come from the agent), character select, 7.2 art, 7.3 bubbles, 7.4 dash, 7.5 storm.
Verified with the Editor as host (Miley) and the Mac app as client (Mr. Monopoly): six bubbles took the client from 150 to 96, Storm made 20 bubbles, the dash popped all of them and a 50-damage hit during it did nothing, an agent swap kept name, color and place, and both machines heard the same sounds with no errors. The slow on bubble hits compiles but was not run.

### In progress

**M5: Playtest and tune.** Done when the kit feels good with real players.
- Rebuild the standalone app, play real matches, and tune what they show.
- **Playtest checklist**
  - **Throw lag:** a client sees its own card only after the round trip. If it feels bad, see client prediction under Future goals.
  - **Speed trick:** throwing the bag ahead of you is faster than walking. If too strong, add a short slow after picking it back up, or a longer return timer.
  - **Snowballing:** whether doubling plus uncapped money lets one player run away with the match.
  - **Recall and Special:** damage, stun and blast radius feel fair at 150 health.
  - **Readability:** the color outlines in a busy fight, and the draw cost of a very large pile of cards.
- **Tuning knobs that exist:** `BagScaling`, damage per dollar, cooldowns, `BagRecall` and `BagSpecial` settings.

**7.6 Balance and mixed matches** (the rest of M7). Done when a mixed match plays start to finish and both agents win about as often as each other.
- Play Monopoly vs Miley and Miley vs Miley.
- Watch for: Storm plus dash killing from full health too easily (the storm's bubbles already do 9 each on the way out), the dash being too safe as an escape, the slow being too strong when many bubbles hit, and whether 0.28 s bubbles out-trade cards.
- With no cap on hits, the combo is tuned through cooldowns and bubble damage, not a cap.

### Planned

**M8: Map design.** The arena is still the M1 test room: one rectangle with two walls. Give matches real places to fight in. Done when there are at least two maps that play differently, the host can pick one, and both agents work on them.
- 8.1 A map format (a script or a Tilemap) with spawn points and bounds as data.
- 8.2 Two or three maps.
- 8.3 A map choice for the host in the lobby.
- 8.4 Playtest both agents on each map.
- Decide: size per player count (the room is 30 by 20 units), cover that blocks cards and bubbles, chokepoints and open areas, fair spawn points, a look per map, and whether maps have hazards or pickups.
- Watch: Miley's dash flies over walls and her bubbles stop at them, and Mr. Monopoly's cards land at walls, so wall layout changes both kits.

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

**More agents** (primary, secondary, special ideas)

| Agent | Primary | Secondary | Special |
|---|---|---|---|
| Carl Marx | Alternating Sickle (pull) and Hammer (push) | Weapon-dependent tiles: crop field (invisibility), train tracks (fast travel) | Burn his crop fields? |
| Muhammad | Essence projectiles (invincibility?) | Invisibility or temporary speed | Mountain AoE: blocks projectiles, duplicates own projectiles, extends range |

**Not planned for now:** protection against cheating (each player controls their own movement).

---

## 8. Risks and open questions

- **Unbounded duplication:** ground cards can grow without limit. Decision: no cap, ever. Optimize replication instead (a delta-updating network list, watched in playtests).
- **Recall desync:** the owner keeps moving while cards fly, so client animation differs slightly from the server. Acceptable, since only the server's hits and arrivals count.
- **Throw and bubble latency:** without prediction a client's own action lags by the round trip. See client prediction under Future goals.
- **Storm plus dash:** the intended strongest combo must stay beatable. Tuned in 7.6.
- **Owner-authoritative movement** allows cheating by a modified client. Accepted for friend playtests, and to be revisited before any public release.
- **Open design items:** match size and length, map pickups, and how Specials charge.
- **Version risk:** NGO 2.14.0 on Unity 6.6 is new. APIs we rely on were confirmed in M3.
