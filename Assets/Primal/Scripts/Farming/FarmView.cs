using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.Gameplay
{
    /// <summary>
    /// Draws the fields: cultivated squares and their moisture go into one small map that the terrain and grass shaders read
    /// (PrimalFarm in TerrainSurface.cginc), and plants near the camera are drawn instanced, one batch per model. No plant is
    /// an object of its own.
    /// </summary>
    public sealed class FarmView : MonoBehaviour
    {
        const int Map = 512, Batch = 1023; const float Range = 90, Near = 40;
        FarmWorld world; Material material; Texture2D mask;
        readonly Color32[] texels = new Color32[Map * Map];
        Vector2Int mapOrigin; int drawn = -1; float nextBuild; Vector3 builtAt; bool mapped;
        sealed class Model { public Mesh mesh; public readonly List<Matrix4x4[]> batches = new List<Matrix4x4[]>(); public int count; }
        readonly Dictionary<int, Model> models = new Dictionary<int, Model>();
        static readonly int RectId = Shader.PropertyToID("_PrimalFarmRect");

        /// <summary>The wild plants drawn around the camera: what is seen is what can be picked.</summary>
        public readonly List<FarmWorld.Wild> wild = new List<FarmWorld.Wild>();
        public int Drawn { get; private set; }

        public void Begin(FarmWorld owner)
        {
            world = owner;
            mask = new Texture2D(Map, Map, TextureFormat.RGBA32, false, true) { name = "Farm map", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            Shader.SetGlobalTexture("_PrimalFarm", mask);
            Shader.SetGlobalTexture("_PrimalSoilDry", Resources.Load<Texture2D>("Vegetation/Crops/soil_cultivated_dry"));
            Shader.SetGlobalTexture("_PrimalSoilMoist", Resources.Load<Texture2D>("Vegetation/Crops/soil_cultivated_moist"));
            material = new Material(Shader.Find("Primal/PS1 Lit")) { name = "Crops", enableInstancing = true, mainTexture = Resources.Load<Texture2D>("Vegetation/Crops/crops_tex") };
            material.SetFloat("_Cutoff", .5f); material.SetFloat("_Cull", 0); material.SetFloat("_Wind", .035f); material.SetFloat("_ActorDetail", 1);
        }

        void OnDestroy()
        {
            Shader.SetGlobalVector(RectId, Vector4.zero);
            foreach (var m in models.Values) if (m.mesh) Destroy(m.mesh);
            if (mask) Destroy(mask); if (material) Destroy(material);
        }

        void Add(CropKind kind, CropStage stage, Vector3 at, float yaw, float scale)
        {
            int key = (int)kind * 16 + (int)stage;
            if (!models.TryGetValue(key, out var m)) models[key] = m = new Model { mesh = ItemModels.Load("Vegetation/Crops/" + kind + "_" + stage + "_PS1", true) };
            if (m.count == m.batches.Count * Batch) m.batches.Add(new Matrix4x4[Batch]);
            m.batches[m.count / Batch][m.count % Batch] = Matrix4x4.TRS(at, Quaternion.Euler(0, yaw, 0), Vector3.one * scale);
            m.count++;
        }

        /// <summary>Size within a stage, so a plant fills out between models instead of jumping.</summary>
        static float Size(CropRecord c)
        {
            float vary = .93f + c.yaw / 360 * .14f;
            if (c.dead || c.growth >= 1) return vary;
            float start = c.growth >= .66f ? .66f : c.growth >= .33f ? .33f : 0;
            return vary * Mathf.Lerp(start == 0 ? .6f : .8f, 1.12f, (c.growth - start) / .34f);
        }

        void LateUpdate()
        {
            var cam = Camera.main; if (!cam) return;
            var eye = cam.transform.position;
            if (world.Version != drawn || Time.time >= nextBuild || (eye - builtAt).sqrMagnitude > 25) Rebuild(eye);
            foreach (var m in models.Values)
                for (int i = 0; i * Batch < m.count; i++)
                    Graphics.DrawMeshInstanced(m.mesh, 0, material, m.batches[i], Mathf.Min(Batch, m.count - i * Batch), null, ShadowCastingMode.On, true, 0, cam, LightProbeUsage.Off);
        }

        void Rebuild(Vector3 eye)
        {
            bool changed = world.Version != drawn;
            drawn = world.Version; nextBuild = Time.time + 3; builtAt = eye; Drawn = 0;
            foreach (var m in models.Values) m.count = 0;
            foreach (var c in world.crops.Values)
            {
                float dx = c.x - eye.x, dz = c.z - eye.z; if (dx * dx + dz * dz > Range * Range) continue;
                Add(c.kind, c.Stage, world.Ground(c.x, c.z), c.yaw, Size(c)); Drawn++;
            }
            wild.Clear();
            foreach (var w in world.WildNear(eye, Range))
            {
                if ((w.at - eye).sqrMagnitude < Near * Near && FarmWorld.Occupied(w.at)) continue; // a trunk or a hut stands there
                wild.Add(w); Add(w.kind, CropStage.Wild, w.at, w.yaw, w.scale); Drawn++;
            }
            PaintMap(eye, changed);
        }

        void PaintMap(Vector3 eye, bool changed)
        {
            var origin = FarmWorld.CellOf(eye) - new Vector2Int(Map / 2, Map / 2); var off = origin - mapOrigin;
            bool moved = !mapped || Mathf.Abs(off.x) > 48 || Mathf.Abs(off.y) > 48;
            if (!changed && !moved) return;
            if (moved) { mapOrigin = origin; mapped = true; }
            System.Array.Clear(texels, 0, texels.Length); bool any = false;
            foreach (var pair in world.soil)
            {
                int x = pair.Key.x - mapOrigin.x, z = pair.Key.y - mapOrigin.y;
                if (x < 0 || z < 0 || x >= Map || z >= Map) continue;
                texels[z * Map + x] = new Color32(255, (byte)(pair.Value.moisture * 255), 0, 255); any = true;
            }
            if (any) { mask.SetPixels32(texels); mask.Apply(false); }
            Shader.SetGlobalVector(RectId, any ? new Vector4(mapOrigin.x * FarmWorld.Cell, mapOrigin.y * FarmWorld.Cell, 1 / FarmWorld.Cell, Map) : Vector4.zero);
        }
    }
}
