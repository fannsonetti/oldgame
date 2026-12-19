# VESTIGE solar selection handoff

This menu depends on the unpublished survivor customization work in the local checkout. The working tree already contains the changes to six dependency files. `SolarLobby.patch` records those changes for replay on the survivor branch after it lands. Do not apply it twice. Before publishing, integrate against the survivor changes and verify the branch builds in a clean checkout.

## Ownership

- MainMenuPage opens SolarMenuPage through MenuController.Open. The solar page pushes SoulLobbyPage on the same stack so Back returns to the system. Direct invitation entry still goes through OpenSoulLobby.
- SoulLobbyPage preserves the lobby's world, opens the party and uses StartGame for leader launch. Local entry keeps the solar renderer alive through Back. Direct invites without a solar selection still use the separate lobby globe.
- SolarOrbits renders sphere meshes on layer 27 with a locked orthographic camera pitched 32 degrees. One moon per planet shares the orbital plane. Wheel zoom and hover scaling affect presentation only. PlanetaryResonance samples height, temperature, moisture and sea ice from the generated plan. The shader computes terrain lighting, atmospheric scattering and analytic shadows between each planet and its moon. Legacy nonplanet saves use a procedural stand-in and retain their original scene routes.
- The solar creation path counts readable local saves, including legacy worlds. Existing excess files remain accessible in groups of eight. SurvivorStore caps new profiles separately. Joining reads the host's offer and never invokes local creation.

## Creation and arrival

The four presets set area, temperature offset, sea level and roughness. The seed controls the remaining ranges. Sea level is a threshold in the elevation field. Hover shows measured ocean share after the plan is available. Creation passes difficulty index 1 to the existing save API. Existing saves keep their original difficulty.

Create planet reserves the next orbital slot in memory using the existing radius and satellite spacing rules. The camera frames this body beside the form, and dragging turns it locally for inspection. WorldPreview debounces changes for 250 ms, cancels superseded generation, and exposes the accepted WorldPlan to SolarMenuPage. The menu renderer samples physical channels and survey colours from that plan. The Mercator projection uses the same plan with PlanetMap. The in-game exploration map and orbital gameplay renderer keep their own presentation paths.

PlanetaryResonance uses its existing formation front to reveal the first geography and to blend previous and incoming terrain on edits. The draft uses the same sphere and atmosphere as the solar catalogue. Form planet becomes available when the current request, visible projection and resonance have finished. It promotes the existing body, persists the plan's exact seed, settings and checksum, and passes the plan to PlanetScene's prepared-world slot for launch. Cancel discards the body and pending preview without creating a save.

SolarMenuPage keeps one SolarOrbits instance through the entire local round trip. The camera follows the rotating planet using a quintic curve for framing, orientation and distance. Back reverses the curve against the current orbital position. The overview locks again at 32 degrees. A single long frame advances the flight by at most 1/30 second.

The same sphere, shader, lighting, clouds and atmosphere stay active while a background task samples a 1536 × 768 physical surface texture from the world plan. Detail blends into the existing material as it arrives. The camera never waits on this task. If it fails, the original surface remains available. Unity camera, material and texture creation stays on the main thread.

Each local planet owns an orbital anchor and a resident model. The anchor follows the moving planet independently of terrain spin. The stage borrows that resident for the round trip and returns it after the retreat. The perspective character camera tracks the anchor's projected position and travels from about 16 km to 8 m in character space. The solar camera remains orthographic. Background cards stay behind the residents. Outside the flight, parked renderers skip drawing at subpixel size. This is menu presentation only.

FlyIn moves the existing soul on a straight line to the animated Chest bone over 1/18 second (55.6 ms). Keep the slope, height and duration in sync with OrbitalArrival. The six strands use the Vestige field and player tint and drain toward the chest over 0.29 seconds. SoulRush.wav starts 0.115 seconds before contact. SoulContact.wav starts on the first frame crossing chest contact. The stereo mix layers wind, fire and twig recordings with a short bass transient and descending resonance. VestigeBody receives the local chest and 0.54-second restoration progress in _Restore. The dormant passes restore color, close gaps and release each region to normal lighting while unreached areas retain their drift. Unassigned arrivals keep the idle soul. Normal manifestation uses the original path.

Unity Play Mode verification used four in-memory saves. Two complete round trips were captured continuously at 1280 × 720 and 30 fps, first with a returning survivor and then with an unassigned planet using the blue debug swatch. The temporary capture script was removed. The local video is outside Git.

The local assignment key is `Vestige.Planet.<save ID>.Survivor` in PlayerPrefs. The selected survivor is recorded when StartGame sets SaveSystem.Current for that local world. Browsing alone does not assign one. A missing or deleted ID leaves an unformed arrival, including at eight profiles. An older world without this key requires one explicit choice. Guest assignment and host-authoritative progress remain multiplayer integration work.

## Unoccupied survivor

SoulStage and GamePlanet share the male and female original FBXs in `Assets/Resources/Characters/Original`, including their meshes, 53-bone rigs and 128 × 128 authored face and hair atlases. Both apply the same AdultShape controls and pigment choices. The menu uses the closed-eye atlas and suspended motion. GamePlanet uses the open-eye source pixels, PS1 gameplay lighting and the original rig centred over the player motor. Clip sampling on the existing gameplay animation rig transfers pose changes by joint name, while movement, IK, contacts and weapon handling use the active original rig. Tailored garments follow the customized body and modeled armour is fitted in its bind space. The starter costume is part of the source mesh and stays visible with the base body.

Select a formed survivor, open F8 and enable **Preview instability on selected survivor**. Closing F8 clears the preview. The two sliders persist locally. Instability intensity defaults to 0.72 and ranges from 0 to 1. Animation speed defaults to 1 and ranges from 0 to 2. Zero speed holds the resonance pattern while the suspended idle continues.

The unoccupied state uses separate depth, translucent body and plasma passes in VestigeBody. The ordinary formation passes retain their original coverage and lighting when Dormant is zero. The moving surface samples the existing resonance fields in the survivor's coordinate frame. Coincident vertices share displacement across normal seams. The neutral layer carries the survivor texture and the exposed resonance takes the player's party color.

Checked isolated Unity renders of both survivor models at multiple shader times, two party colors, black and gray backgrounds, zero intensity and ordinary manifestation. This check used temporary cameras and the existing suspended idle clip. It did not run a planetary arrival.

## Integration plan dependencies

1. Step 5 owns the network protocol. SurvivorStore.Bind attaches the selected local profile's KnowledgeState to the host and world records before launch. Gameplay mutates this object by reference. The profile book flushes on scene unload and application quit. Inventory, clothing grants and physical state remain per world. The old world knowledge fields are replaced on launch. There is no automatic attribution of pre-profile knowledge to a new survivor.
2. Guests still use the host-authoritative knowledge record keyed by player ID. For shared progression, the multiplayer owner needs to associate authenticated player and survivor IDs, validate incoming progress, and persist accepted state when PlayerKnowledge.Replace replaces the object. Preserve the remote save flag. Shared planet routing and the prototype remain unchanged.
3. Steps 10 and 11 own NewGamePage, WorldPreview and MenuController. Reconcile any alternate creation paths with the eight-save check before enabling them. Keep the map, the orbital gameplay renderer and this menu view independent. New planets use WorldSettings.ProceduralPlanet with resolved ranges and slider overrides stored in the normal save. No preset ID or separate solar database is required.

## Nonvisual checks

Live creation review used MainMenu and GamePlanet in Unity Play mode. The seed `live-planet-review` produced checksum `18848984818dfd19` at 4 km². Both projections agreed on that checksum and reported 28% land and 72% ocean. The test checked confirmation while requests were pending, accepted changes from all four sliders and the preset, verified that confirmation reused the same WorldPlan instance, and confirmed that cancel left the save list unchanged.

GamePlanet spawned both original rigs. The male retained the skin, hair, height, weight and muscularity sent through world entry. A sampled attack changed the original arm pose, first person enabled the original head mask, and the female equipped seven test garments including all five heavy armour pieces. Heavy armour still shows intersections around portions of the original dress and limbs. Multiplayer, sustained combat and lunar flight were outside this Play mode check.

Before binding an existing world with survivor records, the menu writes a one-time copy of its owner knowledge to `LegacyKnowledge/<world-id>.json` under persistentDataPath. This archive sits outside the save list. A write failure cancels launch. The backup has no in-menu import command.

Checked 800 orbit positions for repeatability, plane and radius, sphere winding, the four slider presets and unassigned and returning carousel indices for zero through eight profiles. Both shaders passed Unity's error check.

Unity compiled the scripts and imported PlanetaryResonance without shader errors. Tested four presets at 4, 16, 64 and 128 km² with ten seed pairs per combination for reproducibility and variation. In-memory profile checks covered XP, learned entries, JSON round-trip, switching profiles and remote exclusion. No player files were created by these checks.

For play testing, restart the menu after script reload. Check Enter, Back, creation, launch and returning with the same survivor on another planet. Test full lists, duplicate names, deletion confirmation, and accepting an invitation with all eight local slots occupied.
