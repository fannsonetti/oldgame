#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Play the Game scene, then run PRIMAL/Check Log Holder: build it, stack carried logs, take them back, the guest's copy, and
    /// taking down a full one. Results and pictures go to Temp/PrimalValidation/LogHolder. Everything made is removed.
    /// </summary>
    public sealed class LogHolderPlayModeChecks : MonoBehaviour
    {
        const string Folder = "Temp/PrimalValidation/LogHolder";
        readonly List<string> results = new List<string>();
        Camera shot;

        [UnityEditor.MenuItem("PRIMAL/Check Log Holder (Play Mode)")]
        static void Run() { if (Application.isPlaying) new GameObject("Log holder checks").AddComponent<LogHolderPlayModeChecks>(); }

        void Check(bool condition, string message)
        {
            results.Add((condition ? "PASS " : "FAIL ") + message); File.WriteAllLines(Folder + "/results.txt", results);
            if (!condition) Debug.LogError("[Log holder checks] " + message);
        }

        void Picture(string name, Vector3 target, float distance, Vector3 from)
        {
            if (!shot) { shot = new GameObject("Check camera").AddComponent<Camera>(); shot.enabled = false; shot.fieldOfView = 45; shot.nearClipPlane = .05f; }
            shot.transform.position = target + from.normalized * distance; shot.transform.LookAt(target);
            var rt = RenderTexture.GetTemporary(960, 640, 24); shot.targetTexture = rt; shot.Render();
            var old = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(960, 640, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, 960, 640), 0, 0); t.Apply();
            File.WriteAllBytes(Folder + "/" + name + ".png", t.EncodeToPNG());
            RenderTexture.active = old; shot.targetTexture = null; RenderTexture.ReleaseTemporary(rt); Destroy(t);
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(Folder);
            var session = FindObjectOfType<GameplaySession>(); var builds = BuildingWorld.Instance; var food = FoodWorld.Instance;
            var butcher = FindObjectOfType<PlayerButcher>(); var player = butcher.GetComponent<PlayerMotor>(); var pack = butcher.GetComponent<Inventory>();
            var home = player.transform.position; var homeRot = player.transform.rotation; pack.ReleaseLog(); pack.ReleaseCarcass();
            var viewer = new GameObject("Check builder").transform; string why = null;
            BuildingPiece Place(string id, Vector3 near)
            {
                // the first clear, level spot around here
                for (int i = 0; i < 400; i++)
                {
                    float a = i * 2.4f, r = 3 + i * .12f; var at = near + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r); at.y = session.environment.GroundHeight(at.x, at.z);
                    var before = new HashSet<uint>(builds.pieces.Keys); viewer.position = at + Vector3.back * 2.5f;
                    var plan = builds.Solve(BuildingDefinition.Find(id), new Ray(at + Vector3.up * 2, Vector3.down), viewer, false, 2, 0);
                    if (!plan.valid) { why = plan.reason; continue; }
                    builds.Execute(new BuildOp { kind = BuildOpKind.Place, def = id, position = plan.position, rotation = plan.rotation, amount = 1 }, viewer.position);
                    var made = builds.pieces.Values.FirstOrDefault(p => !before.Contains(p.Id)); if (made) return made;
                }
                return null;
            }
            var researched = BuildingDefinition.Researched;
            BuildingDefinition.Researched = k => k != "log_holder"; Check(!Place("log_holder", home + new Vector3(0, 0, 8)), "Refused until its engram is learned");
            BuildingDefinition.Researched = _ => true; var holder = Place("log_holder", home + new Vector3(0, 0, 8)); BuildingDefinition.Researched = researched;
            Destroy(viewer.gameObject);
            Check(holder && holder.Complete, "The holder is placed by the authority once known: " + why); if (!holder) yield break;
            var side = holder.transform.TransformPoint(0, .2f, -2.1f); player.Teleport(side, holder.transform.rotation); yield return new WaitForSeconds(.5f);
            var middle = holder.transform.TransformPoint(0, .75f, 0); var view = holder.transform.rotation * new Vector3(1, .45f, -.75f);
            Picture("1_empty", middle, 4.2f, view);

            var rng = new System.Random(5); float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());
            TimberData Timber() { float h = R(6, 12), r = R(.07f, .16f), y = R(0, 3); return new TimberData { r0 = r * 1.15f, r1 = r * .5f, height = h, y0 = y, y1 = y + R(.6f, 2) }; }
            void Store(TimberData t) => food.Submit(new FoodOp { kind = FoodOpKind.StoreRack, station = holder.Id, part = (int)ItemId.Log, timber = t, position = holder.transform.position }, player.transform.position);
            var first = Timber(); pack.CarryLog(first); pack.ReleaseLog(); Store(first); yield return null;
            Check(StorageRack.All(holder).Count == 1 && !pack.CarryingLog, "A carried log is stacked");
            int refused = 0;
            for (int i = 0; i < 80 && refused < 3; i++)
            {
                Store(Timber()); yield return null;
                if (pack.CarryingLog) { refused++; pack.ReleaseLog(); }
                if (i == 8) Picture("2_some", middle, 4.2f, view);
            }
            int full = StorageRack.All(holder).Count; var shown = holder.GetComponentsInChildren<MeshRenderer>().Count(r => r.name.EndsWith("on rack"));
            Check(refused > 0, "A log that no longer fits goes back on the carrier's shoulder");
            Check(full >= 20 && shown == full, $"Every stored log is shown ({shown} of {full})");
            Picture("3_full", middle, 4.2f, view); Picture("3_end", middle, 3.2f, holder.transform.right); Picture("3_side", middle, 4, -holder.transform.forward); Picture("3_above", middle, 4, holder.transform.rotation * new Vector3(.3f, 1, -.4f));

            // the guest's copy, from the same message the host sends
            var guest = new GameObject("Guest log holder").AddComponent<BuildingWorld>(); string json = JsonUtility.ToJson(holder.state);
            guest.Apply(JsonUtility.FromJson<BuildingRecord>(json)); var copy = guest.pieces[holder.Id];
            Check(StorageRack.All(copy).Select(l => (l.id, l.position)).SequenceEqual(StorageRack.All(holder).Select(l => (l.id, l.position))) && json.Length < 400000, $"A guest sees the same stack ({json.Length / 1024} KB a change)");
            guest.gameObject.SetActive(false); Destroy(guest.gameObject);

            // what the player aims at is what comes out, unless others lie on it
            var all = StorageRack.All(holder); var top = all.OrderBy(l => -l.position.y).First(); var under = all.First(l => !StorageRack.Free(holder, l));
            var over = holder.transform.TransformPoint(top.position) + Vector3.up * 2;
            Check(StorageRack.Aimed(holder, new Ray(over, Vector3.down)) == top, "Aiming at the top log picks it");
            food.Submit(new FoodOp { kind = FoodOpKind.TakeRack, station = holder.Id, id = under.id }, player.transform.position);
            Check(!pack.CarryingLog && StorageRack.All(holder).Count == full, "A log under others stays");
            string went = JsonUtility.ToJson(top.timber);
            food.Submit(new FoodOp { kind = FoodOpKind.TakeRack, station = holder.Id, id = top.id }, player.transform.position); yield return null;
            Check(pack.CarryingLog && JsonUtility.ToJson(pack.CarriedTimber) == went && StorageRack.All(holder).Count == full - 1, "The top log goes onto the shoulder, unchanged");
            food.Submit(new FoodOp { kind = FoodOpKind.TakeRack, station = holder.Id, id = top.id }, player.transform.position);
            Check(StorageRack.All(holder).Count == full - 1, "It is taken once");
            yield return new WaitForSeconds(1); Picture("4_taken", middle, 5.5f, holder.transform.rotation * new Vector3(1, .4f, -.5f));
            pack.ReleaseLog();

            // taking a loaded holder apart leaves every log on the ground, near where it stood
            player.Teleport(home, homeRot); yield return null;
            var yard = session.ResourceNodes.Timber; var known = new HashSet<int>(yard.pieces.Keys); var spot = holder.transform.position;
            builds.Execute(new BuildOp { kind = BuildOpKind.Dismantle, piece = holder.Id }, spot);
            Picture("5_released", middle, 5.5f, view);
            List<TimberPiece> Fallen() => yard.pieces.Values.Where(p => p && !known.Contains(p.id)).ToList();
            for (float t = 0; t < 15 && Fallen().Any(p => !p.Settled); t += Time.deltaTime) yield return null;
            var fallen = Fallen(); float far = fallen.Count == 0 ? 0 : fallen.Max(p => Vector3.Distance(p.Centre, spot));
            Check(!builds.pieces.ContainsKey(holder.Id) && fallen.Count == full - 1 && far < 6, $"Taking it apart drops every log ({fallen.Count} of {full - 1}, at most {far:F1} m away, {fallen.Count(p => p.Settled)} at rest)");
            Picture("6_fallen", spot + Vector3.up * .4f, 6, view);
            foreach (var p in fallen) { yard.pieces.Remove(p.id); Destroy(p.gameObject); }
            results.Add("DONE"); File.WriteAllLines(Folder + "/results.txt", results);
            if (shot) Destroy(shot.gameObject); Destroy(gameObject);
        }
    }
}
#endif
