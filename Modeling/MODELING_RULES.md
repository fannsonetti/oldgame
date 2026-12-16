## Mandatory Model Approval Checkpoint

Divide animated asset production into two stages.

### Stage 1 — Model creation

- Create the mesh, basic UV mapping, textures and materials.
- Establish the intended anatomy, proportions, silhouette, scale and visual style.
- Match the existing assets in Primal.
- Produce a sufficiently developed model for the user to evaluate its appearance.
- Present a simple multi-angle preview using Blender.

Do not attempt to perfect the model during this stage. Minor imperfections, unfinished topology and temporary details are acceptable as long as the intended final appearance is clear.

Once the model is visually representative, stop and request user approval before continuing.

Do not begin final rigging, weight painting, animation authoring or extensive polishing before receiving approval.

If the user requests changes, modify the existing model rather than rebuilding it unnecessarily, and request approval again.

### Stage 2 — Production completion

Once the user approves the model:

- Resolve remaining significant geometry and texture issues.
- Finalize topology and UV mapping.
- Rig and weight-paint the model.
- Create the appropriate animation set.
- Perform consolidated quality control.
- Export the complete asset and provide implementation notes.

Do not request additional approval for routine technical decisions during this stage.

Preserve the approved appearance throughout production. Do not introduce significant visual changes without user authorization.

### Approval rules

- Request approval early rather than spending excessive resources refining an unapproved design.
- The model does not need to be perfect to qualify for approval.
- Do not interpret the original asset request as automatic approval to begin animations.
- Never proceed past the approval checkpoint without explicit user approval.
- Static assets do not require this checkpoint unless specifically requested. Armor and clothing follow the mandatory armor set checkpoint below regardless.
- Efficiency and visual consistency take precedence over unnecessary perfectionism.

## Mandatory Armor Set Approval Checkpoint

All new armor and clothing sets, and significant visual redesigns of existing sets, require explicit design approval before adaptation to the full character lineup. This applies even when the asset would otherwise be exempt from the animated asset approval checkpoint.

### Stage 1 — Average male body only

- Model the complete proposed set on the existing average male character body only.
- Establish the silhouette, geometry, coverage, materials, textures and fit sufficiently to evaluate the design.
- Present clear front, three-quarter, side and rear previews in Blender, verified using the MCP `look` tool.
- Stop and request explicit user approval of the design. Do not adapt the set to any other body type, build additional character variants, or begin full production and implementation before approval.
- If changes are requested, revise only the average male version and present it for approval again.

### Stage 2 — Remaining character variants

- After explicit approval, finalize the approved model and adapt it to all supported character body types.
- Complete fit, rigging, weight painting, clipping checks, inventory icons, export and implementation as applicable.
- Preserve the approved visual design across all variants. Routine technical adjustments do not require additional approval; significant visual changes do.

The initial asset request is not design approval. Do not bypass this checkpoint based on a general instruction to skip model approval; armor and clothing require a specific, explicit exception from the user. The purpose is to avoid spending resources on the full character lineup before the design is accepted.

## Blender MCP Requirement

- All modeling work must be done through the Blender MCP server running on `localhost:9876`.
- Do not model, edit or export assets by any other route (manual scripts outside the MCP, other tools, or unconnected Blender sessions).
- Before starting, confirm the server is reachable on `localhost:9876` (check `get_addon_status` and `get_scene_info`). If it is not reachable, stop and tell the user rather than working around it.
- Use the MCP `look` tool to verify the model visually before presenting it for approval.

## Build, Do Not Generate

- Build every model in the user's live Blender, step by step through the Blender MCP, so the user can watch it, inspect it and keep developing it.
- Do not use AI model generators (such as `generate_3d`) or import ready-made models in place of building one.
- Do not write standalone build scripts that generate a whole asset in one run. Send small `execute_blender_code` steps, one part or change at a time, and check each with `look`.
- Change the existing model in place. Never rebuild it from scratch or overwrite the user's edits to meshes, UVs or textures unless the user asks.