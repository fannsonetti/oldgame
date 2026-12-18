# VESTIGE solar selection handoff

This menu depends on the unpublished survivor customization work in the local checkout. The working tree already contains the changes to six dependency files. `SolarLobby.patch` records those changes for replay on the survivor branch after it lands. Do not apply it twice. Before publishing, integrate against the survivor changes and verify the branch builds in a clean checkout.

## Ownership

- MainMenuPage opens SolarMenuPage through MenuController.Open. The solar page pushes SoulLobbyPage on the same stack so Back returns to the system. Direct invitation entry still goes through OpenSoulLobby.
- SoulLobbyPage preserves the lobby's world, opens the party and uses StartGame for leader launch. SoulStage.Composition uses a copy of the selected settings and seed. With no planet it keeps the old demonstration globe.
- SolarOrbits renders sphere meshes on layer 27 with a locked orthographic camera pitched 32 degrees. One moon per planet shares the orbital plane. Wheel zoom and hover scaling affect presentation only. PlanetaryResonance samples height, temperature, moisture and sea ice from the generated plan. The shader computes terrain lighting, atmospheric scattering and analytic shadows between each planet and its moon. Legacy nonplanet saves use a procedural stand-in and retain their original scene routes.
- The solar creation path counts readable local saves, including legacy worlds. Existing excess files remain accessible in groups of eight. SurvivorStore caps new profiles separately. Joining reads the host's offer and never invokes local creation.

## Creation and arrival

The four presets set area, temperature offset, sea level and roughness. The seed controls the remaining ranges. Sea level is a threshold in the elevation field. Hover shows measured ocean share after the plan is available. Creation passes difficulty index 1 to the existing save API. Existing saves keep their original difficulty.

SolarMenuPage prepares SoulStage under the opaque solar image. A selected plan can be shared between preview sampling and the lobby. The last approach and crossfade wait until the globe is ready and its camera is enabled. A failed or timed-out build returns to selection without deleting the save. The stage delays its occupant sync until arrival, then moves the existing Vestige effect independently of the survivor pivot. The temporary Dormant shader property desaturates the waiting body. The same stage is handed to SoulLobbyPage after the merge.

The local assignment key is `Vestige.Planet.<save ID>.Survivor` in PlayerPrefs. The selected survivor is recorded when StartGame sets SaveSystem.Current for that local world. Browsing alone does not assign one. A missing or deleted ID leaves an unformed arrival, including at eight profiles. An older world without this key requires one explicit choice. Guest assignment and host-authoritative progress remain multiplayer integration work.

## Unoccupied survivor

Select a formed survivor, open F8 and enable **Preview instability on selected survivor**. Closing F8 clears the preview. The two sliders persist locally. Instability intensity defaults to 0.72 and ranges from 0 to 1. Animation speed defaults to 1 and ranges from 0 to 2. Zero speed holds the resonance pattern while the suspended idle continues.

The unoccupied state uses separate depth, translucent body and plasma passes in VestigeBody. The ordinary formation passes retain their original coverage and lighting when Dormant is zero. The moving surface samples the existing resonance fields in the survivor's coordinate frame. Coincident vertices share displacement across normal seams. The neutral layer carries the survivor texture and the exposed resonance takes the player's party color.

Checked isolated Unity renders of both survivor models at multiple shader times, two party colors, black and gray backgrounds, zero intensity and ordinary manifestation. This check used temporary cameras and the existing suspended idle clip. It did not run a planetary arrival.

## Integration plan dependencies

1. Step 5 owns the network protocol. SurvivorStore.Bind attaches the selected local profile's KnowledgeState to the host and world records before launch. Gameplay mutates this object by reference. The profile book flushes on scene unload and application quit. Inventory, clothing grants and physical state remain per world. The old world knowledge fields are replaced on launch. There is no automatic attribution of pre-profile knowledge to a new survivor.
2. Guests still use the host-authoritative knowledge record keyed by player ID. For shared progression, the multiplayer owner needs to associate authenticated player and survivor IDs, validate incoming progress, and persist accepted state when PlayerKnowledge.Replace replaces the object. Preserve the remote save flag. Shared planet routing and the prototype remain unchanged.
3. Steps 10 and 11 own NewGamePage, WorldPreview and MenuController. Reconcile any alternate creation paths with the eight-save check before enabling them. Keep the map, the orbital gameplay renderer and this menu view independent. New planets use WorldSettings.ProceduralPlanet with resolved ranges and slider overrides stored in the normal save. No preset ID or separate solar database is required.

## Nonvisual checks

Before binding an existing world with survivor records, the menu writes a one-time copy of its owner knowledge to `LegacyKnowledge/<world-id>.json` under persistentDataPath. This archive sits outside the save list. A write failure cancels launch. The backup has no in-menu import command.

Checked 800 orbit positions for repeatability, plane and radius, sphere winding, the four slider presets and unassigned and returning carousel indices for zero through eight profiles. Both shaders passed Unity's error check.

Unity compiled the scripts and imported PlanetaryResonance without shader errors. Tested four presets at 4, 16, 64 and 128 km² with ten seed pairs per combination for reproducibility and variation. In-memory profile checks covered XP, learned entries, JSON round-trip, switching profiles and remote exclusion. No player files were created by these checks.

For play testing, restart the menu after script reload. Check Enter, Back, creation, launch and returning with the same survivor on another planet. Test full lists, duplicate names, deletion confirmation, and accepting an invitation with all eight local slots occupied.
