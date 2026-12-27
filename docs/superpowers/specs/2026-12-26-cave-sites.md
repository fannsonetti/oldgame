# Cave sites: where a cave fits under the planet

`CaveSites` finds where whole caves fit under the land. It only reads the land. The game does not use it yet. A separate test scene opens one mouth at a time. How caves are made is in [cave generation](2026-12-26-cave-generation.md).

## How a site is found

The planet's canonical ground is divided into cells of about 512 m. `CaveSites.Find(cell)` gives that cell's cave, or null.

1. Half of the cells stay empty (`Share`). The rest draw a size.
2. Every 8 m the search tries a mouth. It needs dry land one can walk up to that is not tilted much, with room behind it for a hill (`CaveHill`). Gentle land that rises a little behind the mouth comes first. The tunnel is 15 m long: 3 m level at the height of the ground, then 12 m going down 5 m.
3. The cell's cave is generated and turned so its entrance meets the tunnel. The first mouth where the whole cave fits is taken. If none does, the next smaller size is tried.

A cave fits when it has at least 1.5 m of rock above it everywhere, no river, lake or sea above it, its lowest floor at least 3 m above the sea, and all of it inside its cell. Because caves stay in their cells they cannot meet, and a cell can be asked on its own, in any order and on any thread.

`PlanetCaveGround` connects this to a planet. It uses `PlanetGround.Generated`, the land as the seed made it and without the hills, so digging never moves a cave. Positions are canonical, and heights are above the sea.

`CaveSite` has the mouth, the direction it faces, and `ToGround`, which turns a point of the cave's plan into a place in the land. A floor's height above the sea is `Base` plus its height in the cave.

## Checks

`CaveSiteReport` checks every site again on a 0.5 m lattice, without the finder's own tests: tunnel joined to the cave, mouth on the ground, rock above, water, sea level, caves meeting, tunnel roof.

Results on 2026-12-26, with the mouths in hills: 613 caves on planets 1 to 40 (16 km2), no problems. The earlier search, with mouths cut into hillsides, was also run on 4 and 128 km2 planets, on other threads and in reverse order, 1,044 caves in all, and a moved and a raised cave were reported as they should be. Those runs have not been repeated since the mouths changed.

Not checked: other machines, and the terrain meshes as drawn in the game.

## The mouth

Every mouth is above ground, in a hill of its own. `CaveHill` says how much the land is raised at a place. It depends only on where the mouth is and which way it faces: about 6.5 m high, 38 m wide and 29 m deep. `CaveHillGround` is the land with the hill on it.

`CaveRock.Entrance` (in `CaveCrag.cs`) builds the way in. The tunnel starts on the arch of the cave's entrance, climbs to the height of the ground, and opens in a crag about 5 m high in the front of the hill. The crag runs back until the hill covers it. Loose boulders lie at its foot and on the hill.

The terrain leaves out the whole square metres that the crag touches. `CaveMouth` fills what is left of them with land. Its outer edge lies on the terrain's own points and its inner edge on the foot of the crag, and it uses the terrain's material. A flap tucked under the terrain's edge hides the pinholes that the shader's pixel snapping would leave.

`Assets/Scenes/CaveMouthTest.unity` shows this. Press Play, wait a few seconds, and walk in. The panel changes the planet, the cave and the stone. `CaveSiteView` builds the scene's land and cave, `CaveMouthBench` runs it. It has no sea, plants, animals or weather, and does not use `PlanetRegion`.

Checks:

- `CaveMouthCheck`: cave, tunnel, crag and land form one closed surface, open only along the terrain. There is rock over the whole tunnel.
- `CaveMouthWalk` (PRIMAL / Caves / Walk Cave Mouths): a player-sized walker goes in and out along three lanes, and rays over the whole mouth look for holes. With the land patch taken away the rays do find the hole.

Results on 2026-12-26: 613 mouths on planets 1 to 40 joined without a gap, with at least 2 m of rock over the tunnel. 92 mouths on planets 1, 2, 5, 7, 23 and 31 passed all walks, six at each. Nobody has walked it by hand yet.

## Before the game can use it

- **Raising the hills in the game.** `PlanetGround` has to add `CaveHill` wherever a site is, before anything asks for a height. Only the test scene does so now. Plants, paint and rivers must know of it too.
- **Opening the ground in the game.** `PlanetRegion` has to leave out the same squares and show the same land. `PlanetMines` sets a tile's holes as well, and the last to do so wins, so the two need one shared list.
- **Digging into a cave.** This works in the test scene. See `2026-12-27-cave-digging.md`.
- **Asking for the ground.** Animals, plants, buildings and the camera use the surface height. Under ground that is the wrong floor.
- **Copies of the ground.** Tiles can be drawn half-turned, and the origin moves. A cave has to be placed through the tile's frame like everything else.
- **Multiplayer.** World generation avoids library sines and arctangents so that every machine gets the same numbers. The cave code uses them. Either replace them, or have the host send its sites and fingerprints. Decide this before saves depend on it.
- **Time.** A cell takes about a third of a second on average, and up to several seconds. Search in the background, well before the player arrives.
- **Landmarks and the arrival place** are not avoided yet.
