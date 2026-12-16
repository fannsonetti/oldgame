# Primal — Progression, Balancing and Gameplay Audit (2026-12-15)

Read-only audit. No game file, scene or asset was changed; nothing was rebalanced. The only things written are this report and `progression-sim/` (two Node scripts that read the live catalogs).
The older `PrimalAudit/REPORT.md` was **not** used for conclusions. Its world-sample counts were used as a lead and cross-checked (boulders: my own scene query gives 6/23/74/225 within 50/100/200/400 m vs the sample's 5/22/72/218 — agrees).

**Evidence tags:** **[V]** verified in code/data, **[M]** modelled with an explicit assumption, **[U]** not verifiable without playing. Nothing here is player feedback.

---

## 0. Headline

1. The *raw labour* to reach "fully equipped + base" is small, because the new-world **starter camp already contains** a campfire, spit, 2 lean-tos, 2 beds, a **workbench** and a **drying rack**, plus 7 wood, 3 stone, 1 flint, 2 fibre, 2 sticks, a spear and a club [V `BuildingWorld.cs:126-145`]. Modelled time: **≈45 min optimised / ≈110 min ordinary / ≈330 min struggling** [M].
2. The grind is not in total volume. It is concentrated in **specific traps and chores**: hand-axe boulder mining, fibre→cord, drink-by-berry, timber crosscutting, research table shuffling, and several hidden mechanics.
3. **Water cannot be drunk.** Thirst rises only from fruit/vegetables [V `PlayerSurvival.cs:90-98,150-162`; no other `thirst +=` anywhere]. At the standard difficulty (18 min empty) that is one red berry every 76 s, for the whole session.
4. The strongest *obtainable* armour is **wooden** (chest, bracers, leg guards, helmet) + leather boots. Steel "Heavy Assault" exists but is developer-command only [V `Inventory.cs:93`].
5. Everything needed lies within ~250 m of spawn. 2.0 km² of the 36 km² map is playable grassland [V, measured from `Regions.bytes`]; the area inside 300 m is 0.28 km² (14%) and already holds all Age I inputs. The map is far larger than the content.

---

## 1. What "strongest equipment" actually is [V]

| Slot | Best obtainable | Stops cut/stab/blunt (fresh) | Durability | Mass |
|---|---|---|---|---|
| Torso+upper arm | Wooden chest plates | .55 / .50 / .30 | 140 | 5.5 kg |
| Forearm | Wooden bracers | same | 90 | 0.8 |
| Legs | Wooden leg guards | same | 120 | 3.0 |
| Head | Wooden helmet | same | 110 | 1.2 |
| Feet | Hide boots (leather) | .45 / .30 / .10 | 80 | 0.8 |

Other Age I materials: leather .45/.30/.10, fur .38/.25/.20 (very warm), wool tunic .18/.08/.28, thatch .16/.10/.22, fibre .10/.05/.15 [`Anatomy.cs:61-77`, `AgeIClothing.cs`]. Wood set total ≈ 11.3 kg → burden 0.31 → **−8.6% move speed, +23% stamina cost, −9% stamina recovery** [V `Anatomy.cs:140-153`]. Gathering tool: **stone axe** (only tool besides hand axe that can break boulders; only tool that splits timber). Melee: spear (30 dmg, 80 dur), stone maul (45 dmg, 200 dur). Ranged: bow (30 dmg).

---

## 2. Objective bill (computed by `sim.js` from `Resources/Crafting/AgeI.json` + `Resources/Knowledge/*.json`) [V]

Objective: hand axe, flint knife, bone knife, spear, stone axe, stone maul, slingshot, bow + 20 arrows, 4 wood armour pieces, hide boots, stone hoe, watering vessel, waterskin, measuring cord, hammer; research table, storage chest, skinning frame.

* **Research:** 25 experiments (timers total 181 s), 22 engrams learned (free and instant — nothing is spent), samples consumed: 3 flint, 3 wood, 3 stick, 2 bone, 2 leather, 1 dried pelt, 1 offcut, 2 wheat seeds, plus kept samples. Instrument wear: every experiment costs 1 wear on each instrument (hammer 4, flint knife 6, hand axe 2, stone axe 4, bone knife 3, stone maul 2).
* **Crafting:** 66 craft operations, 176 s of craft timers. 42 of them are **Cord** (1.4 s each).
* **Raw materials:** **Fibre 156**, Wood 39 (+~12 fuel), Stick 26, Flint 8, Stone 8, Bone 1, Dried pelt 2, Log 1, Fat 1.
  * **126 of the 156 fibre (81%) is cord** (3 fibre → 1 cord). Wood armour alone: chest 18 fibre, legs 20, helmet 12, bracers 8 = **58 fibre, 15 wood**.
* **Tool replacements:** none forced by crafting/research (flint knife total wear 20/40, hand axe 4/40, hammer 5/40). Replacements are forced only by **gathering** (§4.1).
* **Hidden gates:** `concept.projectiles` (needed for slingshot → bow → arrows) has **no experiment**. It is granted only by hitting a creature with a thrown object [V `PlayerInteraction.cs:672`, `ThrownItem.cs:128`]. Nothing in the UI says so [U on UI text].

---

## 3. Progression timeline [M — cumulative minutes]

| Milestone | Prereqs / content | Experiments (new) | Crafts | Net raw gathered | Opt | Ord | Struggling |
|---|---|---|---|---|---|---|---|
| M1 hammer, research table, hand axe | flint inspect + strike | 2 | 6 | wood 3, stick 5, fibre 12, flint | 3 | 7 | 21 |
| M2 stone axe, spear, maul | hafting chain: wood split, stick bend/break, measuring cord, wood load, flint edge, flint haft | 6 | 11 | stone 6, flint 2+, fibre 21, stick 6 | 10 | 23 | 71 |
| M3 knives + ranged kit | bone chain, slingshot/bow/arrows, thrown-stone discovery | 4 | 15 | fibre 29, stick 12, flint 5, bone 1 | 19 | 45 | 139 |
| M4 butchery, curing, leather, boots | pelt stretch, dry, scrape, 3 leather tests | 7 | 9 | 2 pelts, fibre 18, wood 6, 1 log | 31 | 75 | 227 |
| **M5 wood armour (4 pieces)** | needs M4 (`concept.clothing` comes from a *leather* experiment) | 1 | 17 | wood 15, **fibre 58** | **38** | **93** | **275** |
| M6 chest, hoe, vessel | agriculture chain needs wheat seeds | 5 | 8 | fibre 18, wood 12, stone 2 | 45 | 110 | 327 |

Not on this clock: first crop (carrot 1.5 world days = **36 real min**, wheat 60, potato 72, onion 48; a world day is 24 real minutes [V `WorldClock.cs:10`, `Crops.cs`]) — it runs in parallel but a farm that actually feeds you is >1 h away. Also unmodelled: fire fuel, cooking, injuries/infection, wolves, sleep.

### Time distribution [M]

| Category | Opt | Ordinary | Struggling |
|---|---|---|---|
| Gathering (pickups, bush stripping) | 12% | 10% | 7% |
| Processing (axe on timber/rock) | 10% | 10% | 7% |
| Transport / walking | 18% | 18% | 18% |
| Crafting (UI + handling) | 7% | 7% | 6% |
| Research (table handling, exploration) | 11% | 19% | 26% |
| Building | 2% | 2% | 2% |
| Hunting (incl. fighting; not split) | 17% | 18% | 16% |
| Survival upkeep (berries) | 5.5% | 7% | 12% |
| Waiting on timers (craft + research + drying) | 17% | 11% | 6% |
| Exploring | inside travel (scouting factor 1.0 / 1.5 / 2.5) | | |

Action counts, ordinary: ~320 axe swings, 8 trees, 2 boulders, 66 crafts, 25 experiments, 21 learns, 32 bushes stripped, 6 rabbits, ~3.4 km walked. Optimised: ~210 swings, 4 trees, 0 boulders, ~2.2 km. Struggling: ~5.8 km.

**Assumptions [M, not verified]:** sprint-cycle travel 5.0/3.9/3.0 m/s (walk 2.8, sprint 6.4 with 100 stamina at 8/s [V]); per-action UI overhead 0.5/1.2/2.5 s; per-experiment table handling 8/18/35 s; per-craft UI 2.5/5/10 s; rabbit hunt 60/130/260 s; exploration factor on research ×1/1.6/2.5; general overhead ×1.12/1.35/1.8. Axe swing seconds (0.72 stone axe, 0.6 hand axe) assume model length ≈0.7/0.3 m, not measured. Halving or doubling the UI constants moves ordinary time by roughly ±25 min.

---

## 4. Excessive grind: evidence

### 4.1 Hand-axe boulder mining [V mechanics, M counts]
`Anatomy.StoneWear = 10`, hand-axe `Brittleness = 1.6` ⇒ **16 wear per swing on a 40-durability axe**; edge loss 19/swing against edge life 25 ⇒ power 1.0, 0.58, 0.45, and the axe is gone after **3 swings (≈2 damage)** [`Anatomy.cs:181-236`, `ResourceField.cs:354-420`]. A boulder has `max(12, 15·radius)` hp.

| Boulder hp | Hand axe: swings / **axes consumed** | Returns | Stone axe: swings / axes | Stone axe + sharpening |
|---|---|---|---|---|
| 12 | 18 / **7** | 2 stone, 5 flint | 11 / 1 | 7 / 1 (3 sharpens) |
| 15 | 22 / **8** | 2 stone, 6 flint | 13 / 2 | 9 / 1 (4 sharpens) |
| 30 | 45 / **16** | 4 stone, 9 flint | 26 / 3 | 17 / 2 (7 sharpens) |

One stone via hand axe ≈ 4 hand axes = 4 craft ops, 12 fibre, 11 swings. The **starter camp supplies 3 stone, so the first stone axe needs no boulder**; the trap hits players who try the natural verb ("Break"). Stone axe is 8× better per boulder and 2× per tree. Sharpening is instant, free, needs a stone in the pack (not consumed) and costs 25% of the dulled amount in durability [`PlayerInteraction.cs:729-737`] — undiscoverable except by right-click hint in the inventory.

### 4.2 Timber [V]
Effort: felling 990×(r/0.28)², floor 347; crown strip 90×(2+h/4, 3–6); each crosscut the same area law at its height [`Timber.cs:10-90,217`]. Sampled trees (r0 0.17–0.42, 2.4–5.3 m usable trunk) ⇒ ≈3,600 effort per tree: **38 stone-axe blows (+1 sharpen), or 70 hand-axe blows and 2 axes**. Output depends on a hidden technique:
* No splitting (hand axe cannot split; "only the stone axe splits"): every ≤0.59 m round is **one** Wood ⇒ ≈**6 Wood/tree**, 5 crosscuts.
* Stone axe, stand ≤0.8 m rounds upright and split (one blow each, `Timber.cs:61-67,830`): halves → quarters → eighths; ≈**17 Wood/tree** for ~14 extra blows.
Stumps (2 Wood for ~4 blows) are the cheapest wood but there are only ~33 within 200 m [sample]. Wood is a 1-item-per-object pickup (`Offer`, 0.65 s each).
Needed: ~50 Wood (39 + fuel) = **3 trees (informed) vs 8 trees (not)**.

### 4.3 Fibre and cord [V]
156 fibre. Bushes hold `max(3, round(6·width))` pieces (≈6), 80% fibre, harvested **one piece per hold of 0.7 s**; the bush is then **permanently removed** (`stage = -1`, saved) [`ResourceField.cs:310-337`]. That includes berry bushes once empty — stripping one for fibre deletes a water source. 156 fibre ≈ **32 bushes, ~190 hold actions**, ~2 km of walking at the sampled density (255 bushes inside 200 m). Then **42 separate 1.4 s cord crafts**.

### 4.4 Drinking [V]
`thirstMinutes = 18` (The Hunt), 11 (Long Winter), 30 (Abundance); red berry +0.07, blue +0.08, black +0.06 (toxin), carrot +0.06 [`PlayerSurvival.cs`, `Difficulty.cs`]. Waterskin only washes wounds / waters crops. Sustaining thirst = **0.79 berries/min = 47/h** (Long Winter: 80/h). A bush gives ~4 berries and re-ripens ~192 s after a pick (+24 s per berry) [`ResourceField.cs:655-668`]. Modelled cost 4–7 s per berry ⇒ 5.5–12% of play, but it is a hard interrupt every ~76 s of thirst budget. Hunger is covered for free (berry +0.09 vs 28-min drain). Thirst is *not* restored by meat, so hunting never helps water. Farming can't carry it: 1 carrot = 0.06 → ~18 carrots per 18 min.

### 4.5 Research handling [V mechanics, M time]
Pure timers are tiny (181 s). Cost is the table: one **sample slot + one slot per instrument kind**, tools must be moved in and out, the sample is **destroyed** for 11 of 25 experiments, the player must stay at the table, then switch to the Engram page to learn (21 clicks, free). The tree has ~40 non-known discoveries with cross-dependencies (e.g. stick limit needs the measuring cord *crafted first*), so a first-time player explores far more than 25 experiments (×1.6/2.5 factor is **[M]**).

### 4.6 Leather gate for armour [V]
Wood armour engrams need `concept.clothing`, revealed by `leather_impact` (leather + stitching), which needs `technique.hideworking` ← scraping a **dried pelt**, ← pelt stretch, ← rack, ← killing and skinning an animal ← skinning frame (needs a **Log**). So a "wood" armour requires hunting, curing and a log haul. Pelts needed: 3 (two for research, one for boots).

### 4.7 Stamina on repeated blows [V]
Axe swing = `7·√mass` stamina clamped, ×0.45 = **≈4.1 per swing**, 100 stamina ⇒ ≈24 swings; regen delay is 1.1 s but the swing interval is ~0.72 s ⇒ **no regeneration during continuous chopping**. Armour burden raises this by 23%. Forced pauses ~1–5 s per 24 swings (+8–25% chopping time in my model).

### 4.8 Fire fuel [V]
`WoodSeconds = 90`, 6 slots ⇒ 9 min per full fire; keeping the camp fire lit for an hour costs **40 Wood** — equal to the whole armour objective. Starter fuel exists; fire is required for cooking and one experiment (`wool_damp`) only.

### 4.9 Logs [V]
Hauling speed ×`clamp(1/(1+0.67·effort), .2, .95)`, no sprinting, 2·effort stamina/s with leg damage when empty. A trunk round of r=0.28 has effort ≈6.5 ⇒ **×0.19 speed (0.5 m/s)**. Structural items need whole logs (frame 1, foundation 4, doorway 5, wall 3, palisade 8–9).

---

## 5. Top 20 tedious requirements (worst first)

| # | Item | Current (verified) | Quantitative evidence | Time (ordinary) | Why frustrating | Source / value |
|---|---|---|---|---|---|---|
| 1 | Drink-by-berry | no drink action; 0.07/berry; 18 min | 47 berries/h; poison/white berries mix in | ~7% of all play, forever | Chore with no skill/choice; mandatory | `PlayerSurvival.cs:9,85,150`; `Difficulty.cs` |
| 2 | Hand-axe boulder mining | 16 wear/swing, 40 dur | 8 axes, 22 swings for 2 stone | ~1.5–2 min per stone | Craft-swing-craft loop; trap | `Anatomy.cs:213`, `Brittleness` |
| 3 | Fibre supply | 1 piece per 0.7 s hold, bush deleted | 156 fibre = 32 bushes, ~190 holds | ~10 min | Pure repetition; destroys berry bushes | `ResourceField.cs:310-337` |
| 4 | Cord crafting | 3 fibre → 1 cord, 1.4 s each | 42 crafts (126 fibre) | ~4 min incl. UI | Same click 42×; 81% of fibre | `AgeI.json` `cord` |
| 5 | Research table handling | sample + instrument slots, sample destroyed | 25 experiments, 21 learns | 20 min (incl. exploration) | Menu shuffling dominates 181 s of real work | `Research.cs` |
| 6 | Hidden: stone-axe splitting/standing | only stone axe splits; ≤0.8 m rounds | 6 vs 17 Wood/tree | +5 trees / ~8 min if unknown | Mechanic undiscoverable by feel | `Timber.cs:15,61,830` |
| 7 | Crosscut effort | same r² law per cut | ~520 effort/cut, 4–5 cuts/tree = 58% of tree work | ~6 min | Each cut ≈ felling again, yields 1 Wood | `Timber.cs:81-86` |
| 8 | Hidden: `concept.projectiles` | event-only discovery | gates slingshot/bow/arrows | unknown (stall) | Dead end with no hint | `PlayerInteraction.cs:672` |
| 9 | Leather chain before wood armour | clothing concept from leather | 3 pelts, 7 experiments, 1 log | ~30 min (M4) | "Wood" armour needs a hunt first | `AgeI.json` experiments |
| 10 | Stamina on continuous swings | delay 1.1 s > interval 0.72 s | 24 swings/bar, +23% with wood set | +10–15% chopping | Stalls mid-job | `PlayerStamina.cs:7`, `WeaponMove.cs` |
| 11 | Campfire fuel | 90 s/Wood | 40 Wood/h | ongoing | Fire dies; costs the same as armour | `CampfireFuel.cs:15` |
| 12 | Log hauling | ×0.19–0.6 speed, 2 stamina/s | 0.5 m/s for a big round | ~1–3 min per haul | Crawling | `PlayerMotor.cs:112` |
| 13 | Tool consumption of hand axe/flint knife | durability 40 | knife 20/40 used by objective | low | Bounded; not a bottleneck | `Inventory.cs:197` |
| 14 | Hunting for pelts | rabbit spawns 10–45 m, respawn 45 s, count 14 | 6 rabbits | ~20 min | Food is irrelevant (berries) so hunting is only for pelts | `Rabbit.asset`, `AnimalField.cs` |
| 15 | Stick gathering | pickups hold 3 | 26 sticks ≈ 9 pickups | ~2 min | minor | `ResourceField.cs:371` |
| 16 | Building hits | 2–3 hammer hits/component, 40-durability hammer | ~25 hits for table/chest/frame | ~3 min | minor | `BuildingDefinition.cs:205` |
| 17 | Wood pickups | 1 item per piece, 0.65 s | 50 Wood = 50 pickups | ~4 min | Many tiny pieces | `Timber.cs:771` |
| 18 | Crop wait | carrot 36 min, wheat 60 | cannot supply thirst | passive | Farm is not a survival answer | `Crops.cs` |
| 19 | Wool/fur only for upgrades | not on the path | — | — | Shears/wool optional | — |
| 20 | Heavy armour burden | −8.6% speed, +23% stamina cost | wood set 11.3 kg | permanent | Upgrade makes core loop slower | `Anatomy.cs:148-153` |

(Rows 13, 15–19 are small; they are listed to complete the ranking and show what is **not** a problem.)

---

## 6. World environment [V unless noted]

* Playable grassland: **2.0 km²** of a 6×6 km terrain; spans x −674…867, z −1020…1500; 100% grass inside 300 m, 81% inside 500 m, 63% inside 800 m of spawn (0,0).
* Procedural densities per 100 m² (grassland): trees 0.09, bushes 0.2, boulders 0.03, loose sticks 0.04, loose flint 0.025 [`Biomes.cs:29`]. Authored scatter dominates near spawn: standing trees (pine+broadleaf) ≈ 4/22/396/1375 within 50/100/200/400 m; boulders 5/22/72/218; loose stones 0/1/2/28 (25/50/100/200 m, sample); flint 77 within 100 m; sticks 74 within 100 m; bushes 53 within 100 m; berry bushes ≈ 26 within 100 m.
* Nothing the objective needs is scarce, and nothing needs travel beyond ~250 m except stumps (33 within 200 m) and stones if you skip boulders (28 loose within 200 m).
* Wildlife: rabbit 14 (near player, respawn 45 s), chicken 30 (map-wide), sheep 24 (map-wide ≈ one per 83,000 m²), wolf 6 (grassland weight 0.15, 240 s respawn); horse and ram are 0-count. Rabbit meat 1.19 kg ≈ 0.71 of a hunger bar; sheep 17.7 kg. Food supply is more than adequate; **water is the scarce survival resource**.
* Regeneration: berries regrow (~290 s per full bush); fibre bushes do **not**; boulders regrow after `regrowSeconds = 240 × difficulty`; stumps/trees: not re-checked [U].
* Exploration value: Age I content fits in ~14% of the playable area. No Age II+ content exists to pull the player outward [V — `Ages` have no requirements beyond I]. Map scale is not justified by current content.

---

## 7. Equipment efficiency [V stats, M time]

| Upgrade | Acquisition (opt min cumulative) | Gain | Pays back? |
|---|---|---|---|
| Hand axe → stone axe | M2 ≈ 7 min (opt), 16 (ord) | tree 70→38 blows, 2→1 tools; boulder 8→1–2 axes; unlocks splitting (6→17 Wood/tree); dmg 25 vs 20 | **Yes, inside the objective** (≈50 Wood saves ~5 min ordinary, one boulder saves ~1.5 min) |
| Stone axe → antler pick | 5 recipe + bone chain | cannot break boulders or split; wreck 24 | **Worthless for gathering** |
| Spear → maul | 4 stone, 2 wood | 45 dmg, 200 dur, 1.36 s interval | marginal (33 vs 39 raw dps) |
| Spear vs club (free in camp) | spear free in camp | 30 vs 30 dmg; spear reach 2.3 m | camp already ships both |
| Bow | slingshot + bow + arrows research | ranged; needs hidden discovery | gated by #8 |
| Leather → wood armour | M5 ≈ 7 min opt / 18 ord | cut +.10, stab +.20, blunt +.20 over leather | Only vs club/wolf damage; −8.6% speed, +23% stamina cost |
| Wood armour vs nothing | — | 55% cut / 50% stab / 30% blunt per covered zone | Yes if fighting; ~wolf 6 and rabbit don't threaten |

Raw weapon rates (interval from `WeaponMove`, before load scaling): knife 18/0.40 s = 45; harpoon 34/0.76 = 45; spear 30/0.76 = 39; spiked club 35/0.96 = 36; club 30/0.92 = 33; maul 45/1.36 = 33; stone axe 25/0.82 = 30; bone/flint knife edge 30/25–30 life. In flesh a blow wears a tool only 25% of the time, so **weapon durability is irrelevant** (spear ≈320 blows). Armour absorbs wear too, so replacement is rare.

**Does progression change how the player interacts with the world?** Only once: hand axe → stone axe (rocks and wood become available). Wood armour, maul, bow and boots change survival numbers but not what the player *does* in a grassland with six wolves and no hostile pressure.

---

## 8. Gameplay quality [subjective; derived from the numbers]

| Stage | Repetition | Decisions | Skill | Risk/reward | Verdict |
|---|---|---|---|---|---|
| Bootstrap / first tools | low | some (what to research first) | low | none | engaging, readable |
| Timber (fell, crosscut, stand, split) | high | direction, length choice | physics aiming | none | **best mechanic** but hidden and uneven |
| Boulders | high | none | none | none | trap |
| Fibre/cord | very high | none | none | none | pure chore |
| Research | medium | which test next | none | none | good fiction, heavy UI |
| Hunting | medium | approach, weapon | yes (aiming, bow) | wolf risk (rare) | engaging but unrewarded (food unneeded) |
| Water | constant | none | none | punishing if ignored | chore |
| Building | low | yes (placement) | low | none | fine |

Technically sophisticated but contributing little: per-piece timber with exact cut positions yields 1 Wood each; the injury/infection/mushroom/farming systems have no pressure in the current scope; steel armour exists only for commands.

---

## 9. Bottlenecks

1. **Minutes 1–25:** fibre + cord, hand-axe boulder trap, no water action, hidden research order.
2. **M3–M4:** `concept.projectiles` dead end; leather chain before wood armour.
3. **Return loop:** after M6 there is nothing to chase — no Age II, no threat, 4 wolves max.
4. Players who find the water chore early are likely to leave before reaching armour [**U** — behavioural guess].

---

## 10. Recommended changes (proposals only — need approval)

Priority = expected improvement per effort.

| P | Change | Current → proposed | Expected effect |
|---|---|---|---|
| 1 | Add a drink action | none → at running water: 2 s, +0.35 thirst; waterskin sip +0.25 | removes 47 berries/h chore; frees 5–12% of time |
| 2 | Cord recipe | 3 fibre → 1 cord (1.4 s) → **2 fibre → 1**, and craft ×N in one op | fibre 156 → ~110; 42 → ~10 operations |
| 3 | Fibre bushes | delete when stripped; 0.7 s/piece → keep bush (regrow 240 s), hold 1 pull = 3 pieces | removes ~190 holds; protects berry bushes |
| 4 | Hand axe on rock | StoneWear brittleness 1.6 → 1.0, durability 40 → 60 | axes per 15-hp boulder 8 → 5 (computed) — or simply disallow hand axe on boulders |
| 5 | Crosscut effort | per-cut = felling at same radius → **×0.5** | tree 3,600 → 2,600 effort; ~8 fewer blows/tree |
| 6 | Wood yield per round | 1 Wood per ≤0.59 m round → 2 per round if thickness ≥ 0.4 m | hand-axe players: 6 → ~9 Wood/tree without hidden splitting |
| 7 | Stamina on swings | regen delay 1.1 s → 0.5 s for work actions (or axe cost 7 → 5) | removes forced pauses (+10–15% speed on chopping) |
| 8 | Research table | learn step free but separate → auto-learn when requirements met; tools drawn from pack within 3 m | 21 clicks + 25 shuffles removed (≈8–10 min ordinary) |
| 9 | `concept.projectiles` | event-only → also revealed by `stone.heavy` + any throw, or a one-line hint on the slingshot engram | removes dead end |
| 10 | Campfire fuel | 90 s → 180 s per Wood | 40 → 20 Wood/h |
| 11 | Wood armour gate | requires leather chain → `concept.clothing` also revealed by an existing wood/fibre test (e.g. `wood_frame`) | removes 3 pelts + 7 experiments from the armour path |
| 12 | Age II | none → give the game a reason to leave 14% of the map | long-term retention |

Values for #4 computed with the same model as §4.1 (5 hand axes for hp 15). The others are design proposals, not simulated.

---

## 11. Final verdict

* **Realistic time to be fully equipped with a basic base:** about **1¾ hours ordinary** (range 45 min experts to ~5½ hours for a struggling first-timer), plus ≥ 36–72 min of passive crop growth before any farm yields. [M]
* **Repetitive labour:** about **40–50% of ordinary time** is fibre/cord, rock/timber swinging, hunting walks and survival upkeep; the rest is research handling and walking. [M]
* **Meaningful mechanics:** the physical timber work (aim a cut, stand a round, split), hunting with a real weapon, the deductive research tree (discover → combine → learn), and placing structures.
* **Wasted time:** drink-by-berry, hand-axe boulders, per-piece fibre, 42 cord crafts, table shuffling, campfire feeding.
* **Compelling loop today?** Not yet. The first hour has a clear arc (flint → hafted axe → knives → armour). After M6 there is no sink, no threat and no goal; hunger is trivial, thirst is a chore, not a decision.
* **Greatest-impact changes:** (1) drinking, (2) fibre/cord economy, (3) remove the hand-axe boulder trap, (4) streamline the research table, (5) cut crosscut effort and show the split technique, (6) add pressure/goals after M6.

### Caveats
* **Not checked in Play:** real swing durations, UI overhead, animal flee/aim difficulty, wolf encounters, hidden tutorials/tooltips, actual berry colours/poison share, whether the starter camp is intact at the player's spawn on every world.
* The simulation ignores injuries, deaths, night, cooking, fire upkeep, and wasted trips; ordinary/struggling multipliers are my assumptions, not data.
* Hit points per boulder use `max(12, 15·r)`; typical r not measured (table gives 12/15/20/30).
* Scripts: `PrimalAudit/progression-sim/sim.js`, `sim2.js` (outputs `sim_out.json`, `sim2_out.json`).
