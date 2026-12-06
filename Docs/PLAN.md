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
Server-authoritative player, cards replicated as spawn events, synced ground cards and bag state.
- **Done when:** two clients can fight with the full kit.

### M4: Minimal match loop
Spawn points, win and lose detection, restart, a simple arena with walls, and the rest of the player HUD (bag money, kill feed). The skill cooldown bar already exists from 2.3. The test respawner from M1 is removed here.
- **Done when:** a full match plays start to finish with 2+ players.

### M5: Playtest and tune
Damage constant, slowdown curve, ranges, cooldowns, juice.
- **Done when:** the kit feels good with real players.

---

## Risks and open questions

- **Unbounded duplication:** Ground cards can grow without limit. Track a debug counter from 2.1. A safety cap (set high) may be needed in M3 if replication gets heavy.
- **Networking scope:** The multiplayer path isn't proven until M3. An optional bare-bones two-player test could be pulled forward to just after M1.
- **Real people and trademarks:** Mr. Monopoly is a Hasbro trademark. Carl Marx and Muhammad (later agents) are real people, and depicting Muhammad in particular can cause serious backlash or platform rejection. Consider original characters if this will be published.
- **Open design items:** match size and length, shrinking zone, map pickups, and how Specials charge are not decided yet.

---

## Future agents (out of scope for now)

| Agent | Primary | Secondary | Special |
|---|---|---|---|
| Carl Marx | Alternating Sickle (pull) and Hammer (push) | Weapon-dependent tiles: crop field (invisibility), train tracks (fast travel) | Burn his crop fields? |
| Muhammad | Essence projectiles (invincibility?) | Invisibility or temporary speed | Mountain AoE: blocks projectiles, duplicates own projectiles, extends range |
| Bubble Agent | Throws bubbles | Dash through all own bubbles: untargetable and damages enemies along the path | Throws bubbles everywhere, damaging multiple enemies |
