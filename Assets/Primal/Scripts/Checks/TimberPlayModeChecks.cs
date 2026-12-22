#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Primal.Gameplay
{
    /// <summary>
    /// Run in a disposable Game play session: fells a tree with a notch at a chosen height, watches the top go over and
    /// come to rest, strips its crown, cuts it into a log and wood, picks them up and breaks the stump, with pictures
    /// along the way. Results and pictures: Temp/PrimalValidation/Timber.
    /// </summary>
    public sealed class TimberPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/Timber";
        readonly List<string> results = new List<string>();
        public bool Done { get; private set; }

        void Check(bool ok, string label)
        {
            results.Add((ok ? "PASS " : "FAIL ") + label);
            Directory.CreateDirectory(Folder); File.WriteAllLines(Folder + "/results.txt", results);
            if (!ok) Debug.LogError("[Timber checks] FAIL " + label);
        }

        Camera cam; ThirdPersonCamera follow;
        IEnumerator Shot(string name, Vector3 from, Vector3 at)
        {
            cam.transform.position = from; cam.transform.LookAt(at);
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Folder + "/" + name + ".png", tex.EncodeToPNG()); Destroy(tex);
        }

        IEnumerator Start()
        {
            var session = FindObjectOfType<GameplaySession>();
            while (!session || !session.Ready) yield return null;
            yield return new WaitForSeconds(.5f);
            Directory.CreateDirectory(Folder);
            var field = session.ResourceNodes; var yard = field.Timber; var player = session.Players[0];
            cam = Camera.main; follow = cam.GetComponent<ThirdPersonCamera>(); if (follow) follow.enabled = false;

            // a tall tree with open ground on one side
            ResourceField.Source tree = null; Vector3 side = Vector3.zero;
            foreach (var s in field.sources.Where(s => s.punch && !s.IsStump && s.visual && s.visual.GetComponent<TrunkShape>() && s.visual.GetComponent<TrunkShape>().height * s.visual.transform.lossyScale.x > 6).OrderBy(s => (s.position - player.transform.position).sqrMagnitude))
            {
                for (int a = 0; a < 8 && tree == null; a++)
                {
                    var dir = Quaternion.Euler(0, a * 45, 0) * Vector3.forward;
                    if (!Physics.SphereCast(s.position + Vector3.up * 2, .6f, dir, out _, 10, ~0, QueryTriggerInteraction.Ignore)) { tree = s; side = dir; }
                }
                if (tree != null) break;
            }
            Check(tree != null, "Found a tree with room to fall");
            if (tree == null) { Done = true; yield break; }
            var shape = tree.visual.GetComponent<TrunkShape>(); var root = tree.visual.transform;
            player.Teleport(tree.position + side * 3 + Vector3.up * .2f, Quaternion.LookRotation(-side)); Physics.SyncTransforms();
            var from = tree.position + side * 1.2f;
            var basePoint = root.TransformPoint(shape.basePos);

            // a notch where the blows land: low on the trunk, facing the striker
            var low = basePoint + Vector3.up * .8f * root.lossyScale.x + side * shape.r0;
            field.Punch(tree, from, low);
            Check(tree.notch != null && Mathf.Abs(tree.notch[0].y - .8f) < .051f, $"The notch is cut where the first blow landed ({tree.notch[0].y:F2} m up)");
            var toward = root.rotation * shape.rot * new Vector3(tree.notch[0].toward.x, 0, tree.notch[0].toward.y);
            Check(Vector3.Dot(toward, side) > .9f, "The notch faces the striker");
            var bark = root.Find("Tree Bark").GetComponent<MeshFilter>().sharedMesh;
            if (tree.notchMaterial) // a modelled species: the bark's shader cuts the notch, centred on the cut's height up the axis
            {
                var centre = tree.notchMaterial.GetVector("_NotchO"); var up = root.rotation * shape.rot * Vector3.up;
                float at = Vector3.Dot((Vector3)centre - basePoint, up) / root.lossyScale.x;
                Check(Mathf.Abs(at - tree.notch[0].y) < .01f && tree.notchMaterial.GetVector("_NotchU").w > 0, $"Only the trunk around the notch is cut ({at:F2} m up)");
            }
            else {
            var moved = bark.vertices.Select((v, i) => (v, i)).Where(p => p.i < shape.trunkVerts && Vector3.Distance(p.v, tree.barkVerts[p.i]) > .001f).Select(p => (Quaternion.Inverse(shape.rot) * (tree.barkVerts[p.i] - shape.basePos)).y).ToList(); // up the trunk's own (leaning) axis
            Check(moved.Count > 0 && moved.All(y => Mathf.Abs(y - .8f) < TrunkShape.HalfWidth + .01f), "Only the trunk around the notch is carved");
            }
            while (tree.remaining > TimberRules.Power(ItemId.None)) field.Punch(tree, from, low);
            yield return Shot("1-notched", from + side * 1.5f + Vector3.up * 1.4f + Vector3.Cross(side, Vector3.up) * 1.2f, basePoint + Vector3.up * .8f);

            // the fall: from the stump's own pose, over toward the notch, with nothing jumping between frames
            field.Punch(tree, from, low);
            var stump = field.Get(tree.id); var top = yard.pieces.Values.Where(p => !p.stump && p.body).OrderByDescending(p => p.id).First();
            Check(stump != null && stump.IsStump && Mathf.Abs(stump.timber.y1 - .8f) < .051f, "A stump is left at the height of the cut");
            Check(Vector3.Distance(top.transform.position, basePoint) < .01f && Vector3.Angle(top.transform.up, root.rotation * shape.rot * Vector3.up) < .1f, "The top starts exactly where the trunk stood: no snap into physics");
            var lastPos = top.transform.position; var lastRot = top.transform.rotation; float worstTurn = 0, worstMove = 0; var clock = Time.time; bool tipped = false; float down = -1, released = -1;
            var trace = new List<string>(); float nextTrace = 0;
            while (top && !top.Settled && Time.time - clock < 15)
            {
                yield return null;
                if (!top) break;
                worstTurn = Mathf.Max(worstTurn, Quaternion.Angle(lastRot, top.transform.rotation)); worstMove = Mathf.Max(worstMove, Vector3.Distance(lastPos, top.transform.position));
                lastPos = top.transform.position; lastRot = top.transform.rotation;
                float t = Time.time - clock;
                if (released < 0 && !top.hinge) released = t;
                if (down < 0 && Vector3.Angle(top.transform.up, Vector3.up) > 75) down = t;
                if (t >= nextTrace) { nextTrace += .5f; trace.Add($"{t:F1}s v {top.body.velocity.magnitude:F2} w {top.body.angularVelocity.magnitude:F2} tilt {Vector3.Angle(top.transform.up, Vector3.up):F0}"); }
                if (!tipped && Vector3.Angle(top.transform.up, Vector3.up) > 35) { tipped = true; yield return Shot("2-falling", tree.position + Vector3.Cross(side, Vector3.up) * 9 + Vector3.up * 3, tree.position + side * 3 + Vector3.up * 2); }
            }
            File.WriteAllLines(Folder + "/fall.txt", trace);
            float settled = Time.time - clock;
            Check(top && top.Settled && settled - down < 3.5f, $"The top leaves the stump at {released:F1} s, is down at {down:F1} s and at rest at {settled:F1} s");
            var lying = top.transform.up;
            Check(Vector3.Angle(lying, Vector3.up) > 55 && Vector3.Dot(Vector3.ProjectOnPlane(lying, Vector3.up).normalized, side) > .6f, "It falls toward the notch side and lies down");
            Check(worstTurn < 12 && worstMove < .6f, $"No frame jumps: at most {worstTurn:F1}° and {worstMove:F2} m per frame");
            Check(top.body.isKinematic, "A resting trunk costs no physics");
            var mid = top.Centre;
            yield return Shot("3-fallen", mid + Vector3.Cross(lying, Vector3.up).normalized * 5 + Vector3.up * 3, mid);

            // the crown is cut away first: sticks and thatch lie about
            int before = field.sources.Count(s => s.item == ItemId.Stick && s.IsPickup);
            for (int i = 0; i < 10 && top.HasCrown; i++) yard.Apply(top.id, top.height - .3f, Vector2.up, 2);
            Check(!top.HasCrown && field.sources.Count(s => s.item == ItemId.Stick && s.IsPickup) > before, "Stripping the crown leaves sticks to pick up");
            Check(!top.Collectable(out _, out _, out var why) && why != null && why.StartsWith("Too long"), "A whole trunk is too long to carry: " + why);

            // cut a log from the butt end, then a short length of wood
            int id = top.id; float cutAt = top.y0 + 1.75f / top.Scale; var clockCut = Stopwatch.StartNew(); int blows = 0;
            while (yard.pieces.ContainsKey(id) && blows < 200) { yard.Apply(id, cutAt, Vector2.up, 1); blows++; } // a life-size butt log takes dozens
            float perBlow = (float)clockCut.Elapsed.TotalMilliseconds / blows;
            var halves = yard.pieces.Values.Where(p => !p.stump && p.id > id).ToList();
            Check(!yard.pieces.ContainsKey(id) && halves.Count == 2, $"A cut through the trunk leaves two pieces ({blows} blows, {perBlow:F2} ms each)");
            var butt = halves.OrderBy(p => p.y0).First(); var rest = halves.OrderBy(p => p.y0).Last();
            for (float t = Time.time; Time.time - t < 12 && !(butt.Settled && rest.Settled);) yield return null;
            Check(butt.Settled && butt.Collectable(out var item, out int n, out _) && item == ItemId.Log && n == 1, $"A {butt.Length:F1} m length of trunk is a log");
            float shortCut = rest.y0 + .43f / rest.Scale; int restId = rest.id;
            for (int blow = 0; blow < 20 && yard.pieces.ContainsKey(restId); blow++) yard.Apply(restId, shortCut, Vector2.up, 2);
            var wood = yard.pieces.Values.Where(p => !p.stump && p.id > restId).OrderBy(p => p.y0).First();
            for (float t = Time.time; Time.time - t < 12 && !wood.Settled;) yield return null;
            bool isWood = wood.Collectable(out item, out n, out _) && item == ItemId.Wood && n == 1;
            Check(wood.Settled && isWood, $"A short {wood.Length:F1} m length of a thick trunk is wood, never a log under 60 cm");
            var thin = wood;
            float saved0 = thin.r0, saved1 = thin.r1; thin.r0 = thin.r1 = .06f / thin.Scale;
            Check(thin.Collectable(out item, out _, out _) && item == ItemId.Wood, "A short segment of wood thickness is wood");
            thin.r0 = thin.r1 = .03f / thin.Scale;
            Check(thin.Collectable(out item, out _, out _) && item == ItemId.Stick, "A short segment too thin for wood is a stick");
            thin.r0 = saved0; thin.r1 = saved1;
            yield return Shot("4-cut", butt.Centre + Vector3.Cross(butt.transform.up, Vector3.up).normalized * 4 + Vector3.up * 2.5f, butt.Centre);

            // gathered by hand, through the field like any pickup
            Check(butt.pickup != null && field.sources.Contains(butt.pickup), "The log is a pickup");
            Check(field.Use(butt.pickup, butt.Centre, out var reward) && reward[0].item == ItemId.Log, "Picking it up gives a log");
            yield return null;
            Check(!butt, "The picked-up log is gone from the world");
            Check(ItemModels.Build(ItemId.Log, new System.Random(1)).vertexCount > 0 && ItemIcons.Get(ItemId.Log), "A log has a held model and an icon");

            int stoneBlow = 2 | TimberPiece.StoneBlow;
            field.SpawnDroppedLog(-99999, tree.position + Vector3.right * 3, TimberData.Standard, true);
            var stand = field.Timber.pieces[-99999];
            Check(stand.Settled && Vector3.Dot(stand.transform.up, Vector3.up) > .999f, "Placed log stays upright");
            Check(!yard.Apply(stand.id, (stand.y0 + stand.y1) * .5f, Vector2.right, stoneBlow), "A side strike does not split the upright log");
            Check(!yard.Apply(stand.id, stand.y1, Vector2.right, 2) && !yard.Strike(stand, stand.Point(stand.y1), stand.Point(stand.y1) + Vector3.right, 2), "A hand axe cannot split it");
            var piecesBefore = yard.pieces.Count; float fullMass = stand.Data.Mass; var baseAt = stand.Point(stand.y0);
            Check(yard.Apply(stand.id, stand.y1, Vector2.right, stoneBlow) && !yard.Apply(stand.id, stand.y1, Vector2.right, stoneBlow) && !yard.pieces.ContainsKey(stand.id), "The first strike splits the log once");
            var slices = yard.pieces.Values.Where(p => p.id > stand.id && p.Upright).ToList();
            Check(slices.Count == 2 && yard.pieces.Count == piecesBefore + 1 && slices.All(h => Mathf.Approximately(h.sweep, 180) && h.pickup != null && h.pickup.item == ItemId.Log), "It becomes two equal slices, still too thick to be wood");
            Check(Mathf.Abs(slices[0].Data.Mass + slices[1].Data.Mass - fullMass) < .01f * fullMass && slices.All(h => Mathf.Approximately(h.r0, stand.r0) && Mathf.Approximately(h.Scale, stand.Scale)), "The slices keep the log's dimensions and mass between them");
            yield return new WaitForSeconds(.6f);
            Check(slices.All(h => (new Vector3(h.transform.position.x, 0, h.transform.position.z) - new Vector3(baseAt.x, 0, baseAt.z)).magnitude > .005f && Vector3.Dot(h.transform.up, Vector3.up) > .999f) && slices.All(h => h.GetComponent<MeshCollider>()), "They ease apart, upright, with their own colliders");
            var half = slices[0]; yard.Apply(half.id, half.y1, Vector2.right, stoneBlow);
            var quarters = yard.pieces.Values.Where(p => p.id > slices[1].id && p.Upright).ToList();
            Check(quarters.Count == 2 && quarters.All(q => Mathf.Approximately(q.sweep, 90) && q.pickup != null && q.pickup.item == ItemId.Wood), "Each half splits into two quarters, which are wood");
            yard.Apply(quarters[0].id, quarters[0].y1, Vector2.right, stoneBlow);
            var sticks = yard.pieces.Values.Where(p => p.id > quarters[1].id && p.Upright).ToList();
            Check(sticks.Count == 2 && sticks.All(s => s.pickup != null && s.pickup.item == ItemId.Stick) && !sticks[0].CanSplit(out _, out _), "A piece of wood splits into two sticks, which cannot be split again");

            // the stump stays until its base is broken
            var stumpPiece = stump.timber; float tall = stumpPiece.y1;
            field.Punch(stump, from);
            Check(stumpPiece && stumpPiece.y1 < tall, "Each blow beats the stump down");
            while (stump.remaining > 0) field.Punch(stump, from);
            yield return null;
            Check(!stumpPiece && !field.sources.Contains(stump) && field.sources.Any(s => s.item == ItemId.Wood && s.IsPickup && (s.position - tree.position).sqrMagnitude < 4), "Broken out, the stump leaves wood behind");

            Check(yard.pieces.Values.All(p => !p.body || p.body.isKinematic || !p.Settled), "Every resting piece is kinematic");
            if (follow) follow.enabled = true;
            Done = true;
            Debug.Log("[Timber checks]\n" + string.Join("\n", results));
        }
    }
}
#endif
