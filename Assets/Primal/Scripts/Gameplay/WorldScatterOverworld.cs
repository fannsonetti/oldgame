using System.Collections.Generic;
using Primal.Planet;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.Gameplay
{
    using Kind = Primal.WorldGen.PlantKind;

    /// <summary>
    /// The scatter on overworld planets. What stands where is decided by <see cref="PlantPicker"/> from the biomes' own tables, which the world lab can
    /// draw without Unity; here it only becomes models. Numbers in ids are the picker's: 0..506 in each chunk.
    /// </summary>
    public sealed partial class WorldScatter
    {
        bool Overworld => OnPlanet && planet.Plan.Settings.Overworld;
        PlantPicker picker; PlantPicker Picker => picker ??= new PlantPicker(planet.Ground, campX, campZ, World.Current.Vegetation * 100);
        readonly List<Picked> picked = new List<Picked>(); readonly List<OutcropRock> outcrops = new List<OutcropRock>();

        Item[] GrowOverworld(Cell c)
        {
            int chunk = ChunkId(c), cx = Mathf.RoundToInt(c.cx / Chunk), cz = Mathf.RoundToInt(c.cz / Chunk); var habitats = Habitats; if (habitats != null) c.site = habitats.Landmark(cx, cz);
            picked.Clear(); outcrops.Clear(); Picker.Outcrops(cx, cz, outcrops); outcrops.RemoveAll(r => c.site.Contains((float)r.x, (float)r.z, 1) || Home((float)r.x, (float)r.z) < 18);
            Picker.Chunk(cx, cz, Picker.Land(cx, cz), c.site, outcrops, picked);
            var items = new List<Item>(picked.Count + outcrops.Count);
            foreach (var p in picked)
            {
                Spot(c, p.u, p.v, out float x, out float z, out _, out _);
                float y = Height(x, z);
                bool rock = p.kind == Kind.Rock, cypress = p.kind == Kind.Tall && p.variant < 2;
                if (rock || cypress) // bedded into a slope, so that neither a boulder's lower side nor a cypress's knees hang in the air
                {
                    float r = p.scale * (cypress ? 2.2f : p.variant >= 5 && p.variant < 8 ? 2 : .96f), low = Mathf.Min(Mathf.Min(Height(x + r, z), Height(x - r, z)), Mathf.Min(Height(x, z + r), Height(x, z - r)));
                    y -= Mathf.Clamp(y - low - (rock ? .18f * p.scale : 0), 0, (rock ? .7f : .5f) * p.scale);
                }
                else if (p.kind == Kind.Roots) y -= .3f * p.scale; // only the arches show
                items.Add(new Item { id = IdBase + chunk * PerChunk + p.slot, kind = p.kind, variant = p.variant, scale = p.scale, yaw = Turn(c, p.yaw), at = new Vector3(x, y, z) });
            }
            AddOutcrops(c, chunk, items);
            return items.ToArray();
        }

        /// <summary>The sea floor's plants and animals are bare meshes: they get the leaves' material with their own atlas. Built last, so that nothing older draws other numbers.</summary>
        void MarinePrototypes(System.Action<Kind, GameObject, float> add)
        {
            var materials = new Dictionary<string, Material>();
            foreach (var kind in new[] { Kind.Kelp, Kind.Seagrass, Kind.Seaweed, Kind.Coral, Kind.Sponge, Kind.Anemone })
                foreach (string model in EnvironmentModels.Slots(KindNames[(int)kind]))
                {
                    var source = EnvironmentModels.LoadMarine(model); var go = source ? Instantiate(source) : new GameObject(); go.name = model; // an empty one keeps the numbers of the others
                    string atlas = EnvironmentModels.MarineTexture(model); bool sways = kind == Kind.Kelp || kind == Kind.Seagrass || kind == Kind.Seaweed;
                    if (!materials.TryGetValue(atlas, out var m))
                    {
                        materials[atlas] = m = new Material(env.LeavesMaterial) { name = atlas, mainTexture = Resources.Load<Texture2D>(atlas), color = Color.white, renderQueue = (int)RenderQueue.AlphaTest };
                        m.SetFloat("_Cutoff", .5f); m.SetFloat("_Wind", sways ? .08f : 0); m.SetFloat("_Cull", (float)CullMode.Off); bushMaterials.Add(m); // destroyed with them
                    }
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = m;
                    add(kind, go, 1);
                }
        }

        void GrassOverworld(Cell c, MeshBuilder b)
        {
            var rng = Rng(c, 3); var land = Picker.Land(Mathf.RoundToInt(c.cx / Chunk), Mathf.RoundToInt(c.cz / Chunk)); const int n = PlantPicker.Lattice, draws = 1800; const float full = 1.6f; // the profiles' tufts, thickened: .27 a m² there is .43 here
            for (int k = 0; k < draws; k++)
            {
                float u = (float)rng.NextDouble(), v = (float)rng.NextDouble(), roll = (float)rng.NextDouble(), size = (float)rng.NextDouble(), yaw = Turn(c, (float)rng.NextDouble() * 180), shade = .82f + (float)rng.NextDouble() * .24f;
                var here = land[Mathf.Min((int)(v * n), n - 1) * n + Mathf.Min((int)(u * n), n - 1)];
                if (roll >= Picker.Grass(here, out float height, out var tint) * full * Chunk * Chunk / draws) continue;
                Spot(c, u, v, out float x, out float z, out float nx, out float nz); if (c.site.Contains(nx, nz) || Home(nx, nz) < 5) continue;
                float y = Height(x, z); if (y < MapPanel.SeaLevel + .9f || WaterMap.Depth(new Vector3(x, y, z)) > -.04f || Mathf.Abs(Moved(new Vector3(x, y, z))) > TurfGone) continue;
                float s = (size < .28f ? Mathf.Lerp(.18f, .30f, size / .28f) : .35f + size * .45f) * env.tuftHeight * height; Color foot = tint * shade, tip = foot; /* MeshBuilder makes them linear */ foot.a = 0; tip.a = 1;
                for (int q = 0; q < 2; q++)
                {
                    var d = Quaternion.Euler(0, yaw + q * 90, 0) * Vector3.right * s * .6f; var p = new Vector3(x, y - .03f, z);
                    b.Quad(p - d, p - d + Vector3.up * s, p + d + Vector3.up * s, p + d, Vector2.zero, Vector2.up, Vector2.one, Vector2.right, foot, tip, tip, foot);
                }
            }
        }
    }
}
