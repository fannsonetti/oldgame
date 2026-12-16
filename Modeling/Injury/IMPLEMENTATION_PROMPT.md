# Task: implement bruising, bleeding, stab holes, dismemberment and bandaging in PRIMAL

Unity 2022.3.62f3, built-in pipeline, project root `D:\Vibecoded\OldGame`. Follow `.claude/rules/development.md`: all Unity work goes through the UnityMCP tools (port 6400); if they are not available, stop and tell the user. Any mesh modeling goes through the Blender MCP per `Modeling/MODELING_RULES.md`. The textures are finished; implement with them, don't repaint them.

## Requirements (from the user)

1. Bruising and bleeding texture layers appear on the character as it gets hurt.
2. Stabbed: a hole forms by pushing a vertex inward and putting the flesh texture on the pushed-in area.
3. Limbs can be cut off. The severed limb comes away and blood/flesh shows at the cut.
4. A severed limb or a stab hole spurts blood.
5. A severed limb is dead (region health 0). A cut or stabbed limb that is still attached is damaged but not dead. Head stabs are fatal. Torso stabs only cause bleeding, not instant death.
6. While bleeding, the torso slowly loses health until the wound is treated.
7. Treatment is a bandage item: in the inventory the player drags it onto the injured body part, and the character plays an applying animation.

Confirm with the user before coding: their wording on requirement 5 was partly contradictory (they also quoted "a cut or stabbed arm/leg drops to 0 and stops working"). Also ask how bandages are obtained (crafted from Fiber/Cord, found, or debug only).

## Assets (`Modeling/Injury/`)

| File | Use |
|---|---|
| `M_bruise.png`, `F_bruise.png` | 128x128 RGBA overlay, sRGB |
| `M_blood.png`, `F_blood.png` | 128x128 RGBA overlay, sRGB |
| `M_regions_index.png`, `F_regions_index.png` | 128x128, linear. R byte = (`BodyPart` + 1) * 40; 0 = unused. Head 40, Torso 80, LeftArm 120, RightArm 160, LeftLeg 200, RightLeg 240 |
| `flesh.png` | 32x32 opaque, tiling (wrap Repeat). Stab holes and stump caps |
| `preview_male.png`, `preview_female.png` | Reference only (bruise, blood, both at full strength); don't import |

- `Parts/{M,F}_{blood,bruise}_{Head,Torso,LeftArm,RightArm,LeftLeg,RightLeg}.png`: the same overlays split by body part (24 files). No UV pixel is shared between parts, and the six parts add up to the full layer.
- **Requirement from the user: blood is applied to each body part individually, never the whole model at once.** Hurting one part must change only that part. Either way works: (a) six severities in the shader, picked per pixel through the region map, using the full overlays; or (b) sample or composite only the injured part's file from `Parts/`. Prefer (a): two textures instead of twelve. Blood and bruise severities are separate per part. `preview_per_part.png` shows one part bloodied at a time (reference only).
- Overlays share the body UVs. One set per gender covers all three body shapes and every face, skin and hair choice.
- Copy the files you use to `Assets/Resources/Characters/Layers/`. `PrimalAssetPostprocessor` already gives point filtering, no mips, no compression there, and linear sampling for names containing `_index`. Verify the imported settings.
- Overlay alpha is graded (steps of 1/8): strong blotch centres, weaker edges and later blotches. Reveal by severity per region, for example `opacity = saturate((a - (1 - severity)) * 3)`, so marks appear and grow with damage. Tune in game. Bruise severity can follow `AnatomicalHealth.Severity(part)`; blood should follow bleeding wounds and clear or dim after bandaging (your call, keep it simple).

## Code map (`Assets/Primal/`)

- `Shaders/PS1Lit.shader`: there is a comment marking where "region-masked injury decals" blend (after the palette lookup, before lighting). Use the same `uv` as the base. Pass six severities as two float4 uniforms. Default them to zero so menu and world materials are unaffected.
- `CharacterPresentation.ownedMaterial` is the per-character material. `Core/CharacterAppearance.Apply` sets its maps and knows the gender.
- `Scripts/Gameplay/AnatomicalHealth.cs`: six regions, authority guard, `Damaged` event, `Snapshot`. `ApplyDamage` carries no hit position or damage type, so stabs and cuts need a wound entry point that does. Add bleeding to this authority-driven model.
- `SharedWorld.cs` sends health snapshots. Bleeding, severed limbs and wounds must replicate too, or remote players look unhurt.
- `CharacterPresentation` already creates bone-attached `BodyPartHitbox` capsules.
- Weapons currently only hit trees (`PlayerInteraction`); I found no attack that damages a character. Ask the user whether to add weapon hits now; at least add stab / sever / bleed buttons to `GameplayDebug` (F8).
- `ItemId` is saved as a number: append `Bandage` at the end. Icon and drag-and-drop go in `ItemIcons.cs`, `InventoryPanel.cs`; body diagram in `AnatomyGraphic.cs`. The apply animation is procedural, like the others in `CharacterPresentation`.

## Mesh notes

- Each body is one low-poly skinned mesh (about 370 to 400 vertices) with no stump geometry and no separate limbs. Nothing was modeled for this.
- Modify a per-character copy of the mesh, never the shared asset. Reset must restore it (`session.ResetPlayer`).
- Stab hole: hard edges duplicate vertices, so move all coincident ones together. One vertex covers a large area; locally subdivide the hit triangle first if the dent looks too big. Give the dented triangles a second submesh with a flesh material and their own tiling UVs.
- Severing: remove triangles weighted to the cut bone chain, close both open loops with caps using the flesh material, and drop the severed piece (bake it to a static mesh with the character material). Keep the `Fist.L` / `Fist.R` blend shapes and the runtime hand measurement working when an arm is gone.
- `AnatomyGraphic` and `InventoryPanel` bake or read the skinned meshes; check them after changing topology.

## Done when

Compiles with a clean console; existing injury and gameplay play-mode checks still pass; one new check covers bleed drains torso, bandage stops it, severed limb reads 0, reset restores the mesh; verified visually in play mode for both genders.
