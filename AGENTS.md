## Large World Editing Rules

The world contains a large number of persistent environmental GameObjects.

- Never retrieve the entire scene hierarchy unless explicitly requested.
- Scope hierarchy searches to relevant objects, regions or categories.
- Avoid reading the raw serialized world scene file in its entirety.
- Modify source prefabs rather than individual instances when making global changes.
- Use C# editor scripts for bulk operations instead of individual Unity MCP calls.
- Exclude environmental scatter objects from unrelated gameplay investigations.
- Limit tool output to relevant results and summaries.

## Planetary work (read before changing planet code)

- The roadmap is `docs/superpowers/plans/2026-12-17-planetary-integration.md` (11 steps). Steps 1 to 4 are done (`35adb30`); step 5 is next. Check `git log` and `git fetch` before starting a step. Do not restart or replace the plan.
- Direction (2026-12-18): Looping Planet becomes the only world mode, using generator 2. Preset Map and bounded Procedural are temporary legacy modes. `GamePlanet` is the primary planetary gameplay scene. `PlanetPrototype` is outdated and retires after its multiplayer code is migrated.
- Create World's globe preview, the in-game Mercator map and the orbital renderer are three separate systems. Keep them separate.
- The orbital renderer and its heights are in `docs/superpowers/specs/2026-12-18-orbital-altitude.md`. `GlobeStart` 0.15 is experimental.
- Another agent may be implementing the integration on another computer. Its unpublished work is not in this checkout. Do not assume it is here.
- Do not rename or delete scenes, and do not change scene routing, multiplayer or menu consolidation, without the integration agent's coordination.