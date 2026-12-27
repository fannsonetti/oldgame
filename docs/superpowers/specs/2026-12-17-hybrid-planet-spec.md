# Procedural planet: hybrid architecture spec

Status: draft, supersedes `2026-12-16-procedural-worlds-design.md` for geography and topology. Stage 1 settings and UI work from that spec still apply where they do not conflict with this document.

## Architecture

Three layers, one authoritative geography:

1. **Spherical geography (authoritative data).** Deterministic from a world seed and parameters, using spherical 3D noise, fractal noise and domain warping. Canonical spherical coordinates (latitude, longitude) are the only authoritative geographic representation.
2. **Locally flat playable terrain.** Unity terrain stays flat with conventional vertical gravity and the existing physics. The planet is never built as a physically spherical mesh. A projection maps spherical coordinates to locally flat Cartesian gameplay coordinates.
3. **Spherical orbital representation (later).** A separate spherical mesh built from the same geographic data, used for altitude transitions.

## Planetary geography

- Deterministic generation from the world seed.
- Total surface area configurable from 4 to 128 km², including oceans. Default 128 km².
- Continents, islands, elevation, ocean bathymetry, mountain ranges, rivers, lakes, drainage basins, temperature, moisture and biomes.
- Independent parameters for continent size, continent scale and fragmentation.

Default parameters:

| Parameter | Default |
| --- | --- |
| Planetary surface area | 128 km² |
| Sea level | 48 (see open questions) |
| Continent scale | 3.3 |
| Continent size | 42 |
| Fragmentation | 88 |
| Terrain roughness | 45 |
| Mountain intensity | 70 |
| Temperature offset | -3 |
| Moisture offset | 0 |
| Vegetation density | 65 |

## Playable terrain

- Locally flat, conventional gravity, existing Unity physics.
- Multiscale generation:
  - **Macro:** planetary geography.
  - **Regional:** mountains, valleys, coastlines, rivers and biome transitions.
  - **Local chunk:** high-resolution terrain, vegetation, resources and detail.
- Do not upscale a low-resolution planetary heightmap directly into playable terrain.

## Topology and traversal

- Seamless east-west circumnavigation through longitude wrapping.
- Traversal across both poles through coordinate transforms.
- No ordinary north-south wrapping (that would be toroidal, not spherical).
- Preserve direction, velocity, orientation, nearby entities and vehicle attachments across transitions.
- Terrain, water, colliders and environmental objects stay continuous across chunk boundaries and projection seams.
- Canonical geographic IDs prevent duplicate entities and modifications across wrapped coordinates.
- A global flat projection introduces distortion. Local projection and coordinate-chart approaches must be evaluated for minimal distortion and seam discontinuity, especially near the poles.

## Streaming and precision

- Asynchronous chunk generation and streaming around each player.
- Double-precision geographic coordinates where needed; local floating-point for Unity transforms and physics.
- Floating-origin or local-reference-frame system if required.
- Terrain LODs, GPU instancing, distance culling, deterministic scatter.
- Never load or simulate the whole planet at once.

## Biomes

- Terrestrial: latitude, temperature, moisture, elevation and other variables.
- Marine: water temperature, depth, seabed slope, substrate, sunlight.
- Coherent colonies, forests, clearings, reefs and underwater meadows, not uniform scatter.
- Existing Primal environmental assets are integrated through data-driven biome definitions.

## Ocean

- Bathymetry, continental shelves, underwater cliffs, ridges and trenches.
- Continuous ocean surface across chunks and seams.
- One shared wave-sampling interface for rendering, swimming, buoyancy and future vessels.
- Depth-dependent underwater rendering and procedural marine ecosystems.

## Multiplayer and persistence

- Five-player cooperative. Independent exploration.
- Host-authoritative simulation.
- Clients generate base terrain locally from identical seeds and settings.
- Persistent modifications are synced, not generated terrain.
- Buildings, harvested resources, dropped items and persistent entities use canonical geographic IDs.
- Proximity voice, entity replication, physics and distance calculations must work across seams.

## World map

- Mercator-style map opened with M.
- Same authoritative geography as the terrain generator.
- Mercator is for visualization and navigation only, never the physics coordinate system.
- Poles are drawn separately, since Mercator cannot represent them.

## Orbital representation (later)

- Seamless transitions between ground, atmospheric flight and space.
- Separate spherical mesh from the same geographic data: continents, oceans, mountains, climate regions and polar ice match the playable terrain.
- Transition between local terrain, regional LODs and the orbital mesh by altitude.
- Preserve geographic position during transitions.
- No unrelated decorative planet.

## Compatibility

- Unity 2022.3.62f3.
- The handcrafted map stays as a separate Preset mode.
- Existing save compatibility is preserved.
- A shared world interface lets existing systems run on both preset and procedural worlds.
- Do not rewrite character controllers, construction, inventory, combat or other gameplay systems unnecessarily.
- Procedural worlds do not contain the existing early-access frontier.

## Technical validation (before full integration)

A functional prototype must show:
- Deterministic generation.
- Continuous high-resolution streaming.
- Complete east-west circumnavigation.
- Traversal across both poles.
- Seamless terrain, water and physics across transitions.
- Correct geographic distance calculations.
- Independent multiplayer exploration.
- Persistent modifications across seams.
- Correspondence between spherical geography and playable terrain.

The projection, chart architecture and transition mechanism must be justified by these tests. Rectangular world wrapping is not assumed to reproduce spherical topology.

## Open questions

- Sea level: the brief defaults to 48 on the slider, but the earlier spec fixed sea level at -36 and made the slider move the land. Which model is correct?
- Area range: 4–128 km² here, versus 4–64 km² in the earlier spec. This document uses 4–128.
- Which projection or chart to prototype first (candidates to be compared in the prototype).
