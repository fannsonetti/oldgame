using Primal.Planet;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>The local player's earthworks on a planet: the antler pick digs wherever one looks, down, ahead or overhead, and the hoe
    /// levels, raises and smooths open ground or fills a hollow. It asks <see cref="Groundwork"/> for every change.</summary>
    public sealed partial class PlayerFarmer
    {
        /// <summary>What the hoe does to open ground now; R goes on to the next. Worlds with earthworks have no fields yet (see FarmWorld.Fertile); once they do, cultivating has to be one of these.</summary>
        internal GroundWork hoeing = GroundWork.Level;

        /// <summary>True when the tool in hand is for the ground here, so nothing else should be offered.</summary>
        bool Earthwork(ItemId held)
        {
            var world = Groundwork.Instance; bool pick = held == GroundRules.DigTool; if (!world || !pick && held != GroundRules.ShapeTool) return false;
            if (hands.Looked != null || hands.LookedTimber || !AimGround(out var at, out var along, out bool wall)) return false;
            if (!pick && !wall && Input.GetKeyDown(KeyCode.R)) hoeing = hoeing switch { GroundWork.Level => GroundWork.Raise, GroundWork.Raise => GroundWork.Smooth, _ => GroundWork.Level };
            if (!pick && !wall && FarmWorld.Instance.SoilAt(at) != null) return false; // the field comes first
            var op = new GroundOp { work = pick ? GroundWork.Dig : wall ? GroundWork.Fill : hoeing, position = at, tool = held };
            if (pick) op.position = at + along * (GroundRules.DigBite - GroundRules.DigRadius); // set into the rock along the view
            var why = world.Refusal(op, transform.position); bool pays = GroundRules.Pays(op.work) && !hands.Creative; string earth = Items.Get(GroundRules.Earth).name.ToLowerInvariant();
            if (why == null && pays && inventory.Available(GroundRules.Earth) < GroundRules.EarthCost) why = $"Needs {GroundRules.EarthCost} {earth}";
            ClaimsMouse = true; string cost = pays ? $" ({GroundRules.EarthCost} {earth})" : "";
            tip.Begin(Items.Get(held).name, pick ? "" : op.work.ToString());
            if (why == null) tip.Key("LMB", op.work switch { GroundWork.Dig => "Dig", GroundWork.Fill => "Fill the hollow" + cost, GroundWork.Level => "Level to your feet", GroundWork.Raise => "Raise the ground" + cost, _ => "Smooth the ground" });
            if (!pick && !wall) tip.Key("R", "Change the work");
            if (why != null) tip.Note(why, true);
            tip.End(); Mark(op, at, along, why == null);
            if (why == null && Mouse()) hands.SwingTool(at, () =>
            {
                if (body.Held != held || pays && inventory.Remove(GroundRules.Earth, GroundRules.EarthCost) < GroundRules.EarthCost) return; // handed back if nothing comes of it
                world.Submit(op, transform.position, pays);
            });
            return true;
        }

        /// <summary>A ring on the open ground, or round the spot on a wall or roof that a blow would take.</summary>
        void Mark(in GroundOp op, Vector3 at, Vector3 along, bool good)
        {
            Line(16, good); bool ball = op.work == GroundWork.Dig || op.work == GroundWork.Fill; var turn = Quaternion.FromToRotation(Vector3.up, -along); float radius = ball ? .6f : GroundRules.Brush(op.work).radius;
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI / 8; var ring = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius;
                if (ball) { mark.SetPosition(i, at + turn * ring - along * .08f); continue; }
                var p = at + ring; if (World.Current.GroundAt(p.x, p.z, out float y)) p.y = y; mark.SetPosition(i, p + Vector3.up * .05f);
            }
        }

        /// <summary>The bare ground or rock in view, within reach of the hands; <paramref name="wall"/> if it was laid bare by digging.</summary>
        bool AimGround(out Vector3 at, out Vector3 along, out bool wall)
        {
            at = default; var ray = input.view.Aim; along = ray.direction; float stop = Vector3.Distance(ray.origin, transform.position) + GroundRules.Reach + 2; Collider met = null;
            foreach (var h in Physics.RaycastAll(ray, stop, ~0, QueryTriggerInteraction.Ignore)) if (h.distance < stop && !h.collider.transform.IsChildOf(transform)) { stop = h.distance; met = h.collider; at = h.point; }
            wall = met && met.TryGetComponent<MineWall>(out _); if (!(wall || met is TerrainCollider || met && met.transform.parent && met.transform.parent.name.StartsWith("Mine "))) return false;
            var off = at - transform.position; float high = Mathf.Abs(off.y - 1.2f); off.y = 0; return off.magnitude <= GroundRules.Reach && high <= GroundRules.ReachHigh;
        }
    }
}
