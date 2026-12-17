using UnityEngine;

namespace Primal
{
    /// <summary>Fresh water as a grid of texels: surface height in red and green, flow speed in blue, presence in alpha (255 under
    /// the sheet, less on its margin). See <see cref="WaterMap"/>.</summary>
    public sealed class WaterGrid
    {
        public float x0, z0, cell = 1; public int width, height; public Color32[] texels; public Texture texture;
    }

    /// <summary>
    /// The world being played, as every system sees it. <see cref="WorldRegions"/>, <see cref="WaterMap"/> and
    /// <see cref="GrasslandPlan"/> answer from here, so gameplay code does not know whether the land was made by hand
    /// (<see cref="PresetWorld"/>) or from a seed (ProceduralWorld).
    /// </summary>
    public abstract class World
    {
        static World current;
        /// <summary>The handcrafted world unless another has been entered.</summary>
        public static World Current => current ?? (current = new PresetWorld());
        /// <summary>Makes a world the current one; null goes back to the handcrafted one.</summary>
        public static void Enter(World world) { current = world; WaterMap.Bind(); }

        /// <summary>Region ids over the terrain, as described in <see cref="WorldRegions"/>.</summary>
        public abstract byte[] Regions { get; }
        /// <summary>Landmarks, and the zones that steer plants, deposits and wildlife.</summary>
        public abstract GrasslandPlan Features { get; }
        /// <summary>Rivers and lakes; null when there are none.</summary>
        public abstract WaterGrid Water { get; }
        /// <summary>Fresh water at a point, for worlds that have no one grid of it. See <see cref="WaterMap.TryGet"/>.</summary>
        public virtual bool TryWater(float x, float z, out float level, out float speed, out bool open) { level = speed = 0; open = false; return false; }
        /// <summary>Forgets baked data that the editor has just rebuilt.</summary>
        public virtual void Reload() { }
        public abstract bool IsDeveloped(int region);
        /// <summary>The Early Access wall around the developed regions.</summary>
        public virtual bool Frontier => false;
        /// <summary>How thickly plants grow, against the biomes' own measure. Never touches rocks, flint or sticks.</summary>
        public virtual float Vegetation => 1;
        /// <summary>True when the land was generated: landmark footprints and zones may lie in any biome.</summary>
        public virtual bool Generated => false;
    }

    /// <summary>The handcrafted map: its baked resources, exactly as they were.</summary>
    public sealed class PresetWorld : World
    {
        byte[] regions; GrasslandPlan features; bool featuresRead; WaterGrid water;

        public override byte[] Regions
        {
            get
            {
                if (regions == null) { var asset = Resources.Load<TextAsset>("World/Regions"); if (asset && asset.bytes.Length == WorldRegions.Res * WorldRegions.Res) regions = asset.bytes; }
                return regions;
            }
        }

        public override GrasslandPlan Features
        {
            get
            {
                if (!featuresRead) { featuresRead = true; var a = Resources.Load<TextAsset>("World/GrasslandFeatures"); if (a) features = JsonUtility.FromJson<GrasslandPlan>(a.text); }
                return features;
            }
        }

        public override WaterGrid Water
        {
            get
            {
                if (water != null) return water;
                var map = Resources.Load<Texture2D>(WaterMap.ResourcePath);
                return map ? water = new WaterGrid { x0 = WaterMap.X0, z0 = WaterMap.Z0, width = WaterMap.Width, height = WaterMap.Height, texels = map.GetPixels32(), texture = map } : null;
            }
        }

        public override void Reload() { regions = null; featuresRead = false; water = null; }
        public override bool IsDeveloped(int region) => WorldRegions.Developed.Contains(region);
        public override bool Frontier => true;
    }
}
