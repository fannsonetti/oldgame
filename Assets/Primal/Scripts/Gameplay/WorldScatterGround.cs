using System;
using System.Collections.Generic;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// The scatter on ground that players have worked. What grows, and under which id, is still decided by the ground as the seed made
    /// it, so digging never makes a plant, a stone or a taken find come and go. They only stand as high as the ground does now.
    /// </summary>
    public sealed partial class WorldScatter
    {
        /// <summary>Metres of moved ground that bury or tear off the turf, and the small growth that cannot be gathered.</summary>
        const float TurfGone = .12f, GrowthGone = .3f;
        /// <summary>While a chunk's plants are being chosen, heights are those of the generated ground.</summary>
        bool growing;

        Item[] Grown(Cell c)
        {
            if (!OnPlanet) return Items(c);
            Item[] items; growing = true; try { items = Items(c); } finally { growing = false; }
            if (planet.Ground.Edits.Any || planet.Mines.Any) for (int i = 0; i < items.Length; i++) items[i].at.y += Moved(items[i].at);
            return items;
        }

        /// <summary>Metres the open ground was moved at a local point: worked up or down, or dug away.</summary>
        float Moved(Vector3 at)
        {
            if (!OnPlanet || !planet.Ground.Edits.Any && !planet.Mines.Any) return 0;
            var n = World.Current.Send(at, out _); double by = planet.Ground.Edits.At(n.x, n.z); if (!planet.Mines.Any) return (float)by;
            double sunk = planet.Ground.Height(n.x, n.z, out _) - planet.Mines.Ground(n.x, n.z); return (float)(sunk > .05 ? by - sunk : by);
        }

        /// <summary>The ground was worked: the chunks over it are set to it again.</summary>
        internal void Reworked(Func<Vector3, float> by, double midX, double midZ, float reach)
        {
            if (!OnPlanet) return;
            foreach (var c in cells.Values)
            {
                Place(c); if (planet.Surface.Distance(midX, midZ, c.cx + Chunk * .5, c.cz + Chunk * .5) > reach + Chunk * .71f) continue;
                if (c.items != null) for (int i = 0; i < c.items.Length; i++) c.items[i].at.y += by(c.items[i].at);
                if (c.near)
                {
                    var found = new HashSet<Transform>(); foreach (var s in c.sources) { if (s.visual) found.Add(s.visual.transform); if (!s.timber) s.position.y += by(s.position); }
                    foreach (Transform t in c.near.transform)
                    {
                        if (c.formation && t.TryGetComponent(out MeshCollider rock) && rock.sharedMesh == c.formation) continue; // bedrock stays
                        float up = by(t.position); if (up == 0) continue;
                        if (!found.Contains(t) && Mathf.Abs(Moved(t.position)) > GrowthGone) Destroy(t.gameObject); else t.position += Vector3.up * up;
                    }
                }
                if (c.grass && !c.regrass) { c.regrass = true; work.Enqueue((c, 6)); }
                if (c.far && !c.refar) { c.refar = true; work.Enqueue((c, 7)); }
            }
        }

        /// <summary>Jobs 6 and 7: makes a chunk's grass or distant stand-in again, and only then drops the old.</summary>
        void Remake(Cell c, bool grass)
        {
            if (grass) { c.regrass = false; if (!c.grass) return; var old = c.grass; c.grass = Grass(c); Discard(ref old); }
            else { c.refar = false; if (!c.far) return; var old = c.far; c.far = FarMesh(c); Discard(ref old); }
        }
    }
}
