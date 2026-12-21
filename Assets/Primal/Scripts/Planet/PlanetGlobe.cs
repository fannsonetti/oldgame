using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// The whole planet as a globe of square chunks, four ground tiles on a side, cut from the canonical half of the plan (which covers the sphere
    /// exactly once, so the globe has no seams to stitch). Each chunk is built on a worker thread at the level of detail its distance to the
    /// camera asks for, from the same heights, water and paint as the streamed tiles (<see cref="PlanetGround"/>). Meshes carry the shape,
    /// while textures carry the finer colour, water coverage, surface normals and climate. Chunks of different
    /// detail meet over skirts. Where it is drawn, and how flat its middle is, is the shader's business: see OrbitalSurface.shader.
    /// </summary>
    public sealed class PlanetGlobe
    {
        const int ChunkTiles = 4, Workers = 4, UploadsPerFrame = 4;
        const double ChunkMetres = ChunkTiles * PlanetSurface.Tile;
        /// <summary>Quads along a whole chunk, and texels along it, at each level of detail.</summary>
        static readonly int[] Quads = { 8, 16, 32, 64 }, Texels = { 32, 64, 128, 128 };

        sealed class Chunk
        {
            public double x0, z0, w, h; public Vector3 middle; public float span;
            public MeshRenderer renderer; public Mesh mesh; public Texture2D colours, surfaceDetail; public MaterialPropertyBlock block;
            public int lod = -1, want; public Task<Built> task;
        }
        sealed class Built { public int lod, tw, th; public Vector3[] v, n; public Vector4[] t, p; public Vector2[] uv; public int[] tri; public Color32[] px, surfaceDetail; }

        readonly PlanetWorld world; readonly PlanetSurface surface; readonly Chunk[] chunks; readonly Transform root; readonly Color water;
        readonly bool orbitalSurface;
        readonly List<Chunk> done = new List<Chunk>();
        public readonly Material Material;
        /// <summary>Every chunk has been drawn at least coarsely.</summary>
        public bool Ready { get; private set; }
        public int Building { get; private set; }
        public int Detail { get; private set; }

        public PlanetGlobe(PlanetWorld world, Transform parent, Shader surfaceShader = null)
        {
            this.world = world; surface = world.Surface; water = world.waterMaterial ? world.waterMaterial.color : new Color(.16f, .42f, .6f);
            orbitalSurface = !surfaceShader;
            Material = new Material(surfaceShader ? surfaceShader : Shader.Find("Primal/Orbital Surface")) { name = "Orbital globe" };
            if (world.groundMaterial) Material.SetColor("_Color", world.groundMaterial.color);
            root = new GameObject("Orbital Globe").transform; root.SetParent(parent, false); root.position = Vector3.zero;
            int nx = (int)Math.Ceiling(surface.Period / ChunkMetres), nz = (int)Math.Ceiling(surface.Half / ChunkMetres); var list = new List<Chunk>();
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    var c = new Chunk { x0 = i * ChunkMetres, z0 = j * ChunkMetres, block = new MaterialPropertyBlock() };
                    c.w = Math.Min(ChunkMetres, surface.Period - c.x0); c.h = Math.Min(ChunkMetres, surface.Half - c.z0);
                    var m = surface.Direction(c.x0 + c.w / 2, c.z0 + c.h / 2); c.middle = new Vector3((float)m.x, (float)m.y, (float)m.z);
                    foreach (var (fx, fz) in new[] { (0.0, 0.0), (1.0, 0.0), (0.0, 1.0), (1.0, 1.0), (.5, 0.0), (0.0, .5), (1.0, .5), (.5, 1.0) })
                    {
                        var d = surface.Direction(c.x0 + fx * c.w, c.z0 + fz * c.h); c.span = Mathf.Max(c.span, Vector3.Angle(c.middle, new Vector3((float)d.x, (float)d.y, (float)d.z)) * Mathf.Deg2Rad);
                    }
                    var go = new GameObject($"Chunk {i} {j}"); go.transform.SetParent(root, false); go.AddComponent<MeshFilter>();
                    c.renderer = go.AddComponent<MeshRenderer>(); c.renderer.sharedMaterial = Material; c.renderer.enabled = false;
                    c.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; c.renderer.receiveShadows = false;
                    list.Add(c);
                }
            chunks = list.ToArray();
            Debug.Log($"[Primal] Orbital globe: {nx}x{nz} chunks of {ChunkMetres} m on a planet {surface.Period} m around.");
        }

        public bool Shown { get => root.gameObject.activeSelf; set { if (root.gameObject.activeSelf != value) root.gameObject.SetActive(value); } }

        /// <summary>
        /// Picks each chunk's detail by how far the camera is from where the chunk lies on the sphere, starts builds and takes in what is done.
        /// <paramref name="toLocal"/> turns a direction of the planet into local space; <paramref name="centre"/> and <paramref name="radius"/> place the sphere.
        /// <paramref name="detailScale"/> extends the detail ranges for larger presentation views.
        /// </summary>
        public void Update(Vector3 camera, Vector3 centre, float radius, Func<Vector3, Vector3> toLocal, float detailScale = 1)
        {
            int ready = 0; Building = 0; Detail = 0;
            foreach (var c in chunks)
            {
                var up = toLocal(c.middle); var at = centre + up * radius; var to = camera - at; float far = to.magnitude, size = Mathf.Max(1, c.span * radius);
                bool behind = Vector3.Dot(to, up) < -size; float ratio = far / (size * detailScale);
                c.want = behind ? 0 : ratio < 2.5f ? 3 : ratio < 5 ? 2 : ratio < 10 ? 1 : 0;
                if (c.task != null) { Building++; if (c.task.IsCompleted) done.Add(c); }
                if (c.lod >= 0) ready++; if (c.lod == 3) Detail++;
            }
            int uploads = 0;
            foreach (var c in done)
            {
                if (uploads >= UploadsPerFrame) break;
                if (c.task.IsFaulted) { Debug.LogException(c.task.Exception); c.task = null; continue; }
                Take(c, c.task.Result); c.task = null; uploads++;
            }
            done.Clear();
            Ready = ready == chunks.Length;
            // start new builds: chunks with nothing first, then the nearest of those whose detail is wrong
            for (int free = Workers - Building; free > 0; free--)
            {
                Chunk best = null; float score = float.MaxValue;
                foreach (var c in chunks)
                {
                    if (c.task != null || c.want == c.lod) continue;
                    float s = c.lod < 0 ? -1000 + c.want : (c.want < c.lod ? 50 : 0) - c.want * 10 + (toLocal(c.middle) * radius + centre - camera).magnitude / (radius * 4);
                    if (s < score) { score = s; best = c; }
                }
                if (best == null) break;
                int lod = best.lod < 0 ? 0 : best.want; var chunk = best; best.task = Task.Run(() => Make(chunk, lod)); Building++;
            }
        }

        void Take(Chunk c, Built b)
        {
            if (!c.mesh) { c.mesh = new Mesh { name = c.renderer.name }; c.renderer.GetComponent<MeshFilter>().sharedMesh = c.mesh; }
            c.mesh.Clear(); c.mesh.SetVertices(b.v); c.mesh.SetNormals(b.n); c.mesh.SetTangents(b.t); c.mesh.SetUVs(0, b.p); c.mesh.SetUVs(1, b.uv); c.mesh.SetTriangles(b.tri, 0, false);
            c.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1e6f); // drawn where the shader puts it, which no box round the sphere would hold
            UploadTexture(ref c.colours, b, b.px, c.renderer.name, linear: false);
            c.block.SetTexture("_MainTex", c.colours);
            if (b.surfaceDetail != null)
            {
                UploadTexture(ref c.surfaceDetail, b, b.surfaceDetail, c.renderer.name + " surface detail", linear: true);
                c.block.SetTexture("_SurfaceDetail", c.surfaceDetail);
            }
            c.renderer.SetPropertyBlock(c.block); c.renderer.enabled = true; c.lod = b.lod;
        }

        void UploadTexture(ref Texture2D texture, Built b, Color32[] texels, string name, bool linear)
        {
            if (!texture || texture.width != b.tw || texture.height != b.th)
            {
                if (texture) UnityEngine.Object.Destroy(texture);
                texture = new Texture2D(b.tw, b.th, orbitalSurface ? TextureFormat.RGBA32 : TextureFormat.RGB24, true, linear)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = orbitalSurface ? FilterMode.Point : FilterMode.Bilinear,
                    anisoLevel = orbitalSurface ? 1 : 4,
                    name = name
                };
            }
            texture.SetPixels32(texels);
            texture.Apply(true, false);
        }

        /// <summary>One chunk at one level of detail. Safe on any thread.</summary>
        Built Make(Chunk c, int lod)
        {
            var ground = world.Ground; double R = surface.Radius;
            int quads = Quads[lod] * (orbitalSurface ? 2 : 1);
            int qx = Math.Max(1, (int)Math.Round(c.w / ChunkMetres * quads)), qz = Math.Max(1, (int)Math.Round(c.h / ChunkMetres * quads));
            double sx = c.w / qx, sz = c.h / qz; int gw = qx + 3, gh = qz + 3; // one point beyond each edge, for the normals
            var pos = new (double x, double y, double z)[gw * gh]; var height = new double[gw * gh]; var sea = new bool[gw * gh];
            for (int j = 0; j < gh; j++)
                for (int i = 0; i < gw; i++)
                {
                    double x = c.x0 + (i - 1) * sx, z = c.z0 + (j - 1) * sz; int k = j * gw + i;
                    double hgt = ground.Height(x, z, out double wet); bool open = hgt < 0 && double.IsNaN(wet); if (!double.IsNaN(wet) && wet > hgt) hgt = wet; if (open) hgt = 0;
                    height[k] = hgt; sea[k] = open; var d = surface.Direction(x, z); pos[k] = (d.x * (R + hgt), d.y * (R + hgt), d.z * (R + hgt));
                }
            int row = qx + 1, inner = row * (qz + 1), rim = 2 * (qx + qz); var b = new Built { lod = lod };
            b.v = new Vector3[inner + rim]; b.n = new Vector3[inner + rim]; b.t = new Vector4[inner + rim]; b.p = new Vector4[inner + rim]; b.uv = new Vector2[inner + rim];
            void Point(int vi, int i, int j, double drop)
            {
                int k = (j + 1) * gw + i + 1; var p = pos[k]; double len = Math.Sqrt(p.x * p.x + p.y * p.y + p.z * p.z), r = len - drop;
                b.v[vi] = new Vector3((float)(p.x / len * r), (float)(p.y / len * r), (float)(p.z / len * r));
                var ex = pos[k + 1]; var wx = pos[k - 1]; var nz = pos[k + gw]; var sz2 = pos[k - gw];
                double ax = ex.x - wx.x, ay = ex.y - wx.y, az = ex.z - wx.z, bx = nz.x - sz2.x, by = nz.y - sz2.y, bz = nz.z - sz2.z;
                var n = new Vector3((float)(ay * bz - az * by), (float)(az * bx - ax * bz), (float)(ax * by - ay * bx)); if (Vector3.Dot(n, b.v[vi]) < 0) n = -n; b.n[vi] = n.normalized;
                var flat = new Vector3((float)(-(height[k + 1] - height[k - 1]) / (2 * sx)), 1, (float)(-(height[k + gw] - height[k - gw]) / (2 * sz))).normalized;
                b.t[vi] = new Vector4(flat.x, flat.y, flat.z, sea[k] ? 1 : 0);
                b.p[vi] = new Vector4((float)(c.x0 + i * sx), (float)(c.z0 + j * sz), (float)(height[k] - drop), 0);
                b.uv[vi] = new Vector2((float)(i / (double)qx), (float)(j / (double)qz));
            }
            for (int j = 0; j <= qz; j++) for (int i = 0; i <= qx; i++) Point(j * row + i, i, j, 0);
            // the skirt: the edge again, hung down far enough to hide a crack against a neighbour drawn in less detail
            var edge = new List<(int i, int j)>(rim);
            for (int i = 0; i < qx; i++) edge.Add((i, 0)); for (int j = 0; j < qz; j++) edge.Add((qx, j)); for (int i = qx; i > 0; i--) edge.Add((i, qz)); for (int j = qz; j > 0; j--) edge.Add((0, j));
            double hang = Math.Max(sx, sz) * .75 + 2; for (int e = 0; e < rim; e++) Point(inner + e, edge[e].i, edge[e].j, hang);
            var tri = new List<int>(qx * qz * 6 + rim * 6);
            for (int j = 0; j < qz; j++) for (int i = 0; i < qx; i++) { int a = j * row + i; tri.Add(a); tri.Add(a + row); tri.Add(a + 1); tri.Add(a + 1); tri.Add(a + row); tri.Add(a + row + 1); }
            for (int e = 0; e < rim; e++) { int f = (e + 1) % rim, u = edge[e].j * row + edge[e].i, v = edge[f].j * row + edge[f].i; tri.Add(u); tri.Add(v); tri.Add(inner + f); tri.Add(u); tri.Add(inner + f); tri.Add(inner + e); }
            b.tri = tri.ToArray();
            int texels = orbitalSurface ? Math.Min(256, Math.Max(64, quads * 2)) : Texels[lod];
            double texel = ChunkMetres / texels;
            b.tw = Math.Max(1, (int)Math.Round(c.w / texel)); b.th = Math.Max(1, (int)Math.Round(c.h / texel)); b.px = new Color32[b.tw * b.th];
            if (orbitalSurface)
            {
                PaintOrbitalChunk(c, b);
                return b;
            }

            double tx = c.w / b.tw, tz = c.h / b.th;
            for (int j = 0; j < b.th; j++)
                for (int i = 0; i < b.tw; i++)
                {
                    double x = c.x0 + (i + .5) * tx, z = c.z0 + (j + .5) * tz, hgt = ground.Height(x, z, out double wet);
                    if (ground.Plan.Settings.Overworld)
                    {
                        double ex = ground.Height(x + 2, z, out _) - hgt, ez = ground.Height(x, z + 2, out _) - hgt;
                        b.px[j * b.tw + i] = Palette.Place(ground, x, z, hgt, wet, Math.Sqrt(ex * ex + ez * ez) / 2); continue;
                    }
                    int gx = (int)Math.Floor(x / 4), gz = (int)Math.Floor(z / 4), n = PlanetGround.Colours, salt = (gz % n) * n + gx % n + gx / n * 31 + gz / n * 17;
                    Color colour = world.Colour(ground.Paint(x, z, hgt, wet), salt);
                    if (hgt < 0 && double.IsNaN(wet)) colour = Color.Lerp(Color.Lerp(colour, water, .72f), new Color(.04f, .12f, .3f), Mathf.Clamp01((float)(-hgt / 60)) * .6f); // the sea over its floor
                    else if (!double.IsNaN(wet) && wet > hgt) colour = Color.Lerp(colour, water, .72f); // rivers and lakes
                    if (world.Freezes && (hgt < 0 || wet > hgt) && ground.Frozen(x, z, wet) > 0) colour = world.IceColour;
                    b.px[j * b.tw + i] = colour;
                }
            return b;
        }

        void PaintOrbitalChunk(Chunk c, Built b)
        {
            var ground = world.Ground;
            var plan = ground.Plan;
            double tx = c.w / b.tw, tz = c.h / b.th;
            int stride = b.tw + 2;
            var samples = new (double bed, double water, Vector3 point)[stride * (b.th + 2)];
            b.surfaceDetail = new Color32[b.px.Length];
            // The extra samples let normals use the same central differences at chunk edges.
            for (int j = -1; j <= b.th; j++)
                for (int i = -1; i <= b.tw; i++)
                {
                    double x = c.x0 + (i + .5) * tx, z = c.z0 + (j + .5) * tz;
                    double bed = ground.Height(x, z, out double freshWater);
                    double waterLevel = double.IsNaN(freshWater) ? 0 : freshWater;
                    var d = surface.Direction(x, z);
                    float r = (float)(surface.Radius + Math.Max(bed, waterLevel));
                    samples[(j + 1) * stride + i + 1] = (bed, freshWater, new Vector3((float)d.x, (float)d.y, (float)d.z) * r);
                }

            for (int j = 0; j < b.th; j++)
                for (int i = 0; i < b.tw; i++)
                {
                    double x = c.x0 + (i + .5) * tx, z = c.z0 + (j + .5) * tz;
                    int index = j * b.tw + i, k = (j + 1) * stride + i + 1;
                    var sample = samples[k];
                    Vector3 up = sample.point.normalized;
                    bool sea = sample.bed < 0 && double.IsNaN(sample.water);
                    bool fresh = sample.water > sample.bed;
                    Vector3 normal = up;
                    if (!sea && !fresh)
                    {
                        Vector3 east = samples[k + 1].point - samples[k - 1].point;
                        Vector3 north = samples[k + stride].point - samples[k - stride].point;
                        Vector3 slope = Vector3.Cross(east, north).normalized;
                        if (slope != Vector3.zero) normal = Vector3.Dot(slope, up) < 0 ? -slope : slope;
                    }

                    var surfaceSample = SamplePlan(plan, x, z);
                    Color colour;
                    if (plan.Settings.Overworld)
                    {
                        double Top(int at) => Math.Max(samples[at].bed, double.IsNaN(samples[at].water) ? 0 : samples[at].water);
                        double ex = (Top(k + 1) - Top(k - 1)) / (2 * tx), ez = (Top(k + stride) - Top(k - stride)) / (2 * tz);
                        colour = Palette.Place(ground, x, z, sample.bed, sample.water, Math.Sqrt(ex * ex + ez * ez));
                    }
                    else if (sea)
                    {
                        float depth = (float)-sample.bed;
                        colour = Color.Lerp(new Color(.24f, .52f, .49f), new Color(.062f, .26f, .36f), Smooth(1, 46, depth));
                        colour = Color.Lerp(colour, new Color(.029f, .105f, .22f), Smooth(28, 210, depth));
                        colour = Color.Lerp(colour, new Color(.68f, .79f, .81f), surfaceSample.ice);
                    }
                    else if (fresh)
                    {
                        colour = Color.Lerp(Biomes.All[Biomes.Riverbed].color, water, Smooth(0, 6, (float)(sample.water - sample.bed)));
                    }
                    else
                    {
                        byte paint = ground.Paint(x, z, sample.bed, sample.water);
                        colour = Color.Lerp(surfaceSample.colour, BiomeColour(paint), .26f);
                        float slope = 1 - Vector3.Dot(up, normal);
                        float rock = Smooth(.07f, .4f, slope) * Smooth(12, 90, (float)sample.bed);
                        if (paint != Biomes.Snow) colour = Color.Lerp(colour, Biomes.All[Biomes.MountainRock].color, rock * .62f);
                        float beach = (1 - Smooth(1, 8, (float)sample.bed)) * (1 - Smooth(.02f, .24f, slope))
                            * (1 - Smooth(14, 52, surfaceSample.shore));
                        colour = Color.Lerp(colour, Biomes.All[Biomes.Sand].color, beach * .7f);
                    }
                    // Alpha is open ocean coverage. It is sampled per texel, independent of the mesh triangles.
                    if (!plan.Settings.Overworld) colour.a = sea ? 1 : 0; // the palette fills it in, and dulls the shine of sea ice
                    b.px[index] = colour;
                    b.surfaceDetail[index] = new Color(normal.x * .5f + .5f, normal.y * .5f + .5f, normal.z * .5f + .5f, surfaceSample.humidity);
                }
        }

        static float Smooth(float from, float to, float value) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));

        static Color BiomeColour(byte biome) => Biomes.All[biome == WorldPlan.SeaRegion ? Biomes.Sand : biome].color;

        static (Color colour, float humidity, float ice, float shore) SamplePlan(WorldPlan plan, double x, double z)
        {
            double gx = x / WorldPlan.Cell - .5, gz = z / WorldPlan.Cell - .5;
            int ix = (int)Math.Floor(gx), iz = (int)Math.Floor(gz);
            float u = (float)(gx - ix), v = (float)(gz - iz);
            Color colour = Color.clear;
            float humidity = 0, ice = 0, shore = 0;
            for (int j = 0; j < 2; j++)
                for (int i = 0; i < 2; i++)
                {
                    int cell = plan.At(ix + i, iz + j);
                    float weight = (i == 0 ? 1 - u : u) * (j == 0 ? 1 - v : v);
                    colour += BiomeColour(plan.region[cell]) * weight;
                    humidity += (plan.moisture[cell] * .6f + plan.rain[cell] * .4f) * (weight / 255);
                    if (plan.ice != null) ice += plan.ice[cell] * (weight / 255);
                    shore += (float)plan.ShoreMetres(cell) * weight;
                }
            return (colour, humidity, ice, shore);
        }

        public void Close()
        {
            foreach (var c in chunks)
            {
                if (c.mesh) UnityEngine.Object.Destroy(c.mesh);
                if (c.colours) UnityEngine.Object.Destroy(c.colours);
                if (c.surfaceDetail) UnityEngine.Object.Destroy(c.surfaceDetail);
            }
            if (Material) UnityEngine.Object.Destroy(Material); if (root) UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
