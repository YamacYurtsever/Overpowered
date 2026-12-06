# Overpowered: Game Plan

A top-down multiplayer battle royale. Players pick an agent, get dropped onto a battleground, and fight until one is left.

## Pitch

- Select a character
- Get dropped onto a playground
- Fight until death

**Why it's fun:** simple goal, juicy mechanics, interesting abilities, skill expression, dumb moments, cool tricks to learn, and overpowered skills that break the game.

**Design pillars**
1. **Simple goal, deep kit.** Pick an agent, drop in, fight until one is left.
2. **Overpowered on purpose.** Each agent has one move that feels broken.
3. **Readable chaos.** Projectiles and effects stay legible with many players on screen.

## Art

- One sprite, flipped for facing
- Weapons rotate around the player

## References

Diep.io, Surviv.io, Archvale, Enter the Gungeon, Realm of the Mad God

## Tools

Unity 6 (6000.6.12f1), Visual Studio Code + GitHub Copilot, Aseprite + PixelLab, Netcode for GameObjects (NGO), Git + GitHub

## Scope

**Only Mr. Monopoly is in scope for now.** Other agents come after his kit feels good.

---

## Technical decisions

- **Netcode:** NGO, server-authoritative. Host-client for the prototype. Relay/Lobby can come later.
- **Projectiles and cards:** Not one NetworkObject each. Replicate a spawn event (origin, direction, start time, owner) and simulate locally on every client. The server stays authoritative for hits.
- **Abilities:** Data-driven. An `AgentDefinition` ScriptableObject holds the Primary, Secondary and Special slots, each with a cooldown and a list of effects. Shared status effects: stun, invisible, untargetable, invincible, speed.
- **Movement:** Top-down 2D. Client-side prediction for your own player, interpolation for everyone else.
- **Build order:** The kit is built offline first (M2) so rules can be debugged without latency. Networking comes in at M3.

---

## Agent spec: Mr. Monopoly (v0.1)

**Weapon:** Bag

### Passive: the bag
- Starts with 10 cards: 2× each of $5, $10, $15, $20, $25.
- Damage is proportional to the card's dollar value: `damage = value × k` (`k` is tunable).
- The bag's visual size grows with the money in it, uncapped: `scale = 0.4 + 0.0367 × sqrt(money)`.
- Movement slows with money, uncapped: `speed = baseSpeed / (1 + (money / 500) ^ 1.3)`, with a 3% safety floor. A heavy bag is punishing (about 83% at the starting $150, 50% at $500, 29% at $1,000, 14% at $2,000, under 5% at $5,000).
- There is no cap on the bag or on its effects. Tuning lives on `BagScaling` (`slowdownScale`, `slowdownSharpness`, `sizeGrowth`). The bag pops briefly when cards are added.

### Primary (left click)
- Throws the next card in the bag, which is a queue. The starting order is fixed (ascending: $5, $5, $10, $10, ... $25, $25), thrown cards leave from the front, and picked-up cards join the back.
- The card lands when it hits an enemy, hits a wall, or reaches max range.
- If it hit an enemy, one more card of the same value drops next to it, so a hit doubles the card. The number of extra cards is a tunable field (`extraCardsOnHit`).
- Every card stays on the ground. Duplication is unlimited for now.

### Secondary
- **Passive:** walking over a card puts it back in the bag.
- **Active (right click):** every card on the ground flies back to him, damaging and stunning any enemy in its path. Only cards already on the ground are recalled, not cards in flight.

### Special (space)
- Lobs the whole bag at the cursor (range 1.5 to 9 units). It flies over everything and explodes where it lands, scattering bills. The bag can fly over walls, but it always lands on the nearest walkable spot (inside the arena, not inside a wall), so it can be picked up again. Explosions still pass through walls.
- Blast radius and damage scale with the square root of the bag's money, uncapped: radius `0.12 × sqrt(money)`, damage `5 × sqrt(money)`, falling to 50% at the edge. The owner is not hurt.
- He is bagless afterward: he can move but cannot throw, recall or pick up cards.
- The empty bag lies where it landed. It comes back after 6 seconds, or when he walks over it, with exactly the cards it held when thrown. This closes an exploit where throwing the bag refilled it with the starting 10 cards. The bagless time is the Special's cooldown, so it cannot be chained.
- At $500 or more the bag in his hands glows gold, with a small screen shake as it crosses the threshold.

### Working defaults (tunable)
- Slowdown reaches its floor at around 40 cards.
- Scattered money is visual and damaging, not collectable.
- Recall damage per card is its dollar value × `k`.

---

## Milestones

### M0: Project setup
2D URP, NGO package, folder structure, assembly definitions, `.gitignore`.
- **Done when:** the empty project builds and two editor instances can connect.

### M1: Core feel (offline)
Top-down movement, mouse aim, a training dummy, hit feedback (flash, knockback, screenshake), world-space health bars, and death (fade-out, shake, test respawn).
- **Done when:** moving and aiming feels responsive, and you can read and finish a fight.
- **Status:** built. The playground scene is `Assets/_Project/Scenes/Playground.unity` and is rebuilt by the `Overpowered > Build M1 Playground` menu item. The test respawner stays until M4.

### M2: Mr. Monopoly
The full kit, built offline against dummies.

| Sub | Goal | Done when |
|---|---|---|
| 2.1 | **Bag and Primary:** card data with dollar values, the 10-card starting bag, queue-order throw, landing on the ground, a duplicate on enemy hit, a debug counter for ground cards | You can throw cards, hit the dummy and watch cards pile up |
| 2.2 | **Dynamic bag scaling:** bag size and slowdown follow bag money, damage proportional to card value | Picking up and dropping cards visibly changes the bag and his speed |
| 2.3 | **Secondary + skill bar:** walk-over pickup, plus recall that flies cards back, damaging and stunning enemies in the path, and a bottom-of-screen skill bar with a cooldown for each of the three skills (the Special slot is wired up in 2.4) | A recall with 30+ cards on the ground reads as satisfying and chaotic |
| 2.4 | **Special:** bag throw, explosion scaled by money, bagless state, bag returns on timer or pickup, threshold effect | A full cycle works: grow the bag, explode, go bagless, recover |

- **M2 done when:** the whole kit plays through against dummies and feels good.
- **Status:** 2.1 to 2.4 are built. What remains is playtesting and tuning the numbers.

### M3: Networking
Turn the offline kit into a networked one with NGO. **Done when:** a host and one or more clients can fight with the full kit (move, aim, throw, recall, Special, health, death, respawn) at 100 to 150 ms simulated latency, with no desync in ground cards or bags after a 2-minute fight, and a client that joins late sees the right state.

**Model**
- **Host-client** (listen server) over direct IP with Unity Transport. Playing alone is just hosting alone, so the offline workflow keeps working.
- **Server-authoritative** for everything that matters: health, damage, stun, bag contents, ground cards, hits and explosions.
- **Owner-authoritative movement** (the owning client moves its own player, and others interpolate). This is a deliberate shortcut: it needs no prediction code and feels instant. The cost is that a modified client could cheat on movement. That is fine for friend playtests, and we can revisit it before any public release.
- **Cosmetic prediction** on the owner: the throw, recall and Special play instantly on the local client, and the server confirms or corrects them.
- **Events, not objects.** Cards, thrown bags and bills are never one NetworkObject each. The server sends a small event (origin, direction, start time, owner, value) and every client simulates the flight locally, catching up by the elapsed time.

| Sub | Goal | Done when |
|---|---|---|
| 3.0 ✅ | **Spike and setup.** Install NGO's companion tooling (Multiplayer Play Mode), add a NetworkManager with Unity Transport, a temporary Host / Join screen, and a networked player prefab with owner-authoritative movement | Two Editor instances connect and each sees the other walk around. This is also the old M0 "two editors connect" check |
| 3.1 ✅ | **Ownership and per-player wiring.** Input, camera, skill bar and HUD bind only to the local player. Replicate aim direction so remote players flip and swing their bag correctly. Spawn points. The animator is driven from movement | Two players each control only their own character, and each camera follows its own player |
| 3.2 ✅ | **Health and combat authority.** `Health` becomes server-authoritative (replicated health, death and revive). Hit feedback plays on every client. The owner applies knockback and stun when told by the server. Dummies become server-spawned | Damage dealt on the host shows on the client and the other way around. A kill and respawn work for both |
| 3.3 ✅ | **Bag state and Primary.** The server owns the bag (queue, money, has-bag). The owner is told count and next card, and everyone sees money so the bag scales. Throw is a request the server validates (cooldown, stun, card available), then a replicated throw event. The server resolves the hit, damage and duplicate | A client throws cards and hits the host with correct damage, and both see the same cards land |
| 3.4 ✅ | **Ground cards.** The server owns the list of cards on the floor and replicates it (a network list of id, value and position), so late joiners get the full state. Clients draw them. Pickup is decided by the server | Both players see identical cards on the floor. A pickup removes the card for both, and a late joiner sees the existing cards |
| 3.5 ✅ | **Recall.** A request the server validates, then a replicated start event. The server runs the authoritative flight, hits, stun and arrival. Clients animate toward the owner's current position | A recall by either player pulls every card back, damages and stuns the other player, and the bags end up with the right contents |
| 3.6 ✅ | **Special.** A request with the target point. The server snapshots and removes the bag, replicates the thrown bag and blast (position, radius, money), applies damage, and tracks the dropped bag and its return timer, including walk-over pickup | The Special explodes at the same place for everyone, damages the other player once, and the bag comes back with its contents |
| 3.7 ✅ | **Robustness.** Disconnect and reconnect, a player leaving mid-fight, a late join with cards and dropped bags on the floor, with no cap on floor cards (by design). Test with simulated latency, jitter and packet loss | The done-when conditions hold at 100 to 150 ms with 5% loss, and a 4-player test stays smooth |

**What has to change in the existing code**
- Single-player assumptions to remove: input read straight from the keyboard and mouse in `PlayerController`, `PlayerAim`, `BagThrower`, `BagRecall` and `BagSpecial`, `Camera.main` in `PlayerAim` and `BagSpecial`, and `DebugHud` searching for the canvas. `SkillBar` and `CameraRig` are wired to one player in the scene builder.
- Static state to replace: the `GroundCard.All` list becomes the replicated server list, and `Time.time` cooldowns move to server time.
- The scene builder must generate the networked prefabs, register them with the NetworkManager, and add the Host / Join screen.

**Risks**
- **Unbounded duplication** means the floor can hold hundreds of cards. Replicating them is the biggest bandwidth question. There is deliberately no cap. The plan is a delta-updating network list, measured in 3.4 and 3.7, and we optimize replication rather than limit cards.
- **Recall desync.** The owner keeps moving while cards fly, so client animation will differ slightly from the server. That's acceptable, since only the server's hits and arrivals count.
- **Throw latency.** Without prediction, a throw would lag by the round trip. The local cosmetic prediction in 3.3 covers it.
- **Cheating** on owner-authoritative movement is accepted for now.
- **Playing with friends outside a LAN** needs port forwarding or Unity Relay. Relay needs a linked Unity Cloud project, so I'd treat it as a later step after M3.
- **Version risk:** NGO 2.14.0 on Unity 6.6 is new. 3.0 will confirm the APIs we rely on before we build further.

**Suggested order:** 3.0 first as a go/no-go spike, then 3.1 and 3.2 together, then 3.3 to 3.6 in order, with 3.7 last.

### M4: Minimal match loop (done)
Spawn points, win and lose detection, restart, a simple arena with walls, and the rest of the player HUD (bag money, kill feed). The skill cooldown bar already exists from 2.3. The test respawner from M1 is removed here.
- **Done when:** a full match plays start to finish with 2+ players.
- **Built:** `MatchManager` (server-run): Lobby (free practice and respawn), Enter starts a 3 second countdown that resets everyone, players who die stay dead, last player alive wins, Enter plays again. Players who join mid-match watch. `MatchHud`: alive count, countdown and winner text, bag panel, kill feed with attacker tracking, and a spectator camera (click to switch). No shrinking zone, by decision. Players have names (typed on the start screen, saved between runs, or `-name`). The start screen is a pixel-font menu (name, join address, Host / Join), Esc leaves back to it, and the training dummies exist only in the lobby (they disappear when a match starts).

### M5: Playtest and tune
Damage constant, slowdown curve, ranges, cooldowns, juice.
- **Done when:** the kit feels good with real players.
- **Order:** rebuild the player so every machine runs the same version, play real matches (two windows, or a friend with port 7777 forwarded), then tune what they show.
- **Playtest checklist**
  - **Throw lag:** a client sees its own card only after the round trip. If it feels bad, add local prediction for the owner's throw.
  - **Speed trick:** throwing the bag ahead of you is faster than walking. If too strong, add a short slow after picking the bag back up, or a longer return timer.
  - **Snowballing:** whether doubling plus uncapped money lets one player run away with the match.
  - **Recall and Special:** damage, stun and blast radius feel fair.
  - **Readability:** the color outlines in a busy fight with many cards on the floor, and draw cost of a very large pile.
- **Tuning knobs that already exist:** `BagScaling` (slowdown and size), damage per dollar, cooldowns, `BagRecall` and `BagSpecial` settings.

### M6: Sound effects (done)
Add audio to the whole game so actions are readable by ear as well as by eye. Everything is played locally from the same events the visuals already use, so no new networking is needed (the server already tells every machine about throws, hits, recalls, explosions and eliminations).
- **Done when:** every action in the list below has a sound, the mix is balanced, and you can tell what is happening in a fight with your eyes closed.

| Sub | Goal | Done when |
|---|---|---|
| 6.0 ✅ | **Audio setup.** An `AudioManager` with a mixer (master, effects, UI), a pooled one-shot player, random pitch and volume variation, and distance falloff so far-away sounds are quieter. Volume sliders on the start screen and a mute key | A test sound plays from any script and the volumes can be changed |
| 6.1 ✅ | **Mr. Monopoly sounds.** Throw, card hit (louder for bigger cards), card landing on the floor, pickup, recall start and the whoosh of cards flying back, the bag changing size or crossing $500, Special throw, explosion (scaled by money), the bag landing, the bag returning, the stun | Each skill sounds distinct, and a big bag sounds heavier than a small one |
| 6.2 ✅ | **Player and match sounds.** Taking damage, death, the countdown ticks, match start, win and elimination stingers, kill feed ping, UI clicks and typing in the menu | The whole match flow is audible from the menu to the winner screen |
| 6.3 ✅ | **Music and ambience.** A menu loop, a lobby loop and a fight loop that gets busier as fewer players remain. Easy to turn off | Music changes with the match state and never covers the effects |
| 6.4 ✅ | **Mix and polish.** Balance levels against each other, limit how many sounds play at once (hundreds of cards must not become noise), and test on speakers and headphones | A busy fight with many cards on the floor stays clear |

- **Built:** `AudioManager` (pooled one-shots, random pitch wobble, volume falling off with distance from the camera, stereo pan, a minimum gap per sound so piles of cards cannot become noise, 20 sounds at once at most). 22 sounds and 4 music loops, generated by a script in a retro style (clips in `Assets/_Project/Resources/Audio`). Music: menu, lobby, and a fight loop that adds drums when 3 or fewer players are alive. Sound and music sliders are on the start screen (saved), and **M** mutes in game. Sounds are driven by the same events that draw the visuals, so every machine hears every action.
- **Not tested by ear:** levels and the mix are my best guesses, so tune them while playing (the volumes are set at the sound's call, or in `AudioManager`).
- **Sources (original plan):** free or CC0 sound libraries, or generated retro-style sounds to match the pixel art. Check licenses before shipping anything.
- **Risks:** unbounded cards could mean too many sounds at once, so pickups and landings need a per-frame limit and grouping. Server-driven events arrive with a delay, so a client's own throw may sound late until throw prediction exists (see the M5 checklist).

### M7: Miley (the Bubble Agent) (built, balance pending)
The second agent, so matches can have different characters fighting each other. Her kit, from the design doc: **Primary** throws bubbles. **Secondary** dashes through all of her own bubbles, untargetable, and damages enemies along the path. **Special** throws bubbles everywhere, damaging multiple enemies. Some of the design is decided (see below), and 7.1 settles the numbers and the rest.
- **Done when:** a match can mix Mr. Monopoly and Miley, both work over the network, and both feel distinct and fair.

| Sub | Goal | Done when |
|---|---|---|
| 7.0 ✅ | **Agent framework.** So far the game assumes Mr. Monopoly. Define an agent as data (name, prefab, skills, icons, art), let each player pick one on the start screen or in the lobby, spawn the right prefab for each player, and bind the skill bar from the agent. Move anything Monopoly-specific out of shared code (the bag panel in the HUD, outline and color setup, the card ownership rules) | Two players can pick different agents and each gets the right character, skills and skill bar. Mr. Monopoly still works exactly as before |
| 7.1 ✅ | **Design spec (v0.1).** Write her numbers the way Mr. Monopoly's were: bubble speed, range, size, damage, how long bubbles last and how many can exist, the dash's cooldown and distance and untargetable time, the Special's count and area, health, movement speed, and what her passive is (if any). Answer the open questions below | A written spec in this plan that you have approved |
| 7.2 ✅ | **Art.** Idle and run animations, a held item (her bubble wand or similar), bubble sprites (flying, resting, popping), skill icons, and a pop effect | She looks right next to Mr. Monopoly and her bubbles read clearly on the floor |
| 7.3 ✅ | **Primary: bubbles.** The owner asks, the server validates and resolves hits, and everyone draws the bubble from the same event (the same pattern as the cards). Bubbles stay in the arena as the dash path | Bubbles fly, hit, damage and stay or pop as designed, identical on every machine |
| 7.4 ✅ | **Secondary: the bubble dash.** The server runs the dash through her bubbles in order, makes her untargetable during it, and damages enemies along the path. The owner moves her, so the path is sent to the owner as an instruction | The dash follows the bubbles, nothing can hit her while it runs, and enemies on the path take damage |
| 7.5 ✅ | **Special: bubbles everywhere.** Bubbles all over the arena or around her, damaging multiple enemies | It hits several enemies at once, looks big, and is not unbeatable |
| 7.6 | **Balance and mixed matches.** Play Monopoly vs Miley and Miley vs Miley, fix what is unfair, check the outlines and HUD for both, and give her sounds if M6 is done | A mixed match plays start to finish and both agents win about as often as each other in testing |

- **Decided so far (design v0.1)**
  - Bubbles are **projectiles that hurt** on contact.
  - She can have **as many bubbles out as she wants**, but each one **disappears after a while**, so the count limits itself by time, not by a cap.
  - A bubble's motion: it **starts fast, slows down, and lingers briefly**, then goes away. The lingering part is what the dash can use.
  - The **Special needs no resource**, only a cooldown. It fills the arena with bubbles.
  - The **Special and the Secondary combine**: with many bubbles out, the dash goes through all of them, so the Special sets up a very powerful dash. That combo is intended to be her strongest play.
- **Decided (second round)**
  - A bubble **pops when it hits an enemy**, and the enemy takes the damage. Bubbles hurt **while lingering too, with no reduction**. Enemies can **walk into a bubble to pop it**, and they take the damage when they do.
  - **Dash route:** from wherever she is, she always goes to the **nearest remaining bubble**, re-chosen at each step throughout the dash, and the dash **ends at the last bubble** (she does not return).
  - The dash **pops each bubble when she reaches it**. If a bubble pops or times out while she is flying toward it, **she still flies to where it was**.
  - **No cap on hits.** Each bubble that connects does its damage, so Special plus dash can be a kill from full health. That is intended, and 7.6 checks that it is beatable.
  - **Passive:** none for now.
  - **Health and speed (starting values, to be tuned):** health 120 (Mr. Monopoly has 150), movement speed 5.5 (his base is 5 and his bag slows him). She is faster and more fragile, and her bubbles are her range.
  - **Look:** blonde hair, like Miley Cyrus. Keep the character design its own (see the risk below).
- **Still to set in 7.1:** bubble speed, deceleration, range, size, damage, how long they linger and live, the dash speed and the damage along its path, the Special's bubble count and pattern, the Special's cooldown, and the dash cooldown.
- **Risks:** with no cap on hits, the Special plus dash combo can become unbeatable, so 7.6 must test it and tune cooldowns or bubble damage rather than add a cap. The character is named after a real person, so keep her design original (blonde hair and a bubble theme, not a likeness or any real branding), the same caution as the real-people note in the risks section. The agent framework touches code that now assumes one agent, so 7.0 is the largest step. The dash moves a player, which the owner controls, so server rules for untargetable time and damage along the path must not depend on exactly where each machine thinks she is.
- **Order:** this can come before or after M6 (sound). 7.0 is useful on its own, since every later agent needs it.
- **Built (7.0 to 7.5):**
  - **Agent framework.** Agents are data in `Resources/Agents` (written by the scene builder): prefab, portrait frames, icons, skill names and text, health, speed, color. The choice travels with the connection request and the server spawns that agent's prefab. Changing agent in the lobby (or after a match) swaps the prefab on the spot and keeps your name, color and position. The skill bar, the bottom-left panel (`IHudInfo`) and the match reset (`IMatchReset`) come from the agent, so shared code no longer assumes Mr. Monopoly. Test option: `-agent miley`.
  - **Character select.** The start screen has an AGENT row (portrait, name, tagline). Clicking it, or pressing **C** in the lobby, opens the picker: one card per agent with an animated portrait (the picked one runs), health and speed, and the three skills with icons and a short description. Esc or a click outside closes it.
  - **Untargetable** is a server flag on `Health`: no damage, no stun, and cards fly through.
  - **Art:** idle and run frames (blonde hair, pink top), a bubble wand, a see-through bubble whose rim is the owner's color (plain blue with outlines off), a pop effect, three skill icons. Sounds: bubble, pop, dash, storm.
  - **Verified** with the Editor as host (Miley) and the Mac app as client (Mr. Monopoly): six bubbles took the client from 150 to 96, Storm made 20 bubbles, the dash popped all of them and a 50-damage hit during it did nothing, the agent swap kept name, color and place, a match started with bubbles cleared, and both machines heard the same sounds with no errors. Not yet tested by hand: how the dash feels with real input and lag, and Miley vs Miley.
- **Spec v0.1 (starting numbers, tune in 7.6):**

| | Value |
|---|---|
| Health / speed | 120 / 5.5 (Mr. Monopoly 150 / 5, slowed by his bag) |
| Bubble (LMB, hold) | every 0.28 s, starts at 14 units/s and slows (range about 4.4 units), radius 0.32, 9 damage, lives 3.5 s, stops at walls |
| Slow | any bubble hit (including a dash burst) slows the enemy to 55% speed for 1.5 s, refreshed by each hit |
| Bubble Dash (RMB) | needs at least one bubble, 6 s cooldown after landing, 20 units/s, untargetable from start to 0.25 s after the end, 6 damage to each enemy flown through (once per dash), each bubble reached pops in a burst: 10 damage within 1 unit. Flies over walls between bubbles |
| Bubble Storm (Space) | 12 s cooldown, 20 bubbles in a ring at 7 to 17 units/s, slower decay (so they spread further), live 5 to 5.6 s |
| Passive | none |

- **7.6 (left):** play Monopoly vs Miley and Miley vs Miley and tune. Watch for: Storm plus dash killing from full health too easily (Storm bubbles that hit on the way out already do 9 each), the dash being too safe as an escape, and whether 0.28 s bubbles out-trade cards.

### M8: Map design (future)
The arena is still the M1 test room: one rectangle with two walls. Give matches real places to fight in.
- **Done when:** there are at least two maps that play differently, the host can pick one, and both agents work on them.
- **Ideas to decide:** size per player count (the room is 30 by 20 units now), cover that blocks cards and bubbles, chokepoints and open areas, spawn points that are fair, a look per map (floor and wall tiles, props), and whether maps have hazards or pickups (an open question in the risks section).
- **Steps:** 8.1 a map format (built by a script or drawn with a Tilemap, see the 2D tile tools), with spawn points and bounds as data. 8.2 two or three maps. 8.3 a map choice for the host in the lobby. 8.4 playtest both agents on each.
- **Watch:** Miley's dash flies over walls and her bubbles stop at them, and Mr. Monopoly's cards land at walls, so wall layout changes both kits.

### Future goals (not scheduled)
Things we know we want but are not doing yet. None of them block playing with friends.

**Online play**
- **Relay.** Lets friends join without port forwarding or a VPN. Uses Unity Relay, which needs a linked Unity Cloud project and swapping the transport's direct IP connection for a join code. Until then, play over the same network, a VPN such as Tailscale, or by forwarding UDP 7777 on the host's router.
- **Client prediction and reconciliation.** Today everything other than movement waits for the server, so a client sees its own throw, bubble or special after the round trip. Goal: the owner's machine shows its own actions immediately and corrects itself if the server disagrees.
  - Mr. Monopoly: show your own thrown card at once, and reconcile its id and hit result with the server's.
  - Miley: show your own bubble at once, and reconcile it with the server's id and hits. The dash already runs from the server's route, so it needs a decision on starting the owner's flight early.
  - Also covers the known gaps: a recalled card that lands mid-flight can differ slightly per machine, and the old `Time.time` cooldowns are per machine.
  - Do this after playtests with real ping show how much it hurts, and measure with the `-lag` and `-loss` options.
- Windows and Linux builds, a signed and notarized Mac app so friends do not need to right-click to open it, and a dedicated server (the host would no longer be a player).

**Game**
- **More agents.** After Miley, the others are listed under future agents below.
- **Map design** is M8 above.

**Not planned for now**
- Protection against cheating (each player controls their own movement).

---

## Risks and open questions

- **Unbounded duplication:** Ground cards can grow without limit. Track a debug counter from 2.1. Decision: no cap, even in M3. Optimize replication instead.
- **Networking scope:** The multiplayer path isn't proven until M3. An optional bare-bones two-player test could be pulled forward to just after M1.
- **Real people and trademarks:** Mr. Monopoly is a Hasbro trademark. Carl Marx and Muhammad (later agents) are real people, and depicting Muhammad in particular can cause serious backlash or platform rejection. Consider original characters if this will be published.
- **Open design items:** match size and length, shrinking zone, map pickups, and how Specials charge are not decided yet.

---

## Future agents (out of scope for now)

| Agent | Primary | Secondary | Special |
|---|---|---|---|
| Carl Marx | Alternating Sickle (pull) and Hammer (push) | Weapon-dependent tiles: crop field (invisibility), train tracks (fast travel) | Burn his crop fields? |
| Muhammad | Essence projectiles (invincibility?) | Invisibility or temporary speed | Mountain AoE: blocks projectiles, duplicates own projectiles, extends range |
| Miley (the Bubble Agent) | Throws bubbles | Dash through all own bubbles: untargetable and damages enemies along the path | Throws bubbles everywhere, damaging multiple enemies |

### M3 status (done)
- Host/Join screen (temporary IMGUI), or the command line `-host` / `-join <ip>`. Test options: `-lag <ms>`, `-loss <percent>`, `-netlog` (prints what each machine sees every 2 seconds).
- Verified with the Editor as host and a Mac build as client, including at 120 ms lag and 5% loss, a late join with 40 floor cards, and a reconnect. Remote play with real mouse input on the client is untested: run two instances and try it.
- Known gaps for later: the owner's own throw has no local prediction (a client sees its own card after the round trip), a recalled card that lands mid-flight can differ slightly per machine, and the old `Time.time` cooldowns are per machine. Movement is owner-authoritative, so a hacked client could cheat. Remote play over the internet needs port forwarding or Relay.

### Lobby and ownership rules (after M4)
- A match needs 2 players to start. Hosting alone and not pressing Enter is solo practice (combat, dummies, respawn all work in the lobby). Names are unique (a number is added to a duplicate). Someone joining mid-round spectates ("you join the next round") and is included when the host restarts.
- Players have 150 health (dummies 100). Tune `PlayerMaxHealth` in the scene builder.
- Cards belong to the player who threw them (the duplicate from a hit too). Only the owner can pick a card up or recall it. A dead or departed player's cards are removed 3 seconds later.
- The host decides whether outlines show, for everyone (the menu switch and the O key set it; clients cannot change it during a game).
- Each player has a color (8 in the palette, lowest free one assigned by the server). It shows as an outline around the character, bag, thrown bag, dropped bag and their cards, and colors their name in the kill feed and winner text.
