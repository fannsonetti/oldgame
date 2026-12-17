# Looping planet: prototype findings

Checkpoint report for the [design](2026-12-17-looping-planet-design.md). Everything under "Tested" ran in Unity 2022.3.62f3 on 17 December 2026, most of it in a separate built program. Nothing of the game has been moved to the new world yet.

**Result: the flat, looping architecture holds.** Nothing found needs round terrain, radial gravity or another networking framework. Open risks are listed at the end.

## 1. Tested

| Question | Result |
| --- | --- |
| Geography (several seeds at 4, 32, 64, 128 km²) | 58 of 58 checks. Irregular continents, connected ranges, rivers, ice caps, no square edges |
| Projection | 34 of 34 checks. Angles exact, poles at 0.96x scale |
| Flat ground | 17 of 17 checks. Shared tile edges are identical to the bit, folds included |
| Walking round, east-west and over both poles, at 4, 32, 64 and 128 km² | 160 of 160 checks. Each lap ends on its starting place within 0.4 mm |
| Five players in five programs, at 16 and 128 km², and at 4 km² with 80 ms delay and 5 % loss | 2,398 of 2,400 checks in 12 runs. The two misses are one runner who stopped 45 m away where the trial allows just under 45 m |
| Players shown in the right place on the host (the `group` trial), at 4 and 16 km² | 12 of 12 checks |
| Handcrafted map | Loads without errors and can be walked. The game's own checks give the same results as before this work (section 5) |

**Walking** used the game's own `PlayerMotor`, at 8 to 14 times running speed for whole laps and at normal speed over each pole. No step, physics body or camera jumped at a fold, a pole or a moved origin. Placed blocks and felled trees were still right after their ground had been unloaded and loaded again. A rolling ball crossed the seams, and an origin move, without a jump.

**Five players** crossed the seam and the fold together, met from opposite sides, struck each other and pushed a ball across the fold, explored more than 1 km apart, crossed alone, left, rejoined and found the same world. All five always agreed on every block and tree. The host refused a blow, a block and a felling from out of reach.

## 2. Distortion

- **Underfoot there is none.** Distances, speed, building and angles are the same everywhere, poles included.
- **What varies is the size of a place on the globe compared with underfoot.** 95.7 % of the globe is within 1.5x of the average. The rest lies round four *fold points* (45° N and S, 90° E and W) and takes up 19 % of the ground. A bay there looks small on the globe and is large to cross.
- **At a fold point a full turn round the point takes half a turn.** Close by, the same spot can be seen in two directions. The generator keeps these points in open sea: land never came nearer than 315 m at 16 km². A player who sails there could notice.
- **Only straight north, south, east and west lines return exactly to their start.** A diagonal line goes round the planet for ever but may not meet its own beginning.
- A lap is 2.8 km at 4 km² (7 minutes of running) and 16.1 km at 128 km² (42 minutes).

## 3. Multiplayer

- The existing framework was enough. It needed one small change: any running world can now be joined through the lobby, not only `SharedWorld`.
- **Small planets limit separation.** At 4 km² players share a region up to 555 m apart instead of 760 m, so five players cannot all have ground of their own. This only affects how the host groups them.
- With 80 ms delay and 5 % loss, the worst correction of another player at running speed was 0.19 m beyond a normal step.
- **One fault was found and fixed while repeating the trials.** The host could show a player a whole lap away, or on the far side of a fold point, although the two stood side by side. It happened after a sudden long move by someone at the end of a chain of players, and after circling a fold point. The host now places players beside each other, outward from its own. The `group` trial covers both cases: it failed before the change and passes after it.
- The host sent about 2.3 to 2.6 MB in a whole trial of about four minutes at 16 and 128 km², and 4.7 MB at 4 km², where everyone is always near everyone.
- **In the game today the host sends every animal to every guest.** That must become "only what is near", as in the prototype, before players can spread out over a planet.
- **Proximity voice chat does not exist in the project**, so there is nothing to preserve or test. It would use the same canonical distances.

## 4. Performance

Intel Core Ultra 7 255U with its built-in graphics.

| | |
| --- | --- |
| Making a planet | 0.06 s at 4 km², about 0.5 s at 32, 1 to 1.5 s at 64, 2 to 4 s at 128, in the background |
| One player, 1920 x 1080, stand-in graphics | 3 ms a frame, 5 to 6 ms at 99 %, 17 ms at worst, also at 51 m/s |
| Host with five separate regions, without drawing | 0.4 ms a frame, 1 to 2 ms at 99 %. Usually under 12 ms at worst, once 57 ms |
| Ground kept for five separate players | 92 to 109 tiles of 128 m |

These numbers do **not** include the game's grass, trees, animals, water or terrain shader. Those will cost far more than the ground does, and need measuring as each one moves over.

## 5. Compatibility

- **26 files ask `Terrain.activeTerrain`, `WaterMap`, `WorldRegions` or `GrasslandPlan` directly**, and 29 read `position.x/z`. They must go through the shared world interface.
- **Anything that remembers a position must follow when the origin moves.** The known case is the smoothed pivot of `ThirdPersonCamera`.
- `Primal/PS1 Terrain` needs its control maps built per tile. The prototype's plain material shows faint lines at all tile borders, which is a matter of the material and not of the folds.
- **The game's own checks already fail in places**, on the code from before this work as well: Crafting Replication, Pickup Replication, Gameplay Foundation, Harvest Holds, 2 of 19 menu checks, and the shared world check, which stops at line 304 after 14 steps. So they cannot guard the migration until they are repaired.
- **A flaw in `PlayerMotor`, already in the game.** It measures its speed over the last part of a frame, which can be microseconds long. At about 60 frames a second, a test player running at 51 m/s was reported at anything from 0 to 90 m/s, and the motor sometimes took a step up to 0.67 m too long. Given whole sixtieths of a second, both disappeared (1,054 odd frames became 0). The long steps were only seen at test speeds. The motor has not been changed.

## 6. Not tested

- Steam's relay, real internet delay, reordered messages, and five real computers.
- The real wildlife, building, combat, water, weather and vegetation on a planet. The prototype uses blocks, balls and simple walkers.
- Sessions longer than about ten minutes.
- One jump of 0.46 m by another player, seen once in 13 runs with delay and loss before the last fix, while the computer was busy. It was not explained. In seven such runs since, the largest was 0.17 m.
- The starting place over hundreds of seeds (20 of 20 were good: grassland, with fresh water within 500 m).
- The globe preview, Mercator map, `locate` command and orbital view: not built, as agreed.

## 7. Try it

`PRIMAL / World / Play Planet Prototype` in Unity. WASD and mouse, Shift runs, F runs eight times faster, E fells, B builds, G rolls a ball. Keys 1 to 5 travel to the start, the north pole, the south pole, a fold point and the far side.

## 8. Suggested next steps, after approval

1. Repair the failing checks and the `PlayerMotor` flaw, so the migration has something to lean on.
2. The shared world interface, with the handcrafted map behind it first and unchanged.
3. Ground, water, vegetation and resources on the planet, measured one at a time.
4. Animals with interest management, then building, combat, weather and saves.
5. World creation, map and `locate`. The orbital renderer comes last.
