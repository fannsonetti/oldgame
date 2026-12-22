using System;
using System.Collections.Generic;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>The shape of the solid ice over a tile's water. Kept apart from the scene so that it can be checked without Unity.</summary>
    public sealed partial class PlanetGround
    {
        const int Ridges = 1322;
        /// <summary>Metres the ice stands out of the water, and the height of the edge it shows there.</summary>
        const float Freeboard = .1f, Lip = .5f;
        /// <summary>Metres an ice shelf stands higher than pack ice, once the sea under it is deep enough to float it, and the highest pressure ridge in the pack.</summary>
        const float ShelfRise = 2.2f, RidgeRise = .6f;
        /// <summary>Metres an overworld's sheet may lie above the bank it ends on. A quad that would hang higher is left out.</summary>
        public const float Hang = .3f;

        /// <summary>Ice over one tile, in metres from its corner, heights above the sea.</summary>
        public sealed class IceSheet
        {
            public readonly List<Vector3> Points = new List<Vector3>(); public readonly List<int> Faces = new List<int>();
            /// <summary>Overworlds only, one per point: normals that agree across tiles, and the kind of ice, 0 pack to 1 shelf.</summary>
            public readonly List<Vector3> Normals = new List<Vector3>(); public readonly List<float> Shelf = new List<float>();
            /// <summary>The first of the four points of each lip along a cut; the first two are its upper edge.</summary>
            public readonly List<int> Lips = new List<int>();
        }

        /// <summary>How high the sea's ice stands out of the still sea: shelves tall, the pack low with ridges where floes were pressed together. An overworld's only.</summary>
        float Stand(double x, double z, float ice, double height)
        {
            if (Plan.cover == null || ice <= 0 || height >= 0) return Freeboard;
            float shelf = Mathf.Clamp01(ice - 1), afloat = Mathf.Clamp01((float)-height / 3); if (shelf >= 1) return Freeboard + ShelfRise * afloat;
            var d = surface.Direction(x, z); double s = globe / 38; float crest = Mathf.Max(0, 1 - (float)Math.Abs(GenNoise.Gradient(GenNoise.Stream(Plan.Seed, Ridges), d.x * s, d.y * s, d.z * s)) / .16f);
            return Freeboard + (ShelfRise * shelf + RidgeRise * crest * crest * Mathf.Clamp01(ice * 3) * (1 - shelf)) * afloat;
        }

        /// <summary>A sheet cut where the tile's ice field passes 0, with a lip along the cut. Null where there is none.</summary>
        /// <param name="turned">Whether the tile lies half-turned; the points come out as it lies.</param>
        /// <param name="sea">The sea's ice, which rises and falls with the tide, or that of rivers and lakes.</param>
        public IceSheet Ice(Tile tile, int tx, int tz, bool turned, bool sea)
        {
            const int n = WaterSamples; bool own = Plan.cover != null; double x0 = tx * (double)PlanetSurface.Tile, z0 = tz * (double)PlanetSurface.Tile;
            var sheet = new IceSheet(); var points = sheet.Points; var faces = sheet.Faces; var corners = new (Vector3 at, float ice, float ground, bool fresh, int k)[4]; var cut = new List<(Vector3 at, bool edge, int k)>(); float[] tops = null;
            for (int j = 0; j < n - 1; j++)
                for (int i = 0; i < n - 1; i++)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        int ci = i + (k >= 2 ? 1 : 0), cj = j + (k == 1 || k == 2 ? 1 : 0), w = cj * n + ci, h = cj * 4 * Samples + ci * 4; // clockwise from above
                        if (turned) { w = n * n - 1 - w; h = Samples * Samples - 1 - h; }
                        bool fresh = !float.IsNaN(tile.Water[w]); float ice = tile.Ice[w];
                        float level = fresh ? tile.Water[w] + Freeboard : Stand(x0 + w % n * 4, z0 + w / n * 4, ice, tile.Heights[h]); corners[k] = (new Vector3(ci * 4, level, cj * 4), ice, tile.Heights[h] - level, fresh, w);
                    }
                    // a river's level is known for a few metres beyond its water: carry it on under the bank, so the sheet runs into the ground there
                    int wet = -1; for (int k = 0; k < 4; k++) if (corners[k].fresh && (wet < 0 || !own || (corners[k].at.y, corners[k].ice).CompareTo((corners[wet].at.y, corners[wet].ice)) < 0)) wet = k; // the lowest, so that a half-turned tile picks the same
                    if (wet >= 0) for (int k = 0; k < 4; k++) if (!corners[k].fresh)
                    {
                        float rise = corners[k].ground + corners[k].at.y - corners[wet].at.y; if (rise < (own ? -Hang : 0)) continue; // ground above the sheet
                        corners[k] = (new Vector3(corners[k].at.x, corners[wet].at.y, corners[k].at.z), corners[wet].ice, rise, true, corners[k].k);
                    }
                    bool any = false, over = false; foreach (var c in corners) { any |= c.ice > 0; over |= c.ground < (sea ? 1.5f : 0); }
                    over |= own && !sea && tile.Open(i, j, turned); // a creek may run between the corners
                    bool mixed = corners[0].fresh != corners[1].fresh || corners[1].fresh != corners[2].fresh || corners[2].fresh != corners[3].fresh;
                    if (mixed && own && sea)
                    {
                        // where a stream runs out under the sea's ice the two sheets are joined; anywhere else the fresh one ends on its bank
                        bool mouth = false, dry = false; foreach (var c in corners) if (!c.fresh) { float h = c.ground + c.at.y; mouth |= h < 0; dry |= h >= Washed; } mixed = !mouth || dry;
                        // there every corner keeps the height it has in the squares beside this one
                        if (!mixed) for (int k = 0; k < 4; k++) { int w = corners[k].k, h = w / n * 4 * Samples + w % n * 4; if (float.IsNaN(tile.Water[w])) { float y = Stand(x0 + w % n * 4, z0 + w / n * 4, tile.Ice[w], tile.Heights[h]); corners[k] = (new Vector3(corners[k].at.x, y, corners[k].at.z), tile.Ice[w], tile.Heights[h] - y, false, w); } }
                    }
                    else mixed |= corners[0].fresh == sea;
                    if (!any || !over || mixed) continue;
                    cut.Clear();
                    for (int k = 0; k < 4; k++)
                    {
                        var a = corners[k]; var b = corners[(k + 1) & 3]; if (a.ice > 0) cut.Add((a.at, false, a.k));
                        if (a.ice > 0 == b.ice > 0) continue; var iced = a.ice > 0 ? a : b; if (own && b.ice > 0) (a, b) = (b, a); var rim = Vector3.Lerp(a.at, b.at, a.ice / (a.ice - b.ice)); // from the iced end, so that the square across finds the same point to the bit
                        if (sea) rim.y = iced.at.y; cut.Add((rim, true, iced.k)); // a shelf ends in a wall
                    }
                    int first = points.Count; foreach (var c in cut) points.Add(c.at); for (int k = 2; k < cut.Count; k++) { faces.Add(first); faces.Add(first + k - 1); faces.Add(first + k); }
                    if (own)
                    {
                        if (sea) tops ??= Tops(tile, tx, tz); var flat = Vector3.zero; for (int k = 2; k < cut.Count; k++) flat += Vector3.Cross(cut[k - 1].at - cut[0].at, cut[k].at - cut[0].at); flat = flat.normalized;
                        foreach (var c in cut) { sheet.Normals.Add(sea ? Lean(tops, c.k, turned) : flat.y > .1f ? flat : Vector3.up); sheet.Shelf.Add(sea ? Mathf.Clamp01(tile.Ice[c.k] - 1) : 0); }
                    }
                    for (int k = 0; k < cut.Count; k++)
                    {
                        var a = cut[k]; var b = cut[(k + 1) % cut.Count]; if (!a.edge || !b.edge || cut.Count < 3) continue;
                        Wall(sheet, a.at, b.at, sea, own, sea ? Mathf.Clamp01(tile.Ice[a.k] - 1) : 0);
                    }
                }
            if (points.Count == 0) return null; if (own) Close(sheet, tile, turned, sea); return sheet;
        }

        /// <summary>A side below an edge of the sheet, given in the order of the face it belongs to. At sea it goes down into the water.</summary>
        static void Wall(IceSheet sheet, Vector3 a, Vector3 b, bool sea, bool own, float shelf)
        {
            if (own && Vector3.Cross(Vector3.down, b - a).normalized == Vector3.zero) return; // the cut fell on a corner: nothing to close
            float deep = own ? Lip + Mathf.Abs(a.y - b.y) / 2 : Lip; // an edge runs straight over the bend of a fall, at most this much above it
            Vector3 under = a + Vector3.down * deep, beside = b + Vector3.down * deep; if (sea) under.y = beside.y = Freeboard - Lip; var points = sheet.Points; var faces = sheet.Faces;
            int at = points.Count; points.Add(a); points.Add(b); points.Add(under); points.Add(beside); sheet.Lips.Add(at);
            faces.Add(at); faces.Add(at + 2); faces.Add(at + 1); faces.Add(at + 1); faces.Add(at + 2); faces.Add(at + 3);
            if (own) { var side = Vector3.Cross(under - a, b - a).normalized; for (int q = 0; q < 4; q++) { sheet.Normals.Add(side); sheet.Shelf.Add(shelf); } }
        }

        /// <summary>
        /// Gives a side to every edge that still stands over the ground, such as a shelf's beside the mouth of a stream, where squares are left out.
        /// Edges on the tile's border are left to the neighbour, whose ice normally goes on from there.
        /// </summary>
        static void Close(IceSheet sheet, Tile tile, bool turned, bool sea)
        {
            static (int, int, int) Key(Vector3 v) => (Mathf.RoundToInt(v.x * 1000), Mathf.RoundToInt(v.y * 1000), Mathf.RoundToInt(v.z * 1000));
            float Over(Vector3 v) { int h = Mathf.RoundToInt(v.z) * Samples + Mathf.RoundToInt(v.x); if (turned) h = Samples * Samples - 1 - h; return v.y - (sea ? Mathf.Max(tile.Heights[h], 0) : tile.Heights[h]); }
            var edges = new Dictionary<((int, int, int), (int, int, int)), (int a, int b)>(); var points = sheet.Points; var faces = sheet.Faces;
            for (int f = 0; f < faces.Count; f++)
            {
                int a = faces[f], b = faces[f % 3 == 2 ? f - 2 : f + 1]; var from = Key(points[a]); var to = Key(points[b]); if (from == to) continue;
                if (!edges.Remove((to, from))) edges[(from, to)] = (a, b); // the faces on both sides run along a shared edge in opposite ways
            }
            var open = new List<(int a, int b)>(edges.Values); open.Sort(); const float end = PlanetSurface.Tile;
            var lips = new HashSet<int>(); foreach (int l in sheet.Lips) for (int q = 0; q < 4; q++) lips.Add(l + q);
            foreach (var (i, j) in open)
            {
                Vector3 a = points[i], b = points[j]; if (lips.Contains(i) || a.x == b.x && (a.x == 0 || a.x == end) || a.z == b.z && (a.z == 0 || a.z == end)) continue;
                if (Over(a) > .15f || Over(b) > .15f || Over((a + b) / 2) > .15f) Wall(sheet, a, b, sea, true, sheet.Shelf[i]);
            }
        }

        /// <summary>Heights of the sea's ice on the tile's 4 m lattice and one step beyond it on every side, so that slopes agree on both sides of a tile's edge. NaN where there is none.</summary>
        float[] Tops(Tile tile, int tx, int tz)
        {
            const int n = WaterSamples, m = n + 2; var tops = new float[m * m]; double x0 = tx * (double)PlanetSurface.Tile, z0 = tz * (double)PlanetSurface.Tile;
            for (int j = -1; j <= n; j++)
                for (int i = -1; i <= n; i++)
                {
                    bool inside = i >= 0 && j >= 0 && i < n && j < n; double x = x0 + i * 4, z = z0 + j * 4, height, water; float ice;
                    if (inside) { height = tile.Heights[j * 4 * Samples + i * 4]; water = tile.Water[j * n + i]; ice = tile.Ice[j * n + i]; }
                    else { height = Height(x, z, out water); ice = height < Washed && double.IsNaN(water) ? Frozen(x, z, double.NaN) : -1; }
                    tops[(j + 1) * m + i + 1] = double.IsNaN(water) && ice > 0 ? Stand(x, z, ice, height) : float.NaN;
                }
            return tops;
        }

        static Vector3 Lean(float[] tops, int k, bool turned)
        {
            const int n = WaterSamples, m = n + 2; int at = (k / n + 1) * m + k % n + 1; float here = tops[at]; if (float.IsNaN(here)) return Vector3.up;
            float Or(int j) => float.IsNaN(tops[j]) ? here : tops[j]; float x = (Or(at - 1) - Or(at + 1)) / 8, z = (Or(at - m) - Or(at + m)) / 8; if (turned) { x = -x; z = -z; }
            return new Vector3(x, 1, z).normalized;
        }
    }
}
