# Cave generation: foundation

A cave is planned as a graph, built out of predefined modules, then checked. It is not connected to the procedural world yet.

## How a cave is made

1. **Plan** (`CaveTopologyPlanner`). Rooms are hung on open branches one by one, then pairs of rooms in different branches are chosen to be joined by loops. No geometry is involved. A draft is thrown away unless:
   - the first real choice comes within one room of the entrance;
   - at least half the junctions lead to two or more branches that hold a chamber or join a loop;
   - no more than two rooms in a row have only one way on;
   - with five or more chambers, every third of the depth has one, and no branch off the first fork holds more than 70 % of them;
   - no room is more than two rooms from a chamber.
2. **Build** (`CaveAssembler`). Each loop is built first, as one whole ring, by `CaveLoopFitter`. The other branches then grow off the rings, dead ends last. A module is turned to face the socket it joins, at whatever angle that gives. There is no grid. If a part does not fit, the last few parts are taken down and built differently.
3. **Set heights** (`CaveHeights`). Every room gets one level floor, the entrance is at 0, and the cave mostly goes down from there. The passages between two rooms share the climb unevenly, never steeper than `MaxSlope` (24 degrees; 0 gives a flat cave). Heights belong to rooms, so loops always meet. This step has its own random stream and does not change the plan view.
4. **Check** (`CaveValidator`). Works from the finished geometry and links, not from what the build believes: sockets within 2 cm and 0.5 degrees, floors within 5 mm at every socket, level rooms, no floor over the slope limit, no overlaps, at least 0.6 m of rock between modules that are not joined, everything reachable from the entrance, the exact number of rooms and loops, no passage run over the limit, and rooms joined exactly as planned.

An attempt that fails is started again with its own random stream, up to 200 times. `CaveGenerator.Generate(worldSeed, size, caveIndex)` gives the same cave for the same arguments. `CaveGenerator.Fingerprint` hashes a layout to compare two machines.

## Modules

Rooms are in `CaveRoomShapes`, passages in `CaveModuleLibrary`. A module is a wall loop with sockets and pillars.

- A socket has a position, a heading and one of three widths: 1.2, 2.0 or 3.0 m. Two sockets join when their widths are equal.
- To add a room, write its outline counter-clockwise with `CaveOutline` and yield it from `CaveRoomShapes.All`. `CaveOutline.Problems` rejects bad outlines when the library loads.
- A passage may be flexed by the generator to close a loop: its length by 0.8 to 1.25, its bend by up to 18 degrees. Art made for a passage later has to follow the same flex, for example with a spline.

`CaveBlockoutMesh` turns modules into flat grey floors, walls, ceilings and pillars, to see the plain shapes.

## Rock walls

`CaveRock` builds the rock of a placed module: walls, roof, floor and pillars, facing into the cave. The same mesh is the collider.

- **Joints.** Every opening is a `CaveArch`. Its shape depends only on the width, so any two modules of one width fit. At a joint both modules read the arch from the same socket and get the very same points, so there is no gap, not even a rounding one. That matters here: the PS1 shader snaps corners to a grid, and corners that differ at all would open and close as the camera moves.
- **Passages** are swept from arch to arch along smooth curves through the module's corners, so a flexed passage gets flexed rock.
- **Rooms** have a wall round the outline and a domed roof. Floor and roof share one triangulated plan (`CaveTriangulation`), with pillars as holes in it.
- **Unevenness** comes from noise tied to the place in the cave, so two copies of a module do not look alike and the same cave always looks the same. It fades out towards every opening.
- **Floors** follow the module's `Floor` heights, but curved and slightly uneven. The layout's limit of 24 degrees is exact only for the blockout's flat floor pieces. In 120 caves the rock floor reached 26.9 degrees, with 0.15 to 0.33 percent of its area above 24. The player's limit is 48.
- **The foot of every wall slopes out**, by at least 0.16 m in its first row. A character controller that climbs while brushing a nearly upright foot takes the wall for ground that is too steep, and stops dead. Keep this if the wall shape changes: the walk test found it in only one walk of 1,652.
- **Limits.** Rock stands at most about 0.3 m outside a module's outline, half the clearance between modules, and 0.2 m inside it (0.08 m in narrow passages). Where a room curves forward round the start of the next module, it stays inside its own outline.
- **Sunlight.** `ToShadowMesh` is a second shape that only casts shadows, 0.12 m back in the rock. The visible rock lets lines of sun in, because shadow drawing pulls flat-shaded triangles apart. Turn shadows off on the visible mesh and use this one.

A new module needs no wall work: write its outline and the rock follows.

## Stone types

A cave can be any of the six stones that the ore deposits sit in. The mesh is the same for all of them and has no colour of its own. Only the materials change: `CaveStones.Of(stone)` gives the two for `CaveRock.ToMesh`, one for the sides and one for floors and roofs.

| Stone | Ores that sit in it |
| --- | --- |
| Grey stone | copper, iron, tin, nickel, silver, zinc, titanium, quartz, `Gold_GreyStone`, `Lead_GreyStone` |
| Sandstone | gold, `Copper_Sandstone` |
| Basalt | platinum, sulfur, `Iron_Basalt`, `Nickel_Basalt`, `Silver_Basalt`, `Titanium_Basalt` |
| Limestone | lead, `Zinc_Limestone` |
| Coal shale | coal |
| Tuff | obsidian |

- Read from the deposit textures in `Resources/NewWorldArt/Deposits`, in all three sizes. The names coal shale and tuff are ours: the art does not name those two stones. Salt and rock salt show no clear host rock, and neither do the big clumps of pure ore (`Cluster_*`). The owner does not want the clumps in caves.
- Sandstone, limestone and coal shale have layers. They run level through the whole cave. Those stones have a second texture without layers for floors and roofs.
- Textures are in `Assets/Art/Textures/CaveStones`, 256 pixels for 5 m, and tile. `Tools/make_cave_stones.py` paints them. Materials are in `Assets/Primal/Resources/Caves`.
- To add a stone: add it to the script and to `CaveStone`, and make a material with the same name (plus one ending in `Level` if it has layers).
- The generator does not choose a stone yet.

## Ores

`CaveOres.Place(layout, seed, caveIndex, stone)` gives the deposits of a cave, and `CaveOres.Create` puts one in the scene. The layout and its fingerprint do not change.

- Only ores from the table above are used, so a deposit always matches the rock round it. A cave has two or more kinds where its stone has that many, common metals more often, and each room has one kind.
- **Ore stands only on ore spots.** Each room in `CaveRoomShapes` lists its own with `Ore(x, y, largest)`: a point on the wall and the largest deposit that may be there. Large spots are in the deep ends and corners. The seed picks which spots of a room are used. *Ore spots* on the test bench draws them all.
- **`CaveOres.Problems` checks the spots of every room when the library loads**, with the largest deposit on every one of them at once. All openings must still be joined by a way about 1.1 m wide, each deposit must be reachable from its front, and spots must keep off openings, pillars and each other. A room without spots is rejected.
- Every dead end and every chamber has ore, half the junctions have some, and passages have none. How much depends on the room's floor (`Amounts` in `CaveOres`):

| Room | Floor | Deposits | Small | Medium | Large |
| --- | --- | --- | --- | --- | --- |
| Small: dead ends, junctions, the alcove | under 50 m2 | 1 to 2 | 65 % | 30 % | 5 % |
| Medium | 50 to 80 m2 | 1 to 3 | 50 % | 35 % | 15 % |
| Big | over 80 m2 | 3 to 5 | 40 % | 35 % | 25 % |

- How common each ore is, as a share of all deposits in caves of its stone (measured over 900 caves each). About half are small, a third medium and a sixth large, whatever the metal:

| Stone | Shares |
| --- | --- |
| Grey stone | iron 33.6 %, copper 22.9 %, quartz 11.4 %, tin 11.0 %, zinc 7.7 %, lead 6.6 %, nickel 3.2 %, silver 1.6 %, titanium 1.4 %, gold 0.6 % |
| Sandstone | copper 76.0 %, gold 24.0 % |
| Basalt | iron 46.5 %, sulfur 29.0 %, nickel 11.3 %, silver 5.8 %, titanium 5.5 %, platinum 2.0 % |
| Limestone | lead 50.1 %, zinc 49.9 % |
| Coal shale | coal 100 % |
| Tuff | obsidian 100 % |

- A deposit that would reach through the wall into the next module takes another spot, or is one size smaller. So is one with no spot of its size left. Five rooms have no spot for a large one: the narrow and the wide dead end, and the long, the pillar and the wide cross junction.
- The places and sizes come from the seed and the layout alone. Another stone puts other ores in the same places. Size does not depend on the metal.
- The existing deposit models in `Resources/NewWorldArt/Deposits` are used as they are, with their own textures. `CaveOres.Create` puts the game's shader on them and gives them a mesh collider when a cave is built. They are imported with Read/Write on, because a dent is made in a copy of the mesh. Set that on new models too; the walk test reports one without it. `Reach` and `Back` in `CaveOres` are measured from the models, so check them when a model gets bigger.
- **Mining.** `ResourceField.OreSource` makes a deposit a boulder like any other: the same tools (hand axe, and stone axe for twice as much), the same blows for its size, and the same `StoneDamage` for dents, cracks and the break. Unlike boulders, a broken deposit never grows back: its source is removed for good, as a picked-up item's is. A cave is built from its seed with every deposit whole, so whatever puts caves in the world has to save the broken ones and leave them out (the test scene does not, and starts whole each time). Two more things differ from a boulder: the pieces land on the cave's floor and not on the land above, and the broken faces show the cave's stone.
- **Drops.** A broken deposit gives its ore and the cave's own stone, all of it at the last blow (`CaveOres.Drops`, `ResourceField.Spill`). The amounts are fixed by its size:

  | Pieces | Small | Medium | Large |
  | --- | --- | --- | --- |
  | Common ore (coal, copper, iron, lead, nickel, obsidian, quartz, sulfur, tin, zinc) | 2 | 5 | 10 |
  | Precious ore (gold, silver, platinum, titanium) | 1 | 3 | 6 |
  | The cave's stone | 3 | 6 | 12 |

  They land on the cave floor in piles of up to three, on the side the blow came from, and are picked up as any loose item is. The 14 ores and six stones are items of their own (`Items.IsMined`), made from the item models that were already there. Nothing is crafted from them yet. As with boulder pieces, piles left lying are not saved.
- Whoever builds a cave in the game adds each deposit to the session's `ResourceField` as `CaveTestBench.PlaceOres` does, with ids that are the same on every machine. Until then part-mined deposits are neither saved nor shared.
- **Shine.** The metal glints in the light of a torch, campfire or lamp; the rock round it does not, and without fire nothing shines. It is `_Shine` in `PS1Lit.shader`, off everywhere else. The shader tells metal from rock by colour: `MetalColour` and `RockColour` in `CaveOres`. Give a new ore a colour there.
- Salt and rock salt are not used, because they have no clear host rock.

## Two rules that make loops work

- **A ring is solved whole.** Placing one room of a loop and then searching for a way back failed most of the time, because the first room usually faced the wrong way.
- **A room on a loop has at most three openings, and a ring never closes around an opening that still waits for a branch.** Otherwise that branch has to grow inside the ring, where there is no ground for it.

## Testing

- `Assets/Scenes/CaveTest.unity`: change the seed, cave number and size on *Cave Test Bench*, or in the panel while playing. Sizes are Small, Medium, Large and Custom. *Walls* switches between rock and blockout, *Stone* changes what the rock is made of and which ores are in it, *Ores* shows or hides them, a left click close to an ore while playing is one blow with a stone axe, and F turns the camera's torch on and off while playing. The view shows module boundaries (cyan), sockets (by width; red is unlinked, green is the entrance) and connections (white; the passage that closes each loop in magenta, dead ends as grey dots).
- `PRIMAL / Caves / Seed Sweep`: 500 seeds per size. Also generates every cave twice to compare, and looks for shared ground on a lattice that does not use the generator's own overlap test. Report in `Logs/cave_seed_sweep.txt`.
- `PRIMAL / Caves / Rock Fit Check`: joins all the rock of a cave where corners have exactly the same coordinates, with no tolerance. The result must be one closed surface with a single hole, the entrance, and no rock may pass through other rock. Report in `Logs/cave_fit_check.txt`.
- `PRIMAL / Caves / Walk Test`: moves a player-sized capsule through every opening, checks that every wall is solid, bakes a navigation mesh and paths from the entrance to every opening of every module, and walks a character controller with the player's settings from the entrance to every room and back. The cave's ores are in place, and paths have to go round them as if they were a fifth wider than they are. Report in `Logs/cave_walk_test.txt`.

### Results, 2026-12-26

- Seeds 1 to 500 in each size: 1,500 of 1,500 caves valid, all different, all identical when repeated, no shared ground. Largest socket gap 0.001 mm, no floor steps at sockets, thinnest rock 0.60 m, steepest floor 24.0 degrees.
- Lowest floor: Small about 6 m below the entrance on average, Medium 10 m, Large 13 m. The deepest was 25.8 m down, the highest 7.2 m up.
- Rock fit check, seeds 1 to 100 in each size: 300 caves, 14,766 joints, no gaps, no doubled edges, no slivers, no rock through rock. As a control, a build with a deliberately mismatched arch failed.
- Walk test on the rock, seeds 1 to 40 in each size: 11,966 openings, 41,995 walls, 11,966 paths and 1,652 walks to a room and back, no problems. This ran in a separate Unity 2022.3.62f3 project with copies of the cave scripts. As a control, a cave with 60 degree slopes failed on the blockout walls, and the walker was stopped by a wall.
- The same walk test with ores in place, all six stones in turn: no problems, and every deposit stands on the floor. Again with the largest deposit on every ore spot of every room at once: no problems.
- Mining, in play mode in a copy of the project: all 174 deposits of one medium cave in the six stones were reached from their front, dented by a hand axe, and broken with a stone axe. Bare hands, club and antler pick did nothing, all pieces landed on the floor and went away, and a deposit came back whole. 12 to 24 points of damage each. A blow took about 4 ms on average, the slowest 67 ms. Not tried with a player's own swing, because no cave is in the game yet.
- Drops, in the same test on 2026-12-27: all 174 deposits gave exactly the amounts in the table. Every pile lay on the floor inside its own room, could be picked up, and went into an inventory. All 20 items have a name, model, texture and icon.
- Ores, seeds 1 to 300 in each size: about 14 deposits in a small cave, 27 in a medium and 49 in a large one, of which 2, 5 and 9 are large. A small room has a large deposit in 4 % of cases, a medium one in 29 %, a big one in 67 %. 11 % of small caves and 1 % of medium ones have none. Every deposit is on an ore spot, every dead end and chamber has some, the result is identical when repeated, and none reaches into another module.
- Scraping a walker along every wall of 7 large caves at a shallow angle: 11 stops in 24,390 tries. In 10 the head meets the low roof beside an opening. Steering a little away frees it. This was a one-off test and is not in the project.
- Rock: about 9,000 triangles in a small cave, 19,000 in a medium and 35,000 in a large one, in 0.05 to 0.2 s.
- Time to generate: Small 0.01 s, Medium about 0.5 s, Large about 0.9 s on average. The slowest was 6.2 s. Large caves took 3.5 attempts on average.

## Before caves go into the world

- **Passages never cross over each other.** Heights are set after the plan view is finished, so a cave has slopes but only one level at any point. Stacked levels need heights while building, and overlap tests in three dimensions. There are no shafts or drops, and rooms are level.
- **A cave needs ground above it.** Medium and large caves can go down 25 m, and some branches rise a few metres above the entrance. Placement has to check the terrain over the whole cave.
- **The entrance** is one socket of the first chamber, kept open, with 12 m of free ground in front of it. Nothing joins it to the terrain yet.
- **Larger caves take about a second to generate, and now and then several.** It uses no Unity types, so it can run on a background thread.
- **Multiplayer:** send the seed and compare fingerprints. The generator only uses its own random numbers, but it has only been run on Windows with Mono. IL2CPP and other processors have not been compared.
