# VESTIGE solar selection handoff

This menu depends on the unpublished survivor customization work in the local checkout. The working tree already contains its four connection edits. `SolarLobby.patch` records just those edits for replay on the survivor branch after it lands. Do not apply it twice. Before publishing, integrate against the survivor changes and verify the branch builds in a clean checkout.

## Ownership

- MainMenuPage opens SolarMenuPage through MenuController.Open. The solar page pushes SoulLobbyPage on the same stack so Back returns to the system. Direct invitation entry still goes through OpenSoulLobby.
- SoulLobbyPage preserves the lobby's world, opens the party and uses StartGame for leader launch. SoulStage.Composition uses a copy of the selected settings and seed. With no planet it keeps the old demonstration globe.
- SolarOrbits draws an orthographic menu projection. PlanetMap supplies a biome texture via WorldGenerator.Build. Only one menu map builds at a time. A failed preview leaves a plain globe. Nonplanet legacy saves use the plain globe and continue to use their existing scene routes.
- The solar creation path counts readable local saves, including legacy worlds. Existing excess files remain accessible in groups of eight. SurvivorStore caps new profiles separately. Joining reads the host's offer and never invokes local creation.

## Integration plan dependencies

1. Step 5 owns the network protocol. SurvivorStore.Bind attaches the selected local profile's KnowledgeState to the host and world records before launch. Gameplay mutates this object by reference. The profile book flushes on scene unload and application quit. Inventory, clothing grants and physical state remain per world. The old world knowledge fields are replaced on launch. There is no automatic attribution of pre-profile knowledge to a new survivor.
2. Guests still use the host-authoritative knowledge record keyed by player ID. For shared progression, the multiplayer owner needs to associate authenticated player and survivor IDs, validate incoming progress, and persist accepted state when PlayerKnowledge.Replace replaces the object. Preserve the remote save flag. Shared planet routing and the prototype remain unchanged.
3. Steps 10 and 11 own NewGamePage, WorldPreview and MenuController. Reconcile any alternate creation paths with the eight-save check before enabling them. Keep the map, the orbital gameplay renderer and this menu view independent. New planets use WorldSettings.ProceduralPlanet with resolved ranges stored in the normal save. The same seed, preset and area reproduce those settings. No preset ID or separate solar database is required.

## Nonvisual checks

Before binding an existing world with survivor records, the menu writes a one-time copy of its owner knowledge to `LegacyKnowledge/<world-id>.json` under persistentDataPath. This archive sits outside the save list. A write failure cancels launch. The backup has no in-menu import command.

Checked 800 orbit positions at fixed times for repeatability and distinct orbital distances.

Unity compiled the scripts and imported PlanetaryResonance without shader errors. Tested four presets at 4, 16, 64 and 128 km² with ten seed pairs per combination for reproducibility and variation. In-memory profile checks covered XP, learned entries, JSON round-trip, switching profiles and remote exclusion. No player files were created by these checks.

For play testing, restart the menu after script reload. Check Enter, Back, creation, launch and returning with the same survivor on another planet. Test full lists, duplicate names, deletion confirmation, and accepting an invitation with all eight local slots occupied.
