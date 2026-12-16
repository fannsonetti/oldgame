# PRIMAL — Knowledge Audit (Research, Items, Crafting, Buildings, Technology)

Read-only audit of the current Primal source, JSON catalogues, ScriptableObject assets, prefabs and registered definitions. Written so that a reader with no repository access can understand the interconnected systems. Nothing in the project was modified. Exact in-game names are preserved; internal identifiers are given in `code font`.

Excluded: `Modeling/Backups/**` (old snapshots, not live), `Library/`, `Temp/`, `Logs/`, `build/`, `Captures/`, `Renders/`, `graphify-out/`.

Notation used in status columns:

| Status | Meaning |
| --- | --- |
| **Implemented** | Defined in data and reachable/used by runtime code. |
| **Partial** | Defined and partly used, with a gap noted in the row. |
| **Placeholder** | Exists in data or a model, but behaves as a stand-in or has no meaningful effect. |
| **Planned** | Named or scaffolded in data/code, but no reachable content. |
| **Unused** | Defined, with no consumer found in code or catalogues. |

---

## 0. Sources of truth (file index)

| Domain | Files |
| --- | --- |
| Research catalogue (data) | `Assets/Primal/Resources/Knowledge/AgeI.json` (one file per age; only `AgeI.json` exists) |
| Crafting catalogue (data) | `Assets/Primal/Resources/Crafting/AgeI.json` |
| Research model, rules, catalogue loader | `Assets/Primal/Scripts/Knowledge/Research.cs` (`KnowledgeCatalog`, `KnowledgeState`, `Discovery`, `Experiment`, `Engram`, `TechnologyAge`, `ResearchTable`, `ResearchRules`, `PlayerResearch`) |
| Player knowledge (UI-facing state, learning, teaching) | `Assets/Primal/Scripts/Knowledge/PlayerKnowledge.cs` |
| Shared-world (multiplayer) knowledge | `Assets/Primal/Scripts/Knowledge/SharedWorldKnowledge.cs` |
| Knowledge UI | `Knowledge/ResearchPanel.cs`, `EngramPanel.cs`, `FindingsPanel.cs`, `KnowledgePage.cs`, `FindingIcons.cs` |
| Artifacts (models, looks) | `Assets/Primal/Scripts/Knowledge/ArtifactModels.cs`, `Scripts/Gameplay/LandmarkArtifact.cs` |
| Items (enum, table, durability, stacking) | `Assets/Primal/Scripts/Gameplay/Inventory.cs` (`ItemId`, `Items`, `ItemStack`, `Inventory`) |
| Item models/icons | `Scripts/Gameplay/ItemIcons.cs` (`ItemModels`, `ItemIcons`) |
| Crafting | `Scripts/Crafting/CraftingCatalog.cs` (`Recipe`, `CraftingCatalog`, `CraftProgress`), `CraftPlan.cs`, `CraftingPanel.cs`, `PlayerCrafting.cs`, `SharedWorldCrafting.cs` |
| Buildings (definitions, assets, world) | `Scripts/Building/BuildingDefinition.cs`, `BuildingWorld.cs`, `BuildingPiece.cs`, `PlayerBuilder.cs`, `BuildingMenu.cs`, `CampfireFuel.cs`, `DryingRack.cs`, `StorageRack.cs`, `StorageRackStock.cs`, `AbandonedStructure.cs`; assets in `Assets/Primal/Resources/Building/*.asset` |
| Food, butchery, cooking, drying | `Scripts/Cooking/Food.cs`, `FoodWorld.cs`, `FoodBody.cs`, `FoodLook.cs`, `PlayerButcher.cs`; species data in `Resources/Wildlife/*.asset` |
| Wildlife | `Scripts/Wildlife/AnimalSpecies.cs`, `Animal.cs`, `AnimalField.cs`, `AnimalAnatomy.cs`; `Resources/Wildlife/{Sheep,Ram,Rabbit,Chicken,Wolf}.asset` |
| Gathering & world resources | `Scripts/Gameplay/ResourceField.cs`, `WorldScatter.cs`, `Timber.cs` (`TimberRules`, `TimberPiece`, `TimberYard`), `Landmarks.cs`, `WorldMarkers.cs` |
| Anatomy, armour, wear, weapons | `Scripts/Gameplay/Anatomy.cs` (`ArmorProfile`, `EdgeLife`, `Brittleness`), `WeaponProperties.cs`, `AnatomicalHealth.cs`, `CharacterInjuries.cs`, `PlayerSurvival.cs` |
| Clothing | `Scripts/Core/CharacterOutfit.cs`, `Scripts/Gameplay/ClothingArt.cs`, `Scripts/Core/Garment.cs` |
| Save / versions | `Scripts/Core/SaveSystem.cs` (`SaveData.CurrentVersion = 6`) |
| Multiplayer messages | `Scripts/Menu/NetworkLobbyService.cs` (message ids), `Scripts/Gameplay/SharedWorld.cs` |
| Editor generators and checks | `Assets/Primal/Editor/PrimalBuildingCatalog.cs`, `Editor/PrimalAbandoned.cs` (`Editor/World/PrimalAbandoned.cs`), `Scripts/Checks/KnowledgeChecks.cs`, `CraftingChecks.cs`, `BuildingPlayModeChecks.cs`, `CookingPlayModeChecks.cs` |
| Product and design intent | `PRODUCT.md`, `DESIGN.md` (UI-focused), `AGENTS.md` |
| Scenes | `Assets/Scenes/Game.unity`, `Assets/Scenes/MainMenu.unity` |

Asset counts observed: 31 building assets in `Resources/Building`, 1 knowledge JSON, 1 crafting JSON, 60 finding icons in `Resources/Findings`, 13 hand-placed artifact prefabs in `Prefabs/Artifacts`, 28 abandoned-structure prefabs in `Prefabs/Abandoned`, 5 wildlife species assets, 13 weapon FBX models in `Assets/Resources/Weapons`, and about 130 entries in `Resources/Items` (mostly FBX models and PNG textures).

Save format: `SaveData.CurrentVersion = 6`. The file comment lists the version history (0 before survivors, 1 before clothing, 2 before research, 3 before engrams, 4 before techniques, 5 before flint knives, 6 current: flint flakes became whole flints, research-table and workbench slots rearranged).

---

## 1. Research system

### 1.1 Model

Research is built from five kinds of content, all defined in the knowledge JSON and loaded by `KnowledgeCatalog` (`Research.cs`):

| Concept | Meaning | Stored as |
| --- | --- | --- |
| **Discovery** | A thing a survivor understands. Three kinds: `property` (what one material can do; tied to an `item`), `technique` (a way of working that carries over to other materials), `concept` (what a kind of equipment or structure is for). | `discoveries[]` |
| **Experiment** | A test of one **sample** on a **research table**. Needs instruments, optional `needs` (capabilities such as `fire`), optional `requires` (discoveries). Outcome `preserve`, `damage`, `destroy` or `transform`; returns `byproducts`; reveals discoveries. | `experiments[]` |
| **Instrument** | A tool that fills an instrument slot of a research table (`WoodHammer`, `StoneMaul` = percussion, etc.). Durable instruments wear. | `instruments[]` |
| **Engram** | A practical application a survivor learns. Recipes and buildings name it in their `research` field. Requires discoveries (`requires`) and earlier engrams (`after`). Nothing is spent to learn it. | `engrams[]` |
| **Technology Age** | Five named ages. Only the Stone Age has content. | `ages[]` |

Other data: `stations` (research stations: research table only), `capabilities` (percussion, cutting, shaping, measuring, fire), `salvage` (what a broken strange structure leaves), `wreckers` (which tools break structures and how much health a blow takes).

Learn/reveal rules (`Research.cs`, class `Engram` comment and `KnowledgeState`):
- An engram is **Learnable** once every discovery in `requires` and every engram in `after` is known.
- It **shows itself** (status `Locked`/`Available`) once everything in `reveal` is known. With no `reveal` listed, it shows once any of its non-common requirements is discovered.
- Status values: `Undiscovered`, `Locked`, `Available`, `Learned`.
- Known-from-start items (`"known": true`) count as already discovered/learned for everyone.

### 1.2 Known from the start

**Known engrams (13):** `research_table`, `cord`, `club`, `bandage`, `wooden_hammer`, `measuring_cord`, `headband`, `hand_wraps`, `campfire`, `spit_roasting` (Cooking spit), `bedding` (Bed), `lean_to` (Lean-to), `fencing` (Fencing).

**Known discoveries (17):** `stone.heavy`, `fiber.twists`, `wood.burns`, `stick.rigid`, `meat.chars`, `pelt.rots`, `technique.firestarting`, `technique.cordage`, `technique.binding`, `technique.cutting`, `technique.cooking`, `concept.fire`, `concept.basic_shelter`, `concept.hand_tools`, `concept.food`, `concept.basic_barriers`, `concept.carrying`.

Note: `stick.rigid` and `pelt.rots` are known but no engram or experiment requires them (see §4.6).

### 1.3 Discoveries (all 49)

Columns: ID · kind · material (`item`) · in-game name · known at start · legacy ids · in-game description (verbatim from the JSON `about`).

#### 1.3.1 Properties (23 defined; 6 known at start)

| ID | Material | Name | Known | Legacy | Description |
| --- | --- | --- | --- | --- | --- |
| `stone.heavy` | Stone | Dense and hard | Yes | — | Stone is heavy, resists wear and can be used to pound or grind softer materials. |
| `fiber.twists` | Fiber | Suitable for cordage | Yes | — | Plant fibre twisted on itself holds together far better than loose strands. |
| `wood.burns` | Wood | Combustible | Yes | — | Dry wood burns steadily and gives off lasting heat. |
| `stick.rigid` | Stick | Rigid but breakable | Yes | — | A stick keeps its shape under light use and breaks under heavy strain. |
| `meat.chars` | RawMeat | Cooks over fire | Yes | — | Meat held above a fire cooks through. In the flames it burns outside and stays raw within. |
| `pelt.rots` | Pelt | Spoils when damp | Yes | — | A fresh pelt is greasy and wet on the flesh side. Left in a heap it soon rots. |
| `flint.glassy` | Flint | Glassy and brittle | No | — | Flint is fine and even throughout, with a waxy lustre. It is more likely to break than to bruise. |
| `flint.fracture` | Flint | Predictable fracture | No | — | Struck near its edge, flint breaks away in smooth, curved shells that follow the direction of the blow. |
| `flint.edge` | Flint | Keen edge | No | `flake.edge` | Freshly broken flint cuts fibre, hide and flesh cleanly. The edge is thin and dulls with use. |
| `wood.grain` | Wood | Splits along the grain | No | — | Wood parts cleanly along its length, so a block can be split into straight rods and boards. |
| `wood.stiff` | Wood | Stiff under load | No | — | A thick length of wood bends very little under weight. It can carry a floor or a roof. |
| `stick.springs` | Stick | Flexible | No | — | A slender rod bends and returns to its original shape. |
| `stick.limit` | Stick | Bending limit | No | — | A rod can be bent only so far. Beyond that point it fails suddenly. |
| `stick.tension` | Stick | Stores force under tension | No | — | A rod held bent by a cord returns the effort put into it the moment it is released. |
| `thatch.sheds` | Thatch | Sheds water when layered | No | — | Overlapping stems lead water along them and off the lower edge. |
| `bone.hard` | Bone | Harder than wood | No | — | Bone scores wood and keeps its shape where wood is crushed. |
| `bone.splits` | Bone | Splits lengthwise | No | — | A long bone breaks along its length into narrow, strong splinters. |
| `bone.point` | Bone | Holds a fine point | No | — | A bone splinter can be scored, carved and ground to a fine, lasting point. |
| `pelt.dries` | Pelt | Dries when stretched | No | — | Held open to moving air, a pelt dries stiff instead of rotting. |
| `driedpelt.scrapes` | DriedPelt | Softens when worked | No | — | Scraped clean and flexed, a dried skin loses its stiffness and becomes leather. |
| `leather.tough` | Leather | Tough yet supple | No | — | Leather resists cutting and tearing but still folds around the body. |
| `wool.clings` | Wool | Fibres cling when twisted | No | — | Wool fibres are crimped and catch on one another. Twisted, they lock into a strong, even thread. |
| `wool.warm` | Wool | Insulates and cushions | No | — | Wool traps air and recovers its shape. It keeps out cold and softens blows, though a blade parts it easily. |

(`flint.edge` has legacy id `flake.edge`; no other property has a legacy id.)

#### 1.3.2 Techniques (14 defined; 5 known at start)

| ID | Name | Known | Legacy | Description |
| --- | --- | --- | --- | --- |
| `technique.firestarting` | Fire starting | Yes | — | Friction and dry tinder produce an ember that can be fed into a flame. |
| `technique.cordage` | Cordage | Yes | — | Strands twisted against each other hold far better than loose ones. Any fibre that clings can be made into cord. |
| `technique.binding` | Basic binding | Yes | — | Cord wound tight and tied off holds simple parts together for light use. |
| `technique.cutting` | Basic cutting | Yes | — | A sharp edge drawn along a material parts it with less effort than force alone. |
| `technique.cooking` | Basic cooking | Yes | — | Food held near a fire, and turned, becomes safer and easier to eat. |
| `technique.knapping` | Knapping | No | `flint.fracture` | Brittle stone is shaped blow by blow, each strike removing a thin piece from its edge. |
| `technique.hafting` | Hafting | No | `concept.hafting` | A head is seated in a split handle and lashed tight. The handle adds reach and force to every blow. |
| `technique.boneworking` | Boneworking | No | `bone.point` | Bone is split, scored and ground into shapes that stone and wood cannot hold. |
| `technique.drying` | Drying | No | `pelt.dries` | Skins and thin strips of meat are opened to moving air so they dry before they spoil. |
| `technique.hideworking` | Hideworking | No | `driedpelt.scrapes` | A dried skin is scraped clean and worked over an edge until it becomes supple leather. |
| `technique.stitching` | Stitching | No | `concept.stitching` | Pieces are joined edge to edge by thread drawn through punched holes, so flat material can be fitted to a body. |
| `technique.weaving` | Weaving | No | `concept.weaving` | Strands passed over and under one another lock into a sheet. The method suits rods, fibre and spun thread alike. |
| `technique.joinery` | Timber joinery | No | `concept.framing` | Timbers are notched to fit across one another and lashed, so they hold square and carry weight. |
| `technique.thatching` | Thatching | No | `roofing` | Bundles are tied to poles in overlapping courses, each covering the bindings of the one below. |

#### 1.3.3 Concepts (12 defined; 6 known at start)

| ID | Name | Known | Legacy | Description |
| --- | --- | --- | --- | --- |
| `concept.fire` | Fire | Yes | — | Fire gives warmth and light, cooks food and keeps animals wary. |
| `concept.basic_shelter` | Basic shelter | Yes | — | Branches and thatch propped against a pole keep off wind and rain for a few nights. |
| `concept.hand_tools` | Basic hand tools | Yes | — | Simple tools for striking, cutting and measuring extend what bare hands can do. |
| `concept.food` | Food preparation | Yes | — | Raw food is cleaned, divided and cooked before it is eaten. |
| `concept.basic_barriers` | Basic barriers | Yes | — | Posts and rails mark out ground and keep animals in or out. They will not stop a determined attacker. |
| `concept.carrying` | Basic carrying and storage | Yes | — | Goods are bundled to be carried and set down off the damp ground. |
| `concept.clothing` | Protective armor | No | — | A shaped outer layer protects the body from cold and injury. Its material decides what it keeps out. |
| `concept.archery` | Archery | No | — | A stave bent by a string holds the archer's strength and releases it at once into a light, pointed shaft. |
| `concept.barbs` | Barbed points | No | — | Backward-facing teeth keep a point from slipping out of what it strikes. |
| `concept.shelter` | Permanent construction | No | `concept.framing`, `concept.weaving` | A standing frame carries walls, doorways and a roof as parts of a single lasting structure. |
| `concept.barriers` | Defensive construction | No | `fencing`, `palisade` | Close-set, pointed timbers sunk in the ground form a wall that resists attack. |
| `concept.storage` | Enclosed storage | No | `storage_chest`, `storage_rack` | Boards closed on every side keep goods dry, sorted and protected. |

### 1.4 Instruments, capabilities and the research station

**Research station (`stations`)**: `research_table` → building `research_table`, name **Research table**, tier 1, instrument slots `["percussion", "cutting", "shaping", "measuring"]`. The table has one **sample slot** plus one slot per instrument kind. (`ResearchTable.Capacity` requires `instruments.Length < ResearchTable.Capacity`.) Later ages are designed to add higher-tier stations; none exist.

**Capabilities (`capabilities`)**

| ID | Name | About |
| --- | --- | --- |
| `percussion` | Percussion | A wooden hammer or stone maul, for controlled blows. |
| `cutting` | Cutting | A flint knife or bone knife, for slicing, carving and scraping. |
| `shaping` | Shaping | A hand axe or stone axe, for splitting and hewing. |
| `measuring` | Measuring | A measuring cord, for comparing lengths and bends. |
| `fire` | Open flame | A lit campfire within a few steps of the table. |

`fire` is a condition, not a slot. It is checked by `ResearchRules.Surroundings` (a lit campfire within 4 m, `FireReach = 4`). **No experiment in the catalogue uses `needs`**, so `fire` is currently unused (see §6).

**Instruments (`instruments`)** — all 7 made tools that can fill a slot:

| Item | Use (slot kind) | Wear per experiment |
| --- | --- | --- |
| `WoodHammer` (Wooden hammer) | percussion | 1 |
| `StoneMaul` (Stone maul) | percussion | 1 |
| `FlintKnife` (Flint knife) | cutting | 1 |
| `BoneKnife` (Bone knife) | cutting | 1 |
| `HandAxe` (Hand axe) | shaping | 1 |
| `StoneAxe` (Stone axe) | shaping | 1 |
| `MeasuringCord` (Measuring cord) | measuring | 0 (no wear) |

Rule: experiments name `tools`; tools of one kind are alternatives; every kind named must be installed. An instrument that wears is reduced by `wear` each use; `Items.CraftDurability` decides when it breaks (`WoodHammer` 40, `BoneKnife` 40, `FlintKnife` 40, `HandAxe` 40, `StoneAxe` 120, `StoneMaul` 200, `MeasuringCord` no durability entry → no wear).

### 1.5 Experiments (all 52)

Columns: ID · name · sample · instruments (`tools`, by kind) · discovery requirements (`requires`) · seconds · outcome · result/`into` · byproducts · discoveries revealed.

Rules for every experiment (from `ResearchRules`): sample must be in the first sample slot; the table must be a completed Research table within reach; the sample must not be reserved by another job; the researcher needs a functional arm and free hands; the discovery requirements must be known; the experiment must reveal something not yet known (or an artifact not yet studied). Outcomes:
- `preserve`: sample stays on the table.
- `destroy`: one sample is consumed (count − 1); byproducts are given.
- `transform`: sample becomes `into`. If the result is itself researchable it stays on the table; otherwise it goes to the researcher.
- `damage`: (no experiment uses it except `furvest_stress`, which uses `into`). Without `into`, the sample takes craft wear until its durability is spent.

#### 1.5.1 Flint

| ID | Name | Sample | Instruments | Requires | Sec | Outcome | Byproducts | Reveals | Description |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `flint_inspect` | Surface examination | Flint | — | — | 4 | preserve | — | `flint.glassy` | Study the texture, lustre and broken faces of the stone. |
| `flint_strike` | Fracture testing | Flint | WoodHammer | `flint.glassy` | 5 | destroy | — | `flint.fracture`, `technique.knapping` | Strike the stone with controlled blows to determine how it breaks. The sample is destroyed. |
| `flint_edge` | Edge testing | Flint | WoodHammer | `technique.knapping` | 5 | destroy | — | `flint.edge` | Use freshly broken flint on fibre and bark until it fails, to judge its worth for cutting. The sample is used up. |
| `flint_haft` | Handle attachment trials | Flint | FlintKnife, HandAxe | `flint.edge`, `wood.grain`, `stick.limit` | 12 | destroy | — | `technique.hafting` | Try several ways of fixing a worked stone to wood, testing each until it fails. The sample is used up. |

#### 1.5.2 Wood

| ID | Name | Sample | Instruments | Requires | Sec | Outcome | Byproducts | Reveals | Description |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `wood_split` | Grain analysis | Wood | HandAxe or StoneAxe | — | 5 | destroy | Stick ×2 | `wood.grain` | Open the wood from its end to examine its inner structure. The sample is reduced to sticks. |
| `wood_load` | Load testing | Wood | MeasuringCord | — | 6 | preserve | — | `wood.stiff` | Support the wood at both ends, add weight and measure how far it bends. |
| `wood_notch` | Joint construction | Wood | StoneAxe, MeasuringCord | `wood.grain`, `wood.stiff` | 12 | destroy | Stick ×2 | `technique.joinery` | Hew and fit two lengths together in different ways and compare how firmly they hold. The sample is cut up. |
| `wood_frame` | Frame modelling | Wood | WoodHammer, MeasuringCord | `technique.joinery`, `technique.weaving`, `technique.thatching` | 12 | preserve | — | `concept.shelter` | Assemble a small standing frame and consider what a lasting structure would need. |
| `wood_box` | Board assembly | Wood | WoodHammer, StoneAxe | `technique.joinery`, `wood.grain` | 10 | destroy | Stick ×2 | `concept.storage` | Hew the wood into boards and study how they can be fitted together. The sample is cut up. |
| `wood_stakes` | Barrier testing | Wood | StoneMaul, StoneAxe | `technique.joinery`, `wood.grain`, `wood.stiff` | 12 | destroy | Stick ×2 | `concept.barriers` | Set hewn timbers in different arrangements and batter them to compare their resistance. The sample is destroyed. |

#### 1.5.3 Stick

| ID | Name | Sample | Instruments | Requires | Sec | Outcome | Byproducts | Reveals | Description |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `stick_bend` | Flexibility testing | Stick | — | — | 3 | preserve | — | `stick.springs` | Bend the stick lightly and observe how it recovers. |
| `stick_break` | Breaking point testing | Stick | MeasuringCord | `stick.springs` | 4 | destroy | — | `stick.limit` | Increase the bend step by step and measure the point of failure. The sample is destroyed. |
| `stick_string` | Tension testing | Stick | MeasuringCord | `stick.limit` | 5 | preserve | — | `stick.tension` | Hold the stick bent with a cord, release it and compare the effect of different bends. |
| `stick_launch` | Release trials | Stick | StoneAxe, FlintKnife, MeasuringCord | `stick.tension`, `technique.hafting`, `flint.edge` | 15 | destroy | — | `concept.archery` | Hew, carve and test a series of strung staves to find a use for the force they hold. The sample is used up. |
| `stick_weave` | Interlacing trials | Stick | FlintKnife, BoneKnife | `stick.springs`, `stick.limit` | 8 | destroy | — | `technique.weaving` | Cut the stick into thin rods and compare ways of holding them together without cord. The sample is used up. |

#### 1.5.4 Thatch

| ID | Name | Sample | Instruments | Requires | Sec | Outcome | Reveals | Description |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `thatch_layer` | Water resistance testing | Thatch | — | — | 4 | preserve | `thatch.sheds` | Pour water over stems laid in different arrangements and see where it runs. |
| `thatch_tie` | Roof covering trials | Thatch | FlintKnife, BoneKnife | `thatch.sheds`, `stick.limit` | 8 | destroy | `technique.thatching` | Trim and tie bundles to a sloping pole, comparing how well each arrangement stays in place. The sample is used up. |

#### 1.5.5 Bone

| ID | Name | Sample | Instruments | Requires | Sec | Outcome | Reveals | Description |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `bone_inspect` | Hardness testing | Bone | — | — | 3 | preserve | `bone.hard` | Scratch bone against other materials and compare the marks. |
| `bone_break` | Bone fracture testing | Bone | WoodHammer or StoneMaul | `bone.hard` | 5 | destroy | `bone.splits` | Strike a long bone to determine how it breaks. The sample is destroyed. |
| `bone_grind` | Bone shaping | Bone | FlintKnife | `bone.splits` | 6 | destroy | `bone.point`, `technique.boneworking` | Score, carve and grind a splinter to learn what shapes bone will hold. This takes an edge harder than bone. The sample is used up. |
| `bone_barb` | Point retention testing | Bone | FlintKnife, MeasuringCord | `bone.point`, `technique.hafting`, `leather.tough` | 12 | destroy | `concept.barbs` | Carve points of different shapes, drive them into hide and compare how easily each pulls free. The sample is used up. |

#### 1.5.6 Pelt, dried pelt, hide, leather, wool

| ID | Name | Sample | Instruments | Requires | Sec | Outcome | Into / byproducts | Reveals | Description |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `pelt_stretch` | Drying experiment | Pelt | — | — | 6 | preserve | — | `pelt.dries`, `technique.drying` | Stretch the pelt open in moving air and observe how it changes. |
| `driedpelt_scrape` | Hide preparation | DriedPelt | BoneKnife | — | 7 | transform | into `Leather`; HideOffcut ×1 | `driedpelt.scrapes`, `technique.hideworking` | Scrape and flex the stiff skin to see whether it can be made usable. This takes an edge that cleans without cutting through. The sample is transformed. |
| `offcut_lace` | Stitching experiment | HideOffcut | BoneKnife | `bone.point`, `technique.hideworking` | 10 | destroy | — | `technique.stitching` | Pierce scraps of hide and compare ways of fastening their edges. The sample is used up. |
| `leather_cut` | Cut resistance testing | Leather | FlintKnife | — | 5 | destroy | HideOffcut ×1 | `leather.tough` | Cut and pull the leather with a keen edge to judge its strength. The sample is reduced to an offcut. |
| `leather_impact` | Impact testing | Leather | StoneMaul, FlintKnife | `leather.tough`, `technique.stitching` | 15 | destroy | HideOffcut ×1 | `concept.clothing` | Strike and stab layered leather over a soft backing and examine the damage beneath. The sample is ruined. |
| `wool_tease` | Fibre testing | Wool | — | — | 4 | preserve | — | `wool.clings` | Draw out and twist a few fibres to compare them with plant fibre. |
| `wool_press` | Insulation testing | Wool | — | — | 4 | preserve | — | `wool.warm` | Compress the wool, hold it against the skin and observe how it responds. |

#### 1.5.7 Artifact experiments (13 artifact samples)

| ID | Name | Sample | Instruments | Requires | Sec | Outcome | Into / byproducts | Reveals | Description |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `furvest_examine` | Garment examination | OldFurVest | — | — | 6 | preserve | — | `concept.clothing` | Study the cut, thickness and wear of the old chestpiece. |
| `furvest_stress` | Seam testing | OldFurVest | — | — | 5 | damage | into `TornFurVest` | `technique.stitching` | Strain a seam to learn how the pieces were joined. The garment will tear. |
| `tornvest_examine` | Remnant examination | TornFurVest | — | — | 6 | preserve | — | `concept.clothing` | Reconstruct the garment's original form from what remains. |
| `tornvest_unpick` | Garment disassembly | TornFurVest | FlintKnife, BoneKnife | — | 6 | destroy | HideOffcut ×2, Cord ×1 | `technique.stitching` | Cut the old thread and separate the pieces to see how they fitted together. The garment is taken apart. |
| `hidescrap_examine` | Seam examination | HideScrap | — | — | 4 | preserve | — | `technique.stitching` | Follow the path of the thread along the surviving seam. |
| `oldaxe_examine` | Handle examination | OldHaftedAxe | — | — | 6 | preserve | — | `technique.hafting` | Study how the stone head is held by its handle. |
| `oldaxe_strip` | Tool disassembly | OldHaftedAxe | FlintKnife, BoneKnife | — | 6 | destroy | Stick ×1, Flint ×1, Cord ×1 | `technique.hafting`, `flint.edge` | Cut the lashing and separate the parts to examine each one. The tool is taken apart. |
| `lashedhead_examine` | Binding examination | LashedHead | — | — | 5 | preserve | — | `technique.hafting` | Study the lashing and the stub of wood that still grips the stone. |
| `oldbow_examine` | Stave examination | WeatheredBow | — | — | 6 | preserve | — | `concept.archery` | Examine the shape of the stave and flex it carefully to understand its purpose. |
| `oldbow_strip` | Stave disassembly | WeatheredBow | FlintKnife, BoneKnife | — | 5 | destroy | Cord ×1, Stick ×1 | `concept.archery`, `stick.tension` | Cut away the string and observe how the stave responds. The object is taken apart. |
| `shaft_examine` | Shaft examination | ArrowShaft | — | — | 4 | preserve | — | `concept.archery` | Consider the shaft's weight, balance and feathers to work out how it was used. |
| `shaft_unbind` | Shaft disassembly | ArrowShaft | FlintKnife, BoneKnife | — | 5 | destroy | Stick ×1, Flint ×1 | `technique.hafting` | Cut the binding to see how the point was fixed to the wood. The shaft is taken apart. |
| `barb_examine` | Point examination | BarbedPoint | — | — | 4 | preserve | — | `concept.barbs` | Study the shape of the carved point and the purpose behind it. |
| `barb_strip` | Point disassembly | BarbedPoint | FlintKnife, BoneKnife | — | 5 | destroy | Bone ×1, Cord ×1 | `concept.barbs`, `technique.hafting` | Cut the point free of its broken shaft to see how it was seated. The object is taken apart. |
| `joint_examine` | Joint examination | LashedJoint | — | — | 5 | preserve | — | `technique.joinery`, `concept.shelter` | Study how the two timbers meet and what they may have supported. |
| `joint_unbind` | Joint disassembly | LashedJoint | FlintKnife, BoneKnife | — | 5 | destroy | Stick ×2, Cord ×1 | `technique.joinery`, `wood.stiff` | Cut the lashing to examine the hidden faces of the joint and the wear on the timbers. The joint is taken apart. |
| `wattle_examine` | Panel examination | WattleFragment | — | — | 5 | preserve | — | `technique.weaving`, `concept.shelter` | Trace the rods through the panel and consider where it once stood. |
| `wattle_pull` | Panel disassembly | WattleFragment | — | — | 5 | destroy | Stick ×3 | `technique.weaving`, `stick.springs` | Draw the rods out one by one to learn how the panel was made. The panel is taken apart. |
| `thatchsection_examine` | Roof examination | ThatchSection | — | — | 5 | preserve | — | `technique.thatching`, `concept.shelter` | Study how the bundles are arranged and fixed to their pole. |
| `thatchsection_wet` | Weathering analysis | ThatchSection | — | — | 4 | preserve | — | `thatch.sheds` | Pour water over the section and compare its path with the old stains. |
| `palisade_examine` | Stake examination | PalisadeFragment | — | — | 5 | preserve | — | `concept.barriers` | Study the shape and spacing of the stakes and what they were meant to withstand. |
| `palisade_unbind` | Barrier disassembly | PalisadeFragment | FlintKnife, BoneKnife | — | 5 | destroy | Wood ×1, Cord ×1 | `concept.barriers`, `technique.joinery` | Cut the bindings to see how each stake was held to the rail. The fragment is taken apart. |
| `boxjoint_examine` | Corner examination | BoxJoint | — | — | 5 | preserve | — | `technique.joinery`, `concept.storage` | Study how the boards meet and what the corner once belonged to. |
| `boxjoint_split` | Structural disassembly | BoxJoint | WoodHammer, StoneMaul | — | 5 | destroy | Wood ×1 | `technique.joinery`, `wood.grain` | Knock the boards from their post to examine how they were made and fixed. The corner is taken apart. |

Artifact rule: an artifact can be studied once even by someone who already knows everything it shows (`ResearchRules.Done`: `studied` list). Artifacts are not consumed by `preserve` experiments.

Two experiments reveal discoveries that no other path gives, so **artifacts are the only non-material route** to them when a player does not already have the discovery: `concept.archery` via `oldbow_examine`, `shaft_examine`, `stick_launch` (non-artifact); `technique.hafting` via `flint_haft` (non-artifact) or artifacts. (Full route analysis: §4.4.)

### 1.6 Engrams (all 46)

Columns: ID · name · icon · known · `requires` (discoveries) · `after` (earlier engrams) · `reveal` · legacy · unlocks (recipes and buildings that name it) · description.

Note: every engram has `age` defaulting to 1 (no engram sets `age`), so all 46 are Stone Age.

| ID | Name | Known | Requires | After | Reveal | Unlocks (recipes / buildings) | Description |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `research_table` | Research table | Yes | `concept.hand_tools`, `technique.binding` | — | — | Building: Research table | A low table to study materials and old finds with simple instruments. |
| `cord` | Cord | Yes | `fiber.twists`, `technique.cordage` | — | — | Recipe: Cord | Twisted plant fibre. |
| `club` | Club | Yes | `concept.hand_tools` | — | — | Recipe: Club | A heavy length of wood. |
| `bandage` | Bandage | Yes | `technique.binding` | — | — | Recipe: Bandage | Fibre wound to stop bleeding. |
| `wooden_hammer` | Wooden hammer | Yes | `concept.hand_tools`, `technique.binding` | — | — | Recipe: Wooden hammer | Builds structures and, at the research table, strikes samples. |
| `measuring_cord` | Measuring cord | Yes | `concept.hand_tools`, `technique.cordage` | — | — | Recipe: Measuring cord | Measures timber and, at the research table, how far samples bend. |
| `headband` | Headband | Yes | `technique.binding` | — | — | Recipe: Headband | Fibre and cord tied about the brow. |
| `hand_wraps` | Hand wraps | Yes | `technique.binding` | — | — | Recipe: Hand wraps | Wound cord for the hands. |
| `campfire` | Campfire | Yes | `concept.fire`, `technique.firestarting`, `wood.burns` | — | — | Building: Campfire | A ring of stones and a fire. |
| `spit_roasting` | Cooking spit | Yes | `concept.food`, `technique.cooking`, `meat.chars` | — | — | Building: Cooking spit (Tier 1) and Cooking spit (Tier 2) | Forked sticks that hold meat above the flames. |
| `bedding` | Bed | Yes | `concept.basic_shelter` | — | — | Building: Straw bed | Somewhere dry to sleep. |
| `lean_to` | Lean-to | Yes | `concept.basic_shelter`, `technique.binding` | — | — | Building: Lean-to shelter | Branches propped against a pole: a temporary shelter. |
| `fencing` | Fencing | Yes | `concept.basic_barriers`, `technique.binding` | — | — | Building: Fence, Gate | Posts and rails, and a gate. |
| `flint_knife` | Flint knife | No | `technique.cutting`, `flint.fracture`, `technique.knapping` | — | — | Recipe: Flint knife | A knapped flint blade with a bound grip. The first proper cutting tool. |
| `hand_axe` | Hand axe | No | `flint.fracture`, `technique.knapping` | — | — | Recipe: Hand axe | Knap a flint core into a heavy, sharp-edged tool held in the fist. |
| `spear` | Spear | No | `technique.knapping`, `technique.hafting` | — | — | Recipe: Spear | A flint point on a long shaft. |
| `workbench` | Primitive workbench | No | `wood.grain` | — | — | Building: Primitive workbench (crafting_station) | Split timber made into a steady work surface with a rack for tools. |
| `stone_axe` | Stone axe | No | `technique.hafting`, `technique.knapping`, `wood.stiff` | — | `technique.hafting` | Recipe: Stone axe | A flint head hafted in wood. Fells trees in half the swings. |
| `stone_maul` | Stone maul | No | `technique.hafting`, `stone.heavy` | — | — | Recipe: Stone maul | A heavy stone lashed to a handle. |
| `spiked_club` | Spiked club | No | `technique.hafting`, `flint.edge` | `club` | `technique.hafting` | Recipe: Spiked club | Flint teeth set into a club. |
| `shears` | Shears | No | `technique.hafting`, `flint.edge`, `stick.springs` | — | `technique.hafting`, `flint.edge` | Recipe: Shears | Two flint blades on a sprung bow, for fleece. |
| `bone_knife` | Bone knife | No | `bone.splits` | — | — | Recipe: Bone knife | A split bone blade bound to a handle. |
| `jawbone_club` | Jawbone club | No | `bone.hard`, `technique.hafting` | — | `bone.hard` | Recipe: Jawbone club | A toothed jaw on a haft. |
| `antler_pick` | Antler pick | No | `bone.point`, `technique.boneworking`, `technique.hafting` | — | `bone.point` | Recipe: Antler pick | A long ground tine driven point first. |
| `butchery` | Butchery | No | `flint.edge` | — | — | Building: Butchering table, Skinning frame | A skinning frame and a butchering table: hang a carcass, skin it and joint it. |
| `bow` | Bow | No | `concept.archery`, `stick.limit`, `stick.tension` | — | `concept.archery` | Recipe: Bow | A shaped stave and a string. |
| `arrows` | Arrows | No | `concept.archery`, `technique.hafting`, `flint.edge` | `bow` | `concept.archery` | Recipe: Arrows | Flint-tipped shafts for the bow. |
| `harpoon` | Harpoon | No | `concept.barbs`, `technique.boneworking`, `technique.hafting` | — | `concept.barbs` | Recipe: Harpoon | A barbed point on a shaft. |
| `storage_chest` | Storage chest | No | `concept.storage`, `technique.joinery`, `wood.grain` | — | `concept.storage` | Building: Storage chest | Split boards lashed between four posts under a hinged lid: fifteen places to keep things out of the weather. |
| `hide_curing` | Drying rack | No | `pelt.dries`, `technique.drying` | — | — | Building: Drying rack | A frame to dry pelts and thin strips of meat in the wind. |
| `storage_rack` | Storage rack | No | `concept.carrying`, `technique.joinery` | — | — | Building: Storage rack | Shelves on four posts to lay logs and carcasses on, off the damp ground. |
| `dress_hide` | Dressed hide | No | `driedpelt.scrapes`, `technique.hideworking` | `hide_curing` | — | Recipe: Dress hide | Scrape and work a dried pelt into leather at the workbench. |
| `loincloth` | Loincloth | No | `technique.binding`, `technique.hideworking` | — | — | Recipe: Loincloth | A strip of hide tied at the waist. |
| `hide_shirt` | Hide shirt | No | `concept.clothing`, `technique.stitching`, `leather.tough` | — | `concept.clothing` | Recipe: Hide shirt (output `HideVest`) | Hide armour for the chest and shoulders. |
| `hide_dress` | Hide dress | No | `concept.clothing`, `technique.stitching`, `leather.tough` | — | `concept.clothing` | Recipe: Hide dress | A hide wrap slung over one shoulder. |
| `leggings` | Leggings | No | `concept.clothing`, `technique.stitching`, `leather.tough` | — | `concept.clothing` | Recipe: Leggings | Close hide from waist to ankle. |
| `hide_boots` | Hide boots | No | `concept.clothing`, `technique.stitching`, `leather.tough` | — | `concept.clothing` | Recipe: Hide boots | Hide wrapped up the shin. |
| `wool_tunic` | Wool tunic | No | `concept.clothing`, `technique.stitching`, `technique.weaving`, `wool.warm` | — | `concept.clothing`, `wool.warm` | Recipe: Wool tunic | Woven wool for the chest and shoulders. It softens clubs better than hide does; a blade goes through it more easily. |
| `spin_wool` | Spun wool | No | `technique.cordage`, `wool.clings` | — | — | Recipe: Spun wool (Wool → Cord ×2) | Spin wool into strong cord. |
| `timber_framing` | Timber framing | No | `technique.joinery`, `wood.stiff` | — | — | Building: Support post, Support beam, Puncheon floor, Log foundation | Log foundations, posts, beams and floors. |
| `stairs` | Stairs | No | `technique.joinery`, `wood.stiff` | `timber_framing` | — | Building: Stairs, Log steps | Logs laid as steps between floors or up a slope. |
| `wattle_walls` | Wattle walls | No | `concept.shelter`, `technique.weaving`, `stick.springs` | — | `concept.shelter` | Building: Wattle wall, Half wall | Woven panels set in a frame: full walls and half walls. |
| `doorways` | Doorways | No | `concept.shelter`, `technique.weaving`, `technique.joinery` | — | `concept.shelter` | Building: Doorway, Door | A framed opening in a wattle wall and a door to hang in it. |
| `windows` | Windows | No | `concept.shelter`, `technique.weaving`, `technique.joinery` | `wattle_walls` | `concept.shelter` | Building: Window frame | A framed opening left in a wattle wall. |
| `roofing` | Roofing | No | `concept.shelter`, `technique.thatching`, `technique.joinery` | — | `concept.shelter` | Building: Sloped roof, Flat roof, Roof corner, Gable | Thatch laid in courses on a pitched frame. |
| `palisade` | Palisade | No | `concept.barriers`, `wood.grain`, `wood.stiff` | — | `concept.barriers` | Building: Palisade, Palisade gate | Sharpened logs driven into the ground side by side: a defensive wall, and a gate to match. |

Legacy engram ids (for save migration, all in `Research.cs` `Upgrade`): `flint_knife`←`flint_flakes`,`knapping`; `hand_axe`←`knapping`; `spear`←`knapping`; `workbench`←`workbench`; `stone_axe`/`stone_maul`/`spiked_club`/`shears`←`hafting`; `bone_knife`/`jawbone_club`/`antler_pick`←`bone_carving`; `butchery`←`butchery`; `bow`/`arrows`←`archery`; `harpoon`←`barbed_points`; `hide_curing`←`hide_curing`; `dress_hide`/`loincloth`/`hide_shirt`/`hide_dress`/`leggings`/`hide_boots`←`leatherworking`; `spin_wool`←`spinning`; `timber_framing`/`stairs`←`timber_framing`; `wattle_walls`/`doorways`/`windows`←`wattle_walls`; `roofing`←`roofing`.

### 1.7 Salvage and wreckers

Broken strange structures leave a **fragment** (an artifact item) when broken up (`KnowledgeCatalog.FragmentOf`):

| Fragment (artifact item) | Buildings it comes from |
| --- | --- |
| `WattleFragment` | `wall`, `half_wall`, `doorway`, `door`, `window_frame` |
| `LashedJoint` | `foundation`, `floor`, `post`, `beam`, `stairs`, `log_steps`, `lean_to`, `skinning_frame`, `butchering_table`, `drying_rack`, `crafting_station`, `research_table` |
| `ThatchSection` | `roof_slope`, `roof_flat`, `roof_corner` |
| `PalisadeFragment` | `palisade`, `palisade_gate`, `fence`, `gate` |
| `BoxJoint` | `storage_chest`, `storage_rack` |

Wreckers (damage per blow to a structure's health): `StoneMaul` 40, `StoneAxe` 30, `AntlerPick` 24, `SpikedClub` 18, `JawboneClub` 18, `WoodHammer` 15, `Club` 14, `HandAxe` 12. (Not listed: `Spear`, `BoneKnife`, `Harpoon`, `Bow`, `FlintKnife`, `Shears`, etc. — they cannot break structures.)

`Validate()` logs an error for any salvage naming an unknown building. Not verified at runtime in this audit.

### 1.8 Artifacts (the 13 finds)

Artifacts are `Items` whose `kind` begins with `Artifact` (`KnowledgeCatalog.Artifact`). Each has a prefab in `Assets/Primal/Prefabs/Artifacts/` with a `Landmark` (type `Artifact`, never regrows) and a `LandmarkArtifact` (item). `PrimalAbandoned.cs` (Editor) creates these prefabs. **The shipped `Game.unity` and `MainMenu.unity` contain zero placed `LandmarkArtifact` or `AbandonedStructure` components** (script GUID search). At runtime, `Landmarks.cs` only picks up artifacts already present; no runtime spawning code was found. Artifact-based paths are therefore available only in worlds where a designer has placed them.

| Item (`ItemId`) | In-game name | Kind | Prefab name | Where found | Studied by experiment(s) | Reveals |
| --- | --- | --- | --- | --- | --- | --- |
| `OldFurVest` | Old fur chestpiece | Artifact · intact | Old fur chestpiece | Placed | `furvest_examine`, `furvest_stress` | `concept.clothing`; `technique.stitching`; transforms to `TornFurVest` |
| `TornFurVest` | Torn fur chestpiece | Artifact · damaged | Torn fur chestpiece | Placed; or from `furvest_stress` | `tornvest_examine`, `tornvest_unpick` | `concept.clothing`; `technique.stitching` |
| `HideScrap` | Stitched hide scrap | Artifact · incomplete | Stitched hide scrap | Placed | `hidescrap_examine` | `technique.stitching` |
| `OldHaftedAxe` | Broken hafted axe | Artifact · damaged | Broken hafted axe | Placed | `oldaxe_examine`, `oldaxe_strip` | `technique.hafting`, `flint.edge` |
| `LashedHead` | Lashed flint head | Artifact · incomplete | Lashed flint head | Placed | `lashedhead_examine` | `technique.hafting` |
| `WeatheredBow` | Cracked bow stave | Artifact · damaged | Cracked bow stave | Placed | `oldbow_examine`, `oldbow_strip` | `concept.archery`, `stick.tension` |
| `ArrowShaft` | Broken arrow | Artifact · incomplete | Broken arrow | Placed | `shaft_examine`, `shaft_unbind` | `concept.archery`, `technique.hafting` |
| `BarbedPoint` | Barbed harpoon head | Artifact · incomplete | Barbed harpoon head | Placed | `barb_examine`, `barb_strip` | `concept.barbs`, `technique.hafting` |
| `LashedJoint` | Lashed timber joint | Artifact · incomplete | Lashed timber joint | Placed; or salvage from 12 building types | `joint_examine`, `joint_unbind` | `technique.joinery`, `concept.shelter`, `wood.stiff` |
| `WattleFragment` | Wattle panel fragment | Artifact · damaged | Wattle panel fragment | Placed; or salvage | `wattle_examine`, `wattle_pull` | `technique.weaving`, `concept.shelter`, `stick.springs` |
| `ThatchSection` | Bound thatch section | Artifact · damaged | Bound thatch section | Placed; or salvage | `thatchsection_examine`, `thatchsection_wet` | `technique.thatching`, `concept.shelter`, `thatch.sheds` |
| `PalisadeFragment` | Palisade fragment | Artifact · damaged | Palisade fragment | Placed; or salvage | `palisade_examine`, `palisade_unbind` | `concept.barriers`, `technique.joinery` |
| `BoxJoint` | Wooden box corner | Artifact · damaged | Wooden box corner | Placed; or salvage | `boxjoint_examine`, `boxjoint_split` | `technique.joinery`, `concept.storage`, `wood.grain` |

Note: `HideScrap`'s prefab filename is "Stitched hide scrap"; the artifact prefabs are "Find" in some cases (the generator names the mesh child `Find`).

### 1.9 Progression, persistence and multiplayer

**Per-player state (`KnowledgeState`, `Research.cs`).** Four lists:
- `discovered`: discoveries made (known-to-everyone ones are not listed).
- `learned`: engrams learned (known-to-everyone not listed).
- `studied`: artifact item names already studied.
- `known`: legacy only (before save version 4). Read once on upgrade, then cleared.

`Age` is the highest age whose opening engrams (`TechnologyAge.requires`) are known. **Because `AgeI.json` defines no `requires` for ages 2–5, `Age` is always 1.**

**Learning and teaching.**
- `PlayerKnowledge.LearnRefusal` checks: engram exists; not already known; age not above current age; missing discoveries/engrams; creative mode bypasses.
- `PlayerKnowledge.TeachReach = 6` m. A survivor who knows an engram can teach nearby survivors (`SharedWorld.ShareLesson`). A teacher never stands in for missing prerequisites; the taught survivor must already have everything the lesson builds on. Outcome messages: "taught you …" or "explained …, but you lack what it builds on".
- Console (`KnowledgeState.Command`): `all`, `reset`, or one engram/discovery by id or name. Host console `research <slot> <word>` changes a guest's record.

**Experiments.**
- Local play: `PlayerResearch.Begin` reserves the sample/instrument slots (`CraftReservation`), counts down `seconds`, then `Workbench.Commit`, `Effects` (hit or stone sound), `knowledge.Study(e)`.
- Keep the table within reach (`ResearchTable.InReach`, `PlayerBuilder.InteractReach`). Moving away or changing the table cancels with a notice.

**Save and persistence.**
- Owner's knowledge in `SaveData.knowledge`; each guest's in their `Survivor.knowledge` (`SaveSystem.cs`).
- `SaveData.Upgrade()` migrates by version (`SaveSystem.cs`): below v3 keeps old knowledge as `Through(1)`; v3–v4 carry techniques and engrams over (`CarryKnowledgeOver`); v5 revises renamed or removed ids (`ReviseKnowledge`); below v6 trades flint flakes for flints and rearranges research-table and workbench slots (`TradeFlakes`, `RearrangeStations`).

**Multiplayer (host-authoritative).**
- The **host** owns every survivor's knowledge record and every research table. Guests send requests; the host judges and replies.
- Message ids (`NetworkLobbyService.cs`): `Teach` 45, `Taught` 46 (no longer sent), `Experiment` 47, `ExperimentResult` 48, `ExperimentCancel` 49, `Learn` 50, `KnowledgeSync` 51; crafting uses `Craft` 40, `CraftResult` 41, `CraftCancel` 42, `BenchMove` 43.
- `KnowledgeSync` sends the guest's whole knowledge record as JSON plus an optional line for the guest's screen, whenever it changes.
- Host runs guest experiments in `SharedWorld.TickExperiments`; the result, sample leftovers and byproducts are sent back with `ExperimentResult`.
- A guest accepts experiment results only from the host, which is `party[0]` (`SharedWorld.cs` line 651).
- Note: the in-code comment says the host "decides when a guest's experiment ends" (`PlayerResearch.Update`).

### 1.10 Findings UI

`FindingsPanel.cs`, `FindingIcons.cs` and `ResearchPanel.cs` show discoveries with icons from `Assets/Primal/Resources/Findings` (60 PNGs). Every discovery and concept has an icon: `material.png` and `technique.png` and `concept.png`, `artifact.png`, plus per-id icons (`technique_*.png`, `concept_*.png`). No discovery lacks an icon.

---

## 2. Complete item catalogue

### 2.1 Definition

`ItemId` (enum, `Inventory.cs`, saved as numbers: append only) has 63 values (`None` = 0, then 1–62). `Items.Get(id)` returns an `Info` (name, kind, about, maxStack, tint, wear). `Items.CraftDurability`, `Anatomy.EdgeLife`, `Anatomy.Brittleness`, `WeaponProperties.For`, `Anatomy.MaterialOf` (armour), and `Inventory.Accepts`/`SlotWear` are the per-item stat tables.

Slots: hotbar 6 (`HotbarSize`), pack 25 (`PackSize`), equipment 8 (`EquipSize`, one per `Wear`: `Head`, `Torso`, `Hands`, `Legs`, `Feet`, `Waist`, `Back`, `Neck`). `Inventory.Size` = 39.

### 2.2 Complete table

Columns: # · `ItemId` · in-game name · kind · max stack · wear slot · craft durability · edge life (sharpness wear) · how it is obtained · what it is used for (from catalogues and code) · status.

Durability = `Items.CraftDurability` (0 = never wears). Edge life = `Anatomy.EdgeLife`. "Recipe" entries are in §3.

| # | `ItemId` | In-game name | Kind | Max | Wear | Dur. | Edge | Obtained | Used for | Status |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | `Wood` | Wood | Material | 30 | — | 0 | — | Felled trees (Timber), split logs, `wood_split` byproduct | Recipes: Club ×2, Stone maul ×2, Jawbone club ×1, Wooden hammer ×1, Bow ×1. Experiment sample (9). Building parts. | Implemented |
| 2 | `Stick` | Stick | Material | 40 | — | 0 | — | Bushes (20% of yield), loose sticks, Timber branches, experiment byproducts | Recipes: Stone axe ×2, Spear ×3, Bone knife ×1, Shears ×2, Antler pick ×2, Wooden hammer ×1, Measuring cord ×1, Harpoon ×3, Bow ×1, Arrows ×2. Experiment samples (5). Buildings. | Implemented |
| 3 | `Stone` | Stone | Material | 30 | — | 0 | — | Boulders (Stone), loose stone pieces, axe blows on boulders | Recipes: Stone axe ×2, Stone maul ×4. Buildings: campfire ×6, primitive workbench ×3. No research sample. | Implemented |
| 4 | `Flint` | Flint | Material | 30 | — | 0 | — | Flint nodes (scatter), loose flint, boulder knock-outs with axes | Recipes: Stone axe ×1, Spear ×1, Shears ×1, Spiked club ×2, Hand axe ×1, Flint knife ×1, Harpoon ×1, Arrows ×1. Experiment samples (4). | Implemented |
| 5 | `Fiber` | Fiber | Material | 50 | — | 0 | — | Bushes (80% of yield), Cattail and Sedge (scatter) | Recipes: Cord ×3, Bandage ×3, Flint knife ×2, Arrows ×1, Loincloth ×3, Hide dress ×5, Headband ×2, Hide shirt ×4, Hand wraps ×4, Leggings ×6, Hide boots ×3. | Implemented |
| 6 | `Berries` | Berries | Food | 20 | — | 0 | — | Berry bushes (ResourceField, Berries source) | Eaten (food). Not used in any recipe or experiment. | Implemented |
| 7 | `Thatch` | Thatch | Material | 50 | — | 0 | — | Reeds (scatter); loose bundles from Timber/structure code | Recipe: Club ×4. Experiment samples (2). Roofs, lean-to, campfire fuel. | Implemented |
| 8 | `Cord` | Cord | Material | 20 | — | 0 | — | Recipe `cord` (Fiber ×3); recipe `spin_wool` (Wool → Cord ×2); byproducts of `tornvest_unpick`, `oldbow_strip`, `oldaxe_strip`, `barb_strip`, `joint_unbind`, `palisade_unbind` | Recipes: Stone axe ×2, Spear ×1, Bone knife ×1, Shears ×2, Stone maul ×2, Spiked club ×1, Bandage ×1, Jawbone club ×1, Antler pick ×2, Hand axe ×1, Flint knife ×1, Wooden hammer ×1, Measuring cord ×2, Harpoon ×2, Bow ×3, Loincloth ×1, Hide dress ×2, Headband ×1, Hide shirt ×2, Hand wraps ×1, Leggings ×2, Hide boots ×2, Wool tunic ×2. Buildings: lots. | Implemented |
| 9 | `StoneAxe` | Stone axe | Tool | 1 | — | 120 | 40 | Recipe `stone_axe` (workbench) | Instrument (shaping). Chops trees. Splits logs (shaping/split prompt needs a stone axe). Wrecker 30. | Implemented |
| 10 | `Spear` | Spear | Weapon | 1 | — | 80 | 30 | Recipe `spear` | Weapon: two-handed thrust (`WeaponProperties` mass 1.4 kg, balance .45, resistance 55). Sharp (butchery). Wildlife Spear wounds. | Implemented |
| 11 | `Club` | Club | Weapon | 1 | — | 150 | — | Recipe `club` | Weapon: side swing (mass 2.2 kg). Recipe input for Spiked club. Wrecker 14. | Implemented |
| 12 | `BoneKnife` | Bone knife | Weapon (knife) | 1 | — | 40 | 30 | Recipe `bone_knife` | Instrument (cutting). Tool for Loincloth, Hide dress, Hide shirt, Leggings, Hide boots, Wool tunic, Dress hide, Stick weave, Thatch tie, Driedpelt scrape, and artifact disassembly. Weapon (light and fast, mass .25 kg). | Implemented |
| 13 | `StoneMaul` | Stone maul | Weapon | 1 | — | 200 | — | Recipe `stone_maul` (workbench) | Instrument (percussion). Weapon: slow two-handed overhead (5.5 kg). Wrecker 40. | Implemented |
| 14 | `SpikedClub` | Spiked club | Weapon | 1 | — | 100 | 40 | Recipe `spiked_club` (workbench; uses Club) | Weapon (2.8 kg). Wrecker 18. | Implemented |
| 15 | `Bandage` | Bandage | Treatment | 10 | — | 0 | — | Recipe `bandage` | Applied to a bleeding body part; soaks blood; dirt accumulates; right-click removes. Does not restore health. | Implemented |
| 16 | `Loincloth` | Loincloth | Clothing | 1 | Legs | 60 | — | Recipe `loincloth` (workbench) | Worn on legs (Wear.Legs). Leather armour. | Implemented |
| 17 | `HideDress` | Hide dress | Clothing | 1 | Torso | 90 | — | Recipe `hide_dress` (workbench) | Worn on torso. Leather armour. | Implemented |
| 18 | `Headband` | Headband | Clothing | 1 | Head | 40 | — | Recipe `headband` | Worn on head. Fibre armour (cranium). | Implemented |
| 19 | `HideVest` | Hide shirt | Clothing | 1 | Torso | 120 | — | Recipe `hide_shirt` (workbench) | Torso and upper arm. Leather armour. | Implemented |
| 20 | `HandWraps` | Hand wraps | Clothing | 1 | Hands | 50 | — | Recipe `hand_wraps` | Hands. Fibre armour. | Implemented |
| 21 | `Leggings` | Leggings | Clothing | 1 | Legs | 100 | — | Recipe `leggings` (workbench) | Legs: pelvis, thigh, shin. Leather armour. | Implemented |
| 22 | `HideBoots` | Hide boots | Clothing | 1 | Feet | 80 | — | Recipe `hide_boots` (workbench) | Feet and shin. Leather armour. | Implemented |
| 23 | `RawMeat` | Meat | Food | 1 | — | 0 | — | Carcass butchery (cuts, organs, chunks), wildlife yields (Chicken 1, Rabbit 2, Sheep 4, Ram 4, Wolf 5) | Cooked over fire (spit, campfire). Dried via drying rack (recipe `dry_meat`, fresh-cut only). Eaten. Undercooked meat risks sickness (`PlayerSurvival.IllnessRisk`). | Implemented |
| 24 | `JawboneClub` | Jawbone club | Weapon | 1 | — | 90 | 40 | Recipe `jawbone_club` (workbench) | Weapon (1.5 kg). Wrecker 18. | Implemented |
| 25 | `AntlerPick` | Antler pick | Weapon | 1 | — | 120 | 50 | Recipe `antler_pick` (workbench) | Weapon (.85 kg). Wrecker 24. | Implemented |
| 26 | `HandAxe` | Hand axe | Tool/weapon | 1 | — | 40 | 25 | Recipe `hand_axe` | Instrument (shaping). Chops trees and breaks boulders; Wrecker 12. Input to Stone axe recipe as tool (wear 1). | Implemented |
| 27 | `Harpoon` | Harpoon | Weapon | 1 | — | 80 | 30 | Recipe `harpoon` (workbench) | Weapon (1.7 kg). | Implemented |
| 28 | `Bow` | Bow | Weapon | 1 | — | 0 | — | Recipe `bow` (workbench) | Fires `Arrow` items (`ArrowShot.cs`); WeaponProperties mass .8 kg. | Implemented |
| 29 | `Arrow` | Arrow | Ammunition | 30 | — | 0 | — | Recipe `arrows` (yields 5) | Shot from Bow. Mass .065 kg. | Implemented |
| 30 | `WoodHammer` | Wooden hammer | Tool | 1 | — | 40 | — | Recipe `wooden_hammer` | Instrument (percussion). Builds (hammer for building parts). Wrecker 15. Weapon mass .9 kg. | Implemented |
| 31 | `Log` | Log | Material | 4 | — | 0 | — | Felled trees (Timber) | Carried in both hands (outside the pack). Storage racks. Building parts (beam, floor, foundation, post, roof, stairs, palisade). Cannot run while carried. | Implemented |
| 32 | `MeasuringCord` | Measuring cord | Tool | 1 | — | 0 | — | Recipe `measuring_cord` | Instrument (measuring, no wear). Measures timber and sample bend. | Implemented |
| 33 | `Carcass` | Carcass | Food (animal) | 1 | — | 0 | — | Animal death (`AnimalSpecies.carcass`) | Hung on a skinning frame, skinned, plucked (birds), butchered; carried over shoulder if `hauled`. Can be cooked whole if `edibleWhole`. | Implemented |
| 34 | `Pelt` | Pelt | Material (food data) | 1 | — | 0 | — | Skinning a carcass (Rabbit, Sheep, Ram, Wolf; Chicken not) | Dried (drying rack, recipe `dry_pelt`) or sampled (`pelt_stretch`). | Implemented |
| 35 | `Bone` | Bone | Material | 20 | — | 0 | — | Carcass parts (bones count, Food.cs) | Recipes: Bone knife ×1, Jawbone club ×2, Antler pick ×2, Harpoon ×1. Samples (4). | Implemented |
| 36 | `AnimalFat` | Animal fat | Material | 20 | — | 0 | — | Carcass parts (`animalFat`) | None found. | Unused |
| 37 | `SeveredLimb` | Severed limb | Remains | 1 | — | 0 | — | Injuries (`CharacterInjuries.cs`) | Put down or cooked over a fire (`Food.cs` limb config). | Implemented |
| 38 | `FlintFlake` | (retired) | — | 30 | — | — | — | Retired at save version 6 (became `Flint`) | `Items.Known` excludes it. | Unused (retired) |
| 39 | `DriedMeat` | Dried meat | Food | 1 | — | 0 | — | Recipe `dry_meat` (drying rack; copies food of RawMeat) | Eaten. | Implemented |
| 40 | `DriedPelt` | Dried pelt | Material | 5 | — | 0 | — | Recipe `dry_pelt` (drying rack) | Recipe `dress_hide` input; sample of `driedpelt_scrape`. | Implemented |
| 41 | `Leather` | Leather | Material | 20 | — | 0 | — | Recipe `dress_hide` (Leather ×2 + HideOffcut ×1); `driedpelt_scrape` transform | Recipes: Hide dress ×3, Hide shirt ×3, Leggings ×3, Hide boots ×2. Samples (`leather_cut`, `leather_impact`). | Implemented |
| 42 | `HideOffcut` | Hide offcut | Material | 20 | — | 0 | — | Recipe `dress_hide` byproduct; experiment byproducts | Recipe: Loincloth ×1. Samples: `offcut_lace`. | Implemented |
| 43 | `Mushroom` | Mushroom | Material | 20 | — | 0 | — | Mushrooms (WorldScatter) | None found (no recipe, sample or food use). | Unused |
| 44 | `Wildflower` | Wildflower | Material | 20 | — | 0 | — | Flowers (WorldScatter) | None found. | Unused |
| 45 | `Feather` | Feather | Material | 50 | — | 0 | — | Plucking a chicken (6 feathers) | None found (no recipe). | Unused |
| 46 | `Shears` | Shears | Tool | 1 | — | 30 | — | Recipe `shears` (workbench) | Shearing sheep/ram (PlayerButcher.Shear). Shorn wool. | Implemented |
| 47 | `Wool` | Wool | Material | 30 | — | 0 | — | Shearing (Sheep, Ram; grows), skinning an unshorn fleece | Recipes: Spun wool ×1 (→ Cord ×2), Wool tunic ×8. Samples (`wool_tease`, `wool_press`). Tint from the sheep's own colour. | Implemented |
| 48 | `OldFurVest` | Old fur chestpiece | Artifact · intact | 1 | — | 0 | — | Placed artifact prefab | Study (`furvest_examine`, `furvest_stress`). | Implemented (placement pending) |
| 49 | `TornFurVest` | Torn fur chestpiece | Artifact · damaged | 1 | — | 0 | — | `furvest_stress` (into) or placed | Study. Disassembly yields HideOffcut ×2 + Cord ×1. | Implemented (placement pending) |
| 50 | `HideScrap` | Stitched hide scrap | Artifact · incomplete | 1 | — | 0 | — | Placed | Study. | Implemented (placement pending) |
| 51 | `OldHaftedAxe` | Broken hafted axe | Artifact · damaged | 1 | — | 0 | — | Placed | Study; disassembly yields Stick, Flint, Cord. | Implemented (placement pending) |
| 52 | `LashedHead` | Lashed flint head | Artifact · incomplete | 1 | — | 0 | — | Placed | Study. | Implemented (placement pending) |
| 53 | `WeatheredBow` | Cracked bow stave | Artifact · damaged | 1 | — | 0 | — | Placed | Study; disassembly yields Cord, Stick. | Implemented (placement pending) |
| 54 | `ArrowShaft` | Broken arrow | Artifact · incomplete | 1 | — | 0 | — | Placed | Study; disassembly yields Stick, Flint. | Implemented (placement pending) |
| 55 | `BarbedPoint` | Barbed harpoon head | Artifact · incomplete | 1 | — | 0 | — | Placed | Study; disassembly yields Bone, Cord. | Implemented (placement pending) |
| 56 | `LashedJoint` | Lashed timber joint | Artifact · incomplete | 1 | — | 0 | — | Placed; salvage | Study; disassembly yields Stick ×2, Cord. | Implemented (placement pending) |
| 57 | `WattleFragment` | Wattle panel fragment | Artifact · damaged | 1 | — | 0 | — | Placed; salvage | Study; pull yields Stick ×3. | Implemented (placement pending) |
| 58 | `ThatchSection` | Bound thatch section | Artifact · damaged | 1 | — | 0 | — | Placed; salvage | Study. | Implemented (placement pending) |
| 59 | `PalisadeFragment` | Palisade fragment | Artifact · damaged | 1 | — | 0 | — | Placed; salvage | Study; disassembly yields Wood, Cord. | Implemented (placement pending) |
| 60 | `BoxJoint` | Wooden box corner | Artifact · damaged | 1 | — | 0 | — | Placed; salvage | Study; split yields Wood. | Implemented (placement pending) |
| 61 | `WoolTunic` | Wool tunic | Clothing | 1 | Torso | 80 | — | Recipe `wool_tunic` (workbench) | Torso and upper arm. Wool armour (blunt .28, cut .18, stab .08). | Implemented |
| 62 | `FlintKnife` | Flint knife | Tool (knife) | 1 | — | 40 | 25 | Recipe `flint_knife` | Instrument (cutting). Tool for many recipes and experiments. Weapon (.25 kg). | Implemented |

Other items:
- Item names used in catalogues: `Stone axe`, `Stone maul`, `Bone knife`, `Spiked club`, `Jawbone club`, `Antler pick`, `Hand axe`, `Flint knife`, `Wooden hammer`, `Measuring cord`, `Hide shirt` (kind `HideVest`), `Hand wraps`, `Dried meat`, `Dried pelt`, `Hide offcut`, `Animal fat`, `Severed limb`, `Flint flake` (retired).
- Items with `kind` "Remains" (`SeveredLimb`) or "Carcass" (`Carcass`) and "Food" (`Berries`, `RawMeat`, `DriedMeat`) use food data (`FoodData`).
- Weapons with `WeaponProperties.For` values: StoneAxe 1.8 kg, Spear 1.4, Club 2.2, BoneKnife .25, FlintKnife .25, StoneMaul 5.5, SpikedClub 2.8, JawboneClub 1.5, AntlerPick .85, HandAxe .65, Harpoon 1.7, Bow .8, WoodHammer .9, Arrow .065. Default for anything else: 1 kg.

### 2.3 Models and icons

- Procedural/placeholder models: `ItemModels.Build` produces meshes from `Resources/Items/<Id>_PS1.fbx` for Wood, Stick, Log, Stone, Flint, Cord, Berries, RawMeat, Bandage, MeasuringCord, Feather, Shears, Wool, Bone, AnimalFat. Tools and weapons load `Resources/Weapons/<Id>_PS1.fbx` (13 models: AntlerPick, Arrow, BoneKnife, Bow, Club, FlintKnife, HandAxe, Harpoon, JawboneClub, Spear, SpikedClub, StoneAxe, StoneMaul, WoodHammer). Clothing uses `ClothingArt`. Artifacts use `ArtifactModels`. Mushroom and Wildflower are generated from `GrasslandFeatures`. Leather and HideOffcut are generated blobs. SeveredLimb is a generated forearm frustum. Fiber and Thatch use the camp atlas.
- Status: items without an FBX in `Resources/Items` (e.g. Leather, Hide offcut, DriedPelt) are built procedurally, so they are **implemented but with simplified visuals**.
- Placeholder props exist in `Prefabs/Placeholders` (Boulder, Club, DryingRack, FirePit, Firewood, Meat, MeatStick, SeatLog, SeatStone, Shelter, Spear, StoneAxe). No runtime code references the `Placeholders` folder (only `PrimalPlaceholderProps.cs` in the editor). Treat as **placeholder/unused in play**.

### 2.4 How items are obtained, processed and used (summary)

| Source | Produces |
| --- | --- |
| Trees (`TimberYard`, `Landmarks.cs`) | Wood (chopped and split), Log (≥0.6 m), Stick (thin), Thatch (fallen-bundle code) |
| Bushes (`ResourceField.cs`) | Sticks 20% and Fiber 80%; Berries (berry bush). Minimum one stick. |
| Boulders | Stone; struck by a hand axe (2/3 flint) or stone axe (1/3 flint) per the knock-out code |
| Scatter (`WorldScatter.cs`) | Flint nodes, Stone rocks, loose Stick (×3), loose Flint, Reed→Thatch, Cattail/Sedge→Fiber, Flower→Wildflower, Mushroom→Mushroom |
| Animals (`AnimalSpecies.yield`, `Food.cs`) | RawMeat (count per species), Carcass, Bone, Animal fat, Pelt (skinning), Feather (chicken plucking), Wool (shearing/skinning) |
| Recipes (`CraftingCatalog`) | all crafted items (§3) |
| Research experiments (`Research.cs`) | byproducts and transforms (Stick, Cord, Flint, Bone, HideOffcut, Wood, Leather, TornFurVest) |
| Broken structures (`KnowledgeCatalog.Salvage`) | artifact fragments |
| Placed artifacts (`Landmarks.cs` picks up `LandmarkArtifact`) | the 13 artifacts |

Process chains are in §5.

---

## 3. Complete building and crafting catalogue

### 3.1 Crafting stations (`Crafting/AgeI.json` → `stations`)

| Station id | Building | Name | Age | Used by recipes |
| --- | --- | --- | --- | --- |
| `workbench` | `crafting_station` | Primitive workbench | 1 | 16 recipes (listed in §3.2) |
| `drying_rack` | `drying_rack` | Drying rack | 1 | `dry_pelt`, `dry_meat` |
| `research_table` | `research_table` | Research table | 1 | none (it is a research station; `CraftingCatalog.Station` still registers it) |
| `storage_chest` | `storage_chest` | Storage chest | 1 | none (used as a storage container by `CraftingRules.AtStation`) |

`CraftingRules` checks the player is within reach of a built station of that building (`PlayerCrafting.cs`, `CraftPlan.cs`). Recipes with no `station` are hand-craft (no building).

### 3.2 Recipe catalogue (all 36)

Columns: recipe id · output(s) · inputs (materials) · tools (wear) · station · research engram · category · time (s) · notes.

| Recipe | Output | Materials | Tools (wear) | Station | Research | Category | Sec |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `cord` | Cord ×1 | Fiber ×3 | — | — | `cord` | Materials | 1.4 |
| `stone_axe` | Stone axe ×1 | Stick ×2, Stone ×2, Flint ×1, Cord ×2 | Hand axe (1) | workbench | `stone_axe` | Knapping | 6 |
| `spear` | Spear ×1 | Stick ×3, Flint ×1, Cord ×1 | — | — | `spear` | Weapons | 3 |
| `club` | Club ×1 | Wood ×2, Thatch ×4 | — | — | `club` | Weapons | 2.4 |
| `bone_knife` | Bone knife ×1 | Stick ×1, Bone ×1, Cord ×1 | — | — | `bone_knife` | Tools | 2.5 |
| `shears` | Shears ×1 | Stick ×2, Flint ×1, Cord ×2 | — | workbench | `shears` | Tools | 4 |
| `spin_wool` | Cord ×2 | Wool ×1 | — | — | `spin_wool` | Materials | 2 |
| `stone_maul` | Stone maul ×1 | Wood ×2, Stone ×4, Cord ×2 | Wooden hammer (1) | workbench | `stone_maul` | Weapons | 5 |
| `spiked_club` | Spiked club ×1 | Club ×1, Flint ×2, Cord ×1 | Wooden hammer (1) | workbench | `spiked_club` | Weapons | 5 |
| `bandage` | Bandage ×1 | Fiber ×3, Cord ×1 | — | — | `bandage` | Treatment | 1.6 |
| `jawbone_club` | Jawbone club ×1 | Wood ×1, Bone ×2, Cord ×1 | Flint knife (1) | workbench | `jawbone_club` | Weapons | 4 |
| `antler_pick` | Antler pick ×1 | Stick ×2, Bone ×2, Cord ×2 | Flint knife (1) | workbench | `antler_pick` | Tools | 5 |
| `hand_axe` | Hand axe ×1 | Flint ×1, Cord ×1 | — | — | `hand_axe` | Tools | 2 |
| `flint_knife` | Flint knife ×1 | Flint ×1, Fiber ×2, Cord ×1 | — | — | `flint_knife` | Tools | 2.5 |
| `wooden_hammer` | Wooden hammer ×1 | Wood ×1, Stick ×1, Cord ×1 | — | — | `wooden_hammer` | Tools | 3 |
| `measuring_cord` | Measuring cord ×1 | Stick ×1, Cord ×2 | — | — | `measuring_cord` | Tools | 2 |
| `harpoon` | Harpoon ×1 | Stick ×3, Bone ×1, Flint ×1, Cord ×2 | Flint knife (1) | workbench | `harpoon` | Weapons | 6 |
| `bow` | Bow ×1 | Wood ×1, Stick ×1, Cord ×3 | Flint knife (2) | workbench | `bow` | Weapons | 7 |
| `arrows` | Arrow ×5 | Stick ×2, Flint ×1, Fiber ×1 | Flint knife (1) | workbench | `arrows` | Weapons | 4 |
| `loincloth` | Loincloth ×1 | HideOffcut ×1, Fiber ×3, Cord ×1 | Bone knife (1) | workbench | `loincloth` | Leatherwork | 4 |
| `hide_dress` | Hide dress ×1 | Leather ×3, Fiber ×5, Cord ×2 | Bone knife (2) | workbench | `hide_dress` | Leatherwork | 7 |
| `headband` | Headband ×1 | Fiber ×2, Cord ×1 | — | — | `headband` | Clothing | 1.8 |
| `hide_shirt` | Hide shirt (`HideVest`) ×1 | Leather ×3, Fiber ×4, Cord ×2 | Bone knife (2) | workbench | `hide_shirt` | Leatherwork | 7 |
| `hand_wraps` | Hand wraps ×1 | Fiber ×4, Cord ×1 | — | — | `hand_wraps` | Clothing | 2 |
| `leggings` | Leggings ×1 | Leather ×3, Fiber ×6, Cord ×2 | Bone knife (2) | workbench | `leggings` | Leatherwork | 7 |
| `hide_boots` | Hide boots ×1 | Leather ×2, Fiber ×3, Cord ×2 | Bone knife (2) | workbench | `hide_boots` | Leatherwork | 6 |
| `wool_tunic` | Wool tunic ×1 | Wool ×8, Cord ×2 | Bone knife (1) | workbench | `wool_tunic` | Clothing | 8 |
| `dry_pelt` | Dried pelt ×1 | Pelt ×1 | — | drying_rack | — (none) | Drying | 18 |
| `dry_meat` | Dried meat ×1 (copies food of RawMeat) | RawMeat ×1 (`preparation: fresh_cut`) | — | drying_rack | — (none) | Drying | 14 |
| `dress_hide` | Leather ×2, HideOffcut ×1 | DriedPelt ×1 | Bone knife (2) | workbench | `dress_hide` | Leatherwork | 5 |

Recipe ids and engram ids are the same for most entries; differences: `hide_shirt` (engram) → `HideVest` (item name "Hide shirt"). `dry_pelt` and `dry_meat` have no engram; they need only the drying rack (which needs engram `hide_curing`).

**Recipe category names used by the crafting menu:** Materials, Knapping, Weapons, Tools, Treatment, Leatherwork, Clothing, Drying. (The `Knapping` category holds only `stone_axe`; there is no separate knapping minigame.)

**Recipe fields used (not all used in data):** `id`, `category`, `station`, `research`, `discovery` (none set in data), `preparation` (`fresh_cut` only), `seconds`, `materials`, `outputs` (with `copyFoodFrom` for `dry_meat`), `tools` (with `wear`), `age` (all 1).

Validity (`CraftingCatalog.Valid`): recipe needs id, category, age ≥ 1, seconds > 0, at least one output, the station must exist, no duplicate material types, tool wear ≤ durability, outputs cannot be DriedMeat unless `copyFoodFrom` is set.

Crafting time is a real-time progress bar (`CraftPlan`, `CraftingPanel.cs`), and is also used by the shared-world host to judge guest crafts (`SharedWorldCrafting.cs`).

### 3.3 Building catalogue (31 assets)

Columns: id · display name · category · order · required engram (`research`) · max HP · component materials (in building order; a component consumes its listed item/count) · fuel/bed/shelter/insulation · model (`Resources/Camp/*_PS1.fbx`, with notes).

Category index: 0 Foundations, 1 Walls, 2 Frames, 3 Roofs, 4 Access, 5 Fencing, 6 Camp (`BuildCategory`). `category: 6` is "Camp" for furniture/workstations.

| Id | Display name | Category | Order | Engram | HP | Components (materials, count) | Notes | Model |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `foundation` | Log foundation | Foundations | 0 | `timber_framing` | 500 | Stone ×6; Log ×1; Log ×1; Log ×1; Log ×1; Wood ×8 | insulation .2, shelter 0; ground contact | `Camp/foundation_PS1` |
| `floor` | Puncheon floor | Foundations | 1 | `timber_framing` | 250 | Log ×1; Log ×1; Wood ×5 | insulation .2, shelter 1 | `Camp/floor_PS1` |
| `post` | Support post | Frames | 0 | `timber_framing` | 200 | Log ×1 | — | `Camp/post_PS1` |
| `beam` | Support beam | Frames | 1 | `timber_framing` | 200 | Log ×1; Cord ×1 | — | `Camp/beam_PS1` |
| `wall` | Wattle wall | Walls | 0 | `wattle_walls` | 300 | Log ×1; Log ×1; Stick ×6; Stick ×6; Log ×1; Cord ×2 | insulation .5, shelter 1 | `Camp/wall_PS1` |
| `half_wall` | Half wall | Walls | 1 | `wattle_walls` | 200 | Wood ×1; Wood ×1; Stick ×5; Log ×1; Cord ×1 | insulation .3, shelter .5 | `Camp/half_wall_PS1` |
| `doorway` | Doorway | Walls | 2 | `doorways` | 300 | Log ×1 ×4; Stick ×3; Stick ×3; Wood ×1; Log ×1; Cord ×3 | insulation .4, shelter .8 | `Camp/doorway_PS1` |
| `window_frame` | Window frame | Walls | 3 | `windows` | 280 | Log ×1; Log ×1; Stick ×4; Wood ×1; Stick ×2; Stick ×2; Wood ×1; Stick ×1; Log ×1; Cord ×2 | insulation .4, shelter .8 | `Camp/window_frame_PS1` |
| `door` | Door | Walls | 4 | `doorways` | 150 | Stick ×8; Stick ×3; Cord ×2 | insulation .3, shelter .8; openable (hinge) | `Camp/door_PS1` |
| `roof_slope` | Sloped roof | Roofs | 0 | `roofing` | 200 | Wood ×2; Wood ×2; Wood ×2; Stick ×5; Cord ×2; Thatch ×12 | insulation .6, shelter 1 | `Camp/roof_slope_PS1` |
| `roof_flat` | Flat roof | Roofs | 1 | `roofing` | 200 | Wood ×5; Thatch ×10; Stick ×2; Cord ×2 | insulation .5, shelter 1 | `Camp/roof_flat_PS1` |
| `roof_corner` | Roof corner | Roofs | 2 | `roofing` | 200 | Wood ×2; Wood ×2; Wood ×2; Stick ×5; Cord ×2; Thatch ×12 | insulation .6, shelter 1 | `Camp/roof_corner_PS1` |
| `gable` | Gable | Roofs | 3 | `roofing` | 200 | Log ×1; Stick ×4; Cord ×1 | insulation .5, shelter 1 | `Camp/gable_PS1` |
| `stairs` | Stairs | Access | 0 | `stairs` | 250 | Wood ×2 ×5 (five parts of Wood ×2) | — | `Camp/stairs_PS1` |
| `log_steps` | Log steps | Access | 1 | `stairs` | 150 | Wood ×1; Wood ×2 | — | `Camp/log_steps_PS1` |
| `fence` | Fence | Fencing | 0 | `fencing` | 120 | Wood ×1; Wood ×1; Stick ×2; Stick ×2 | — | `Camp/fence_PS1` |
| `gate` | Gate | Fencing | 1 | `fencing` | 120 | Wood ×1; Wood ×1; Stick ×6 | openable; `IsGate` | `Camp/gate_PS1` |
| `palisade` | Palisade | Fencing | 2 | `palisade` | 600 | Log ×1 (min log dia 0.18 m) ×8; Wood ×2; Wood ×2; Cord ×2 | — | `Camp/palisade_PS1` |
| `palisade_gate` | Palisade gate | Fencing | 3 | `palisade` | 450 | Log ×1 ×2; Log ×6 (min 0.18 m); Wood ×3; Cord ×2 | openable; `IsGate` | `Camp/palisade_gate_PS1` |
| `campfire` | Campfire | Camp | 0 | `campfire` | 100 | Stone ×6; Wood ×2 | fuelled: adds `CampfireFuel` (Wood up to 6 logs, Thatch up to 6 bundles; Burning low/steadily/high) | `Camp/Campfire_PS1` |
| `bed` | Straw bed | Camp | 2 | `bedding` | 100 | Stick ×4; Thatch ×8 | insulation .4, sleepQuality .85 | `Camp/bed_PS1` |
| `lean_to` | Lean-to shelter | Camp | 1 | `lean_to` | 150 | Wood ×1; Wood ×1; Log ×1; Thatch ×10 | insulation .3, shelter .6 | `Camp/lean_to_PS1` |
| `crafting_station` | Primitive workbench | Camp | 4 | `workbench` | 150 | Wood ×2; Wood ×3; Stone ×3 | the **workbench**: crafting station for `workbench` recipes; tool rack | `Camp/crafting_station_PS1` |
| `research_table` | Research table | Camp | 5 | `research_table` | 120 | Stick ×4; Wood ×2; Cord ×2 | Research station (sample slot + 4 instrument slots) | `Camp/research_table_PS1` |
| `drying_rack` | Drying rack | Camp | 3 | `hide_curing` | 120 | Wood ×4; Stick ×3; Stick ×3; Stick ×3 | three hooks; dries Pelt and RawMeat (`DryingRack.cs`) | `Camp/drying_rack_PS1` |
| `butchering_table` | Butchering table | Camp | 6 | `butchery` | 180 | Wood ×2; Wood ×2; Stick ×2; Wood ×4 | Butchery surface (`PlayerButcher`) | `Camp/butchering_table_PS1` |
| `skinning_frame` | Skinning frame | Camp | 5 | `butchery` | 150 | Wood ×3; Wood ×3; Log ×1; Cord ×2 | hangs a carcass to skin or pluck (`hook`) | `Camp/skinning_frame_PS1` |
| `storage_chest` | Storage chest | Camp | 7 | `storage_chest` | 150 | Wood ×2; Wood ×4; Cord ×2; Wood ×2 | 15 slots (`BuildingRecord.workbench`); lid hinged at x | `Camp/storage_chest_PS1` |
| `storage_rack` | Storage rack | Camp | 11 | `storage_rack` | 150 | Wood ×4; Stick ×4; Stick ×4; Stick ×4 | shelves (`StorageBay`) for logs and carcasses (`StorageRack.cs`) | `Camp/storage_rack_PS1` |
| `cooking_spit_1` | Cooking spit (Tier 1) | Camp | 9 | `spit_roasting` | 100 | Stick ×2; Stick ×2 | spit: `IsSpit`; rotates over fire | `Camp/cooking_spit_1_PS1` |
| `cooking_spit_2` | Cooking spit (Tier 2) | Camp | 10 | `spit_roasting` | 100 | Stick ×2; Stick ×2 | spit; **no model** (`model` empty; placeholder solids) | — (placeholder) |

Notes on the table:
- "Components" are read from the asset's parts: a part with `join: 0` begins a component with its own item and count. Joined parts take no extra cost. Multi-part `×N` entries are separate components (e.g. `doorway` has four Log components).
- `order` is the menu order inside a category.
- A builder can place a structure only if they know its engram (`BuildingWorld.cs:202`: `Knows(def.research)` for the local builder; a guest is checked against their saved survivor record).

**Build process (`BuildingPiece`, `PlayerBuilder`, `BuildingWorld`):** pick structure in the hammer menu (right mouse to choose; the Wooden hammer builds). Each component is set in place by holding the material on it, then strikes home with the hammer (`hits` per component). A structure stands by support rules (`supportCost`, `maxSlope`, `maxGap`, sockets with kinds `FloorSide`, `Edge`, `Corner`, `RoofSide`, `Door`, `FenceEnd`, `Campfire`, `CookingSpit`). Log components have min/max diameters (palisade logs ≥ 0.18 m).

### 3.4 Furniture and processing mechanics

| Building | Mechanics (from code) | Status |
| --- | --- | --- |
| Workbench (`crafting_station`) | Hosts all `workbench` recipes. Holds tools in a rack; slots shared with the storage workbench layout (`BuildingRecord.workbench`). | Implemented |
| Research table (`research_table`) | Sample slot + instrument slots (`ResearchTable`). Experiments run here. Within 4 m of a lit campfire enables `fire` (no current experiment needs it). | Implemented (fire condition unused) |
| Campfire (`campfire`) | `CampfireFuel`: Wood (up to 6) and Thatch (up to 6) bundles, burns and gives `Burning low/steadily/high`. Cooks food on spit or fire. Provides `fire` for research (unused). | Implemented |
| Cooking spit (`cooking_spit_1`, `_2`) | `IsSpit`; spit pivots; `SpitLimits`; cooks RawMeat/Carcass parts over campfire. Tier 2 has no separate research or behaviour in data. | Partial (Tier 2 identical) |
| Drying rack (`drying_rack`) | `DryingRack.cs`: hangs Pelt (→ DriedPelt via `dry_pelt`) or fresh-cut RawMeat (→ DriedMeat via `dry_meat`) on three hooks. Times 18 s and 14 s. | Implemented |
| Butchering table / skinning frame | Hang carcass (`hook`) to skin (knife) or pluck birds. `PlayerButcher` cuts parts; `Food.cs` pieces. | Implemented |
| Storage chest (`storage_chest`) | 15 slots; hinged lid; container for items. Not a crafting station in play. | Implemented |
| Storage rack (`storage_rack`) | `StorageBay`: shelves (`.363`, `.863`, `1.363` m); holds logs and carcasses (`maxLength` 2.6 m). Taller shelves need more gap. | Implemented |
| Bed (`bed`) | `sleepQuality` .85; insulation .4. Rest and sleep (`PlayerRest`). | Implemented |
| Lean-to, walls, roofs, doors | shelter and insulation values drive climate/warmth (`BuildingWorld.cs` ~1101). | Implemented (climate formula not traced in full) |
| Abandoned structures | 28 `Old …` prefabs in `Prefabs/Abandoned`: one for every building kind except `gable` and the two cooking spits. `AbandonedStructure` starts at `condition` .4 of its max health and yields fragments on break. Not placed in shipped scenes. | Implemented (placement pending) |

Note: `Old` prefabs include: butchering table, campfire, door, doorway, drying rack, fence, flat roof, gate, half wall, lean-to shelter, log foundation, log steps, palisade gate, palisade, primitive workbench, puncheon floor, research table, roof corner, skinning frame, sloped roof, stairs, storage chest, storage rack, straw bed, support beam, support post, wattle wall, window frame.

---

## 4. Technological progression

### 4.1 Ages

| Number | Name | Opening requirements (`TechnologyAge.requires`) | Content in data | Status |
| --- | --- | --- | --- | --- |
| 1 | Stone Age | none (always open) | All 46 engrams, 52 experiments, 49 discoveries, 36 recipes, 31 buildings | Implemented |
| 2 | Copper Age | none listed → unreachable | none | Planned |
| 3 | Bronze Age | none listed → unreachable | none | Planned |
| 4 | Iron Age | none listed → unreachable | none | Planned |
| 5 | Industrial Age | none listed → unreachable | none | Planned (name conflicts with prehistory; see §6) |

Mechanics: `KnowledgeState.Age` only advances to age N+1 if that age has `requires` and all are known. With none listed, the player stays at Age I. Engram and recipe `age` fields exist (all set to 1). Station `tier` exists (research table tier 1; `ResearchStation.tier`), but no higher-tier stations exist.

### 4.2 Starting engrams and knowledge

- **Starting engrams (13):** `research_table`, `cord`, `club`, `bandage`, `wooden_hammer`, `measuring_cord`, `headband`, `hand_wraps`, `campfire`, `spit_roasting`, `bedding`, `lean_to`, `fencing`.
- **Starting discoveries (17):** `stone.heavy`, `fiber.twists`, `wood.burns`, `stick.rigid`, `meat.chars`, `pelt.rots`, `technique.firestarting`, `technique.cordage`, `technique.binding`, `technique.cutting`, `technique.cooking`, `concept.fire`, `concept.basic_shelter`, `concept.hand_tools`, `concept.food`, `concept.basic_barriers`, `concept.carrying`.
- Starting buildings available without research (engram known): Research table, Campfire, Cooking spit (both tiers), Straw bed, Lean-to shelter, Fence, Gate. Starting recipes: Cord, Club, Bandage, Wooden hammer, Measuring cord, Headband, Hand wraps.

### 4.3 Dependency graph (text)

Read as "requires → engram". Discovery nodes in square brackets are learned by experiments (see §1.5). `*` = known from the start.

```
[stone.heavy]* ──────────────────────────────────────────────┐
[stick.limit] ← stick_bend → stick_break                      │
[stick.tension] ← stick_break → stick_string                  │
[flint.glassy] ← flint_inspect → flint_strike → [technique.knapping] + [flint.fracture]
[flint.edge] ← flint_edge (needs knapping) | oldaxe_strip (artifact)
[wood.grain] ← wood_split (sample Wood; destroyed into Stick ×2)
[wood.stiff] ← wood_load (preserve)
[technique.hafting] ← flint_haft (flint.edge, wood.grain, stick.limit) | oldaxe_examine / lashedhead_examine (artifact)
    ├─ spear: knapping + hafting                   → Recipe: Spear
    ├─ stone_axe: hafting + knapping + wood.stiff  → workbench recipe: Stone axe
    ├─ stone_maul: hafting + stone.heavy*          → workbench recipe: Stone maul
    ├─ spiked_club: hafting + flint.edge  (after club*)
    ├─ shears: hafting + flint.edge + stick.springs
    ├─ jawbone_club: bone.hard + hafting
    ├─ antler_pick: bone.point + boneworking + hafting
    ├─ arrows: concept.archery + hafting + flint.edge (after bow)
    └─ harpoon: concept.barbs + boneworking + hafting
[flint.fracture]+[technique.knapping] → hand_axe, flint_knife (+ technique.cutting*)
[bone.hard] ← bone_inspect → [bone.splits] ← bone_break → [bone.point]+[technique.boneworking] ← bone_grind
   → bone_knife (needs bone.splits)
[concept.archery] ← stick_launch (stick.tension, hafting, flint.edge) | oldbow_examine / shaft_examine (artifact)
   → bow (concept.archery, stick.limit, stick.tension); arrows
[concept.barbs] ← bone_barb (bone.point, hafting, leather.tough) | barb_examine (artifact) → harpoon
[pelt.dries]+[technique.drying] ← pelt_stretch → hide_curing (Drying rack building)
[driedpelt.scrapes]+[technique.hideworking] ← driedpelt_scrape (DriedPelt → Leather + HideOffcut) → dress_hide (after hide_curing)
[leather.tough] ← leather_cut
[technique.stitching] ← offcut_lace (bone.point, hideworking) | artifacts
[concept.clothing] ← leather_impact (leather.tough, stitching) | artifacts
   → hide_shirt, hide_dress, leggings, hide_boots (concept.clothing + stitching + leather.tough)
   → wool_tunic (concept.clothing + stitching + weaving + wool.warm)
[wool.clings] ← wool_tease → spin_wool (cordage* + wool.clings)
[wool.warm] ← wool_press
[technique.joinery] ← wood_notch (grain, stiff) | joint_examine (artifact)
   → timber_framing (joinery, stiff) → stairs (after timber_framing)
   → storage_chest (concept.storage, joinery, grain)
   → storage_rack (concept.carrying*, joinery)
[technique.weaving] ← stick_weave (stick.springs, stick.limit) | wattle_examine (artifact)
[technique.thatching] ← thatch_tie (thatch.sheds, stick.limit) | thatchsection_examine (artifact)
[concept.shelter] ← wood_frame (joinery, weaving, thatching) | artifacts
   → wattle_walls (concept.shelter, weaving, stick.springs)
   → doorways (concept.shelter, weaving, joinery); windows (after wattle_walls)
   → roofing (concept.shelter, thatching, joinery)
[concept.barriers] ← wood_stakes (joinery, grain, stiff) | palisade_examine (artifact)
   → palisade (concept.barriers, grain, stiff)
[concept.storage] ← wood_box (joinery, grain) | boxjoint_examine (artifact)
workbench ← [wood.grain]
butchery ← [flint.edge]
```

Known engrams with no prerequisite beyond starting knowledge: `research_table`, `cord`, `club`, `bandage`, `wooden_hammer`, `measuring_cord`, `headband`, `hand_wraps`, `campfire`, `spit_roasting`, `bedding`, `lean_to`, `fencing`.

### 4.4 Shortest legitimate progression paths

Computed from the catalogues: for each engram, the minimal set of experiments (in dependency order) that reveals everything it requires. "No artifacts" uses only materials that are always available (Wood, Stick, Stone, Flint, Fiber, Thatch, Bone, Pelt, Leather, Wool). Experiment count is the number of research tests, not including crafting time. Material gates on top of these are listed in the notes.

| Engram (unlocks) | No-artifact experiments (count) | Order (dependency) | With artifacts (count, **only if placed**) |
| --- | --- | --- | --- |
| `research_table` (building) | 0 | known | 0 |
| `campfire` (building) | 0 | known | 0 |
| `spit_roasting` (cooking spit) | 0 | known | 0 |
| `bedding` (straw bed) | 0 | known | 0 |
| `lean_to` (lean-to) | 0 | known | 0 |
| `fencing` (fence, gate) | 0 | known | 0 |
| `cord`, `club`, `bandage`, `wooden_hammer`, `measuring_cord`, `headband`, `hand_wraps` | 0 | known | 0 |
| `workbench` (primitive workbench) | 1 | `wood_split` | 1 |
| `hand_axe` | 2 | `flint_inspect` > `flint_strike` | 2 |
| `flint_knife` | 2 | `flint_inspect` > `flint_strike` | 2 |
| `bone_knife` | 2 | `bone_inspect` > `bone_break` | 2 |
| `butchery` (butchering table, skinning frame) | 3 | `flint_inspect` > `flint_strike` > `flint_edge` | 1 (`oldaxe_strip`) |
| `storage_rack` | 3 | `wood_split` > `wood_load` > `wood_notch` | 1 (`joint_examine`) |
| `timber_framing` (post, beam, floor, foundation) | 3 | `wood_split` > `wood_load` > `wood_notch` | 2 |
| `stairs` (stairs, log steps) | 3 | as `timber_framing` | 2 |
| `palisade` (palisade, palisade gate) | 4 | `wood_split` > `wood_load` > `wood_notch` > `wood_stakes` | 3 |
| `storage_chest` | 4 | `wood_split` > `wood_load` > `wood_notch` > `wood_box` | 3 |
| `drying_rack` (`hide_curing`) | 1 | `pelt_stretch` (plus Pelt from skinning) | 1 |
| `loincloth` | 1 | `driedpelt_scrape` (plus DriedPelt from a drying rack) | 1 |
| `dress_hide` (workbench recipe) | 2 | `driedpelt_scrape` > `pelt_stretch` | 2 |
| `spin_wool` | 1 | `wool_tease` | 1 |
| `stone_maul` | 7 | `flint_inspect` > `flint_strike` > `flint_edge` > `wood_split` > `stick_bend` > `stick_break` > `flint_haft` | 1 (`oldaxe_examine`) |
| `spear` | 7 | as `stone_maul` | 3 |
| `spiked_club` | 7 | as `stone_maul` | 2 |
| `shears` | 7 | as `stone_maul` | 3 |
| `stone_axe` | 8 | as `stone_maul` + `wood_load` | 4 |
| `jawbone_club` | 8 | `bone_inspect` + flint chain + hafting | 2 |
| `antler_pick` | 10 | `bone_inspect` > `bone_break` > `bone_grind` + flint chain + hafting | 4 |
| `bow` | 9 | `stick_bend` > `stick_break` > `stick_string` + flint chain + `flint_haft` > `stick_launch` | 4 |
| `arrows` (after bow) | 9 | as bow | 6 |
| `harpoon` | 12 | `bone_*` + hafting + `leather_cut` + `bone_barb` | 5 |
| `hide_shirt`, `hide_dress`, `leggings`, `hide_boots` | 7 | `leather_cut` > `bone_inspect` > `bone_break` > `bone_grind` > `driedpelt_scrape` > `offcut_lace` > `leather_impact` | 3 |
| `wool_tunic` | 11 | leather chain + `stick_bend` > `stick_break` > `stick_weave` > `wool_press` | 4 |
| `wattle_walls`, `doorways`, `windows` | 9 | `wood_split` > `wood_load` > `wood_notch` > `stick_bend` > `stick_break` > `stick_weave` > `thatch_layer` > `thatch_tie` > `wood_frame` | 2–3 |
| `roofing` | 9 | as wattle walls | 2 |

Material and crafting gates that the counts above do **not** include:
- **Leather** needs `pelt.dries` and `technique.drying` (`pelt_stretch`, with a Pelt from skinning), a built drying rack (`hide_curing` engram), a DriedPelt from drying, then `dress_hide` or `driedpelt_scrape` to transform it. Every leather-based engram therefore needs `pelt_stretch` plus a drying rack, in addition to the counts above.
- **Experiment samples** must be crafted or gathered: Wood, Stick, Flint, Stone (not researchable), Bone, Thatch, Leather, HideOffcut, Wool, DriedPelt, Pelt. Sample destruction means repeat tests need repeat samples (e.g. flint is used up in `flint_strike`, `flint_edge`, `flint_haft`).
- **Instruments** must be crafted and installed: `WoodHammer`, `StoneMaul`, `FlintKnife`, `BoneKnife`, `HandAxe`, `StoneAxe`, `MeasuringCord`.
- **Buildings** must exist: research table (known), drying rack (`hide_curing`), workbench (`workbench` engram), storage chest/rack, butchering table/skinning frame.
- **Crafting** needs the craft's own engram and station; see §3.2.

Alternative discovery paths:
- **Artifacts** (13 items) give fast routes (e.g. `oldaxe_examine` → hafting, `furvest_examine` → clothing, `oldbow_examine` → archery). They are **not present in the shipped scenes**; availability depends on a designer placing them.
- **Salvage** (broken strange structures) yields artifact fragments that unlock the same discoveries (e.g. breaking a `wall` → `WattleFragment` → weaving/shelter).
- **Teaching** by a survivor who already knows an engram gives it to nearby survivors if prerequisites are met (`TeachReach` 6 m). This does not create new knowledge.

### 4.5 Inaccessible, circular or weak-prerequisite content

| Item | Finding |
| --- | --- |
| Ages 2–5 (Copper, Bronze, Iron, Industrial) | Inaccessible: no `requires` on the age entries and no engram of age ≥ 2. Planned only. |
| Circular dependencies | **None found.** The solver visits all 46 engrams and 49 discoveries without a cycle; every engram is reachable without artifacts. |
| Discoveries not revealed by any experiment | **None.** Every non-known discovery has at least one revealing experiment. |
| Discoveries not required by any engram or experiment | `stick.rigid`, `pelt.rots` (both known at start; purely descriptive). |
| `fire` capability | Declared but no experiment uses `needs`. Inert. |
| Experiments using `damage` outcome | Only `furvest_stress` (with `into`). The no-`into` wear path is implemented but unused. |
| Stone (sample) | Not researchable: no experiment has `sample: Stone`. Its property `stone.heavy` is known from start. |
| Engram prerequisites that are already known | `club` (requires `concept.hand_tools`, known), `stone_maul` uses `stone.heavy` (known) — meaningful only as a gate on `technique.hafting`. Several starting-knowledge gates are trivially met (`research_table`, `bedding`, `lean_to`, `fencing`). |
| Dry recipes without engram | `dry_pelt`, `dry_meat` have no `research`; they depend only on the drying rack building (engram `hide_curing`). |
| Stations `research_table` and `storage_chest` in crafting JSON | Registered as stations but no recipe uses them. |
| Cooking spit Tier 2 | Identical to Tier 1 in research and materials; no separate engram or behaviour. |
| `concept.clothing` and `technique.stitching` | Reachable only via `leather_impact`/`offcut_lace` (non-artifact) or artifacts. Fine, but leather is gated (§4.4). |

### 4.6 Research discoveries not connected to gameplay

- `stick.rigid` and `pelt.rots` are known and never required. They describe properties that have no further consequence in the catalogues. (Pelts do spoil: that is handled by the food/drying code, not by these discovery ids.)
- `flint.glassy` is a precondition for `flint_strike` only; it has no other effect.
- Byproducts that are not consumed by any recipe: `Feather` (none), `AnimalFat` (none), `Mushroom`, `Wildflower`. These are gathered but have no use.

---

## 5. Material processing and production chains

Each chain lists its inputs, tools, stations, durations and results, and the research that gates it.

### 5.1 Timber processing

- **Sources:** felled trees (`TimberYard`, `Timber.cs`) and landmark trees (`Landmarks.cs`, `LandmarkTree.cs`). Felling uses axe blows with `TimberRules.Power`: `StoneAxe` 4.4, `HandAxe` 4.5 per blow. Each swing counts two blows (`PlayerInteraction.cs` line 423). A stone axe adds a `StoneBlow` of 4 (`TimberPiece.StoneBlow`) and marks the cut as clean (`Timber.cs` line 510). Trees are notched, then fall; a fallen trunk is cut into sections.
- **Classification (`TimberRules.Classify`):** longer than 2 m (`TimberPiece.MaxLogLength`) = too long to carry (cut into lengths). Thicker than `MaxCarryThickness` = too heavy (split it). Thinner than `MinWood` = Stick. Otherwise a split section or a section shorter than 0.6 m (`MinLogLength`) = Wood; a whole trunk section of at least 0.6 m = Log.
- **Splitting (`TimberRules.Splittable`):** the section must not be too long (`MaxSplitLength` .8 m), and each half must stay above `MinSplit` (`WoodReference × MinSplitScale`). The world prompt for the split action reads "Needs a stone axe" (`WorldMarkers.cs:144`), so splitting requires a stone axe; the prompt is the gate.
- **Carrying:** logs (`Log`) are carried in both arms outside the pack, slow walking, drain stamina and cannot run (`Inventory.CarryLog`, `LogEffort`).
- **Results:** Wood (split and short sections), Log, Stick (thin pieces and branches), Thatch bundles (from some timber code paths).
- **Research:** `wood_split` (grain), `wood_load` (stiffness), `wood_notch` (joinery), etc. (§1.5.2).
- **Use:** Wood and Log in buildings (beams, floors, foundation, stairs), Wood in recipes (Club, Stone maul, Bow, Wooden hammer), Stick in recipes (many).

### 5.2 Flint knapping

- **Sources:** flint nodes in the scatter (`WorldScatter` Flint kind), loose Flint (`ResourceField.PickupSource`), and knock-outs from boulders: striking a boulder with a hand axe yields Flint about two times in three, a stone axe about one in three (`ResourceField.cs` line 333; the rest is Stone). The flint pickup scale is larger for knocked-out nodules (`ResourceField.cs` line 342).
- **Knapping is not a minigame.** It is a research discovery (`technique.knapping`, from `flint_strike`) plus the `Knapping` recipe category, which contains only `stone_axe`. The flint-knife, hand-axe and spear recipes are plain crafting.
- **Experiments:** `flint_inspect` (glassy, 4 s), `flint_strike` (WoodHammer, 5 s, destroys one Flint, reveals fracture and knapping), `flint_edge` (WoodHammer, 5 s, destroys, reveals keen edge), `flint_haft` (FlintKnife + HandAxe, 12 s, destroys, reveals hafting).
- **Recipes:** Hand axe (Flint 1, Cord 1, 2 s), Flint knife (Flint 1, Fiber 2, Cord 1, 2.5 s), Stone axe (Stick 2, Stone 2, Flint 1, Cord 2, 6 s, workbench, HandAxe tool), Spear, Shears, Harpoon, Arrows, Spiked club.
- **Durability:** knapped flint blades (`FlintKnife`, `HandAxe`) have durability 40 and edge life 40/25 (`Anatomy.EdgeLife`), with Brittleness 1.6 (chips quickly).

### 5.3 Cordage

- **Sources:** Fiber (bushes 80%, Cattail and Sedge), Wool (spin), byproducts (Cord from `tornvest_unpick`, `oldbow_strip`, `oldaxe_strip`, `barb_strip`, `joint_unbind`, `palisade_unbind`).
- **Recipes:** `cord` (Fiber ×3 → Cord ×1, 1.4 s, hand). `spin_wool` (Wool ×1 → Cord ×2, 2 s, hand; engram `spin_wool` requires cordage and `wool.clings`).
- **Research:** `technique.cordage` (known), `fiber.twists` (known), `wool.clings` (`wool_tease`).
- **Use:** Cord is the binding in almost every recipe (see §2.2 use counts) and in buildings (beam, lashings, wall, roof).
- **Note:** The `Cord` item description says "Twisted plant fibre" while `spin_wool` makes Cord from Wool (see §6).

### 5.4 Hunting, skinning and butchering

- **Species** (`Resources/Wildlife/*.asset`; `AnimalSpecies`): Rabbit, Chicken, Sheep, Ram, Wolf. Each has `yield` (RawMeat amount), `carcass` config, optional `wool` and `population` settings.

| Species | Raw meat yield | Feathers / wool | Carcass hauled | Carcass weight (kg) | Skin / cut seconds | Meat name |
| --- | --- | --- | --- | --- | --- | --- |
| Rabbit | 2 | — | no | 2 | 4 / 1 | none set (species name used) |
| Chicken | 1 | Feathers 6 (plucking, 5 s bare hands) | no | 2.5 | 3 / 1 | none set (species name used) |
| Sheep | 4 | Wool (shorn: `fullYield` 4; shear 6 s) | yes | 45 | 10 / 1.8 | Mutton |
| Ram | 4 | Wool (`fullYield` 5; shear 7 s) | yes | 58.5 | 10 / 1.8 | Mutton |
| Wolf | 5 | — | yes | 34 | 9 / 1.8 | Wolf |

- **Hunting:** animals are struck by weapons (`Combat`, `AnimalField.cs`). Wounds, bleeding and deaths are tracked per body part (`Anatomy`, `AnimalAnatomy`). Dead animals spawn a corpse with loot `yield` (RawMeat, amount per species) — the wildlife `yield` block.
- **Skinning:** a carcass on the skinning frame is skinned with a sharp blade (`PlayerButcher.CanSkin`: BoneKnife, FlintKnife, or HandAxe). Skinning removes the hide and yields a Pelt (for animals with a `peltModel`) and Wool (sheep, ram: `wool` count scaled by fleece growth).
- **Plucking:** birds are plucked on the frame (`pluckSeconds` 5, bare hands) and give Feathers and a plucked model.
- **Butchering:** cuts are made per part (`Food.cs` `CarcassPart`: meat in kg, bones, animal fat, chunks, organs, thickness, fat). Parts come off as RawMeat, Bone (per part `bones`), AnimalFat (per part `animalFat`), organs (RawMeat organs). Chicken uses a skinned/plucked model; Sheep and Ram use the same parts but names as "Mutton". Limbs become SeveredLimb items (`Food.LimbConfig`).
- **Knives:** `PlayerButcher.Sharp`: knives, HandAxe, StoneAxe, Spear can cut. Shears (`Shears`) take fleece from a live sheep without killing it (`PlayerButcher.cs` line 125), wearing `Shears` (durability 30).
- **Research gating:** the butchery engram (`butchery`, needs `flint.edge`) gates the butchering table and skinning frame.
- **Carcasses** can be hauled (`Inventory.CarryCarcass`) like a log, or carried in the pack.

### 5.5 Hide and leather processing

1. **Pelt:** skinning a non-bird carcass yields a Pelt (`FoodWorld.cs` 341). A fresh Pelt is "greasy and wet on the flesh side" (`pelt.rots`). It spoils unless dried.
2. **Drying:** hang a Pelt on the drying rack (hooks; 18 s, recipe `dry_pelt`) → **DriedPelt** (max stack 5). Requires the `hide_curing` engram (`pelt.dries`, `technique.drying`).
3. **Hideworking:** `driedpelt_scrape` (BoneKnife, 7 s, transform) turns a DriedPelt into **Leather** and a **HideOffcut**. The leather stays on the table if it can be researched (it can). Or craft `dress_hide` at the workbench (DriedPelt → Leather ×2 + HideOffcut ×1, 5 s, BoneKnife wear 2; engram `dress_hide` requires `driedpelt.scrapes` and `technique.hideworking`).
4. **Leather tests:** `leather_cut` (FlintKnife, destroys one leather → HideOffcut), `leather_impact` (StoneMaul + FlintKnife, reveals clothing).
5. **Clothing** from leather: Hide shirt (HideVest, torso, 7 s), Hide dress (torso), Leggings (legs), Hide boots (feet), Loincloth (legs, uses HideOffcut).

Leather armour (`Anatomy.cs`): blunt .10, cut .45, stab .30, thickness .012. Strongest against cuts.

### 5.6 Wool processing

1. **Shearing:** Sheep and Ram grow fleece (`wool.grows` 1, `regrowDays` 3). Shears (`Shears`) on a live animal give Wool; `minimumShear` .35 (fleece must be long enough). Shorn animals switch to shorn models (`shornModel`) below `ShornBelow` .45.
2. **Skinning an unshorn fleece** also yields Wool (`wool` count).
3. **Research:** `wool.clings` (`wool_tease`, preserve) and `wool.warm` (`wool_press`, preserve).
4. **Spinning:** `spin_wool` (Wool ×1 → Cord ×2, 2 s, hand craft; engram requires `technique.cordage` and `wool.clings`).
5. **Weaving:** Wool tunic (Wool ×8 + Cord ×2, 8 s, workbench, BoneKnife tool wear 1). Engram `wool_tunic` requires `concept.clothing`, `technique.stitching`, `technique.weaving`, `wool.warm`.
6. **Armour (wool):** blunt .28, cut .18, stab .08, thickness .006 — soft against blunt blows, weak against blades.
7. **Colour:** wool keeps the colour of the sheep (`tint`). Dyeing is not implemented (see §6).

### 5.7 Cooking, food preservation and food handling

- **Cooking:** raw meat (RawMeat, cut data with `CookState`: heat, brown, burn, core, done, moisture on four sides) is held over a fire on a cooking spit (`cooking_spit_1`, `cooking_spit_2`) or the campfire. Cooking is data on the food stack, not a separate item (`Food.cs` comment). Undercooked meat risks sickness (`PlayerSurvival.IllnessRisk` = clamp((Undercooked − .1)/.9) × .75). Sickness lasts up to `MaxSickness` 180 s (`PlayerSurvival.cs`).
- **Campfire:** fuel: up to six wood and six thatch slots (`CampfireFuel`), burning low / steadily / high. Lit fires count for the research `fire` condition (within 4 m), though no experiment requires it.
- **Preservation by drying:** RawMeat (fresh-cut, undercooked check not applied) → DriedMeat via `dry_meat` (14 s, drying rack). `DriedMeat` copies the food data of the RawMeat and is `Inventory.CanBeDriedMeat`-validated.
- **Eating:** food restores hunger (`nutrition` .6 for most species, .55 for wolf, per kg of well-cooked meat).
- **Berries:** gathered from berry bushes, eaten raw.
- **Mushroom and Wildflower:** gathered, not eaten; no food effect found (§6).
- **Bandage:** not food. Stops bleeding (see §5.9).

### 5.8 Other implemented material chains

- **Fiber, Thatch and reeds:** Bushes give Fiber and Sticks. Cattail and Sedge give Fiber. Reeds give Thatch. Thatch is made into bundles on roofs (`roof_*`, `lean_to`, `bed`, `campfire` fuel) and into the Club (Thatch ×4).
- **Bone:** carcass parts; split (`bone_break`), ground to points (`bone_grind`), barbs (`bone_barb`). Bone knife, jawbone club, antler pick, harpoon.
- **Feathers:** chicken plucking only; no use yet.
- **Stone:** boulders and loose stone. Stone maul (×4), stone axe (×2), campfire (×6), primitive workbench (×3).
- **Wood/Stick:** timber and bushes. Stick is the frame of nearly every structure and recipe.

### 5.9 Treatment (bandage)

`Bandage` (recipe: Fiber ×3 + Cord ×1, 1.6 s, Treatment category; engram `bandage`, known). Applied to a bleeding body part (`AnatomicalHealth.Bandage`); it soaks blood (`bandageBlood`) and dirt (`bandageDirt`), and holds less the wetter it gets. A soaked bandage stops holding the wound. It is removed with the right mouse button (`CanRemoveBandage`). Bleeding is reduced when bandaged (`Bleeding`). It does not restore health; rest recovers.

### 5.10 Wrecking (structures)

Tools with a wrecking power break up structures (`KnowledgeCatalog.WreckingPower`): see §1.7. The breaking of an abandoned or strange structure leaves its fragment (salvage).

---

## 6. Historical and technological consistency

### 6.1 Intended setting

- `PRODUCT.md`: "A prehistoric survival game intended for seamless solo and five-player cooperative worlds." Warm campfire lobby. Red ochre mammoth-hunting pictographs in the logo.
- No explicit date, era or location is defined in code. The Age list defines Stone Age, Copper Age, Bronze Age, Iron Age and Industrial Age, but Ages 2–5 are empty.
- The game world is a temperate grassland/forest (`Assets/Primal/World`, biomes, rivers, lakes; grasslands, pine, broadleaf, acacia, cactus appear in the scatter kinds).

### 6.2 Technologies unusually advanced for their prerequisites

| Item / engram | Concern | Assessment |
| --- | --- | --- |
| Shears (sprung flint blades on a spring bow) | Needs `technique.hafting`, `flint.edge`, `stick.springs` | Plausible for a late Stone Age, but more advanced than most Stone Age items. |
| Wool tunic and wool spinning | Needs `technique.weaving`, `technique.stitching`, `wool.warm` and sheep domestication | Strongly plausible for a Stone Age economy with sheep. |
| Timber framing, stairs, storage chest | Joinery and stiff wood | Consistent with a settled Stone Age. |
| Palisade (sharpened logs) | Needs `concept.barriers`, grain, stiffness | Consistent. |
| Industrial Age (name) | Named in the Age list | Anachronistic for a prehistoric setting; no content, so it is a name only. |
| Copper, Bronze, Iron ages | Named in the Age list | Expected for a progression beyond the Stone Age; no content. |

No technology in the Stone Age content is advanced beyond its stated prerequisites in a way that contradicts the setting, with the exception of the Industrial Age name.

### 6.3 Items whose descriptions contradict models, recipes or functionality

| Item | In-game description | Contradiction | Source |
| --- | --- | --- | --- |
| `Cord` (Cord) | "Twisted plant fibre. It binds a head to a haft." | `spin_wool` makes Cord from Wool. | `Inventory.cs` line 26; `Crafting/AgeI.json` `spin_wool` |
| `Wool` (Wool) | "… takes dye." | No dye item, recipe or code path exists; only the sheep's own colour (`tint`). | `Inventory.cs` line 65; `Gameplay/ItemIcons.cs` 122 |
| `Arrow` (Arrow) | "Flint-tipped and fletched." | The `arrows` recipe uses Stick ×2, Flint ×1, Fiber ×1. No feathers are used, so the arrow is not fletched in the recipe. | `Inventory.cs` line 47; `Crafting/AgeI.json` `arrows` |
| `Stone axe` (Stone axe) | "The best tool for felling, and the only one that splits logs." | Felling uses axes generally: `HandAxe` power 4.5 is above `StoneAxe` 4.4. The stone axe's distinct effects are the `StoneBlow` hit count and the clean cut. Splitting is gated by a prompt reading "Needs a stone axe" (`WorldMarkers.cs` 144). | `Inventory.cs` line 27; `Timber.cs` 93–94, 808; `PlayerInteraction.cs` 423; `WorldMarkers.cs` 144 |
| Engram `stone_axe` | "Fells trees in half the swings." | Not measurable in the code as written; the hit count is 2 per swing for both axes. Verify in play. | `Research.cs`/`AgeI.json`; `PlayerInteraction.cs` 423 |
| `Feather`, `AnimalFat`, `Mushroom`, `Wildflower` | Materials described as gathered items | No recipe, sample, food or other consumer. | §2.2 |
| `PRODUCT.md` | "No clothing or armor items exist yet." | Clothing exists: nine clothing items and armour profiles (`Anatomy.cs`). The file is stale. | `PRODUCT.md`; `Core/CharacterOutfit.cs` |
| `DESIGN.md` | Describes UI and rendering only. | Not a game-systems design. | `DESIGN.md` |

No other description contradicts its model or recipe in this audit. Meat's "raw, it can make you ill" matches the sickness system.

### 6.4 Inconsistencies between research discoveries and gameplay mechanics

| Discovery | Claim | Gameplay reality |
| --- | --- | --- |
| `flint.edge` | "Freshly broken flint cuts fibre, hide and flesh cleanly. The edge is thin and dulls with use." | Implemented: `Anatomy.EdgeLife` 25 for FlintKnife/HandAxe; dulls with use. Consistent. |
| `wool.warm` | "… softens blows, though a blade parts it easily." | `Anatomy` wool profile: blunt .28, cut .18. Consistent. |
| `leather.tough` | "Leather resists cutting … folds around the body." | Leather cut .45 (strongest). Consistent. |
| `stick.tension` | "A rod held bent by a cord returns the effort … the moment it is released." | Used by the bow recipe; no direct ballistic code was traced. Not verified. |
| `pelt.rots` (known) | "Left in a heap it soon rots." | Spoilage is handled by food code (Pelt/meat). Not traced beyond the description. |
| `stick.rigid` (known) | "A stick keeps its shape … breaks under heavy strain." | No engram or experiment uses it. |
| `concept.storage` | "Boards closed on every side keep goods dry …" | Storage chest holds 15 slots. The storage rack is `BoxJoint` salvage. Consistent. |
| `concept.food` | "Raw food is cleaned, divided and cooked before it is eaten." | Cooking and cutting exist; cleaning is not a separate mechanic. |

---

## 7. Implementation status

### 7.1 By system

| System | Status | Evidence |
| --- | --- | --- |
| Research model (discoveries, experiments, engrams, instruments, stations) | Implemented | `Research.cs`, `AgeI.json`, `KnowledgeChecks.cs` |
| Research table UI and operation | Implemented | `ResearchTable`, `PlayerResearch` |
| Knowledge persistence (save v6) | Implemented | `SaveSystem.cs` |
| Multiplayer knowledge sync and host judgement | Implemented | `SharedWorldKnowledge.cs`, `NetworkLobbyService.cs` |
| Ages 2–5 | Planned | `AgeI.json` ages without `requires`; no content |
| Higher-tier stations | Planned | `tier` field only |
| `fire` capability (experiment condition) | Partial | Surroundings check exists; no experiment uses it |
| Experiment `damage` (wear) outcome without `into` | Partial | Coded; unused |
| Artifacts (13) | Implemented (prefabs, pickup, study) / Pending placement | `PrimalAbandoned.cs`, `LandmarkArtifact.cs`; no instances in shipped scenes |
| Abandoned structures (28 prefabs) | Implemented / Pending placement | `AbandonedStructure.cs`; no instances in shipped scenes |
| Salvage (fragments from strange structures) | Implemented | `KnowledgeCatalog.Salvage`, `FragmentOf` |
| Crafting recipes (36) | Implemented | `CraftingCatalog.cs`, `Crafting/AgeI.json` |
| Buildings (31) | Implemented (30); cooking spit Tier 2 placeholder model | `Resources/Building/*.asset` |
| Item table (63 `ItemId`) | Implemented (retired/unused entries noted in §2.2) | `Inventory.cs` |
| Drying rack | Implemented | `DryingRack.cs` |
| Campfire fuel | Implemented | `CampfireFuel.cs` |
| Storage chest and rack | Implemented | `StorageRack.cs`, `StorageRackStock.cs` |
| Bandage and treatment | Implemented | `AnatomicalHealth.cs`, `CharacterInjuries.cs` |
| Clothing (9 items) and armour | Implemented | `CharacterOutfit.cs`, `ClothingArt.cs`, `Anatomy.cs` |
| Wildlife yields and butchery | Implemented | `AnimalSpecies.cs`, `Food.cs`, `PlayerButcher.cs` |
| Dyeing | Planned / not implemented | No code path |
| Feathers, animal fat, mushroom, wildflower as inputs | Unused | §2.2 |
| Placeholder props (`Prefabs/Placeholders`) | Placeholder | `PrimalPlaceholderProps.cs` only |
| Modeling backups (`Modeling/Backups/**`) | Excluded (old snapshots) | Not part of the build |

### 7.2 Catalogue vs runtime discrepancies

| Catalogue | Runtime observation |
| --- | --- |
| `AgeI.json` → `ages[2..5]` | Listed but never reachable. |
| `AgeI.json` → `stations` only `research_table` | Matches code; no others exist. |
| `Crafting/AgeI.json` → `stations.research_table`, `storage_chest` | Registered; no recipe uses them as a station. |
| `Resources/Building/cooking_spit_2.asset` | `model` empty; placeholder solids used. |
| `Resources/Building/*.asset` `research: workbench` | Engram `workbench` exists. Matches. |
| `Items` table `FlintFlake` | Retired; `Items.Known` excludes it. |
| `Items` `Mushroom`, `Wildflower`, `Feather`, `AnimalFat` | Produced, not consumed. |
| `Knowledge` `flint_knife` legacy `flint_flakes` | Migration only. |
| `Assets/Primal/Prefabs/Artifacts` (13) and `Prefabs/Abandoned` (28) | Exist; no placed instances in `Game.unity` or `MainMenu.unity`. |
| `Resources/Weapons/*.fbx` | Exist in `Assets/Resources/Weapons`, not in `Assets/Primal/Resources`. Both `Resources` roots are used by `Resources.Load`. |

### 7.3 Key verification files

| Claim | File |
| --- | --- |
| Engram/experiment/discovery counts and text | `Assets/Primal/Resources/Knowledge/AgeI.json` |
| Recipe list and stations | `Assets/Primal/Resources/Crafting/AgeI.json` |
| Item names, kinds, stacking, durability | `Assets/Primal/Scripts/Gameplay/Inventory.cs` (`Items.table`, `CraftDurability`) |
| Edge life, brittleness, armour profiles | `Assets/Primal/Scripts/Gameplay/Anatomy.cs` |
| Weapon mass and balance | `Assets/Primal/Scripts/Gameplay/WeaponProperties.cs` |
| Timber rules | `Assets/Primal/Scripts/Gameplay/Timber.cs` (`TimberRules`) |
| Gathering and knock-outs | `Assets/Primal/Scripts/Gameplay/ResourceField.cs`, `WorldScatter.cs` |
| Animal data | `Assets/Primal/Resources/Wildlife/*.asset` |
| Butchery and carcass model | `Assets/Primal/Scripts/Cooking/Food.cs`, `PlayerButcher.cs`, `FoodWorld.cs` |
| Building assets | `Assets/Primal/Resources/Building/*.asset` |
| Building definition fields | `Assets/Primal/Scripts/Building/BuildingDefinition.cs` |
| Research table | `Assets/Primal/Scripts/Knowledge/Research.cs` (`ResearchTable`, `ResearchRules`) |
| Multiplayer | `Assets/Primal/Scripts/Knowledge/SharedWorldKnowledge.cs`, `Scripts/Gameplay/SharedWorld.cs`, `Scripts/Menu/NetworkLobbyService.cs` |
| Save versioning | `Assets/Primal/Scripts/Core/SaveSystem.cs` |
| Artifact prefab generator | `Assets/Primal/Editor/World/PrimalAbandoned.cs` |

---

## 8. Limits of this audit

- Read-only. No Unity Editor state was read through UnityMCP; the findings come from source, JSON and asset YAML.
- Prefab contents, FBX models, textures and the full scene hierarchy were checked only for presence and references, not for visual correctness.
- Balance numbers (durations, damage, nutrition) are taken from data as written; their in-game feel was not tested.
- Some runtime paths (for example the house-climate formula in `BuildingWorld.cs` and the full cooking-side model) were sampled rather than read line by line. These are marked where they matter.
- Shortest-path counts assume free access to materials that are always available; §4.4 lists the gates that add to them.
