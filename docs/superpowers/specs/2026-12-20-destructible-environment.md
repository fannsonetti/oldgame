# Destructible environment: assessment and design

Read against `dagsi/shore-dive` at `c5bcbaa`. The table is the state before Phase 1. "Works" below means the code path is complete and has an existing check; it was not all replayed for this document.

## Assessment

1 = implemented and working, 2 = implemented but needs improvement, 3 = partial, 4 = missing.

| Feature | State | Where it lives now | What is needed |
| --- | --- | --- | --- |
| Digging, raising, flattening, smoothing | 4 | `PlanetGround.Height` is a pure function of the seed | An edit layer added to that function |
| Terrain collider, tile and water refresh | 4 | `PlanetRegion.Patch` builds a tile once | A local update of a built tile |
| Saving and sending terrain edits | 4 | `PlanetState`, `SharedWorld` | One list in the save, two messages |
| Tree felling, stumps, trunks, logs | 1 | `ResourceField`, `TimberYard`, `TimberRules` | Nothing |
| World-wide timber persistence | 1 | `TimberYard.Capture`, `WorldScatter.CaptureSpent`, `PlanetRecords` | Nothing |
| A part-chopped ordinary tree | 3 | `WorldScatter.spent` in memory only | `CaptureSpent` drops any entry with something left |
| Boulders: health, tools, drops, regrowth | 1 | `ResourceField.RockSource`, `Landmark` | Nothing |
| A part-broken ordinary boulder | 3 | As for trees | As for trees |
| Segmented deposits, mined piece by piece | 4 | `Landmark` has one health for a whole rock | Segments per landmark. New models need approval |
| Buried deposits | 4 | None | Depends on digging. Which minerals, and where, is an owner decision |
| Structural support | 1 | `BuildingWorld.Link`, `Spread`, `Remove` | Nothing to its values |
| Foundations that notice the ground change | 4 | `grounded` is set once, at spawn | Re-test the pieces near an edit |
| Support of buildings on unloaded ground | 2 | `BuildingWorld.OnGround` raycasts | See "Existing fault" |
| Tools, durability, XP | 1 | `ItemId.AntlerPick`, `ItemId.StoneHoe`, `PlayerInteraction.SwingTool` | Reused. No new items |
| Host authority, requests, late join | 1 | `SharedWorld`, `NetworkLobbyService` | Extended by its conventions |
| Animals and players on changed ground | 1 | `World.Current.GroundAt`, physics | They follow once the height function does |
| Farming on planets | 4 | `FarmWorld` needs a bounded `Terrain` | Out of scope. It is why the hoe is free for earthworks there |

No phase so far needs an architectural rewrite.

### Existing fault

`BuildingWorld.OnGround` tests for ground with a raycast against loaded terrain. On a planet, a building outside the streamed area has none, so it loads as unsupported, and the next `Remove` anywhere deletes every unsupported piece in the world. It predates this work, but digging would trigger it more often. Phase 1 fixes it: where no ground collider answers, the planet's own height does.

## Phase 1 (built): digging in any direction, and shaping the surface

The owner asked for unrestricted digging: shafts, tunnels, mines and chambers. A height map cannot hold those, so there are two layers, both kept apart from the generated planet.

- **`PlanetMines`: dug rock.** A half-metre lattice of signed bytes, each the distance in centimetres outside everything dug. Rock is what lies under the surface and is not dug, so nothing of the planet is copied. Only 8 m blocks (4 kB) that a dig touched exist. A dig takes a minimum and a fill a maximum, so a message heard twice changes nothing.
- **`PlanetEdits`: moved surface.** Whole centimetres at the points of the 1 m height lattice, for levelling, raising and smoothing. `PlanetGround.Height` adds it to `Generated`, which is untouched.
- **Canonical.** Both are kept by canonical place, with one owner a point, so origin moves, laps and seams need no conversion. Along z = Period/2 both half-turned sides are each other's far side, so the last block draws the faces on that line (`PlanetMines.Last`).
- **Shown** by `PlanetRegion.Patch` (`PlanetRework.cs`): a mesh and collider a block, and a hole in the terrain where a dig opens the surface. The terrain stays whole until every block that replaces it stands. Blocks under the ground are made within 56 m of a player and dropped past 80 m, 4 ms a frame. A tile nobody used for 60 s is packed in memory.
- **Shadows.** A hidden skin with joined faces, turned towards the rock and set 10 cm into it, keeps the sun out. The visible walls have corners of their own, between which light fell.
- **The rim.** A two-sided strip (`Hem` in `MineMesh`) joins the terrain's edge to the dug ground tucked under it, or the sky shows through the slit from low down. Tiles with an opening are drawn at full detail, so that their edge lies where the strip expects it.
- **Saved** in `PlanetState.ground` and `PlanetState.mines`, one compressed record a changed tile, restored before any tile is built. Older saves have neither and load as before. A record that cannot be read is kept as it is, and nobody can dig over it.
- **Shared** through `SharedWorld`: `GroundUse` (a guest asks), `GroundState` (the host's word, 15 bytes a dig) and `GroundRest` (loose stacks that moved). The host checks the tool it sees in hand, the reach, the pace, and that the blow starts from open space. Someone who joins gets the records in the world they are handed.
- **What follows the ground:** plants (still chosen by the generated height, so none come or go), stones, loose stacks, timber, food, settled animals, players and foundations. Roofed tunnels are dry; a shaft open to the sky below the water line counts as flooded.
- The map, globe preview and orbital renderer keep showing the generated planet. Only planets can be dug.

### Provisional numbers

All in `GroundRules`, in metres. None are approved balance.

| Work | Tool | Radius | Step per blow | Other |
| --- | --- | --- | --- | --- |
| Dig | Antler pick | 0.9 | 0.45 | Any direction, no depth limit |
| Fill | Stone hoe, on a dug wall | 0.8 | | 1 Stone |
| Level | Stone hoe | 1.8 | 0.3 | Towards the height underfoot, 6 up or down |
| Raise | Stone hoe | 1.3 | 0.25 | 1 Stone, to 6 above the generated ground |
| Smooth | Stone hoe | 2.2 | half way | Towards the mean of the neighbours |

R changes the hoe's work.

### Checked

- `PlanetMineTrial`, in play mode in the editor on a saved 4 km2 planet: 68 checks, no failures. A shaft, tunnel, chamber and slopes are dug, walked, and compared after an origin move, after their tiles were dropped, and after the scene was loaded again from the save file.
- `PlanetSharedTrial`, five programs on one computer over `LocalLobby`: 411 checks, no failures. A guest digs, the host digs and raises, and one guest leaves and joins again.
- Measured in the editor over 334 blows: median 12 ms, 95% about 25 ms, worst 84 ms over several runs. A dug tile took about 2 kB in the file.

- `FarmingPlayModeChecks` on the preset map: 48 checks, no failures. The planet ground (17) and surface (34) checks pass too.

### Not checked

- Steam, and play between computers.
- Frame times in a build, and very large mines. Steam takes at most 512 kB in one message, and a joining guest is sent the world in one. A new world was 110 kB.

### Limits

- Nothing caves in, and rock left without support stays in the air.
- Water does not flow into what is dug. It is either there or not, by the rule above.

## Phases 2 and 3: what is done

- A part-chopped tree and a part-broken boulder keep what is left of them in the save. `SpentSource.remaining` holds it; older saves have none and load as before, and an older build reads such an entry as grown back. The notch in the bark is not saved, only the wood left.
- Not started: deposits mined piece by piece, and buried deposits. They need new models and the owner's decisions below.

## A fault found on the way

In `f3e24ef`, `SharedWorld.SendBody` had its line that sends the swim pitch swallowed by the comment before it. Every player state came out one byte short and was thrown away, so nobody saw anyone else move. The line is back.

### Left open for the owner

- What digging yields. It gives nothing now: there is no soil item, and paying out Stone would make raising free.
- Which minerals are buried, and how deep.
- Whether digging needs an unlock. It needs only the tools now.
