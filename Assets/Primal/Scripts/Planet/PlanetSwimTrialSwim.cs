using System;
using System.Collections;
using Primal.Gameplay;
using Primal.WorldGen;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>The swimming half: floating, strokes, a dive that stays down, the seabed, breath and drowning, a find picked up from the bed, ice, and back onto the shore.</summary>
    public sealed partial class PlanetSwimTrial
    {
        PlayerMotor Motor => planet.Local.Motor;
        float Depth { get { World.Current.SurfaceAt(Me, out float level, out _, out _); return level - Me.y; } }

        /// <summary>Drives the body by hand for a while, as the keys would.</summary>
        IEnumerator Drive(PlayerCommand command, float seconds, Func<bool> until = null)
        {
            for (float end = Time.time + seconds; Time.time < end && !(until != null && until());) { Motor.Simulate(command, Time.deltaTime); input.view.Face(command.cameraYaw, command.cameraPitch); yield return null; }
        }

        /// <summary>Pictures from the side while it keeps moving, to judge the strokes.</summary>
        IEnumerator Strokes(string name, PlayerCommand command, int count, float apart)
        {
            input.view.enabled = false; var eye = Camera.main.transform; var side = Quaternion.Euler(0, command.cameraYaw, 0) * new Vector3(2.6f, 0, .9f);
            for (int i = 0; i < count; i++)
            {
                for (float end = Time.time + apart; Time.time < end;) { Motor.Simulate(command, Time.deltaTime); eye.position = Me + side + Vector3.up * (Motor.Dive > .5f ? .7f : 1.45f); eye.LookAt(Me + Vector3.up * (Motor.Dive > .5f ? .5f : 1.1f)); yield return null; }
                yield return Shot(name + i);
            }
            input.view.enabled = true;
        }

        IEnumerator InTheWater()
        {
            if (!Shore(.1, .9, out var shore, out var deep)) { Note("No shore found to swim from"); yield break; }
            session.clock.Tide = 100; session.clock.SetPhase(.2); var body = planet.Local.Body; var breath = body.GetComponent<PlayerSurvival>(); var health = body.GetComponent<AnatomicalHealth>(); var bag = body.GetComponent<Inventory>();
            yield return Go(shore.x, shore.z, "Stood on the shore to swim from"); input.enabled = false; bool first = GameSettings.Data.firstPerson; GameSettings.Data.firstPerson = false;
            var sea = Here(deep.x, deep.z); float yaw = Mathf.Atan2(sea.x - Me.x, sea.z - Me.z) * Mathf.Rad2Deg; var out_ = new PlayerCommand { move = Vector2.up, cameraYaw = yaw, cameraPitch = 12 };
            yield return Drive(out_, 60, () => Motor.Swimming); Check(Motor.Swimming, $"Wading out, the water lifts the body at {Depth:0.00} m");
            yield return Drive(out_, 2); float fastest = 0; yield return Drive(out_, 25, () => { fastest = Mathf.Max(fastest, Motor.Speed); World.Current.GroundAt(Me.x, Me.z, out float bed); return Me.y - bed > 3; });
            Check(Motor.Swimming && Motor.Dive < .05f && fastest > 1.5f && fastest < 2.2f, $"Swims on at the surface at {fastest:0.00} m/s"); yield return Shot("swim-surface");
            var still = new PlayerCommand { cameraYaw = yaw, cameraPitch = 12 }; yield return Drive(still, 4); Check(Mathf.Abs(Depth - 1.38f) < .2f && breath.air > .99f, $"Floats with feet {Depth:0.00} m down and breathes"); yield return Strokes("tread", still, 2, .5f); yield return Strokes("crawl", out_, 4, .35f); GameSettings.Data.firstPerson = true; yield return Drive(out_, 1); yield return Shot("surface-first"); GameSettings.Data.firstPerson = false; yield return Drive(still, 2);
            var dive = still; dive.crouch = true; yield return Strokes("dive", dive, 4, .2f); yield return Drive(dive, .8f); float left = Depth; Check(left > 2.2f && Motor.Dive > .9f, $"Crouch takes it under, to {left:0.0} m"); yield return Drive(still, 6); Check(Motor.Dive > .9f && Mathf.Abs(Depth - left) < .6f, $"Let alone it stays down, {Depth:0.0} m"); yield return Shot("swim-hover");
            Check(breath.Submerged && breath.air < .95f, $"Under water the breath runs: {breath.air:0.00} left");
            var down = out_; down.cameraPitch = 45; var from = Me; yield return Drive(down, 1.2f); var way = (Me - from).normalized; Check(way.y < -.3f, $"Swims where the view points: {way.y:0.00} down at 45 degrees"); yield return Shot("swim-down");
            yield return Drive(down, 12, () => { World.Current.GroundAt(Me.x, Me.z, out float bed); return Me.y - bed < .25f; }); World.Current.GroundAt(Me.x, Me.z, out float floor); Check(Me.y > floor - .1f && Me.y < floor + 1, $"Reaches the seabed at {Depth:0.0} m, {Me.y - floor:0.00} m over it");
            var along = out_; along.cameraPitch = 5; yield return Drive(along, 1.5f); yield return Strokes("under", along, 4, .45f); yield return Shot("seabed-third"); GameSettings.Data.firstPerson = true; yield return Drive(along, 1); yield return Shot("seabed-first"); var low = along; low.cameraPitch = 30; yield return Drive(low, .6f); yield return Shot("seabed-first-down"); GameSettings.Data.firstPerson = false;
            // breath
            breath.air = .03f; float whole = health.GetNormalized(BodyPart.Torso); yield return Drive(still, 3); Check(breath.air <= 0 && health.GetNormalized(BodyPart.Torso) < whole, $"Out of breath it drowns: torso {whole:0.00} to {health.GetNormalized(BodyPart.Torso):0.00}");
            var up = still; up.jump = true; yield return Strokes("rise", up, 4, .35f); yield return Drive(up, 20, () => Motor.Dive < .05f); yield return Drive(still, 2); Check(!breath.Submerged, $"Jump brings it up, feet {Depth:0.00} m down"); yield return Drive(still, 5); Check(breath.air > .95f, "Its breath comes back at the surface"); health.ResetHealth();
            // the picture on the way through the surface
            input.view.enabled = false; var eye = Camera.main.transform; foreach (float h in new[] { .12f, 0f, -.12f }) { eye.position = new Vector3(Me.x + 5, World.Current.SeaAt(Me + Vector3.right * 5) + h, Me.z); eye.LookAt(new Vector3(Me.x, eye.position.y, Me.z)); yield return null; yield return Shot($"waterline{h * 100:+0;-0;0}"); } input.view.enabled = true;
            // back to land
            var back = out_; back.cameraYaw = yaw + 180; yield return Drive(back, 70, () => !Motor.Swimming && Motor.Grounded); Check(!Motor.Swimming && Motor.Grounded, "Swims back and stands up on the shore"); yield return Drive(back, 2); yield return Shot("ashore");
            yield return TheFinds(bag, still);
            yield return UnderIce(still);
            input.enabled = true; GameSettings.Data.firstPerson = first;
        }

        IEnumerator TheFinds(Inventory bag, PlayerCommand still)
        {
            ResourceField.Source find = null; float near = float.MaxValue; int count = 0;
            foreach (var s in session.ResourceNodes.sources)
                if (WorldScatter.Owns(s) && s.IsPickup && s.remaining > 0 && s.position.y < WorldPlan.SeaLevel - 2 && (s.item == ItemId.Stone || s.item == ItemId.Flint)) { count++; float d = (s.position - Me).sqrMagnitude; if (d < near) { near = d; find = s; } }
            Check(find != null, $"{count} stones and flints lie on the seabed round here"); if (find == null) yield break;
            var at = World.Current.Send(find.position, out _); int had = bag.Count(find.item); yield return Go(at.x + .5, at.z, "Dived to one"); var down = still; down.crouch = true; yield return Drive(down, 2); yield return Shot("find");
            session.ResourceNodes.Use(find, Me, out var got); if (got != null) foreach (var stack in got) bag.Add(stack.item, stack.count); yield return Drive(down, 1); Check(bag.Count(find.item) > had, $"Picks the {find.item} up off the bed {Depth:0.0} m down");
        }

        IEnumerator UnderIce(PlayerCommand still)
        {
            var plan = planet.Plan; int c = 0; while (c < plan.Cells && !(plan.ice != null && plan.IsSea(c) && plan.ice[c] > 160 && plan.Metres(c) < -6 && planet.Ground.Frozen(plan.Centre(c).x, plan.Centre(c).z, double.NaN) > .1)) c++; /* not one of the pack's open leads */ if (c == plan.Cells) { Note("No sea ice on this planet"); yield break; }
            var p = plan.Centre(c); yield return Go(p.x, p.z, "Went out on the sea ice"); float top = World.Current.SeaAt(Me) + .1f; Check(Mathf.Abs(Me.y - top) < .35f && !Motor.Swimming, $"The ice rides the tide: feet {Me.y - top:0.00} m from its top with the tide at {planet.Tides.At(p.x, p.z):0.00} m");
            Motor.Teleport(Me + Vector3.down * 3, Quaternion.identity); var up = still; up.jump = true; yield return Drive(up, 5); Check(Motor.Swimming && Depth > 1, $"Under it there is no way up: feet {Depth:0.00} m down"); yield return Shot("under-ice");
        }
    }
}
