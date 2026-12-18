# Orbital altitude: decision note

Status: owner approved the orbital view on 2026-12-18. The heights below are **provisional** and to be set by prototyping. **`GlobeStart` = 0.15 is experimental**, kept for visual testing. It is not an approved final threshold.

Where it lives: this is the runtime orbital renderer. It is separate from the Create World globe preview and from the in-game Mercator map (see `docs/superpowers/plans/2026-12-17-planetary-integration.md`, section 9). It is outside the 11 integration steps and runs only inside `PlanetScene` (`GamePlanet.unity`).

## Decision

The height where the view leaves the ground is measured in planet diameters, not metres. A small world and a large one feel the same from the ground: each reaches space after a fixed number of its own diameters.

- Radius comes from `PlanetSurface.Radius` (the radius of the sphere with the same area).
- `OrbitalAltitude` (`Assets/Primal/Scripts/Planet/OrbitalAltitude.cs`) holds these values:
  - `BlendStart`: diameters above the ground where the flat ground starts curving. Provisional default 0.25.
  - `SpaceStart`: diameters above the ground where the view is fully the sphere. Provisional default 1.0.
  - `GlobeStart`: diameters above the ground where the globe replaces the far ground and the flat sea sheet. **Experimental: 0.15** in the working tree (`dagsi/orbital-altitude`, uncommitted). The committed default in `5857319` is 0.02.
  - `TilesEnd` 0.15 and `FlatRadius` 0.3: provisional.
- The blend between values uses smoothstep, so it starts and ends gently.

## What this gives (provisional defaults)

| World | Period | Radius | Diameter | Blend starts | Space starts |
| --- | --- | --- | --- | --- | --- |
| 4 km² | 2,816 m | about 562 m | about 1.1 km | about 280 m | about 1.1 km |
| 16 km² (preset planet, `GamePlanet`) | 5,632 m | about 1,123 m | about 2.25 km | about 560 m | about 2.25 km |
| 128 km² | 16,128 m | about 3.2 km | about 6.4 km | about 1.6 km | about 6.4 km |

## Open for prototyping

- **Walking loop vs sphere.** The flat walk around the equator is `Period` (`sqrt(2 × area)`). The sphere's circumference is `2πR`. The ratio is about 0.80 at every size, so the flat loop is about 20% shorter than the sphere's equator. The geography must still line up, so the prototype has to measure this on real terrain.
- **Blend curve and start height.** Check visually at 4 km² and 128 km².
- **Camera.** Keep the distance to the surface continuous while the ground curves.

## Hybrid rendering (2026-12-18, provisional, awaiting visual review)

The global flat-to-sphere morph was replaced. The globe (`PlanetGlobe`) is always a sphere; only a flat middle around the player is drawn where the flat game draws it, and that middle shrinks to nothing between `BlendStart` and `SpaceStart`.

- `GlobeStart` **0.15 (experimental)**, previously 0.02. Raised so the globe does not replace the flat far ground at a low height. The working-tree value is not yet verified.
- `TilesEnd` 0.15: the streamed tiles stop being drawn; streaming stops above 1.6 times this and starts again on the way down.
- `FlatRadius` 0.3: radius of the flat middle until `BlendStart`.

A scene saved before these fields existed holds zeros for them; `OrbitalView.Open` uses the defaults then.

## Known limitations (as of 2026-12-18)

- No visual approval at any size. The 0.15 value has only been set, not checked in play.
- The flat far ground is drawn out to `PlanetWorld.FarRadius` (up to about 1.4 km). If the globe takes over below the height where its curvature at that radius is small, the far ground appears to fall away. Whether 0.15 removes this is unverified. If it does not, the next suspect is the far-ground edge.
- Physics stays flat. The globe is visual only.
- The orbital view is not on the shared-planet path. Shared planets open in `PlanetPrototype`, which never adds `OrbitalView` (see the integration plan, section 10).
- Heights are relative to planet diameter, so the same fraction gives a different metre height on a 16 km² planet than on a 128 km² one.
- Debug flight (`F9`) moves the player's own body. It is a debug tool, not the gameplay camera.

## Relation to the other specs

- The hybrid architecture spec (`docs/superpowers/specs/2026-12-17-hybrid-planet-spec.md`) exists only on branch `origin/docs/hybrid-planet-spec` (`d5cc6a2`). Its "orbital representation (later)" section is now implemented as this renderer. Treat that section as superseded by this note.
