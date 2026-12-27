# Digging in caves

Every part of a cave can be dug: walls, floor, roof, pillars, the tunnel behind the mouth, and the hillside above. It works in `Assets/Scenes/CaveMouthTest.unity` only. The game has no caves yet, so nothing in it has changed.

## How it works

- **The mines know the cave.** `PlanetMines.Hollow` tells the mining code how far a lattice point lies outside a cave. `CaveHollow` measures that from the cave's own rock. Without a hollow set, the mines behave as before.
- **Only digs are saved.** The cave comes from the seed. `Capture` and `Restore` store what players dug, as for any mine: about 10 kB for 130 blows.
- **Two surfaces share the wall.** The cave keeps its shaped rock. `CaveCut` trims it where a dig cut into it, and trims the dig's surface where it stands out into the cave. Each goes on for 10 cm in the rock behind the other, so no gap shows.
- **Same stone.** Dug rock takes the cave's texture. Its shape is rougher, on the mines' half-metre lattice.
- **One list of terrain holes.** `CaveSiteView.CutTerrain` joins the holes for the mouth with those for digs. In the game, `PlanetRework.CutHoles` still knows only the mines and would close a mouth again.
- **Shadow.** Each dug block sets its shadow surface back along the dig's own direction, so that neighbouring blocks agree. Otherwise sunlight falls into the tunnel between them.
- **Thin shells.** Between a dig and a cave the rock can be thinner than the lattice. `PlanetMines.Would` lets such a shell be struck, so it never stays standing.
- **Filling** puts back only what was dug. It cannot fill the cave itself.

In the test scene the left mouse button digs and the right one fills, with the pick's own radius, bite and reach.

## Checks

`CaveDigCheck` (menu `PRIMAL/Caves/Dig Check (planet 2)`, report in `Logs/cave_dig_check.txt`) digs in a physics scene of its own. In each cave it digs a tunnel, a pit, the roof, a pillar, a joint between two modules, the rock face at the entrance, and a shaft from the hillside. From inside each dig it looks in 260 directions for a way through the rock. It walks the new tunnel, compares the digs after a save, and fills everything again.

| Check | Result |
| --- | --- |
| Inside the caves: tunnel, pit, roof, pillar, joint (18 caves on planet 2) | no findings |
| Rock face at the entrance and shaft from the hillside, the same 18 caves | 16 of all 723,060 looks see through, and 3 meet rock standing a little out, in 5 caves |
| Walks, saving and filling again, the same 18 caves | no findings in 2,806 blows |
| Control: dug rock taken away | reported in all 7 places |
| Old and new `PlanetMines` without a cave, 40 random runs | 4,706 changes, 56,472 places, all the same |

The pinholes at the entrance were not there with the first, simpler mouth. A wider overlap (20 cm) did not close them and made blows slower.

A blow takes 40 to 50 ms on average in the Editor and up to 190 ms, on a machine that was also running other work. That is on the main thread and not measured in a build.

## Known limits

- Rock never collapses. A pillar can be taken away, and a roof stays up on its own.
- Ore deposits in caves are separate work and are not tied to the rock behind them.
- Knife-thin edges, as on the stub of a pillar, can show small dark notches.
- The rock face at the entrance can show pinholes where it is dug. The loose boulders before it cannot be dug.
- The game's own pick can refuse a blow. Straight down on flat ground, 15 % of blows at random places say "There is nothing to dig", because the ball reaches no lattice point. `CaveSiteView.Dig` tries again 0.2 m deeper, which always worked in the same test. `PlayerGroundwork` does not do that yet.

## Before the game can use it

- `PlanetWorld` must set `Hollow`, cut the cave's rock when a change arrives, and join the two lists of terrain holes.
- The host and guests must get the same cave from the seed. Digs already travel as `MineChange`.
- Blows should be spread over frames or moved off the main thread if they prove too slow in a build.
