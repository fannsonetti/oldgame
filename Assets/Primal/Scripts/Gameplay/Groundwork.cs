using System;
using System.IO;
using Primal.Planet;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// What earthworks take and how far they go. PROVISIONAL: every number here waits for the owner's balancing and can be changed in
    /// place. Saves hold only the ground that came of them, so changing a number never moves ground already worked.
    /// </summary>
    public static class GroundRules
    {
        /// <summary>One blow of a dig takes a ball of this radius, set this deep into whatever is struck: floor, wall or roof. There is no limit to how deep or far one may go.</summary>
        public static float DigRadius = .9f, DigBite = .45f;
        /// <summary>The ball a fill puts back into a hollow.</summary>
        public static float FillRadius = .8f;
        public static GroundBrush Level = new GroundBrush { radius = 1.8f, core = .6f, step = .3f, maxDepth = 6, maxRaise = 6 };
        public static GroundBrush Raise = new GroundBrush { radius = 1.3f, core = .4f, step = .25f, maxDepth = 6, maxRaise = 6 };
        public static GroundBrush Smooth = new GroundBrush { radius = 2.2f, core = .5f, step = .5f, maxDepth = 6, maxRaise = 6 };
        public static ItemId DigTool = ItemId.AntlerPick, ShapeTool = ItemId.StoneHoe;
        /// <summary>What raising the ground or filling a hollow uses up, for each blow.</summary>
        public static ItemId Earth = ItemId.Stone;
        public static int EarthCost = 1;
        /// <summary>Metres along the ground and up or down from the worker's chest, and how much further the host allows for a guest's late position.</summary>
        public static float Reach = 3.2f, ReachHigh = 3.2f, Grace = 1.5f;

        public static ItemId Tool(GroundWork work) => work == GroundWork.Dig ? DigTool : ShapeTool;
        public static GroundBrush Brush(GroundWork work) => work switch { GroundWork.Level => Level, GroundWork.Raise => Raise, _ => Smooth };
        public static bool Pays(GroundWork work) => work == GroundWork.Raise || work == GroundWork.Fill;
    }

    /// <summary>One blow at the ground, as a player asks for it. The position is the point worked on; for a dig or a fill, the middle of its ball.</summary>
    public struct GroundOp { public GroundWork work; public Vector3 position; public ItemId tool; }

    /// <summary>
    /// Earthworks on a planet. Like the other world systems it runs requests on the authority, and a guest's go to the host. The change
    /// itself belongs to <see cref="PlanetWorld"/>; everything that stands or lies on the ground follows from here.
    /// </summary>
    public sealed class Groundwork : MonoBehaviour
    {
        public static Groundwork Instance { get; private set; }
        /// <summary>Set on a guest: requests go to the host instead of running here.</summary>
        public Action<GroundOp> Request;
        /// <summary>Authority: the ground was changed, and how to tell others.</summary>
        public event Action<Action<BinaryWriter>> Changed;
        public PlanetWorld Planet { get; private set; }
        GameplaySession session;
        static readonly Collider[] touched = new Collider[64];

        public void Begin(GameplaySession owner, PlanetWorld planet)
        {
            Instance = this; session = owner; Planet = planet; planet.mineMaterial = owner.environment.RockMaterial; planet.Reworked += Resurfaced; planet.Mined += Mined;
        }
        void OnDestroy() { if (Instance == this) Instance = null; if (Planet) { Planet.Reworked -= Resurfaced; Planet.Mined -= Mined; } }

        static float Flat(Vector3 v) { v.y = 0; return v.magnitude; }
        static MineChange Ball(in GroundOp op)
        {
            var at = World.Current.Send(op.position, out _); bool fill = op.work == GroundWork.Fill;
            return MineChange.At(at.x, at.y - WorldPlan.SeaLevel, at.z, fill ? GroundRules.FillRadius : GroundRules.DigRadius, fill);
        }

        /// <summary>Whether someone's field lies within a radius.</summary>
        static bool Farmed(Vector3 at, float radius)
        {
            var farm = FarmWorld.Instance; if (!farm) return false;
            for (float z = -radius; z <= radius; z += .4f) for (float x = -radius; x <= radius; x += .4f) if (x * x + z * z <= radius * radius && farm.SoilAt(at + new Vector3(x, 0, z)) != null) return true;
            return false;
        }

        /// <summary>Why this blow would do nothing, or null. The same answer for the player's hint and the authority's decision.</summary>
        public string Refusal(in GroundOp op, Vector3 from, float grace = 0)
        {
            var p = op.position; if (float.IsNaN(p.x + p.y + p.z) || float.IsInfinity(p.x + p.y + p.z) || (uint)op.work > (uint)GroundWork.Fill) return "The ground cannot be worked";
            if (op.tool != GroundRules.Tool(op.work)) return "Needs " + Items.Get(GroundRules.Tool(op.work)).name.ToLowerInvariant();
            if (Flat(p - from) > GroundRules.Reach + grace || Mathf.Abs(p.y - from.y - 1.2f) > GroundRules.ReachHigh + grace || !World.Current.Covers(p)) return "Too far away";
            if (op.work == GroundWork.Dig || op.work == GroundWork.Fill)
            {
                bool fill = op.work == GroundWork.Fill; float r = fill ? GroundRules.FillRadius : GroundRules.DigRadius; if (!Planet.Mines.Would(Ball(op))) return fill ? "There is nothing to fill" : "There is nothing to dig";
                if (p.y + r > Planet.HeightAt(Ball(op).MidX, Ball(op).MidZ) - .5f && Farmed(p, r)) return "The soil here is cultivated";
                // a player's own building may be undermined, but not buried; the world's own ruins stay put
                int n = Physics.OverlapSphereNonAlloc(p, r, touched, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var piece = touched[i].GetComponentInParent<BuildingPiece>(); if (piece && (fill || piece.state.abandoned)) return "Something is built here";
                    if (fill && touched[i].GetComponentInParent<PlayerMotor>()) return "Someone is standing here";
                }
                return null;
            }
            if (!World.Current.GroundAt(p.x, p.z, out float ground) || Mathf.Abs(ground - p.y) > 1 + grace) return "Only open ground can be shaped";
            if (World.Current.IceOver(p) && World.Current.SurfaceAt(p, out _, out _, out _)) return "Ice lies over the ground";
            var brush = GroundRules.Brush(op.work); if (Farmed(p, brush.radius)) return "The soil here is cultivated"; var at = World.Current.Send(p, out _); double moved = Planet.Ground.Edits.At(at.x, at.z);
            if (op.work == GroundWork.Raise && moved >= brush.maxRaise - .01) return "It goes no higher";
            int m = Physics.OverlapCapsuleNonAlloc(new Vector3(p.x, ground - .5f, p.z), new Vector3(p.x, ground + 1.5f, p.z), brush.radius, touched, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < m; i++) if (touched[i].GetComponentInParent<BuildingPiece>()) return "Something is built here";
            return null;
        }

        /// <summary>Runs a request here, or sends it to the host. What was paid for nothing comes back to the local player's pack.</summary>
        public void Submit(GroundOp op, Vector3 from, bool paid)
        {
            if (Request != null) { Request(op); return; }
            if (!Execute(op, from) && paid) session.Food.Receive(Refund);
        }

        public static ItemStack Refund => new ItemStack { item = GroundRules.Earth, count = GroundRules.EarthCost };

        /// <summary>The authority's side of a request from someone standing at <paramref name="from"/>. False if the ground did not change.</summary>
        public bool Execute(GroundOp op, Vector3 from, float grace = 0)
        {
            if (Refusal(op, from, grace) != null) return false;
            if (op.work == GroundWork.Dig || op.work == GroundWork.Fill)
            {
                var ball = Ball(op); if (!Planet.Mine(ball)) return false; session.MarkDirty(); Changed?.Invoke(w => { w.Write(true); ball.Write(w); }); return true;
            }
            var at = World.Current.Send(op.position, out _); double level = World.Current.GroundAt(from.x, from.z, out float feet) ? feet - WorldPlan.SeaLevel : 0; var ground = Planet.Ground;
            var change = ground.Edits.Shape(op.work, at.x, at.z, level, GroundRules.Brush(op.work), (x, z) => ground.Generated(x, z, out _, out _)); if (change == null) return false;
            Planet.Rework(change); session.MarkDirty(); Changed?.Invoke(w => { w.Write(false); change.Write(w); }); return true;
        }

        /// <summary>A guest: the host's word on how the ground now lies.</summary>
        public void Receive(BinaryReader r)
        {
            if (r.ReadBoolean()) { var ball = MineChange.Read(r); if (ball != null) Planet.Mine(ball); } else { var change = GroundChange.Read(r); if (change != null) Planet.Rework(change); }
        }

        // ------------------------------------------------------------------ what stands and lies on it
        void Resurfaced(GroundChange c)
        {
            Follow(at =>
            {
                var p = World.Current.Send(at, out _); float up = Planet.Rise(c, p.x, p.z); if (up == 0) return 0;
                return at.y + up < Planet.HeightAt(p.x, p.z) - .6f ? 0 : up; // what lies in a tunnel stays there
            }, c.MidX, c.MidZ, Mathf.Max(c.W, c.H) * .71f, true, false, 0);
        }

        void Mined(MineChange c, bool surface)
        {
            Follow(at =>
            {
                var p = World.Current.Send(at, out _); if (Planet.Surface.Distance(p.x, p.z, c.MidX, c.MidZ) > c.Radius + 1) return 0; double y = at.y - WorldPlan.SeaLevel + .3;
                double now = Planet.Mines.Floor(p.x, y, p.z), was = Planet.Mines.Floor(p.x, y, p.z, true); return Math.Abs(now - was) < .01 ? 0 : (float)(now - was);
            }, c.MidX, c.MidZ, c.Radius + 1, surface, true, c.MidY);
        }

        /// <summary>The ground moved: what rests on it goes with it, here as on every machine.</summary>
        void Follow(Func<Vector3, float> by, double midX, double midZ, float reach, bool surface, bool mined, double midY)
        {
            Physics.SyncTransforms();
            bool Near(Vector3 at, float more) { var p = World.Current.Send(at, out _); return Planet.Surface.Distance(p.x, p.z, midX, midZ) < reach + more; }
            if (surface && session.Scatter) session.Scatter.Reworked(by, midX, midZ, reach);
            if (session.ResourceNodes) { session.ResourceNodes.Reworked(by); session.ResourceNodes.Timber.Reworked(by, Near); }
            if (session.Food) session.Food.Reworked(by);
            if (session.Animals) foreach (var a in session.Animals.animals) if (a && Near(a.transform.position, 1)) { float d = by(a.transform.position); if (d > 0 || a.Settled) Lift(a.transform, d); }
            foreach (var player in session.Players.Values) if (player && !player.Carried && Near(player.transform.position, 1)) Lift(player.transform, Mathf.Max(0, by(player.transform.position))); // nobody is left inside raised ground; where it sank they simply fall
            if (session.Buildings) session.Buildings.Reworked(Near, session.HasWorldAuthority);
            Physics.SyncTransforms();
            var camera = Camera.main; if (!camera) return;
            var here = World.Current.Receive(new Vector3((float)midX, 0, (float)midZ), camera.transform.position, out _); if (Flat(here - camera.transform.position) > 60) return;
            if (mined) here.y = (float)(midY + WorldPlan.SeaLevel); else if (!World.Current.GroundAt(here.x, here.z, out here.y)) return;
            if (mined && midY < Planet.HeightAt(midX, midZ) - WorldPlan.SeaLevel - 2) BuildingFx.Stone(here, false); else BuildingFx.Earth(here);
        }

        static void Lift(Transform body, float by)
        {
            if (by == 0) return; body.TryGetComponent(out CharacterController controller); bool on = controller && controller.enabled; if (on) controller.enabled = false;
            body.position += Vector3.up * (by + (by > 0 ? .03f : 0)); if (on) controller.enabled = true;
        }
    }
}
