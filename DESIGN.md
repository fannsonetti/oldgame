---
name: PRIMAL
description: Warm serif navigation and ochre frames over the living prehistoric campsite.
colors:
  text: "#f0eadc"
  muted: "#b9c2bf"
  dim: "#a0adaa"
  disabled: "#e8e0d046"
  ochre: "#e2aa53"
  line: "#e2aa5341"
  shade: "#11191c"
  panel: "#18120eeb"
  control: "#221912eb"
typography:
  headline:
    fontFamily: "Spectral Medium"
    fontSize: "48 Unity canvas units"
    fontWeight: 500
  navigation:
    fontFamily: "Spectral Medium"
    fontSize: "28 Unity canvas units"
    fontWeight: 500
    letterSpacing: "1.5 Unity canvas units"
  title:
    fontFamily: "Barlow Condensed SemiBold"
    fontSize: "25 Unity canvas units"
    fontWeight: 600
  body:
    fontFamily: "Barlow Regular"
    fontSize: "18 Unity canvas units"
    fontWeight: 400
  value:
    fontFamily: "Barlow Regular"
    fontSize: "19 Unity canvas units"
    fontWeight: 400
  label:
    fontFamily: "Barlow Regular"
    fontSize: "16 Unity canvas units"
    fontWeight: 400
    letterSpacing: "0.8 Unity canvas units"
rounded:
  controls: "0 Unity canvas units"
spacing:
  action-gap: "8 Unity canvas units"
  group-gap: "12 Unity canvas units"
  navigation-gap: "14 Unity canvas units"
  form-gap: "16 Unity canvas units"
  control-inset: "18 Unity canvas units"
components:
  button:
    backgroundColor: "{colors.control}"
    textColor: "{colors.text}"
    rounded: "{rounded.controls}"
    height: "48 Unity canvas units"
  button-primary:
    backgroundColor: "rgba(23%, 18%, 11%, 0.95)"
    textColor: "{colors.ochre}"
    rounded: "{rounded.controls}"
  navigation-row:
    textColor: "{colors.text}"
    typography: "{typography.navigation}"
    width: "430 Unity canvas units"
    height: "64 Unity canvas units"
    rounded: "{rounded.controls}"
  field:
    backgroundColor: "{colors.control}"
    textColor: "{colors.text}"
    typography: "{typography.value}"
    height: "50 Unity canvas units"
    width: "600 Unity canvas units"
    rounded: "{rounded.controls}"
  option:
    backgroundColor: "{colors.control}"
    textColor: "{colors.text}"
    height: "46 Unity canvas units"
    width: "600 Unity canvas units"
    rounded: "{rounded.controls}"
  party-tile:
    backgroundColor: "{colors.panel}"
    textColor: "{colors.text}"
    size: "60 Unity canvas units"
    rounded: "{rounded.controls}"
  inventory-panel:
    backgroundColor: "{colors.panel}"
    width: "600 Unity canvas units"
    height: "570 Unity canvas units"
    rounded: "{rounded.controls}"
  quick-slot:
    backgroundColor: "{colors.control}"
    rounded: "{rounded.controls}"
    size: "52 Unity canvas units"
---

# Design System: PRIMAL

## Overview

**Creative North Star: "The Living Campsite"**

Warm bone serif lettering, fine ochre frames and a selection wash that fades into the scene let the prehistoric campsite remain the main visual experience. The existing stone PRIMAL logo, red hunting pictographs and primitive underline retain the established identity. There is no subtitle. This records the user-authorized replacement of the prior Ochre Monolith interface.

The campsite keeps its existing geometry, lighting, characters, props and camera behavior. Warm firelight contrasts with the cold dusk forest. Crisp screen-space Unity uGUI carries navigation, forms and survival information outside the low-resolution PS1 world rendering. This document describes implemented rules; it does not assert finish-review approval.

**Key Characteristics:**
- Compact serif navigation with native drawn action icons.
- Thin ochre frames and a right-fading selection wash.
- Warm charcoal support surfaces with Barlow labels and values.
- A living campsite and the original stone logo remain visible.
- Framed inventory slots and a compact survival dock carry the palette into gameplay.

Evidence: `Assets/Primal/Scripts/UI/UIKit.cs`, `Menu/MenuController.cs`, `Menu/MenuPage.cs`, `Menu/Pages/*.cs`, `Menu/LobbyPanel.cs`, and `Gameplay/{GameplayHud,InventoryPanel,SurvivalGraphic,HotbarGraphic}.cs`. Product commitments live in `PRODUCT.md`; surface composition lives in `.impeccable/surfaces/assets-primal-scripts-menu-menucontroller-cs.md`. Review captures document native output; code owns exact values, including the final bundled Spectral substitution.

## Colors

Warm foregrounds and amber edges sit over brown charcoal controls. Frontmatter reproduces Theme Color32 values, including alpha.

### Primary
- **Ochre:** focused labels, fine frames, primary action text, caret, selected slot and party leader mark. Main navigation uses a burnt-ochre gradient wash rather than solid amber fill.

### Neutral
- **Warm bone text:** primary text and editable values.
- **Mineral muted:** supporting labels, descriptions and metadata.
- **Mineral dim:** input placeholders.
- **Disabled bone:** unavailable control text, reserved for that state.
- **Ochre line:** quiet borders, underlines and dividers.
- **Deep shade:** shared dark reference color retained in Theme.
- **Warm charcoal panel:** inventory and party backing.
- **Warm charcoal control:** resting buttons, fields and slots.

Gameplay additionally assigns food a warm earth tint and water a cool blue tint. Anatomical health uses its own implemented charcoal-to-red-to-bone condition ramp, with brief damage pulses; these semantic signals do not introduce new menu accents.

### Named Rules
**The Amber Focus Rule.** Pointer hover and keyboard selection share amber text and frame emphasis. Primary actions retain amber text at rest; a chosen save remains tinted when focus moves to another action.

## Typography

**Navigation and Page Font:** bundled Spectral Medium.
**Supporting Display Font:** bundled Barlow Condensed SemiBold.
**Body Font:** bundled Barlow Regular.

All three font files and OFL licenses are in `Assets/Resources/Fonts`. Navigation loads `Fonts/Spectral-Medium` directly. The older `Theme.Serif` field resolves to Barlow Condensed by default; it does not define the actual navigation face. Runtime emergency fallbacks for supporting fonts are not identity rules.

**Character:** warm, open serif capitals establish the menu voice; condensed headings and regular sans-serif data keep supporting surfaces compact. Sizes are Unity reference canvas units, not physical pixels. The build establishes no custom line-height scale.

### Hierarchy
- **Headline:** uppercase Spectral subpage titles.
- **Navigation:** uppercase Spectral main actions with the navigation tracking token.
- **Title:** condensed creation section headings where used; saved-world names use the same face at 23 units.
- **Body:** Barlow descriptions; supporting metadata also uses 17 units.
- **Value:** Barlow field and option content.
- **Label:** uppercase Barlow field labels and tabs. Footer hints use 14 units with 0.5-unit tracking.
- **Gameplay:** Barlow condition/resource labels at 14â€“15 units, slot names at 11 and counts at 14. The inventory title uses Spectral at 29 units before the grid's scale.

### Named Rules
**The Artwork Identity Rule.** Keep the original textured PRIMAL logo as artwork; do not recreate it with a display font.

## Layout

The menu canvas scales from 1920 Ã— 1080 with width/height match 0.5. User UI scale adjusts the reference resolution within the controller's 0.75â€“1.5 clamp. Pages additionally fit by `min(1, height / 1020, width / 1340)`. These are continuous native fitting rules, not browser breakpoints. Gameplay has its own 1920 Ã— 1080 overlay scaler.

The main logo occupies 520 Ã— 260 at top-left (60, 65). Five 430 Ã— 64 navigation targets begin at (76, 365), with the navigation gap token and an extra 12-unit spacer between save actions and Settings. Labels inset 72 units to accommodate 32-unit drawn icons positioned 22 units from the left edge. No opaque full-height main-menu panel is used.

Subpages begin at a 104-unit left margin, with a title at y = 103 and a fine rule at y = 194. Shared forms are 600 units wide; their value column starts at 330 and is 230 wide. Create Save presents four rows with the form gap token beside the existing character preview. Load Save narrows its list and actions to 430 units and its shade to 600 units, leaving the campsite character visible; its rename value begins at 184. Settings use 3-unit row gaps.

Party tiles anchor at the top right, 48 units from the right and 38 from the top, with 10-unit gaps. The local member stays rightmost and additional members expand leftward. Footer hints sit 52 units above the bottom.

Gameplay anchors a 308 Ã— 184 condition dock at bottom-left (32, 42), with the anatomical silhouette beside food and water bars. Six slots occupy a centered 352 Ã— 52 hotbar at y = 58. A 352 Ã— 4 stamina track sits at y = 132. Inventory centers a panel containing a six-column grid at 1.35 scale; slots use a 60-unit stride with separation above the quick-slot row.

## Elevation & Depth

Menu depth comes from transparent tonal layers, thin frames and readability gradients. The main left falloff is 470 units wide; top and bottom vignettes are 200 and 260 units tall. Subpage headers add an 800-unit fading shade, narrowed for Load Save. These gradients support text without replacing the visible campsite with a main-menu slab.

Inventory uses a dark translucent veil and a warm backing. HUD prompts and slot text carry native Unity text shadows for legibility over gameplay; these small text shadows are distinct from offset surface shadows. World depth remains the existing geometry, fog and lighting. Menu controls use no drop shadows or glass blur.

## Shapes

Controls, party tiles, inventory and slots have square corners. Buttons use one-unit native mesh frames. Hotbar slots use two-unit frames, with a short amber marker beneath the selected slot. Inventory slots use a two-unit inset fill.

Action icons, plus, chevrons and the party crown are native drawn mesh graphics, not text glyph icons. Resource pictograms are built from mesh cells. Item silhouettes use `ItemGraphic` native geometry shared by inventory and hotbar.

## Components

### Buttons

Warm framed controls replace the prior broad solid-ochre language. The default button is 340 Ã— 48 with 22-unit Barlow text. Primary actions keep amber text and frame over a warm dark fill. Hover/focus warms the frame and text, changes the fill, and shifts the label three units. Colors converge exponentially at response 14 using unscaled time. Disabled controls cannot submit.

### Inputs / Fields

Square rows pair uppercase labels with single-line editable values and an underline. Values disable rich-text parsing. Focus warms text; caret width is two units and selection uses ochre at 0.35 alpha. Save name and seed limits are 28 and 16 characters. The Load Save rename field adapts the columns to its narrower width.

### Options / Sliders

Left/right keys cycle option values; pointer and submit also step them. Native chevrons bracket centered values. Sliders share the label/value alignment with a thin track, proportional fill, narrow knob and numeric output. Settings tabs show a persistent amber underline and allow left/right tab navigation.

### Navigation

The main page contains exactly Load Save, Create Save, Settings, Credits and Quit. Rows use warm serif capitals and drawn action icons. Their burnt-ochre fill fades rightward into the campsite; selection increases its opacity and warms the frame. Load Save and Create Save respect party-leader permission.

Page entry fades and slides 18 units to rest over 0.45 seconds with cubic ease-out; exit moves 12 units left over 0.2 seconds. Registered rows stagger by 0.045 seconds with 0.3-second fades, all in unscaled time.

### Save Setup and Saved Worlds

Create Save opens one form containing save name, difficulty, character and optional seed. Create & Enter writes a save and starts gameplay directly. A pending-save guard reuses the save on a launch retry until a field changes. The action is 600 Ã— 58 with 24-unit text.

Load Save uses 66-unit saved-world rows in a masked 292-unit viewport. Names sit above day/date metadata. Selection persists after focus moves to Load Save, Rename or Delete. Deletion requires Confirm Delete; selecting another save clears confirmation. The compact action rows are 430 Ã— 40 with 19-unit text.

### Party Tiles

Framed tiles show profile images or explicitly identified local test identities, with a native leader crown and one invitation tile below capacity. Local testing visibly names itself and states online invitations are unavailable. This dynamic party display is not the reference's fixed 1/4 badge.

### Survival Dock and Quick Slots

A condition silhouette communicates anatomical health beside labeled rectangular food and water bars. Six framed slots show item geometry, names, counts and key numbers. Selection warms the frame and reveals an amber marker. The thin stamina bar fades in below full stamina and fades out at full stamina. Gameplay item prompts use Barlow over a warm dark backing.

### Inventory

A framed warm panel holds the scaled six-column grid. The same item graphics and stack labels appear here and in the quick slots. Click a stack, then a destination to move, merge or swap; right click cancels. Inventory opens with its bound key, closes with that key or Escape, and blocks gameplay input while open. Lifted stacks use amber frames. The source defines behavior; this document does not declare concurrent gameplay development complete.

## Do's and Don'ts

### Do:
- **Do** preserve the original logo, campsite, character assets and warm-fire/cold-dusk contrast.
- **Do** keep UI text, logo and profile images crisp outside PS1 scene processing.
- **Do** use bundled Spectral for navigation and Barlow for supporting labels and data.
- **Do** retain shared pointer/keyboard focus, chosen-save state and party-leader permissions.
- **Do** identify local testing and unavailable online invitations explicitly.

### Don't:
- **Don't** add a subtitle to the supplied PRIMAL identity.
- **Don't** restore the rejected opaque main-menu panel or oversized block-button composition.
- **Don't** copy the reference's fixed 1/4 party-capacity badge.
- **Don't** invent Steam identities, network invitations or shared-world transport.
- **Don't** treat pending attribution or placeholder environment assets as finished content standards.

Not canonized or repaired: pending credit attribution, environment placeholders and incomplete gameplay/network work remain implementation limitations. Earlier OS-serif captures are superseded by bundled Spectral in source; system display faces are not future rules. No test count or finish-review approval is asserted.

## Revision: worlds, lobby and gameplay look (2026-11-29)

Where this differs from the sections above, this and the source win.

- Main menu: logo 680 x 340, five 580 x 76 rows at 44 units. Selection grows an amber block from the left edge, fills the row ember and enlarges the label. No party tiles.
- Sub-pages: tracked ochre eyebrow, 62-unit Spectral title, heavy short rule.
- World lobby: left column (character, survivor roster, invite, ready/enter), party tiles top right. Absent survivors sit still and greyed. Selecting the character picker zooms to the local seat.
- Load World: picture cards with day, preset and survivors; Rename and Delete are quiet text actions.
- HUD: six 90-unit chamfered plates, the selected one lifts and glows ochre. Hunger (muted ochre haunch) and thirst (desaturated blue drop) are 80-unit dials with thick rings.
- Gameplay picture: cool sky ambient, warm shadow-casting sun, blue distance haze warming toward the sun. Values live in `PrimalGameplayBuilder.ApplyLook`; menu "PRIMAL/Apply Gameplay Look" writes them to the scene.


## Character appearance (2026-11-29)

New survivors choose gender from two drawn male/female symbols, followed by five skin swatches, three face choices and four hair swatches. Four 84-unit rows use the existing 600-unit form column, ochre selection frames and a small bone marker. Keyboard left/right changes the focused row; pointer clicks choose tiles directly. All four rows retain the character camera shot. Returning survivors retain their saved appearance.

Appearance art uses three lossless face index maps and one shared skin/hair palette per gender (eight runtime textures total). The source art remains in Modeling/Items/Variants. Tools/build_character_layers.py verifies every source pixel across all 120 combinations. PS1Lit resolves the palette before lighting; future anatomical injury overlays belong after that lookup and do not multiply the appearance assets. Injury artwork and masks have not been added by this change.

Body type now chooses the matching Average, Lean or Broad/Stocky model for each gender, and persists with appearance. The six models in Resources/Characters/Bodies use the UV layouts of the variant artwork. Face and hair controls use a centered, front-facing close-up derived from the rendered head bounds, with camera drift disabled. Variant models use a stable seated preview with feet positioned for their leg lengths and wrists aligned to the forearms.

## Character menu refinement (2026-11-29)

Appearance rows use quiet Spectral choices, drawn gender symbols and small pigment swatches, with an ochre underline for the chosen value. The form is 560 units wide; body choices read Lean, Average, Broad while retaining the existing saved body codes. Pointer hover controls the camera and leaving the appearance rows returns to the lobby shot without a click. Keyboard navigation retains selection-based preview until the pointer moves.

Face and hair preview retain a centered three-quarter view (38 degrees from the face), with drift disabled. New body previews reconstruct the real mesh bind transforms before posing: FBX default bone transforms contain a different animation frame. Seated wrists retain their bind rotation, clavicles slope gently down, and forearms rest toward the knees. No imported seated animation runs over this pose.

Load World uses a 560-unit list and primary action with smaller thumbnails. Create World appears on the main menu; the load page contains the world list, Rename, Delete, Load World and Back.


## Gameplay pixel terrain and dense grass (2026-11-30)

Gameplay preserves the PS1-inspired artistic identity: original point-filtered ground texture, painted biome palette, snapped geometry, vertex-style lighting and quantized color. Smooth derivative shading and the rejected tapered meadow blades have been removed. Coarse sampling of the original ground texture carries grassy surface detail beyond the geometric grass range without introducing new colors or realistic textures.

The original taller crossed grass cards remain, mixed with a near-continuous short layer. Short grass now averages 9.1 cm tall (40% larger than the prior 6.5 cm average), with only 8.9–9.3 cm height variation and ±1% authored brightness variation. Its dedicated 7 by 5 stepped silhouette has approximately 1.8 cm world-space pixels, matching the taller cards' pixel scale instead of shrinking the 32-pixel tuft artwork. Roots shade subtly darker; all grass inherits the terrain's painted biome colors. The menu retains its existing grass.

DenseGrass draws shared 8 m tiles with GPU instancing, heightmap conformity, terrain slope and water exclusions, CPU frustum culling and three nested density meshes. The near layer has 225 tufts/m²; medium and far meshes retain deterministic subsets at identical world anchors. Extra density shrinks out over 18–35 m and 55–80 m; the last subset fades over 125–180 m. Tall clusters fade over 80–120 m before their streamed chunks unload. Density changes use broad world-space modulation without hard patch boundaries. No grass casts extra sun shadows; grass receives existing shadows.

Implementation: DenseGrass.cs, WorldScatter.cs, CampsiteEnvironment.cs, PixelGrass.shader, PS1Terrain.shader, Resources/PixelGrass.mat. GroundResourceChecks.cs verifies resource pickup and persistence, deterministic generation, biome colors, grass dimensions, nested LODs and travel across chunk/LOD boundaries. Editor timing comparisons are recorded in Temp/PrimalValidation/Ground/performance.txt; they are not standalone or GPU-isolated benchmarks. Final captures: Captures/pixel_grass_larger_final.png and Captures/pixel_grass_close_final.png.


## Grass color and depth refinement (2026-11-30)

Grass inherits the actual unlit terrain color beneath it, including the point-filtered forest-floor detail, half-metre variation cells and distant pixel grain. TerrainSurface.cginc shares that color calculation between PS1Terrain.shader and PixelGrass.shader. DenseGrass binds the existing terrain detail texture and its scalar settings once when the world starts; no per-instance CPU color sampling or additional color-map texture is introduced.

Short and tall grass share slope-aware sky/ground ambient, range-limited point lights, sun lighting and shadow attenuation. Their pixel-row shading darkens roots and lifts tips. World-anchored neighboring-tuft brightness and a broad continuous field add color depth while retaining the terrain palette. The 7 by 5 short-grass silhouette and original tall texture remain intact.

Short-grass mesh generation, density, geometry, LODs and culling are unchanged. About 28% of existing cluster instances use intermediate 18–30 cm heights, with the remaining original tall clusters retained; the total cluster candidate count stays unchanged. Both the campsite ring and streamed terrain use this mix.

Validation: 68 play-mode checks pass, including shared terrain detail bindings, unchanged short-grass vertex count, intermediate/tall mix, pickups, deterministic generation and LOD boundary traversal. Shader compilation and the console are clean. Live-frame captures (which include immediate instanced draws): Captures/grass_terrain_color_gameplay_final.png and Captures/grass_terrain_color_shadow.png. Standalone and GPU-isolated performance have not been benchmarked.

## Pickup and harvesting feedback (2026-11-30)

The gameplay HUD shows up to four pickup notices at the lower right, inset 36 canvas units. Each 290 by 48 row uses the existing charcoal panel, thin ochre frame, Barlow 20 text and rendered item icon. Repeated gains of the same item combine; notices remain for 3.5 seconds and fade over the last half-second. Inventory.Add reports only quantities actually accepted, so a full pack produces no false reward notice. Notices do not intercept input.

Tree foliage and branches have no mesh colliders; the narrow trunk capsule remains solid. Existing shader-based close-camera foliage fading remains. Both campsite and streamed boulders own individual visuals. Gathering progressively chips and shades a private mesh, updates its collider, and hides the exhausted object. Existing regrowth restores its original mesh and collider. Streamed damage is reapplied when a chunk returns, and depleted rocks are omitted from distant chunk meshes until their regrowth timer expires.

Validation: 46 HarvestPlayModeChecks pass in Unity 2022.3.62f3, including reward quantities, full-pack behavior, branch collision, chipped geometry, matching collision, combined notices, disappearance and regrowth. Compile is clean. Captures/HarvestValidation contains results.txt and intact, chipped-with-pickups and broken views rendered from the game camera with a separate crisp HUD pass. These were visually inspected; multiplayer was not exercised.
