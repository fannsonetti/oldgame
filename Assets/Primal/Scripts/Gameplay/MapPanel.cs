using System.Linq;
using Primal.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// M opens a hand-painted hide map of the terrain, marked with where the player stands and looks; M or Esc closes it.
    /// The map starts blank and fills in around the player as they travel (fog of war), kept per player and per world.
    /// </summary>
    // after PauseMenu (-200), so the Esc that closes the map does not also open the pause menu
    [DefaultExecutionOrder(1000)]
    public sealed partial class MapPanel : MonoBehaviour
    {
        const float Side = 940, Contour = 60, MinorContour = 20;
        /// <summary>World height of the sea surface (PrimalWorldGenerator.WorldSeaY).</summary>
        public const float SeaLevel = -36;
        LocalPlayerInput input; AnatomicalHealth health; PlayerMotor motor;
        GameObject root; RawImage picture; RectTransform marker; Texture2D texture, blank, arrow; float arrowYaw;
        public bool Open => root && root.activeSelf;

        /// <summary>How far around the player the map fills in as they travel, in metres. Cartography gear or later technology can raise it.</summary>
        public float revealRadius = 150;
        /// <summary>Share of a biome's area that, once explored, reveals the rest of it.</summary>
        public const float CompleteShare = .9f;
        const int FogRes = WorldRegions.Res;
        byte[] fog; Texture2D fogTexture; Material fogMaterial; string fogFile;
        readonly int[] regionArea = new int[256], regionSeen = new int[256]; readonly bool[] regionDone = new bool[256];
        bool fogChanged, fogUnsaved; Vector3 lastStamp = Vector3.one * 1e9f; float nextSave;

        public void Bind(LocalPlayerInput localInput)
        {
            input = localInput; health = input.GetComponent<AnatomicalHealth>(); motor = input.GetComponent<PlayerMotor>();
            root = UIFactory.Stretch(transform, "Map").gameObject;
            var veil = UIFactory.Image(root.transform, "Veil", new Color(.03f, .022f, .015f, .85f)); UIFactory.StretchLabel(veil.rectTransform);
            var middle = new Vector2(.5f, .5f);
            var frame = UIFactory.Rect(root.transform, "Map picture", middle, middle, Vector2.zero, new Vector2(Side, Side));
            picture = frame.gameObject.AddComponent<RawImage>(); picture.raycastTarget = false;
            marker = UIFactory.Rect(frame, "You", Vector2.zero, middle, Vector2.zero, Vector2.one * (ArrowSize * ArrowPixel));
            arrow = new Texture2D(ArrowSize, ArrowSize, TextureFormat.RGBA32, false) { name = "Map arrow", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var drawn = marker.gameObject.AddComponent<RawImage>(); drawn.texture = arrow; drawn.raycastTarget = false;
            PaintArrow(0);
            root.SetActive(false);
            picture.enabled = false;
            round = World.Current as Planet.PlanetaryWorld;
            if (round != null) { StartCoroutine(PreparePlanet()); return; } // a planet has its own pages and its own explored map (MapPanelPlanet.cs)
            LoadFog();
            StartCoroutine(Prepare());
        }

        /// <summary>Paints the map in the background as the world loads, a few milliseconds a frame, so opening it costs nothing.</summary>
        System.Collections.IEnumerator Prepare()
        {
            while (!World.Current.Single) yield return null; // the map is of one terrain; a planet's has its own page
            yield return null;
            yield return Paint(World.Current.Single, (map, hide) =>
            {
                picture.texture = texture = map; blank = hide; picture.enabled = true;
                var template = Resources.Load<Material>("MapFog");
                if (template) { fogMaterial = new Material(template); fogMaterial.SetTexture("_Blank", blank); fogMaterial.SetTexture("_Fog", fogTexture); picture.material = fogMaterial; }
                else Debug.LogWarning("[Primal] Resources/MapFog.mat is missing: the map shows without fog of war.");
                fogChanged = true;
            });
        }

        void Update()
        {
            if (!input) return;
            if (round != null) { UpdatePlanet(); return; }
            var world = World.Current.Single;
            // exploration runs whether or not the map is open; a stamp every 2 m of travel
            if (world && motor && (motor.transform.position - lastStamp).sqrMagnitude > 4) { lastStamp = motor.transform.position; Reveal(world, lastStamp); }
            if (fogUnsaved && Time.unscaledTime >= nextSave) { nextSave = Time.unscaledTime + 30; SaveFog(); }
            if (!Open)
            {
                if (Input.GetKeyDown(KeyCode.M) && motor.controlsReady && !input.UiOpen && !input.DebugOpen && !input.Resting && !health.IsIncapacitated && World.Current.Single) SetOpen(true);
            }
            else if (Input.GetKeyDown(KeyCode.M) || Input.GetKeyDown(KeyCode.Escape) || health.IsIncapacitated) SetOpen(false);
            if (!Open) return;
            if (fogChanged && fogMaterial) { fogChanged = false; fogTexture.SetPixelData(fog, 0); fogTexture.Apply(false); } // uploaded only while seen, and only when it changed
            var terrain = World.Current.Single; var size = terrain.terrainData.size;
            var at = motor.transform.position - terrain.transform.position;
            marker.anchoredPosition = new Vector2(Mathf.Clamp01(at.x / size.x), Mathf.Clamp01(at.z / size.z)) * Side;
            float yaw = input.view ? input.view.Yaw : motor.transform.eulerAngles.y; // where the camera looks
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, arrowYaw)) > 2) PaintArrow(yaw);
        }

        internal void SetOpen(bool open)
        {
            root.SetActive(open); input.UiOpen = open;
            if (open) root.transform.SetAsLastSibling(); // above the hotbar
            if (open && round != null) OpenPlanet();
            Cursor.lockState = open ? CursorLockMode.None : CursorLockMode.Locked; Cursor.visible = open;
        }

        // ================================================================ fog of war
        /// <summary>This player's explored mask for this world, one byte per region cell (0 unknown .. 255 seen), and the per-biome tallies.</summary>
        void LoadFog()
        {
            fog = new byte[FogRes * FogRes];
            var save = SaveSystem.Current; var net = NetworkLobbyService.Instance;
            string player = net ? net.LocalId : "local";
            // a file per world and per player: in a shared world every client keeps its own explored map beside its copy of the world
            if (save != null) fogFile = System.IO.Path.Combine(SaveSystem.Folder, save.id + ".explored-" + Safe(player) + ".bin");
            try
            {
                if (fogFile != null && System.IO.File.Exists(fogFile))
                    using (var zip = new System.IO.Compression.GZipStream(System.IO.File.OpenRead(fogFile), System.IO.Compression.CompressionMode.Decompress))
                    { int read = 0, n; while (read < fog.Length && (n = zip.Read(fog, read, fog.Length - read)) > 0) read += n; }
            }
            catch (System.Exception e) { Debug.LogWarning("[Primal] Could not read the explored map, starting blank: " + e.Message); System.Array.Clear(fog, 0, fog.Length); }
            fogTexture = new Texture2D(FogRes, FogRes, TextureFormat.Alpha8, false) { name = "Explored", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var regions = WorldRegions.Map;
            if (regions == null) { Debug.LogWarning("[Primal] Resources/World/Regions.bytes is missing: biome completion is off."); return; }
            for (int k = 0; k < fog.Length; k++) { int r = regions[k]; if (r == WorldRegions.Sea) continue; regionArea[r]++; if (fog[k] >= 128) regionSeen[r]++; }
            for (int r = 0; r < WorldRegions.Sea; r++) if (regionArea[r] > 0 && regionSeen[r] >= regionArea[r] * CompleteShare) regionDone[r] = true;
        }

        static string Safe(string id) { foreach (var c in System.IO.Path.GetInvalidFileNameChars()) id = id.Replace(c, '_'); return id; }

        void SaveFog()
        {
            if (!fogUnsaved || fogFile == null) return;
            fogUnsaved = false;
            try
            {
                System.IO.Directory.CreateDirectory(SaveSystem.Folder);
                string temp = fogFile + ".tmp";
                using (var zip = new System.IO.Compression.GZipStream(System.IO.File.Create(temp), System.IO.Compression.CompressionLevel.Fastest)) zip.Write(fog, 0, fog.Length);
                if (System.IO.File.Exists(fogFile)) System.IO.File.Delete(fogFile);
                System.IO.File.Move(temp, fogFile); // a crash mid-write never leaves a half-written map behind
            }
            catch (System.Exception e) { Debug.LogError("[Primal] Could not save the explored map: " + e.Message); fogUnsaved = true; }
        }

        /// <summary>Marks the ground around <paramref name="at"/> as seen: a ragged disc whose edge wanders with the land, so the known world grows in soft, irregular lobes.</summary>
        void Reveal(Terrain terrain, Vector3 at)
        {
            var size = terrain.terrainData.size; var local = at - terrain.transform.position;
            float cell = size.x / FogRes, cx = local.x / cell - .5f, cz = local.z / cell - .5f, radius = Mathf.Max(revealRadius, cell);
            int reach = Mathf.CeilToInt(radius * 1.35f / cell); var regions = WorldRegions.Map;
            for (int j = Mathf.Max(0, (int)cz - reach); j <= Mathf.Min(FogRes - 1, (int)cz + reach); j++)
            for (int i = Mathf.Max(0, (int)cx - reach); i <= Mathf.Min(FogRes - 1, (int)cx + reach); i++)
            {
                float wx = i * cell, wz = j * cell, d = Mathf.Sqrt((i - cx) * (i - cx) + (j - cz) * (j - cz)) * cell;
                // the edge wanders with the world position, not the angle, so overlapping discs agree on where it lies
                d += (Mathf.PerlinNoise(wx / 23 + 7.3f, wz / 23 + 1.9f) - .5f) * .55f * radius + (Mathf.PerlinNoise(wx / 7 + 3.1f, wz / 7 + 11.7f) - .5f) * .18f * radius;
                float seen = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(radius * .62f, radius * 1.02f, d));
                int k = j * FogRes + i; byte v = (byte)(seen * 255);
                if (v <= fog[k]) continue;
                bool was = fog[k] >= 128; fog[k] = v; fogChanged = fogUnsaved = true;
                if (!was && v >= 128 && regions != null) Count(regions, regions[k]);
            }
        }

        void Count(byte[] regions, int r)
        {
            if (r == WorldRegions.Sea || regionDone[r]) return;
            if (++regionSeen[r] < regionArea[r] * CompleteShare) return;
            // the last tenth of a biome fills itself in; its neighbours stay as they are
            regionDone[r] = true;
            for (int k = 0; k < fog.Length; k++) if (regions[k] == r) fog[k] = 255;
            fogChanged = fogUnsaved = true;
        }

        /// <summary>Charts one biome region, or the whole map when <paramref name="region"/> is negative (console "revealmap").</summary>
        public void RevealRegion(int region)
        {
            if (round != null) { RevealPlanetRegion(region); return; }
            var regions = WorldRegions.Map;
            for (int k = 0; k < fog.Length; k++) if (region < 0 || regions != null && regions[k] == region) fog[k] = 255;
            for (int r = 0; r < WorldRegions.Sea; r++) if (region < 0 || r == region) { regionDone[r] = true; regionSeen[r] = regionArea[r]; }
            fogChanged = fogUnsaved = true;
        }

        /// <summary>Explored share of a biome region, 0..1.</summary>
        public float Explored(int region) => regionDone[region] ? 1 : regionArea[region] > 0 ? regionSeen[region] / (float)regionArea[region] : 0;

        // ================================================================ painting
        const int Res = 512; // few, hard pixels: the same grain as the world
        static readonly Color Hide = new Color(.78f, .65f, .45f), Ink = new Color(.19f, .12f, .07f), Sea = new Color(.47f, .45f, .36f), Fresh = new Color(.27f, .45f, .52f);
        const byte Land = 0, Salt = 1, River = 2;

        // ponytail: painted once per session and cached; repaint if the world ever changes while playing
        /// <summary>The painted map and the blank hide that stands in for unexplored ground (same torn edge and mottling, no drawing).</summary>
        static System.Collections.IEnumerator Paint(Terrain terrain, System.Action<Texture2D, Texture2D> done)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool Spent() => clock.ElapsedMilliseconds >= 4;
            var data = terrain.terrainData; var kind = WaterKinds(terrain); var water = kind.Select(k => k != Land).ToArray();
            float seaLevel = SeaLevel - terrain.transform.position.y, metres = data.size.x / Res;
            // the control textures, not GetAlphamaps: the float array for a 2048 px, 20 layer splat is 300 MB
            var splats = data.alphamapTextures; var control = new Color32[splats.Length][];
            for (int c = 0; c < splats.Length; c++) { yield return null; control[c] = splats[c].GetPixels32(); }
            yield return null; clock.Restart();
            var pigment = new Color[data.alphamapLayers];
            for (int l = 0; l < pigment.Length; l++)
            {
                var p = terrain.materialTemplate && terrain.materialTemplate.HasProperty("_Color" + l) ? terrain.materialTemplate.GetColor("_Color" + l) : Hide;
                pigment[l] = Color.Lerp(p, Color.white * p.grayscale, .38f); // earth pigments, not paint: biomes read apart without shouting
            }
            var height = new float[Res * Res];
            for (int y = 0; y < Res; y++)
            {
                for (int x = 0; x < Res; x++) height[y * Res + x] = data.GetInterpolatedHeight((x + .5f) / Res, (y + .5f) / Res);
                if (Spent()) { yield return null; clock.Restart(); }
            }
            var offshore = DistanceFrom(water, false);
            yield return null; clock.Restart();

            var pixels = new Color32[Res * Res]; var hide = new Color32[Res * Res];
            var bare = Color.Lerp(Hide, Ink, .52f); // unexplored: the same hide, darkened and empty
            for (int y = 0; y < Res; y++) for (int x = 0; x < Res; x++)
            {
                int i = y * Res + x, left = y * Res + Mathf.Max(x - 1, 0), right = y * Res + Mathf.Min(x + 1, Res - 1), down = Mathf.Max(y - 1, 0) * Res + x, up = Mathf.Min(y + 1, Res - 1) * Res + x;
                bool shore = water[left] != water[i] || water[right] != water[i] || water[down] != water[i] || water[up] != water[i];
                float blot = Mathf.PerlinNoise(x / 60f, y / 60f), grain = Mathf.PerlinNoise(x / 4f + 31, y / 4f + 17);
                uint hash = (uint)(x * 73856093) ^ (uint)(y * 19349663); hash ^= hash >> 13; hash *= 0x5bd1e995; hash ^= hash >> 15; float dice = (hash & 0xFFFF) / 65536f;
                Color c;
                if (water[i])
                {
                    bool sea = kind[i] == Salt;
                    c = sea ? Color.Lerp(Sea, Hide, Mathf.Clamp01(1 - offshore[i] / 30f) * .45f) : Fresh;
                    int ring = (int)(offshore[i] + blot * 3);
                    if (sea && (ring == 6 || ring == 13 || ring == 22)) c = Color.Lerp(c, Ink, ring == 6 ? .35f : .2f); // ripples drawn around the coast
                    if (sea && shore) c = Color.Lerp(c, Ink, .5f); // rivers are too thin to outline
                }
                else
                {
                    int ax = x * data.alphamapWidth / Res, ay = y * data.alphamapHeight / Res;
                    var ground = Color.black; float forest = 0, marsh = 0, dry = 0;
                    for (int l = 0; l < pigment.Length; l++)
                    {
                        var w = control[l / 4][ay * data.alphamapWidth + ax];
                        float s = (l % 4 == 0 ? w.r : l % 4 == 1 ? w.g : l % 4 == 2 ? w.b : w.a) / 255f; if (s <= 0) continue;
                        ground += pigment[l] * s;
                        if (l < Biomes.Count) { var b = Biomes.All[l]; forest += s * Mathf.Clamp01(b.trees / .8f); marsh += s * b.reeds; dry += s * (b.cacti * 30 + (l == Biomes.Desert || l == Biomes.Sand ? 1 : 0)); }
                    }
                    c = Color.Lerp(Hide, ground, .55f); // the land's own colour, soaked into the hide
                    float dx = (height[right] - height[left]) / (2 * metres), dz = (height[up] - height[down]) / (2 * metres);
                    float light = (dx - dz) * .7f; // sun from the north-west
                    c *= 1 + Mathf.Clamp(light * 2.2f, -.22f, .16f); // soft relief even on gentle ground
                    if (light < -.2f) c = Color.Lerp(c, Ink, light < -.55f ? .4f : .2f);
                    else if (light > .25f) c = Color.Lerp(c, Color.Lerp(Hide, Color.white, .5f), .3f);
                    if (light < -.3f && (x + y) % 5 == 0) c = Color.Lerp(c, Ink, .45f); // charcoal hatching on shadowed slopes
                    float above = height[i] - seaLevel;
                    int band = Mathf.FloorToInt(above / Contour), minor = Mathf.FloorToInt(above / MinorContour);
                    if (band != Mathf.FloorToInt((height[right] - seaLevel) / Contour) || band != Mathf.FloorToInt((height[up] - seaLevel) / Contour)) c = Color.Lerp(c, Ink, .3f);
                    else if (minor != Mathf.FloorToInt((height[right] - seaLevel) / MinorContour) || minor != Mathf.FloorToInt((height[up] - seaLevel) / MinorContour)) c = Color.Lerp(c, Ink, .13f);
                    // a cartographer's marks, sparse enough to stay texture: tree dots, marsh dashes, sand stipple
                    if (forest > .35f && dice < (forest - .35f) * .32f) c = Color.Lerp(c, Ink, .38f);
                    else if (marsh > .3f && y % 3 == 0 && (x + (int)(blot * 9) + y / 3 * 5) % 7 < 2) c = Color.Lerp(c, Ink, .26f);
                    else if (dry > .5f && dice < .05f) c = Color.Lerp(c, Ink, .2f);
                    if (shore) c = kind[left] == River || kind[right] == River || kind[down] == River || kind[up] == River ? Color.Lerp(c, Ink, .45f) : Ink;
                }
                // mottled, worn hide with a torn, darkened edge
                pixels[i] = Paper.Finish(c, x, y, Res, Res, blot, grain, Ink); // shared with the inventory's sheets
                hide[i] = Paper.Finish(bare, x, y, Res, Res, blot, grain, Ink);
                if (x == Res - 1 && Spent()) { yield return null; clock.Restart(); }
            }
            var map = new Texture2D(Res, Res, TextureFormat.RGBA32, false) { name = "World map", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            map.SetPixels32(pixels); map.Apply();
            var empty = new Texture2D(Res, Res, TextureFormat.RGBA32, false) { name = "Blank map", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            empty.SetPixels32(hide); empty.Apply();
            done(map, empty);
        }

        /// <summary>Land, sea or river/lake per map pixel: a top-down render with the water meshes flooded in flat colours (they are not CPU-readable).</summary>
        static byte[] WaterKinds(Terrain terrain)
        {
            var size = terrain.terrainData.size;
            var shader = Shader.Find("Primal/PS1 Unlit");
            var salt = new Material(shader) { color = Color.magenta };
            var sweet = new Material(Shader.Find("Primal/PS1 Water")) { color = Color.cyan }; sweet.SetFloat("_Mask", 1); // flat: freshwater vertex colours are depth/foam/speed data
            var renderers = FindObjectsOfType<MeshRenderer>().Where(r => r.transform.parent && r.transform.parent.name == "Water").ToArray();
            var materials = renderers.Select(r => r.sharedMaterial).ToArray();
            const int Fine = 4; // rendered finer, then a map pixel is river if any of its samples is: brooks are narrower than a pixel
            var target = RenderTexture.GetTemporary(Res * Fine, Res * Fine, 24);
            var eye = new GameObject("Map camera").AddComponent<Camera>(); eye.enabled = false;
            eye.orthographic = true; eye.orthographicSize = size.z * .5f; eye.aspect = size.x / size.z;
            eye.transform.SetPositionAndRotation(terrain.transform.position + new Vector3(size.x * .5f, size.y + 100, size.z * .5f), Quaternion.Euler(90, 0, 0));
            eye.nearClipPlane = 1; eye.farClipPlane = size.y + 200; eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.black; eye.allowMSAA = false; eye.targetTexture = target;
            float fog = Shader.GetGlobalFloat("_PS1_FogDensity"); var snap = Shader.GetGlobalVector("_PS1_SnapRes"); bool sceneFog = RenderSettings.fog;
            Shader.SetGlobalFloat("_PS1_FogDensity", 0); Shader.SetGlobalVector("_PS1_SnapRes", Vector4.zero); RenderSettings.fog = false;
            // rivers and lakes are floated above the land for the picture: seen from this high, terrain LOD swallows shallow channels
            var lift = Vector3.up * 25;
            var frontier = GameObject.Find("Early Access Frontier"); bool frontierShown = frontier && frontier.activeSelf; if (frontierShown) frontier.SetActive(false); // the wall is not geography
            // the wetland's sheet stays put: it spans the whole swamp and only the terrain above it draws its shores
            bool Lifted(MeshRenderer r) => r.name != "Ocean" && r.name != "Wetland Pools";
            float pixelError = terrain.heightmapPixelError; terrain.heightmapPixelError = 1;
            foreach (var r in renderers) { r.sharedMaterial = r.name == "Ocean" ? salt : sweet; if (Lifted(r)) r.transform.position += lift; }
            eye.Render();
            for (int i = 0; i < renderers.Length; i++) { renderers[i].sharedMaterial = materials[i]; if (Lifted(renderers[i])) renderers[i].transform.position -= lift; }
            terrain.heightmapPixelError = pixelError;
            if (frontierShown) frontier.SetActive(true);
            Shader.SetGlobalFloat("_PS1_FogDensity", fog); Shader.SetGlobalVector("_PS1_SnapRes", snap); RenderSettings.fog = sceneFog;
            var previous = RenderTexture.active; RenderTexture.active = target;
            var read = new Texture2D(Res * Fine, Res * Fine, TextureFormat.RGB24, false); read.ReadPixels(new Rect(0, 0, Res * Fine, Res * Fine), 0, 0);
            var fine = read.GetPixels32().Select(p => p.b < 128 ? Land : p.r > 128 && p.g < 80 ? Salt : p.g > 128 && p.r < 80 ? River : Land).ToArray();
            var seen = new byte[Res * Res];
            for (int j = 0; j < Res; j++)
                for (int i = 0; i < Res; i++)
                {
                    byte kind = fine[(j * Fine + Fine / 2) * Res * Fine + i * Fine + Fine / 2]; // the sea keeps its centre sample
                    for (int b = 0; b < Fine && kind != River; b++) for (int a = 0; a < Fine; a++) if (fine[(j * Fine + b) * Res * Fine + i * Fine + a] == River) { kind = River; break; }
                    seen[j * Res + i] = kind;
                }
            RenderTexture.active = previous; eye.targetTexture = null; RenderTexture.ReleaseTemporary(target);
            Destroy(eye.gameObject); Destroy(salt); Destroy(sweet); Destroy(read);
            // widen rivers by a pixel so the thin ones do not break up
            var kinds = (byte[])seen.Clone();
            for (int i = Res; i < kinds.Length - Res; i++) if (seen[i] == Land && (seen[i - 1] == River || seen[i + 1] == River || seen[i - Res] == River || seen[i + Res] == River)) kinds[i] = River;
            return kinds;
        }

        /// <summary>Rough pixel distance from every cell to the nearest one whose mask equals <paramref name="value"/> (two chamfer sweeps).</summary>
        static float[] DistanceFrom(bool[] mask, bool value)
        {
            var d = mask.Select(m => m == value ? 0f : Res * 2f).ToArray();
            for (int pass = 0; pass < 2; pass++)
            {
                int step = pass == 0 ? 1 : -1;
                for (int n = 0; n < d.Length; n++)
                {
                    int i = pass == 0 ? n : d.Length - 1 - n, x = i % Res, y = i / Res;
                    bool x0 = x - step >= 0 && x - step < Res, x1 = x + step >= 0 && x + step < Res, y0 = y - step >= 0 && y - step < Res;
                    if (x0) d[i] = Mathf.Min(d[i], d[i - step] + 1);
                    if (y0) d[i] = Mathf.Min(d[i], d[i - step * Res] + 1);
                    if (x0 && y0) d[i] = Mathf.Min(d[i], d[i - step * Res - step] + 1.414f);
                    if (x1 && y0) d[i] = Mathf.Min(d[i], d[i - step * Res + step] + 1.414f);
                }
            }
            return d;
        }

        // ================================================================ the player's marker
        const int ArrowSize = 37, Middle = ArrowSize / 2; const float ArrowPixel = 3; // odd size: the middle pixel is the player

        /// <summary>A knapped flint point with an amber wedge of sight, drawn pixel by pixel at the heading, so the pixels stay square to the map.</summary>
        void PaintArrow(float yaw)
        {
            arrowYaw = yaw;
            float sin = Mathf.Sin(yaw * Mathf.Deg2Rad), cos = Mathf.Cos(yaw * Mathf.Deg2Rad);
            Vector2 tip = new Vector2(0, 4.3f), left = new Vector2(-3.4f, -3), notch = new Vector2(0, -1), right = new Vector2(3.4f, -3);
            // pixel offset from the middle, turned into the arrow's own frame (y = ahead)
            Vector2 Local(int x, int y) => new Vector2((x - Middle) * cos - (y - Middle) * sin, (x - Middle) * sin + (y - Middle) * cos);
            bool Flint(int x, int y) { var p = Local(x, y); return Inside(p, tip, left, notch) || Inside(p, tip, notch, right); }
            var pixels = new Color32[ArrowSize * ArrowSize];
            for (int y = 0; y < ArrowSize; y++) for (int x = 0; x < ArrowSize; x++)
            {
                var p = Local(x, y); Color c = Color.clear;
                if (Flint(x, y)) c = p.x < 0 ? Theme.Text : HudStyle.Accent; // two facets, lit from one side
                else if (Flint(x - 1, y) || Flint(x + 1, y) || Flint(x, y - 1) || Flint(x, y + 1)) c = Ink;
                else if (p.magnitude <= Middle && Mathf.Abs(Mathf.Atan2(p.x, p.y)) <= 35 * Mathf.Deg2Rad)
                { c = HudStyle.Accent; c.a = p.magnitude < 8 ? .6f : p.magnitude < 13 ? .38f : .18f; } // fades in hard steps
                pixels[y * ArrowSize + x] = c;
            }
            arrow.SetPixels32(pixels); arrow.Apply(false);
        }

        static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float Cross(Vector2 from, Vector2 to) => (to.x - from.x) * (p.y - from.y) - (to.y - from.y) * (p.x - from.x);
            float s = Cross(a, b), t = Cross(b, c), u = Cross(c, a);
            return (s >= 0 && t >= 0 && u >= 0) || (s <= 0 && t <= 0 && u <= 0);
        }

        void OnApplicationQuit() => SaveFog();
        void OnDestroy() { SaveFog(); if (texture) Destroy(texture); if (blank) Destroy(blank); if (arrow) Destroy(arrow); if (fogTexture) Destroy(fogTexture); if (fogMaterial) Destroy(fogMaterial); DestroyPages(); }
    }
}
