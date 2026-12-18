# Orbital altitude: decision note

Status: owner approved the orbital view on 2026-12-18. Heights below are **provisional**, to be set by prototyping.

## Decision

The height where the view leaves the ground is measured in planet diameters, not metres. A small world and a large one feel the same from the ground: each reaches space after a fixed number of its own diameters.

- Radius comes from `PlanetSurface.Radius` (the radius of the sphere with the same area).
- `OrbitalAltitude` (`Assets/Primal/Scripts/Planet/OrbitalAltitude.cs`) holds two values:
  - `BlendStart`: diameters above the ground where the flat ground starts curving. Provisional default 0.25.
  - `SpaceStart`: diameters above the ground where the view is fully the sphere. Provisional default 1.0.
- The blend between them uses smoothstep, so it starts and ends gently.

## What this gives (provisional defaults)

| World | Period | Radius | Diameter | Blend starts | Space starts |
| --- | --- | --- | --- | --- | --- |
| 4 km² | 2,816 m | about 562 m | about 1.1 km | about 280 m | about 1.1 km |
| 128 km² | 16,128 m | about 3.2 km | about 6.4 km | about 1.6 km | about 6.4 km |

## Open for prototyping

- **Walking loop vs sphere.** The flat walk around the equator is `Period` (`sqrt(2 × area)`). The sphere's circumference is `2πR`. The ratio is about 0.80 at every size, so the flat loop is about 20% shorter than the sphere's equator. The geography must still line up, so the prototype has to measure this on real terrain.
- **Blend curve and start height.** Check visually at 4 km² and 128 km².
- **Camera.** Keep the distance to the surface continuous while the ground curves.
