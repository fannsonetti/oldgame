# Looping planet: design

Replaces the square-world parts of `2026-12-16-procedural-worlds-design.md`. Its decisions on the preset map, saves, biomes, landmarks, console and start place still hold.

Status: the owner's request of 2026-12-17 asks for an isolated prototype (steps 1 to 4 of its development order), then a stop for approval. This document covers the prototype and the choices it tests. Migrating gameplay systems and the orbital renderer are **not** approved yet.

**(decided)** came from the owner. **(my call)** can be changed at the checkpoint.

## 1. Purpose

A flat world that loops like a planet. Geography belongs to a sphere; the ground is ordinary flat Unity terrain; the globe, the map and space views are drawn from the same data **(decided)**.

**It would be a failure if** a player noticed a seam, two players stood on different ground, an entity existed twice, the poles were a wall or a stretched mess, or the preset map or an old save changed.

## 2. The flat surface

A closed surface that is flat everywhere but has the shape of a sphere must hold its curvature in a few points. The projection decides where those are. Measured over 200,000 points on the sphere, with scale relative to the average:

| Surface | Globe within 1.5x of average scale | Stretch in one direction (99 % / worst) | Poles |
| --- | --- | --- | --- |
| Latitude/longitude grid | 95.9 % | 7.1x / unbounded | each pole becomes a line as long as the equator |
| Equal-area cylinder | 100 % | 50x / unbounded | the same |
| Mercator as ground | 15.7 % | none | infinitely far away |
| **Square conformal (Guyou)** | 95.7 % | **none** | **ordinary ground at 0.96x scale** |
| Conformal tetrahedron (Lee) | 96.2 % | none | ordinary, but its repeat is not square, so it does not fit terrain tiles |

**Chosen: the square conformal projection (my call).** The plane repeats in two ways only: sliding by the period `T`, or a half turn. Unity terrain cannot be rotated, but a half turn only reverses a height grid, so both fit.

- `T = sqrt(2 x area)`, rounded to 256 m: 2,816 m at 4 km² and 16,128 m at 128 km² (real sizes 3.96 to 130.1 km²).
- The equator and the 0°/180° meridian are straight lines. Walking either one returns to the start after `T` metres. The second crosses both poles.
- Every other straight line also runs on for ever. It goes round the planet but, as on any flat looping world, may not meet its own start exactly.
- **Four fold points** at 45° N and S, 90° E and W hold all the awkwardness. Going round one takes half a turn instead of a full one. The generator turns the continents so these points fall in natural ocean, and deepens the sea there.
- Physical distance, building and speed have no distortion anywhere. What varies is how large a place looks on the globe compared with underfoot. 95.7 % of the globe is within 0.68x to 1.5x. The other 4.3 % lies around the fold points and is stretched over 19 % of the ground, so that is where the generator prefers ocean.

This is not a torus: a torus repeats only by sliding.

## 3. Coordinates

| Name | Type | Use |
| --- | --- | --- |
| Geographic | unit vector, latitude/longitude | noise, climate, globe, Mercator |
| Canonical | `double x, z` in one `T x T/2` half, plus `height` and heading | saves, network, identifiers |
| Local | Unity `float` | terrain, physics, rendering |

A **frame** joins canonical to local: a turn (none or half) and an origin in whole 128 m tiles. Crossing the date line or a pole changes nothing locally, so there is no teleport and no camera turn. Only the canonical numbers fold.

The origin moves when a player is more than 1,024 m from it. This is a slide by whole tiles. Velocities, rotations and physics bodies keep their values.

**Host.** Each group of nearby players is a *region* with its own frame, laid out 8,192 m apart in the same physics scene. The host therefore never simulates further than about 11 km from the Unity origin along either axis, whatever the planet's size. When groups meet, one takes the other's frame: everything in it moves by a slide or half turn. Players part beyond 760 m and groups meet at 562 m, well beyond any interaction. Each canonical tile and entity is loaded once per region.

**Guests** use one frame, their own, and place everyone else at their nearest image.

## 4. Geography

One cell per 16 m over the canonical half, each with a position on the sphere. Neighbours fold at the edges, so flooding, rivers and distances cross them without special cases.

1. Continents: warped low-frequency 3D noise. *Continent scale* sets the frequency, *Fragmentation* the share of the middle frequencies, *Islands* adds small ones.
2. Sea level is a percentile, so the setting means what it says.
3. Ranges along the crests of ridged noise; hills, plains and plateaus by region; winding valleys.
4. Rain, flooding from the sea, lakes, rivers (the existing stage with folding neighbours).
5. Temperature from latitude, height and noise. Moisture from rain. Biomes scored from the existing `Biomes` rows; a new biome is a new row.
6. A start place in grassland near fresh water.

The fine ground is the coarse plan, smoothed, plus small 3D noise and river channels. It is a pure function of seed, settings, version and place.

Settings added: fragmentation; size to 128 km². Existing ones stay (rivers, islands).

## 5. Networking

The existing framework stays: `NetworkLobbyService` messages, the host in charge, guests moving themselves. No limitation was found that needs a new one. One change: the class that admits late joiners becomes an interface, so a world other than `SharedWorld` can serve them.

- Seed, settings and generator version travel in the existing world handoff. Guests answer with the plan's checksum.
- Positions, headings and velocities travel in canonical form.
- The host sends each player only entities near them, and remembers the rest.
- Identifiers: tiles by canonical index, entities by host-issued number.

## 6. Prototype

Its own scene and scripts (`Primal.Planet`); no gameplay system is migrated. It uses the real player movement, the real message framework and real Unity terrain and physics. Stand-ins are used for wildlife, buildings and projectiles.

**Proof required** is the owner's checkpoint list. Multiplayer is tested with five separate game processes on one machine. That does not test Steam's relay or real network delay, and the report must say so.

## 7. Known before starting

- Proximity voice chat does not exist in the project, so it can only be planned for.
- `Terrain.activeTerrain`, `WaterMap`, `WorldRegions` and `GrasslandPlan` are asked for directly in 26 files. Migration goes through the shared world interface.
- On a 4 km² planet the globe has a radius of 564 m, and sight distance is a fifth of the way round.
