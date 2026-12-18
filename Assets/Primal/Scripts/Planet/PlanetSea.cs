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
        // ponytail: waves are drawn on the processor so that they cannot differ from the ones things float on. Move the sum in SeaWaves.Height
        // to the water's vertex shader, with these same solid points as vertex data, when planets get the game's own water shader.
        const int Step = 4, Fine = 28, Coarse = 22, Side = 2 * (Fine + Coarse) + 1;
        /// <summary>Metres from the sheet's middle at which waves are no longer drawn.</summary>
        const float Seen = 420;
        sealed class Sheet { public Vector3[] solid = new Vector3[Side * Side]; public float[] strength = new float[Side * Side]; }

        PlanetWorld world; Mesh mesh; readonly float[] line = new float[Side]; readonly Vector3[] points = new Vector3[Side * Side];
        Sheet sheet; PlanetRegion region, nextRegion; Vector3 centre, nextCentre; Task<Sheet> task;

        internal void Open(PlanetWorld owner)
        {
            world = owner; gameObject.layer = 4; float at = 0, step = Step;
            for (int k = 1; k <= Fine + Coarse; k++) { if (k > Fine) step *= 1.26f; at += step; line[Fine + Coarse + k] = at; line[Fine + Coarse - k] = -at; }
            for (int i = 0; i < points.Length; i++) points[i] = new Vector3(line[i % Side], 0, line[i / Side]);
            var faces = new int[(Side - 1) * (Side - 1) * 6];
            for (int j = 0, f = 0; j < Side - 1; j++) for (int i = 0; i < Side - 1; i++) { int a = j * Side + i; faces[f++] = a; faces[f++] = a + Side; faces[f++] = a + 1; faces[f++] = a + 1; faces[f++] = a + Side; faces[f++] = a + Side + 1; }
            mesh = new Mesh { name = "Sea" }; mesh.MarkDynamic(); mesh.SetVertices(points); mesh.SetTriangles(faces, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh; gameObject.AddComponent<MeshRenderer>().sharedMaterial = world.waterMaterial;
        }

        void OnDestroy() { if (mesh) Destroy(mesh); }

        /// <summary>The origin of a region moved.</summary>
        internal void Shift(PlanetRegion moved, Vector3 by) { if (region == moved) centre += by; if (nextRegion == moved) nextCentre += by; }

        internal void Follow(PlanetPlayer me)
        {
            if (task != null && task.IsCompleted)
            {
                if (nextRegion == me.Region) { sheet = task.Result; region = nextRegion; centre = nextCentre; } task = null;
            }
            float off = Mathf.Max(Mathf.Abs(me.At.x - centre.x), Mathf.Abs(me.At.z - centre.z));
            if (region != me.Region || off > 600) { sheet = null; region = me.Region; } // somewhere else at once: still water until its waves are ready
            if (sheet == null) centre = me.At;
            if (task == null && (sheet == null || off > Step * 4))
            {
                // Middles lie on the fine grid, so its points stay where they are when the sheet moves.
                var bay = me.Region.Frame.Bay; const int s = Step * 4; nextRegion = me.Region; nextCentre = bay + new Vector3(Mathf.Round((me.At.x - bay.x) / s) * s, 0, Mathf.Round((me.At.z - bay.z) / s) * s);
                var origin = me.Region.Frame.Plane(nextCentre); int sign = me.Region.Frame.Turned ? -1 : 1; task = Task.Run(() => Make(origin.x, origin.z, sign));
            }
            double time = world.SeaTime;
            for (int i = 0; i < points.Length; i++) points[i].y = sheet == null || sheet.strength[i] <= 0 ? 0 : world.Waves.Height(sheet.solid[i], sheet.strength[i], time);
            mesh.SetVertices(points); mesh.RecalculateNormals(); transform.position = new Vector3(centre.x, (float)WorldPlan.SeaLevel, centre.z);
        }

        Sheet Make(double x0, double z0, int sign)
        {
            var s = new Sheet();
            for (int i = 0; i < points.Length; i++)
            {
                float dx = line[i % Side], dz = line[i / Side], fade = Mathf.Clamp01((Seen - Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dz))) / 200); if (fade <= 0) continue;
                double x = x0 + sign * dx, z = z0 + sign * dz; s.strength[i] = fade * SeaWaves.Strength(-world.Ground.Height(x, z, out _)); if (s.strength[i] > 0) s.solid[i] = SeaWaves.Solid(world.Surface, x, z);
            }
            return s;
        }
    }
}
