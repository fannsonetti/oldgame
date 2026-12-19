using System;
using System.Threading.Tasks;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// The sea in sight of the local player: one sheet to the horizon, fine near the player and coarse far away, with no joins at tiles,
    /// folds or a moved origin. It takes its waves from <see cref="SeaWaves"/>, as everything in the water does.
    /// </summary>
    public sealed class PlanetSea : MonoBehaviour
    {
        // The water shader raises the waves itself, from the same solid points and angles as SeaWaves.Height, so what floats rides the waves one sees.
        const int Step = 4, Fine = 28, Coarse = 22, Side = 2 * (Fine + Coarse) + 1;
        /// <summary>Metres from the sheet's middle at which waves are no longer drawn.</summary>
        const float Seen = 420;
        /// <summary>At each point: the solid point with the waves' strength, and the depth at mean sea, 1 where ice lies, and how much of the tide comes there.</summary>
        sealed class Sheet { public Vector4[] solid = new Vector4[Side * Side]; public Vector4[] depth = new Vector4[Side * Side]; }

        /// <summary>The ground's heights round the player, a metre a texel, for the depth under every pixel of water: 8 by 8 tiles that wrap round, each in the slot its place gives it.</summary>
        const int Slots = 8, Texels = Slots * PlanetSurface.Tile;
        /// <summary>Metres round the player within which those heights are used; tiles are solid to PlanetRegion.Reach. Beyond it depth comes from the sheet's own points.</summary>
        const float DepthReach = PlanetRegion.Reach - 24;
        static readonly int GroundId = Shader.PropertyToID("_PlanetGround"), PlaceId = Shader.PropertyToID("_PlanetGroundPlace"), ScaleId = Shader.PropertyToID("_PlanetGroundScale"),
            WavesId = Shader.PropertyToID("_PlanetWaves"), TallId = Shader.PropertyToID("_PlanetWaveHeights"), PlaneId = Shader.PropertyToID("_PrimalPlane"), TideId = Shader.PropertyToID("_PlanetTide");
        RenderTexture ground; PlanetRegion groundRegion; Vector3 groundOrigin; Material own; readonly Vector4[] waves = new Vector4[4], tide = new Vector4[3], deep = new Vector4[Side * Side], flat = new Vector4[Side * Side];

        PlanetWorld world; Mesh mesh; readonly float[] line = new float[Side]; readonly Vector3[] points = new Vector3[Side * Side];
        Sheet sheet; PlanetRegion region, nextRegion; Vector3 centre, nextCentre; Task<Sheet> task;

        internal void Open(PlanetWorld owner)
        {
            world = owner; gameObject.layer = 4; float at = 0, step = Step;
            for (int k = 1; k <= Fine + Coarse; k++) { if (k > Fine) step *= 1.26f; at += step; line[Fine + Coarse + k] = at; line[Fine + Coarse - k] = -at; }
            for (int i = 0; i < points.Length; i++) points[i] = new Vector3(line[i % Side], 0, line[i / Side]);
            var faces = new int[(Side - 1) * (Side - 1) * 6];
            for (int j = 0, f = 0; j < Side - 1; j++) for (int i = 0; i < Side - 1; i++) { int a = j * Side + i; faces[f++] = a; faces[f++] = a + Side; faces[f++] = a + 1; faces[f++] = a + 1; faces[f++] = a + Side; faces[f++] = a + Side + 1; }
            mesh = new Mesh { name = "Sea" }; mesh.SetVertices(points); mesh.SetTriangles(faces, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); var b = mesh.bounds; b.Expand(new Vector3(0, 12, 0)); mesh.bounds = b;
            for (int i = 0; i < deep.Length; i++) deep[i] = new Vector4(30, 0, 1, 0); Use(null);
            own = world.seaMaterial ? new Material(world.seaMaterial) : new Material(Shader.Find("Primal/PS1 Water")) { color = world.waterMaterial.color }; own.SetFloat("_Waves", 1);
            ground = new RenderTexture(Texels, Texels, 0, Terrain.heightmapRenderTextureFormat, RenderTextureReadWrite.Linear) { name = "Ground under the sea", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, useMipMap = false }; ground.Create();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh; gameObject.AddComponent<MeshRenderer>().sharedMaterial = own;
        }

        void Use(Sheet s) { sheet = s; mesh.SetUVs(0, s != null ? s.depth : deep); mesh.SetUVs(2, s != null ? s.solid : flat); }
        /// <summary>Waveless water until the sheet for a place is ready, at the place's own tide.</summary>
        void Still(PlanetPlayer me) { var p = me.Region.Frame.Plane(me.At); Vector4 at = SeaWaves.Solid(world.Surface, p.x, p.z); for (int i = 0; i < flat.Length; i++) flat[i] = at; Use(null); }

        void OnDestroy() { if (mesh) Destroy(mesh); if (own) Destroy(own); if (ground) { ground.Release(); Destroy(ground); } Unbind(); }

        /// <summary>Gives the shaders back to worlds that are no planet.</summary>
        internal static void Unbind() { Shader.SetGlobalVector(ScaleId, Vector4.zero); Shader.SetGlobalVector(PlaneId, Vector4.zero); }

        /// <summary>Puts a new tile's heights in their slot.</summary>
        internal void Write(PlanetRegion from, PlanetRegion.Patch patch)
        {
            if (from != groundRegion || !ground) return; var at = patch.Root.transform.position - groundOrigin;
            int Slot(float v) => ((Mathf.RoundToInt(v / PlanetSurface.Tile) % Slots) + Slots) % Slots * PlanetSurface.Tile;
            Graphics.CopyTexture(patch.HeightMap, 0, 0, 0, 0, PlanetSurface.Tile, PlanetSurface.Tile, ground, 0, 0, Slot(at.x), Slot(at.z));
        }

        /// <summary>What the water and ground shaders need to know, every frame.</summary>
        void Bind(PlanetPlayer me)
        {
            if (groundRegion != me.Region || !ground.IsCreated()) { ground.Create(); groundRegion = me.Region; groundOrigin = me.Region.Frame.Bay; foreach (var p in me.Region.All) Write(groundRegion, p); }
            Shader.SetGlobalTexture(GroundId, ground); Shader.SetGlobalVector(PlaceId, new Vector4(groundOrigin.x, groundOrigin.z, me.At.x, me.At.z));
            Shader.SetGlobalVector(ScaleId, new Vector4((float)PlanetGround.Range * 65535f / 32766f, (float)(WorldPlan.SeaLevel + PlanetGround.Lowest), Texels, DepthReach)); // heights are stored up to half range
            world.Waves.Upload(waves, world.SeaTime); Shader.SetGlobalVectorArray(WavesId, waves); Shader.SetGlobalVector(TallId, SeaWaves.Heights);
            world.Tides.Upload(tide, world.Surface.Radius); for (int k = 0; k < 3; k++) tide[k].w = (float)WorldPlan.SeaLevel; Shader.SetGlobalVectorArray(TideId, tide);
            // patterns on the ground and water follow the planet's plane, so they stay put when the origin moves
            var o = me.Region.Frame.Plane(Vector3.zero); Shader.SetGlobalVector(PlaneId, new Vector4((float)o.x, (float)o.z, me.Region.Frame.Turned ? -1 : 1, 0));
        }

        /// <summary>The origin of a region moved.</summary>
        internal void Shift(PlanetRegion moved, Vector3 by) { if (groundRegion == moved) groundOrigin += by; if (region == moved) centre += by; if (nextRegion == moved) nextCentre += by; }

        internal void Follow(PlanetPlayer me)
        {
            if (task != null && task.IsCompleted)
            {
                if (nextRegion == me.Region) { Use(task.Result); region = nextRegion; centre = nextCentre; } task = null;
            }
            float off = Mathf.Max(Mathf.Abs(me.At.x - centre.x), Mathf.Abs(me.At.z - centre.z));
            if (region != me.Region || off > 600) { Still(me); region = me.Region; } // somewhere else at once: still water until its waves are ready
            if (sheet == null) centre = me.At;
            if (task == null && (sheet == null || off > Step * 4))
            {
                // Middles lie on the fine grid, so its points stay where they are when the sheet moves.
                var bay = me.Region.Frame.Bay; const int s = Step * 4; nextRegion = me.Region; nextCentre = bay + new Vector3(Mathf.Round((me.At.x - bay.x) / s) * s, 0, Mathf.Round((me.At.z - bay.z) / s) * s);
                var origin = me.Region.Frame.Plane(nextCentre); int sign = me.Region.Frame.Turned ? -1 : 1; task = Task.Run(() => Make(origin.x, origin.z, sign));
            }
            Bind(me); transform.position = new Vector3(centre.x, (float)WorldPlan.SeaLevel, centre.z);
        }

        Sheet Make(double x0, double z0, int sign)
        {
            var s = new Sheet();
            for (int i = 0; i < points.Length; i++)
            {
                float dx = line[i % Side], dz = line[i / Side], fade = Mathf.Clamp01((Seen - Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz))) / 200);
                double x = x0 + sign * dx, z = z0 + sign * dz, h = world.Ground.Height(x, z, out _); float strength = fade * world.WaveStrength(x, z, h, out float ice);
                s.depth[i] = new Vector4((float)-h, ice > 0 ? 1 : 0, world.Tides.Share(x, z), 0); var p = SeaWaves.Solid(world.Surface, x, z); s.solid[i] = new Vector4(p.x, p.y, p.z, strength);
            }
            return s;
        }
    }
}
