# Looping planet prototype: plan

> **Historical (17 Dec 2026).** This prototype's checks ran and its findings are in `docs/superpowers/specs/2026-12-17-looping-planet-findings.md`. Its "stop after task 6 and ask" gate is past. Current status: `docs/superpowers/plans/2026-12-17-planetary-integration.md`.

**Goal:** prove or disprove the flat looping planet before any gameplay system moves to it.

**Spec:** `docs/superpowers/specs/2026-12-17-looping-planet-design.md`. Executed in one session with checks written first, one commit per task, nothing pushed.

**Constraints:** Unity 2022.3.62f3. Unity changes through UnityMCP. Generator code uses no `UnityEngine`, `System.Random` or trigonometry from the library. `Game.unity` is not touched. Stop after task 6 and ask.

| # | Task | Files | Done when |
| --- | --- | --- | --- |
| 1 | Surface: sphere to plane, folding, nearest image | `WorldGen/PlanetSurface.cs` | Unit vectors match at folded places; equator and meridian close; poles are where they should be; angles are kept |
| 2 | Geography on the sphere | `WorldGen/*Stage.cs`, `WorldPlan.cs`, `WorldSettings.cs`, `GenNoise.cs` | The earlier land and water checks pass at 4, 32, 64 and 128 km²; no step in height across any fold; fold points are sea; checksums repeat; sample sheet and globe looked at |
| 3 | Ground tiles, frames, streaming | `Planet/PlanetGround.cs`, `PlanetFrame.cs`, `PlanetStreamer.cs` | Folded tiles are exact reversals; neighbours share edges exactly; a player walks with the real `PlayerMotor` |
| 4 | Loops and poles | `Planet/PlanetWorld.cs` | Full trips round both ways without a jump in position, velocity or view; origin shifts keep physics; 100 trips leave no error |
| 5 | Multiplayer | `Planet/PlanetSession.cs`, `LocalLobby.cs`, `NetworkLobbyService.cs` | Five processes: same checksum, separate regions, meeting across the date line and a pole, one copy of everything, saved changes, rejoining |
| 6 | Measurements and regression | report | Timings, memory and traffic with five separated players; preset map checks give the same results as before |
