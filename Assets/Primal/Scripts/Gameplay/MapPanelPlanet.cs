using System;
using System.Collections;
using System.Diagnostics;
using System.Threading.Tasks;
using Primal.Planet;
using Primal.UI;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// The map on a planet (a partial of <see cref="MapPanel"/>). A planet has no terrain to paint, so its three pages come from
    /// <see cref="PlanetMap"/>: a Mercator page between 80° north and south, and a page from above each pole. Every page is looked
    /// up in the plan's own cells, so it shows the land the ground is built from. The explored map is one byte per plan cell
    /// (16 m), so it is the same on every page. Left and Right (or Q and E) turn the page.
    /// </summary>
    public sealed partial class MapPanel
    {
        enum Page { Mercator, North, South }
        const int PlanetSide = 512;
        /// <summary>Metres ahead of the player used to read which way the arrow points on a page.</summary>
        const float AheadMetres = 24;

        sealed class PlanetPage
        {
            public Texture2D map, blank, mask; public Material material; public int[] cells; public int width, height; public bool maskStale = true;
        }

        Planet.PlanetaryWorld round; WorldPlan plan; PlanetPage[] pages; Page page; Text pageName; float planetReveal; bool pagesReady;

        // ================================================================ opening
        IEnumerator PreparePlanet()
        {
            while (!round.Planet || round.Planet.Plan == null) yield return null;
            plan = round.Planet.Plan; yield return null;
            planetReveal = Mathf.Max(revealRadius, (float)(2 * Math.PI * plan.Surface.Radius / PlanetSide * 5)); // a disc smaller than a few map pixels would not show; set before the first stamp
            LoadPlanetFog();
            // longest in the background: finding the cell under each pixel is the slow part (see PlanetMap)
            var views = new[] { (Page.Mercator, 0.0), (Page.North, 90), (Page.South, -90) }; var made = pages = new PlanetPage[3];
            var work = Task.Run(() =>
            {
                var done = new (Color32[] pixels, int[] cells, int width, int height)[3];
                int high = PlanetMap.HeightFor(PlanetSide);
                done[0].pixels = PlanetMap.Mercator(plan, PreviewMode.Natural, PlanetSide, high, out done[0].cells); done[0].width = PlanetSide; done[0].height = high;
                for (int v = 1; v < 3; v++) { done[v].pixels = PlanetMap.Globe(plan, PreviewMode.Natural, PlanetSide, views[v].Item2, 0, out done[v].cells); done[v].width = done[v].height = PlanetSide; }
                return done;
            });
            while (!work.IsCompleted) yield return null;
            if (work.IsFaulted) { UnityEngine.Debug.LogError("[Primal] Could not draw the planet's map: " + work.Exception.GetBaseException().Message); yield break; }
            var drawn = work.Result; var template = Resources.Load<Material>("MapFog");
            if (!template) UnityEngine.Debug.LogWarning("[Primal] Resources/MapFog.mat is missing: the map shows without fog of war.");
            for (int v = 0; v < 3; v++)
            {
                var item = made[v] = new PlanetPage { cells = drawn[v].cells, width = drawn[v].width, height = drawn[v].height };
                yield return Develop(item, drawn[v].pixels, v != 0);
                item.mask = new Texture2D(item.width, item.height, TextureFormat.Alpha8, false) { name = "Explored " + views[v].Item1, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                if (template) { item.material = new Material(template); item.material.SetTexture("_Blank", item.blank); item.material.SetTexture("_Fog", item.mask); }
            }
            picture.enabled = true; pagesReady = true; ShowPage(page);
        }

        /// <summary>Soaks the plan's colours into the hide, as the map of a terrain is, with the same mottling and torn edge; a few milliseconds a frame.</summary>
        static IEnumerator Develop(PlanetPage item, Color32[] source, bool disc)
        {
            var clock = Stopwatch.StartNew(); int w = item.width, h = item.height;
            var pixels = new Color32[w * h]; var hide = new Color32[w * h]; var bare = Color.Lerp(Hide, Ink, .52f);
            bool Empty(int x, int y) => x < 0 || y < 0 || x >= w || y >= h || item.cells[y * w + x] < 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x; if (item.cells[i] < 0) continue; // outside the globe: clear
                    float blot = Mathf.PerlinNoise(x / 60f, y / 60f), grain = Mathf.PerlinNoise(x / 4f + 31, y / 4f + 17);
                    Color c = Color.Lerp(Hide, (Color)source[i], .7f);
                    if (disc && (Empty(x - 1, y) || Empty(x + 1, y) || Empty(x, y - 1) || Empty(x, y + 1))) c = Ink; // the planet's limb
                    pixels[i] = Paper.Finish(c, x, y, w, h, blot, grain, Ink);
                    hide[i] = Paper.Finish(bare, x, y, w, h, blot, grain, Ink);
                }
                if (clock.ElapsedMilliseconds >= 4) { yield return null; clock.Restart(); }
            }
            item.map = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Planet map", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            item.map.SetPixels32(pixels); item.map.Apply();
            item.blank = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "Blank planet map", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            item.blank.SetPixels32(hide); item.blank.Apply();
        }

        // ================================================================ every frame
        Vector3 lastPlanetStamp = Vector3.one * 1e9f;

        void UpdatePlanet()
        {
            if (!motor) return;
            float yaw = input.view ? input.view.Yaw : motor.transform.eulerAngles.y; // where the camera looks
            bool placed = round.Canonical(motor.transform.position, yaw, out var place);
            if (fog != null && placed && !round.Planet.SuppressExploration && (motor.transform.position - lastPlanetStamp).sqrMagnitude > 4) { lastPlanetStamp = motor.transform.position; RevealPlanet(place); }
            if (fogUnsaved && Time.unscaledTime >= nextSave) { nextSave = Time.unscaledTime + 30; SaveFog(); }
            if (!Open)
            {
                if (Input.GetKeyDown(KeyCode.M) && pagesReady && motor.controlsReady && !input.UiOpen && !input.DebugOpen && !input.Resting && !health.IsIncapacitated) SetOpen(true);
                return;
            }
            if (Input.GetKeyDown(KeyCode.M) || Input.GetKeyDown(KeyCode.Escape) || health.IsIncapacitated) { SetOpen(false); return; }
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.E)) Turn(1);
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.Q)) Turn(-1);
            var current = pages[(int)page];
            if (fogChanged) { fogChanged = false; foreach (var p in pages) if (p != null) p.maskStale = true; }
            if (current.maskStale) UploadMask(current);
            PlaceMarker(placed, place, current);
        }

        /// <summary>Opens at the page that holds the player.</summary>
        void OpenPlanet()
        {
            float yaw = input.view ? input.view.Yaw : motor.transform.eulerAngles.y;
            if (round.Canonical(motor.transform.position, yaw, out var place)) { var d = plan.Surface.Direction(place.x, place.z); ShowPage(PageHolding(d.x, d.y, d.z)); }
            else ShowPage(page);
        }

        static Page PageHolding(double x, double y, double z)
        {
            double latitude = Math.Asin(Math.Max(-1, Math.Min(1, z))) * 180 / Math.PI;
            return latitude > PlanetMap.Limit ? Page.North : latitude < -PlanetMap.Limit ? Page.South : Page.Mercator;
        }

        internal void Turn(int by) => ShowPage((Page)(((int)page + by + 3) % 3));

        void ShowPage(Page to)
        {
            page = to; var item = pages != null ? pages[(int)to] : null; if (item == null || !item.map) return;
            picture.texture = item.map; picture.material = item.material ? item.material : picture.defaultMaterial;
            picture.rectTransform.sizeDelta = new Vector2(Side, Side * item.height / item.width);
            item.maskStale = true;
            if (!pageName) pageName = MakePageName();
            pageName.text = (to == Page.Mercator ? "The world, from 80° south to 80° north" : to == Page.North ? "Above the north pole" : "Above the south pole") + "   ◄ ►";
        }

        Text MakePageName()
        {
            var holder = UIFactory.Rect(root.transform, "Page name", new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 28), new Vector2(900, 36));
            return UIFactory.Label(holder, "", Theme.Serif, 22, Theme.Text, TextAnchor.MiddleCenter);
        }

        void UploadMask(PlanetPage item)
        {
            item.maskStale = false;
            if (fog == null) return;
            var data = new byte[item.cells.Length];
            for (int k = 0; k < data.Length; k++) { int c = item.cells[k]; if (c >= 0) data[k] = fog[c]; }
            item.mask.SetPixelData(data, 0); item.mask.Apply(false);
        }

        // ================================================================ the player's marker
        void PlaceMarker(bool placed, Place place, PlanetPage item)
        {
            if (!placed || !Project(place.x, place.z, place.yaw, out var at, out float heading)) { marker.gameObject.SetActive(false); return; }
            marker.gameObject.SetActive(true);
            marker.anchoredPosition = new Vector2(at.x * Side, at.y * Side * item.height / item.width);
            if (Mathf.Abs(Mathf.DeltaAngle(heading, arrowYaw)) > 2) PaintArrow(heading);
        }

        /// <summary>Where a canonical place lies on the page shown, 0..1 across it, and which way a heading there points on the page (degrees clockwise from the top).</summary>
        bool Project(double x, double z, float yaw, out Vector2 at, out float heading)
        {
            at = default; heading = 0; var item = pages[(int)page];
            float s = Mathf.Sin(yaw * Mathf.Deg2Rad), c = Mathf.Cos(yaw * Mathf.Deg2Rad);
            var here = plan.Surface.Direction(x, z); var ahead = plan.Surface.Direction(x + s * AheadMetres, z + c * AheadMetres);
            if (!OnPage(here, out double u, out double v) || !OnPage(ahead, out double au, out double av)) return false;
            if (page == Page.Mercator) { au -= u; au -= Math.Round(au); au += u; } // ahead may lie across the seam at longitude 180
            at = new Vector2((float)u, (float)v);
            heading = Mathf.Atan2((float)(au - u) * item.width, (float)(av - v) * item.height) * Mathf.Rad2Deg;
            return true;
        }

        bool OnPage((double x, double y, double z) d, out double u, out double v)
        {
            u = v = 0;
            if (page == Page.Mercator) { (u, v) = PlanetMap.ToMap(d.x, d.y, d.z); return v >= 0 && v <= 1; }
            if (page == Page.North) { if (d.z < 0) return false; u = (d.y + 1) / 2; v = (-d.x + 1) / 2; return true; }
            if (d.z > 0) return false;
            u = (d.y + 1) / 2; v = (d.x + 1) / 2; return true;
        }

        // ================================================================ fog of war
        void LoadPlanetFog()
        {
            fog = new byte[plan.Cells];
            var save = SaveSystem.Current; var net = NetworkLobbyService.Instance; string player = net ? net.LocalId : "local";
            if (save != null) fogFile = System.IO.Path.Combine(SaveSystem.Folder, save.id + ".explored-" + Safe(player) + ".bin");
            try
            {
                if (fogFile != null && System.IO.File.Exists(fogFile))
                    using (var zip = new System.IO.Compression.GZipStream(System.IO.File.OpenRead(fogFile), System.IO.Compression.CompressionMode.Decompress))
                    { int read = 0, n; while (read < fog.Length && (n = zip.Read(fog, read, fog.Length - read)) > 0) read += n; }
            }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[Primal] Could not read the explored map, starting blank: " + e.Message); Array.Clear(fog, 0, fog.Length); }
        }

        /// <summary>The same ragged disc as on a terrain, laid over the plan's cells by walking distance. Its edge follows each cell's canonical place, so every machine and every lap draws it alike.</summary>
        void RevealPlanet(Place at)
        {
            double cell = WorldPlan.Cell; int centre = plan.Index(at.x, at.z);
            double ox = at.x - (Math.Floor(at.x / cell) + .5) * cell, oz = at.z - (Math.Floor(at.z / cell) + .5) * cell; // metres from the middle of the cell the player stands in
            float radius = planetReveal; int reach = Mathf.Min(Mathf.CeilToInt(radius * 1.35f / (float)cell), plan.N / 2 - 1);
            for (int dz = -reach; dz <= reach; dz++)
            for (int dx = -reach; dx <= reach; dx++)
            {
                int k = plan.Step(centre, dx, dz); var c = plan.Centre(k);
                float d = (float)Math.Sqrt((dx * cell - ox) * (dx * cell - ox) + (dz * cell - oz) * (dz * cell - oz));
                float wx = (float)c.x, wz = (float)c.z;
                d += (Mathf.PerlinNoise(wx / 23 + 7.3f, wz / 23 + 1.9f) - .5f) * .55f * radius + (Mathf.PerlinNoise(wx / 7 + 3.1f, wz / 7 + 11.7f) - .5f) * .18f * radius;
                float seen = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(radius * .62f, radius * 1.02f, d));
                byte v = (byte)(seen * 255);
                if (v <= fog[k]) continue;
                fog[k] = v; fogChanged = fogUnsaved = true;
            }
        }

        /// <summary>Console "revealmap": the whole planet, or the cells of one biome.</summary>
        void RevealPlanetRegion(int region)
        {
            if (fog == null) return;
            for (int k = 0; k < fog.Length; k++) if (region < 0 || plan.region[k] == region) fog[k] = 255;
            fogChanged = fogUnsaved = true;
        }

        // ================================================================ for checks (PlanetLookTrial)
        internal bool PagesReady => pagesReady;
        /// <summary>Plan cells seen so far.</summary>
        internal int CellsExplored { get { int n = 0; if (fog != null) foreach (byte b in fog) if (b > 0) n++; return n; } }
        /// <summary>The page shown, and the plan cell drawn under the marker; -1 when there is no marker.</summary>
        internal (string page, int cell, double metresPerPixel) MarkerNow() => (page.ToString(), marker.gameObject.activeSelf ? CellAhead(0) : -1, MetresPerPixel);
        double MetresPerPixel { get { if (page != Page.Mercator) return 2 * plan.Globe / PlanetSide; double z = plan.Surface.Direction(round.Planet.Local.Place.x, round.Planet.Local.Place.z).z; return 2 * Math.PI * plan.Globe / PlanetSide * Math.Sqrt(Math.Max(0, 1 - z * z)); } }
        /// <summary>The plan cell some pixels ahead of the marker, the way its arrow points; -1 off the page.</summary>
        internal int CellAhead(float pixels)
        {
            var item = pages[(int)page]; var at = marker.anchoredPosition / Side * item.width; float a = arrowYaw * Mathf.Deg2Rad; at += new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * pixels;
            int x = Mathf.FloorToInt(at.x), y = Mathf.FloorToInt(at.y); if (page == Page.Mercator) x = (x % item.width + item.width) % item.width;
            return x < 0 || y < 0 || x >= item.width || y >= item.height ? -1 : item.cells[y * item.width + x];
        }

        void DestroyPages()
        {
            if (pages == null) return;
            foreach (var p in pages)
            {
                if (p == null) continue;
                if (p.map) Destroy(p.map); if (p.blank) Destroy(p.blank); if (p.mask) Destroy(p.mask); if (p.material) Destroy(p.material);
            }
        }
    }
}
