using System;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>A canonical place and heading on a planet: the only kind of position that is saved, sent or compared between machines.</summary>
    [System.Serializable] public struct Place
    {
        /// <summary>x in [0, Period), z in [0, Period / 2].</summary>
        public double x, z;
        /// <summary>Unity height, and the heading in degrees on the canonical ground.</summary>
        public float y, yaw;
    }

    /// <summary>
    /// Flat Unity space around one spot on the planet. Local space never bends or jumps when a player walks over a pole or round the
    /// planet; only the conversion to canonical places folds. The origin moves by whole tiles so local numbers stay small.
    /// </summary>
    public sealed class PlanetFrame
    {
        public readonly PlanetSurface Surface;
        /// <summary>Where this frame's origin sits in the Unity scene. Frames that must not touch have distant bays.</summary>
        public readonly Vector3 Bay;
        /// <summary>The tile corner at <see cref="Bay"/>, and whether the ground lies half-turned here.</summary>
        public int TileX { get; private set; }
        public int TileZ { get; private set; }
        public bool Turned { get; private set; }

        public PlanetFrame(PlanetSurface surface, Vector3 bay) { Surface = surface; Bay = bay; }
        const double Tile = PlanetSurface.Tile;
        double Sign => Turned ? -1 : 1;

        /// <summary>Starts afresh around a place given on any copy of the ground.</summary>
        public void Centre(double x, double z) { Turned = false; TileX = (int)Math.Floor(x / Tile + .5); TileZ = (int)Math.Floor(z / Tile + .5); Settle(); }

        /// <summary>Brings the origin back onto the canonical half, which changes neither local space nor the ground under it.</summary>
        void Settle()
        {
            int n = Surface.Period / PlanetSurface.Tile; TileX = Mod(TileX, n); TileZ = Mod(TileZ, n);
            if (TileZ > n / 2) { TileZ = n - TileZ; TileX = Mod(-TileX, n); Turned = !Turned; }
        }
        static int Mod(int v, int n) { v %= n; return v < 0 ? v + n : v; }

        /// <summary>Moves the origin to the tile corner nearest a local point. Returns what must be added to every local position.</summary>
        public Vector3 Recentre(Vector3 local)
        {
            int dx = Mathf.RoundToInt((local.x - Bay.x) / PlanetSurface.Tile), dz = Mathf.RoundToInt((local.z - Bay.z) / PlanetSurface.Tile);
            TileX += Turned ? -dx : dx; TileZ += Turned ? -dz : dz; Settle(); return new Vector3(-dx * PlanetSurface.Tile, 0, -dz * PlanetSurface.Tile);
        }

        /// <summary>The plane position under a local point, not folded.</summary>
        public (double x, double z) Plane(Vector3 local) => (TileX * Tile + Sign * ((double)local.x - Bay.x), TileZ * Tile + Sign * ((double)local.z - Bay.z));

        public Place Canonical(Vector3 local, float yaw)
        {
            var p = Plane(local); var f = Surface.Fold(p.x, p.z); return new Place { x = f.x, z = f.z, y = local.y, yaw = Mathf.Repeat(yaw + (f.turned != Turned ? 180 : 0), 360) };
        }

        /// <summary>Where a place appears in this frame: the copy nearest to a local point.</summary>
        public Vector3 Local(in Place place, Vector3 near, out float yaw)
        {
            var p = Plane(near); var n = Surface.Nearest(p.x, p.z, place.x, place.z); yaw = Mathf.Repeat(place.yaw + (n.turned != Turned ? 180 : 0), 360);
            return new Vector3((float)(Sign * (n.x - TileX * Tile) + Bay.x), place.y, (float)(Sign * (n.z - TileZ * Tile) + Bay.z));
        }

        /// <summary>A velocity or other horizontal direction at a local point, on the canonical ground.</summary>
        public Vector3 ToCanonical(Vector3 v, Vector3 local) { var p = Plane(local); return Surface.Fold(p.x, p.z).turned != Turned ? new Vector3(-v.x, v.y, -v.z) : v; }
        public Vector3 ToLocal(Vector3 v, in Place at, Vector3 near) { var p = Plane(near); return Surface.Nearest(p.x, p.z, at.x, at.z).turned != Turned ? new Vector3(-v.x, v.y, -v.z) : v; }

        /// <summary>The plane tile that covers local tile (i, j) counted from the bay; its ground lies turned if <see cref="Turned"/> differs from the tile's own turn.</summary>
        public (int x, int z) PlaneTile(int i, int j) => Turned ? (TileX - 1 - i, TileZ - 1 - j) : (TileX + i, TileZ + j);
    }
}
