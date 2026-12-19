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
- Home physics stays flat. The home globe is visual only. The Moon has its own curved collision patches.
- Solo and shared planets both use GamePlanet and OrbitalView as of 2026-12-19.

## Shared celestial rendering (2026-12-19, pending visual review)

SolarOrbits uses one page of up to eight saves, sorted by creation time and ID. Capture freezes the page for the launch and live joins. The host sends hashed visual identities, sizes, available 32×16 channel maps and a clock reference. Missing previews use Planetary Resonance's procedural surface. Direct editor play and older offers without a catalogue show just the occupied system. SaveData.solarTime defaults to zero on old saves. The menu resumes the greatest saved epoch across the catalogue. Reordering pages by deleting a save can change orbit slots.

Both views use SolarOrbits.Add and Pose without distance compression. Slot zero is the reference at 100 of its own radii. The next orbit adds the two satellite envelopes (3 parent radii plus 2.1 satellite radii each) and two solar units of clearance. The satellite centre distance is 3 parent radii plus its radius. The nominal surface gap is therefore one parent diameter. Planetary rates follow inverse radius to the power 1.5. Each moon has its own phase and period, with a 12 degree relative inclination. Unity yaw is in degrees, orbital arguments in radians. The reference sun radius is six solar units.

One WorldClock turn advances the catalogue by 1,440 simulation seconds. The existing variable day and night durations and sleep acceleration still govern elapsed gameplay. SetHour on a planet changes only the executing host's occupied body yaw. SaveData.solarRotation and lunarRotation default to zero. Catalogue offsets initialize distant bodies. SharedWorld appends the two live offsets after weather on the host clock packet. LocalPhase is dawn-based, computed from the signed longitude difference between the body-fixed observer and the subsolar meridian, wrapped modulo one turn. The HUD uses this phase. In detached flight the reference is the home subpoint until lunar attachment exceeds half. Rest scheduling, growth and weather simulation keep global time.

OrbitalView supplies the east, up and north basis after the origin shift. Observe converts planet XYZ to solar XZY, applies spin and offsets the camera by the eye's displacement from the centre in rendered radii. OriginShift moves every scene root. RestoreOrigin resets the isolated solar root before sampling occluders and again after terrain recentring. The sky camera uses parent-local coordinates so an origin move cannot change angular size. Layer 27 renders DistantStars, PlanetaryResonance and UpperAtmosphere into an isolated texture. The occupied mesh is hidden and PlanetGlobe still draws the actual world. The sun uses the same sphere throughout flight. Only distant satellites use analytic discs below 0.35 Space. The home moon uses LunarTerrain at every altitude.

WorldSky composites the texture through the cloud and horizon mask. Terrain depth occludes the background. Shadows use the observer-to-sun vector. The globe and lunar terrain each use their own centre-to-sun vector so the terminator stays fixed as the observer travels. PS1Fog uses weather and distance on both surfaces, with a continuous altitude lift independent of tile readiness. Review sunrise, moon phases, opposite longitudes, mesh substitution, fog during both directions of flight and late joins before approving the scales. No orbital thresholds are final.
- Heights are relative to planet diameter, so the same fraction gives a different metre height on a 16 km² planet than on a 128 km² one.
- Debug flight (`F9`) moves the player's own body. It is a debug tool, not the gameplay camera.

## Solar flight and lunar terrain (2026-12-19)

GamePlanet supplies GameplaySession.clock to OrbitalView. SolarOrbits.Advance evaluates the catalogue before movement. Observe uses the resulting observer and orientation to draw layer 27. The occupied satellite is an exception to the disc path above. LunarTerrain draws it at every distance. All coordinates used for navigation exclude the sky camera's Unity origin.

F9 takes control of the local motor. WASD follows the view, Space and Ctrl climb and descend, Q and E roll and Shift boosts. Near the ground the horizon levels and vertical movement becomes surface-relative. The speed limits, roll rate and lunar capture radius are fields on OrbitalView. OrbitalAltitude on PlanetScene sets the home transitions. SolarOrbits.Add and Pose define catalogue radii, distances, inclinations and rates.

1. The existing flat and curved paths run until full curvature. One solar unit spans PlanetSurface.Radius / SolarOrbits.HomeRadius metres. The local-to-solar basis swaps planet Y and Z and applies spin. Departure adds the rotated, scaled displacement from the rendered centre to the home pose.
2. In free flight the motor is a local anchor. Input translates SolarPosition along the rotated camera axes. The inverse basis brings the moving globe and Moon into local metres. The sky camera gets the same eye offset. Horizontal travel no longer advances a folded map coordinate. SuppressExploration stops automatic discovery above GlobeStart and throughout the detached state.
3. Inside the lunar capture band, inherit a smoothly increasing fraction of the Moon's translation and spin. Keep the relative displacement in metres for precision. Parallel transport local up towards the radius while preserving the view. The cube sphere samples one deterministic field per visual identity. Stream the nearest missing fine tile per frame, pin its edges to the coarse chords and retire it outside the wider unload band. Fine triangles also supply MeshCollider geometry. F9 within 8 m of solid ground restores the normal motor. The sky stays in vacuum and the home globe remains in the scene.
4. Returning inside 97% of SpaceStart reverses the spin and axis swap, locates the radial direction on PlanetSurface and chooses the nearest copy in PlanetFrame. Resolve the view after the origin shift. The original terrain and sea streaming thresholds apply again.

The detached pose is transient debug state. Only the launch planet and its own Moon support landing. Other catalogue entries remain visual destinations. This adds no save format, session owner, guest catalogue fields or remote lunar avatars.

For a repeatable check run the Unity 2022.3 editor on an idle copy of the project with `-batchmode -projectPath <copy> -executeMethod Primal.Planet.SolarFlightTrial.Run -logFile <log>`. Keep graphics enabled and omit `-quit` so play mode can finish. Inspect the SolarTrial log entries and captures under Logs. The check flies the normal input path with scripted directions.

### Trial result

Unity 2022.3.62f3, DX11, GamePlanet, seed 1, 16 km². The batch run exited 0. The player left the home frame at 2,269 m, rolled and strafed, approached the Moon, landed and walked 1.46 m with the normal motor. The exploration count held at 299 cells from departure through lunar walking and home re-entry. The return crossed the coast in atmosphere and ended grounded on dry land. The trial sets a starting clock phase and a fixed simulation step for repeatability. It does not exercise live network peers, every world size or manual input bindings.

## Relation to the other specs

- The hybrid architecture spec (`docs/superpowers/specs/2026-12-17-hybrid-planet-spec.md`) exists only on branch `origin/docs/hybrid-planet-spec` (`d5cc6a2`). Its "orbital representation (later)" section is now implemented as this renderer. Treat that section as superseded by this note.
