using System.Collections.Generic;
using Primal.Planet;
using Primal.WorldGen;
using UnityEngine;
using UnityEngine.Rendering;

namespace Primal.Gameplay
{
    /// <summary>
    /// The continuous short grass of overworld planets: <see cref="DenseGrass"/>'s meshes and shader on the streamed ground tiles. The shader reads height, water
    /// and biome weights from each tile's own maps, so grass takes the ground's colour and ends where the ground does; here only tiles in view with any grass are drawn.
    /// </summary>
    public sealed class PlanetTurf : MonoBehaviour
    {
        const int Across = PlanetRegion.Patch.TurfAcross;
        PlanetWorld planet; Material material; readonly Mesh[] meshes = new Mesh[3]; readonly Plane[] planes = new Plane[6];
        readonly Matrix4x4[][] batches = { new Matrix4x4[Across * Across], new Matrix4x4[Across * Across], new Matrix4x4[Across * Across] }; readonly int[] counts = new int[3];
        public int VisibleTiles { get; private set; }
        public int DrawCalls { get; private set; }

        public void Begin(PlanetWorld world, CampsiteEnvironment env)
        {
            planet = world; var ground = world.terrainMaterial; if (!ground) { enabled = false; return; }
            material = new Material(env.GrassMaterial) { name = "Planet turf", enableInstancing = true };
            material.SetTexture("_Detail", ground.GetTexture("_Detail")); foreach (string p in new[] { "_DetailTile", "_DetailMean", "_DetailStrength", "_Variation", "_CellSize" }) material.SetFloat(p, ground.GetFloat(p));
            for (int i = 0; i < Biomes.Count; i++) material.SetColor("_Color" + i, ground.GetColor("_Color" + i));
            for (int c = 0; c < Biomes.ControlMaps; c++)
            {
                Vector4 cover = default, tall = default; for (int k = 0; k < 4; k++) { cover[k] = TurfCover.Of(c * 4 + k); tall[k] = TurfCover.Tall(c * 4 + k); }
                material.SetVector("_GrassCover" + c, cover); material.SetVector("_TurfTall" + c, tall);
            }
            material.SetFloat("_TerrainConform", 1); material.SetFloat("_PlanetCards", 0); material.SetFloat("_Seed", world.Plan.Seed & 0xFFFF); material.SetFloat("_SeaLevel", MapPanel.SeaLevel); material.SetFloat("_HeightResolution", PlanetGround.Samples);
            for (int lod = 0; lod < 3; lod++) meshes[lod] = DenseGrass.BuildMesh(lod);
        }

        void LateUpdate()
        {
            VisibleTiles = DrawCalls = 0; var camera = Camera.main; if (!camera || !planet || !material) return;
            GeometryUtility.CalculateFrustumPlanes(camera, planes); var eye = camera.transform.position; const float size = DenseGrass.TileSize;
            foreach (var region in planet.Regions)
            {
                if (!region.Drawn) continue;
                foreach (var patch in region.All)
                {
                    if (!patch.Grassy || Apart(eye, patch.Root.transform.position, PlanetSurface.Tile) >= DenseGrass.Reach) continue;
                    var at = patch.Root.transform.position; counts[0] = counts[1] = counts[2] = 0;
                    for (int k = 0; k < Across * Across; k++)
                    {
                        if (!patch.Turf(k, out float low, out float high)) continue; var corner = new Vector3(at.x + k % Across * size, at.y + low, at.z + k / Across * size); float away = Apart(eye, corner, size);
                        if (away >= DenseGrass.Reach || !GeometryUtility.TestPlanesAABB(planes, new Bounds(corner + new Vector3(size / 2, (high - low) / 2, size / 2), new Vector3(size + 2, high - low + 3, size + 2)))) continue;
                        int lod = away >= 80 ? 2 : away >= 35 ? 1 : 0; batches[lod][counts[lod]++] = Matrix4x4.Translate(corner);
                    }
                    for (int lod = 0; lod < 3; lod++)
                    {
                        if (counts[lod] == 0) continue; VisibleTiles += counts[lod]; DrawCalls++;
                        Graphics.DrawMeshInstanced(meshes[lod], 0, material, batches[lod], counts[lod], patch.TurfDress, ShadowCastingMode.Off, true, 0, camera, LightProbeUsage.Off);
                    }
                }
            }
        }

        /// <summary>Metres on the level from a point to a square.</summary>
        static float Apart(Vector3 eye, Vector3 corner, float side)
        {
            float x = Mathf.Max(0, corner.x - eye.x, eye.x - corner.x - side), z = Mathf.Max(0, corner.z - eye.z, eye.z - corner.z - side); return Mathf.Sqrt(x * x + z * z);
        }

        void OnDestroy() { foreach (var m in meshes) if (m) Destroy(m); if (material) Destroy(material); }
    }
}
