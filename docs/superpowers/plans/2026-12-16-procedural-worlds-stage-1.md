# Procedural Worlds, Stage 1: Generator and Menu Preview - Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The Create World page can design a procedural world from a seed and sliders, show the real plan of that world live, and save its settings.

**Architecture:** A pure C# generator builds a coarse `WorldPlan` of the whole world (16 m cells) on a background thread. The menu preview only colours that plan, so the preview and the later playable terrain share one algorithm. Settings live in `SaveData.world`; a missing value means the preset map.

**Tech Stack:** Unity 2022.3.62f3, C#, uGUI. No new packages.

**Spec:** `docs/superpowers/specs/2026-12-16-procedural-worlds-design.md`

## Global Constraints

- Unity stays on **2022.3.62f3**.
- All Unity work goes through UnityMCP (`unity_instance="6400"`). If it is not connected, stop and tell the owner.
- After every script change, `read_console` must show no compile errors. Verify each Unity API with `unity_reflect` or `unity_docs` before using it.
- Never open, save or edit `Assets/Scenes/Game.unity`. Never run the world generators under `PRIMAL/World`.
- Work on branch `dagsi/procedural-worlds`. Commit locally after each task, with `.meta` files. Do not push without the owner's word.
- Commit messages end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Generator code uses no `UnityEngine` types, `Mathf`, `System.Random`, `Math.Pow`, `Math.Exp` or trigonometry. `Math.Sqrt`, `Math.Floor` and `Math.Abs` are allowed.
- Generator arithmetic is in `double`, because Mono and IL2CPP can evaluate `float` differently. Stored results are integers.
- Sea level is **-36** everywhere. World size is **4-64 km²**.
- Adding a biome on an existing ground paint must need table rows only.

## Review Focus

1. **Dragging a slider while a preview is still computing:** an older result must never replace a newer one. (Task 7)
2. **Leaving the page mid-computation:** no exception, and no texture written to a closed page. (Task 7)
3. **Create pressed before the preview catches up:** the save holds the values on the sliders, not the last previewed ones. (Task 7)
4. **Unusual seeds** (words, negative numbers, `99999999999`, surrounding spaces): they work, and the same text always gives the same world. (Task 1)
5. **A save with missing or out-of-range settings:** missing opens as preset; out-of-range values are clamped without throwing. (Task 1)

## Files

New, in `Assets/Primal/Scripts/WorldGen/` (namespace `Primal.WorldGen`):

| File | Responsibility |
| --- | --- |
| `WorldSettings.cs` | Saved settings, ranges, defaults, clamping, dimensions |
| `GenNoise.cs` | Integer hash and noise |
| `WorldPlan.cs` | Result arrays, lookups, checksum, coverage |
| `WorldGenerator.cs` | Runs the stages in order, with attempts and cancellation |
| `LandStage.cs` | Landmass, islands, mountains, base height |
| `WaterStage.cs` | Rainfall, lakes, rivers, valleys |
| `BiomeStage.cs`, `BiomeRules.cs` | Final climate, biome table, scoring |
| `StartStage.cs` | Landmasses, start position, grassland guarantee |
| `PlanPainter.cs` | Plan to preview colours |

Also new: `Assets/Primal/Scripts/Menu/WorldPreview.cs` (preview widget) and `Assets/Primal/Editor/Checks/WorldGeneratorChecks.cs` (checks).

Modified: `Core/SaveSystem.cs`, `Menu/Pages/NewGamePage.cs`, `Menu/MenuController.cs`, `Editor/Checks/PrimalMenuVerification.cs`.

## How checks run

The project has no test framework; it uses menu checks, and this plan follows that. `WorldGeneratorChecks` has `[MenuItem("PRIMAL/World/Check World Generator")]`. It writes `PASS`/`FAIL` lines to `Temp/PrimalValidation/WorldGen/results.txt` and logs one summary line: `[World generator checks] N checks; failures: M`.

**"Run the checks"** below means: call `execute_menu_item` with that path, then `read_console`. Passing means `failures: 0`.

`Check(bool ok, string label)` is the assertion helper, as in `BuildingPlayModeChecks`. Before an implementation exists, the expected failure is a compile error naming the missing type.

---

### Task 1: Settings and save field

**Files:** Create `WorldSettings.cs`, `WorldGeneratorChecks.cs`. Modify `Core/SaveSystem.cs` (`SaveData`, `SaveSystem.Create`).

**Interfaces - Produces:**
```csharp
public enum WorldMode { Preset = 0, Procedural = 1 }
[Serializable] public sealed class WorldSettings {
    public WorldMode mode; public int generator;      // generator = version that made the world; 0 for preset
    public int sizeKm2, sea, continents, roughness, mountains, temperature, humidity, vegetation, rivers, islands;
    public static WorldSettings Procedural();          // defaults below
    public WorldSettings Clamped();                    // a copy with every value in range
    public int Chunks { get; }                         // 64 m chunks per side
    public int Side { get; }                           // metres, Chunks * 64
    public bool Same(WorldSettings other);
}
// SaveData:    public WorldGen.WorldSettings world = new WorldGen.WorldSettings();
// SaveSystem:  Create(string worldName, string seed, int difficulty, WorldGen.WorldSettings world = null)
```

All values are whole numbers (percent or km²), so JSON cannot change them.

| Field | Min | Max | Default |
| --- | --- | --- | --- |
| sizeKm2 | 4 | 64 | 16 |
| sea | 15 | 80 | 45 |
| continents, temperature, humidity, rivers | 0 | 100 | 50 |
| roughness, mountains | 0 | 100 | 40 |
| vegetation | 25 | 200 | 100 |
| islands | 0 | 100 | 35 |

- [ ] **Step 1: Write the checks**
```csharp
var old = JsonUtility.FromJson<SaveData>("{\"id\":\"x\",\"seed\":\"7\",\"version\":6}");
Check(old.world != null && old.world.mode == WorldMode.Preset, "A save without settings is the preset map");
var s = WorldSettings.Procedural(); s.sizeKm2 = 37; s.sea = 61;
var back = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(new SaveData { world = s }));
Check(back.world.Same(s), "Settings survive saving");
Check(WorldSettings.Procedural().Side == 4032, "16 km2 is 4032 m");
var wild = new WorldSettings { mode = WorldMode.Procedural, sizeKm2 = 900, sea = -5, vegetation = 0 }.Clamped();
Check(wild.sizeKm2 == 64 && wild.sea == 15 && wild.vegetation == 25 && wild.Side == 8000, "Out-of-range settings are clamped");
Check(SaveSystem.SeedToInt("-12") == -12 && SaveSystem.SeedToInt("0") == 0, "Numeric seeds are used as they are");
Check(SaveSystem.SeedToInt("ab") == (23 * 31 + 'a') * 31 + 'b', "Word seeds keep their formula");
Check(SaveSystem.SeedToInt("99999999999") != SaveSystem.SeedToInt("99999999998"), "Seeds too long for a number still differ");
var made = SaveSystem.Create("Seed check (temporary)", " 42 ", 1);
Check(made.seed == "42" && made.world.mode == WorldMode.Preset, "Seeds are trimmed, and worlds are preset unless asked");
SaveSystem.Delete(made);
```
- [ ] **Step 2: Compile.** Expected: errors for the missing `WorldSettings`.
- [ ] **Step 3: Implement.** `Chunks = (int)Math.Floor(1000 * Math.Sqrt(sizeKm2) / 64 + .5)`. `Create` stores `world ?? new WorldSettings()` and trims the seed text. `CurrentVersion` stays 6.
- [ ] **Step 4: Run the checks.** Expected: `failures: 0`.
- [ ] **Step 5: Commit** `Add world settings to saves`.

### Task 2: Noise

**Files:** Create `GenNoise.cs`.

**Interfaces - Produces:**
```csharp
public static class GenNoise {
    public static uint Hash(int seed, int x, int z);
    public static double Unit(int seed, int x, int z);                  // 0..1 from Hash
    public static double Gradient(int seed, double x, double z);        // about -1..1, smooth, zero at lattice points
    public static double Fbm(int seed, double x, double z, int octaves);   // -1..1, lacunarity 2, gain .5
    public static double Ridged(int seed, double x, double z, int octaves); // 0..1, crests at 1
    public static int Stream(int seed, int index);                      // independent seed per feature
}
```

- [ ] **Step 1: Write the checks**
  - `Hash(1, 2, 3)` equals a literal recorded in the check after the first run, so later edits cannot change it unnoticed.
  - Over 100,000 points of `Fbm(5, x*.37, z*.37, 5)`: all within -1..1, mean within ±0.05.
  - `Gradient` at `x` and `x + 1e-6` differs by less than `1e-4`, including across `x = 0` and `x = -1`.
  - `Stream(9, 1) != Stream(9, 2)`.
- [ ] **Step 2: Compile.** Expected: errors for the missing `GenNoise`.
- [ ] **Step 3: Implement** with unchecked `uint` multiply-xorshift mixing, 8 fixed gradient directions and quintic fade.
- [ ] **Step 4: Run the checks.** Expected: `failures: 0`.
- [ ] **Step 5: Commit** `Add deterministic noise`.

### Task 3: Land and mountains

**Files:** Create `WorldPlan.cs`, `WorldGenerator.cs`, `LandStage.cs`.

**Interfaces**
- Consumes: `WorldSettings.Clamped()`, `Side`; `GenNoise`.
- Produces:
```csharp
public sealed class WorldPlan {
    public const int Cell = 16; public const double SeaLevel = -36; public const byte Sea = 255;
    public readonly int N, Side, Seed; public readonly WorldSettings Settings;
    public short[] height;                        // 1/32 m above sea level; negative is below. Index z * N + x
    public double Metres(int i);                  // height above sea
    public int Index(double x, double z);         // world metres, centred on the origin, clamped to the grid
    public (double x, double z) Centre(int i);
    public double SeaShare { get; }               // 0..1
    public ulong Checksum { get; }                // FNV-1a over every result array
}
public static class WorldGenerator {
    public const int Version = 1;
    public static WorldPlan Build(int seed, WorldSettings settings, CancellationToken cancel = default);
}
```
`N = Side / 16`, so 124 to 500 cells.

**Method (decided):**
- Land potential = warped continent blobs + 5-octave coastline noise + offshore island groups - edge penalty. Continent count runs from 5 at Continent Scale 0 to 1 at 100. Islands are noise-shaped bumps placed along 1-6 shelf lines, never plain circles.
- The outer 3 % of each side is always the lowest ground, so every edge is sea.
- Sort potentials (ties by index). The value at the `sea` percentile becomes the shoreline.
- Mountain ranges are 0-6 warped polylines across land with side ridges. Height falls off with distance to the line, broken by `Ridged` noise. Peaks reach `140 + 10 * side in km` metres.
- A separate low-frequency character map separates plains, rolling hills and plateaus. Roughness scales hill height, not mountain height.

- [ ] **Step 1: Write the checks** (seeds 1-20, default settings unless stated)
  - Two builds have equal `Checksum`, and so does one built inside `Task.Run`. Seeds 1 and 2 differ.
  - Every border cell is below sea level.
  - `Math.Abs(plan.SeaShare - sea / 100.0) < .03` for sea 15, 45 and 80.
  - Mountain cells (above 90 m) in connected groups smaller than 0.05 km² make up under 10 % of all mountain cells across the 20 seeds, so peaks form ranges.
  - Mountains 0 has fewer than a quarter of the mountain cells of mountains 100.
  - At least 35 % of land has a slope under 5°, so worlds are not all hills.
  - A cancelled token makes `Build` throw `OperationCanceledException`.
- [ ] **Step 2: Compile.** Expected: errors for the missing types.
- [ ] **Step 3: Implement** `WorldPlan`, `WorldGenerator.Build`, and `LandStage.Run(WorldPlan plan, CancellationToken cancel)`.
- [ ] **Step 4: Run the checks.** Expected: `failures: 0`.
- [ ] **Step 5: Commit** `Generate land and mountain ranges`.

### Task 4: Rivers and lakes

**Files:** Create `WaterStage.cs`. Modify `WorldPlan.cs`, `WorldGenerator.cs`.

**Interfaces - Produces** (on `WorldPlan`):
```csharp
public byte[] rain;        // 0..255, also the base for final moisture
public int[] down;         // index of the next cell downstream; -1 in the sea
public int[] flow;         // rain-weighted cells draining through this one
public short[] water;      // fresh water surface, same units as height; short.MinValue when dry
public byte[] river;       // width in metres; 0 when not a river
public bool IsLake(int i); // water present and river == 0
```

**Method (decided):**
- Rain = humidity slider + distance to sea + prevailing west wind with rain shadow behind mountains.
- Priority-flood inward from the sea, with ties broken by index. It gives each cell its downstream neighbour, so every river reaches the sea.
- A basin becomes a lake when it is 1-10 m deep and between 2,000 m² and 0.5 km². Smaller basins are filled. Larger or deeper ones are drained by carving along their spill path.
- A cell is a river when its drainage exceeds a threshold that falls from 0.6 km² at River Density 1 to 0.06 km² at 100. River Density 0 gives none.
- Width is `2 + 1.6 * sqrt(drainage / threshold)` metres, at most 40, and never shrinks downstream.
- Valleys are carved around rivers, deeper with flow. Downstream surfaces are lowered where needed, never raised.

- [ ] **Step 1: Write the checks** (seeds 1-20, rivers 50 and 100)
  - Following `down` from every river cell reaches the sea within `N * N` steps.
  - For every river cell, `water[down[i]] <= water[i]` unless `down[i]` is sea, and width never shrinks downstream.
  - Every river or lake surface is above its bed: `water[i] > height[i]`.
  - Each lake has one surface level across all its cells.
  - Rivers 0 gives no river cells. Rivers 100 gives more than rivers 50.
  - At least 18 of the 20 default worlds have a river longer than 1 km.
  - The Task 3 sea share check still passes.
- [ ] **Step 2: Compile.** Expected: errors for the missing members.
- [ ] **Step 3: Implement** `WaterStage.Run(WorldPlan plan, CancellationToken cancel)`, and include the new arrays in `Checksum`.
- [ ] **Step 4: Run the checks.** Expected: `failures: 0`.
- [ ] **Step 5: Commit** `Generate rivers and lakes`.

### Task 5: Climate and biomes

**Files:** Create `BiomeRules.cs`, `BiomeStage.cs`. Modify `WorldPlan.cs`, `WorldGenerator.cs`.

**Interfaces - Produces:**
```csharp
public sealed class BiomeRule {
    public int paint;                                    // Primal.Biomes index, also the region id
    public double tempMin, tempMax, wetMin, wetMax, lowest, highest, slopeMin, slopeMax, coast, weight;
}
public static class BiomeRules { public static readonly BiomeRule[] All; }
// WorldPlan:
public byte[] temperature, moisture;                     // 0..255
public byte[] region;                                    // paint of the best rule; Sea (255) below sea level
public int LandCells { get; }                            // neither sea nor lake
```

Score = `weight - 4 * (temperature overshoot + moisture overshoot) - elevation overshoot / 40 - slope overshoot / 15 - coast overshoot / 40`. Overshoot is the distance outside the rule's range, so some rule always wins. Scores get a small low-frequency noise offset so borders wander.

| Paint | Temp | Wet | Elevation m | Slope ° | Weight |
| --- | --- | --- | --- | --- | --- |
| Grassland | .35-.75 | .30-.65 | 0-140 | 0-25 | 1.0 |
| DrySoil | .65-.95 | .15-.35 | 0-140 | 0-25 | .8 |
| Woodland | .35-.70 | .52-.85 | 0-150 | 0-30 | .95 |
| Taiga | .12-.38 | .35-1 | 0-170 | 0-32 | .95 |
| Rainforest | .68-1 | .75-1 | 0-140 | 0-32 | .9 |
| Swamp | .35-.90 | .78-1 | 0-14 | 0-5 | 1.2 |
| Savanna | .70-1 | .22-.48 | 0-140 | 0-25 | .95 |
| Desert | .75-1 | 0-.22 | 0-140 | 0-25 | 1.0 |
| Badlands | .68-.95 | 0-.25 | 25-160 | 6-40 | .9 |
| Tundra | 0-.22 | 0-.55 | 0-170 | 0-30 | .9 |
| Snow | 0-.14 | .30-1 | 0-999 | 0-38 | 1.0 |
| AlpineMeadow | .12-.45 | .35-1 | 90-200 | 0-25 | 1.05 |
| MountainRock | 0-1 | 0-1 | 60-999 | 24-60 | .9 |
| Limestone | .45-.75 | .25-.50 | 40-140 | 12-30 | .7 |
| Sand, within 40 m of the sea | 0-1 | 0-1 | 0-3 | 0-12 | 1.5 |
| Cliff | 0-1 | 0-1 | 0-999 | 35-90 | 1.4 |

Temperature = slider ± .25 from south to north, minus .5 per 250 m of elevation, ± .08 noise. Moisture = rain plus up to .2 near fresh water.

- [ ] **Step 1: Write the checks** (seeds 1-20)
  - Every land cell has a region below `Biomes.Count`. Sea cells, and only those, are 255.
  - Default worlds average at least 4 regions that each cover 2 % of land or more.
  - Groups smaller than 0.01 km² cover under 3 % of land, not counting Sand, Cliff and MountainRock.
  - Temperature 0 has no Desert, Savanna or Rainforest away from the start. Temperature 100 has no Snow below 100 m.
  - Humidity 0 has more Desert, DrySoil and Badlands together than humidity 100.
  - Appending a test rule with weight 5 makes its paint appear, with no other code changed.
- [ ] **Step 2: Compile.** Expected: errors for the missing types.
- [ ] **Step 3: Implement** `BiomeStage.Run(WorldPlan plan, BiomeRule[] rules, CancellationToken cancel)`.
- [ ] **Step 4: Run the checks.** Expected: `failures: 0`.
- [ ] **Step 5: Commit** `Generate climate and biomes`.

### Task 6: Grassland start, and the full sweep

**Files:** Create `StartStage.cs`. Modify `WorldPlan.cs`, `WorldGenerator.cs`.

**Interfaces - Produces** (on `WorldPlan`): `public int start;` (cell index), `public int attempt;`, `public int[] landmass;` (id per cell, 0 for water, 1 is the largest).

**Method (decided):** Score cells on the largest landmass for flatness over 60 m, distance from the sea and steep ground, and nearness to fresh water. If the best site lacks 0.4 km² of connected grassland, pull temperature and moisture toward .55 / .48 around it, fading out over 600 m, and score biomes again. If it still fails, rebuild with `Stream(seed, 1000 + attempt)`, up to 8 attempts, then throw `InvalidOperationException`. Water, wood, flint and route checks arrive in stage 5.

- [ ] **Step 1: Write the checks**
  - For 200 default seeds, and for every slider at its minimum and maximum with seeds 1-5 at 4, 16 and 64 km²: `Build` succeeds, `region[start]` is Grassland, its connected grassland is at least 0.4 km², ground within 60 m is under 8°, and the start's landmass holds at least a third of all land.
  - Temperature 0 with humidity 0, and 100 with 100, also pass.
  - Checksums of seeds 1, 2 and 3 at default settings equal literals stored in the check. Restart Unity and run again: still equal.
  - Log the average and worst build time at 4, 16 and 64 km².
- [ ] **Step 2: Compile.** Expected: errors for the missing members.
- [ ] **Step 3: Implement** `StartStage.Run(WorldPlan plan, BiomeRule[] rules, CancellationToken cancel)` returning `bool`, and the attempt loop.
- [ ] **Step 4: Run the checks.** Expected: `failures: 0`. If 64 km² takes over 1.5 s, run per-cell loops with `Parallel.For` by row and measure again.
- [ ] **Step 5: Commit** `Guarantee a grassland start`.

### Task 7: Preview and Create World page

**Files:** Create `PlanPainter.cs`, `Menu/WorldPreview.cs`. Modify `NewGamePage.cs`, `MenuController.cs`, `PrimalMenuVerification.cs`.

**Interfaces - Produces:**
```csharp
public enum PreviewMode { Natural, Elevation, Biomes, Temperature }
public static class PlanPainter { public static Color32[] Paint(WorldPlan plan, PreviewMode mode); } // N * N, row 0 is south
public sealed class WorldPreview : MonoBehaviour {
    public static WorldPreview Create(Transform parent, Vector2 topLeft, float size);
    public void Request(int seed, WorldSettings settings, bool now = false);   // waits .25 s unless now
    public void Show(PreviewMode mode);
    public WorldPlan Plan { get; }                // null until one is ready
    public bool Busy { get; }
    public event Action<WorldPlan> Ready;
}
// WorldGenerator:  public static WorldPlan Latest(int seed, WorldSettings settings);  // last finished plan if it matches, else null
// MenuController:  public const string ProceduralScene = "GameProcedural";
//                  string SceneFor(SaveData save);   // gameSceneName for preset, ProceduralScene otherwise
```

`PlanPainter` may use `Color32`. Natural uses `Biomes.All[region].color` with hill shading, river and lake blue, and deeper sea further out. Land darkens toward forest green by `Biomes.All[region].trees * vegetation / 100`, so Vegetation Density shows in the preview. The texture uses point filtering.

**Page layout** (reference width 1340, content from y -200):
- Mode tabs `Preset Map` and `Procedural` at y -200. Preset Map is selected when the page opens, and keeps today's name, seed, survival cards and buttons, moved down 50.
- Procedural, left column (600 wide): name and seed with a `Random` button, then the 10 sliders in the spec's order.
- Procedural, right column (x = Margin + 660, 480 wide): preview, view tabs `Natural / Elevation / Biomes / Temperature`, a stats line, `Regenerate preview`, `Reset to defaults`, a `Survival` option row, `Create World` and `Back`.
- Stats line: `Land 55 %   Water 45 %   4.03 x 4.03 km`. Land excludes sea and lakes.
- `Reset to defaults` resets the sliders and keeps the name and seed. `Random` picks a new seed. An empty seed is filled with a random number when Procedural is chosen, so the preview matches what is created.

**Until stage 2**, `SceneFor` returns a scene that does not exist yet. The current "not configured" path in `StartGame` then shows a message, and a procedural save can never open the handcrafted map.

- [ ] **Step 1: Write the checks**
  - `Paint` returns `N * N` colours in all four modes, and the modes differ from one another.
  - In `PrimalMenuVerification`, the preset flow still passes its existing checks and its save has `world.mode == Preset`.
  - Procedural: three `Request` calls in one frame with sizes 4, 16 and 36 end with `Plan.Settings.sizeKm2 == 36`, and `Ready` fires once.
  - Closing the page while `Busy` logs no error, and the preview texture is unchanged a second later.
  - Set sea to 70 and press Create in the same frame: the save has `sea == 70`, `mode == Procedural` and `generator == WorldGenerator.Version`.
  - `StartGame` on that save shows a status message and loads no scene. The check deletes the save it made.
- [ ] **Step 2: Run both check menus.** Expected: compile errors, then failures for the new page.
- [ ] **Step 3: Implement `PlanPainter`.** Write a contact sheet of seeds 1-12 in all four modes to `Temp/PrimalValidation/WorldGen/sheet.png`.
- [ ] **Step 4: Look at the sheet.** Reject and retune if coasts look circular, mountains look like dots, biomes look speckled, or different seeds look alike. After retuning, rerun every check and update the stored checksums.
- [ ] **Step 5: Implement `WorldPreview`.** Run `Build` in `Task.Run` with a new `CancellationTokenSource` per request, cancel the previous one, and apply results in `Update` only when the request number is still the latest. Log exceptions and show `Could not draw this world.`
- [ ] **Step 6: Implement the page and `SceneFor`,** used in both `StartGame` and `LeaveAndLoad`.
- [ ] **Step 7: Run both check menus.** Expected: `failures: 0` in each.
- [ ] **Step 8: Capture the page** at 1920x1080 and 1280x720 in both modes. Confirm nothing overlaps, and that keyboard navigation reaches every control.
- [ ] **Step 9: Start an existing preset world** and confirm it loads and saves as before.
- [ ] **Step 10: Commit** `Add procedural world creation and preview`.

**Stage 1 is done when** both check menus report `failures: 0`, the owner has seen the contact sheet and the page, and `git status` shows `Game.unity` unchanged.

---

## Later stages

Each gets its own plan when the one before it is finished, because it depends on what that stage's code looks like.

2. **World interface and tiles.** These files read the terrain, water or regions directly and must move to `World.Current`: `BuildingWorld`, `CampsiteEnvironment`, `GrasslandFeatures`, `WaterMap`, `FarmWorld`, `ConsoleCommands`, `GameConsole`, `DenseGrass`, `EarlyAccessFrontier`, `GameplaySession`, `Landmarks`, `MapPanel`, `MushroomMirages`, `PlayerInteraction`, `PlayerSurvival`, `PlayerTemperature`, `ResourceField`, `WorldScatter`, `PS1Renderer`, `WeatherSettings`, `WeatherSystem`, `AnimalField`. The preset comparison is recorded before the first of them changes.
3. **Distribution:** scatter, grass, wildlife.
4. **Water:** river, lake and waterfall meshes, banks, drinking, swimming.
5. **Gameplay placement:** landmarks, dungeon and boss rule support, full validation and repair, `locate`.
6. **Persistence, multiplayer and performance:** including the checksum comparison between the editor and a built game.
