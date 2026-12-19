#if UNITY_EDITOR
using System.Collections;
using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Primal.Planet
{
    // Run in an isolated editor process with -batchmode -executeMethod Primal.Planet.SolarFlightTrial.Run
    [DefaultExecutionOrder(500)]
    public sealed class SolarFlightTrial : MonoBehaviour
    {
        const string Key="Primal.SolarTrial";
        public static void Run()
        {
            if (!Application.isBatchMode) return;
            EditorSceneManager.OpenScene("Assets/Scenes/GamePlanet.unity");
            SessionState.SetBool(Key,true);
            EditorApplication.EnterPlaymode();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (!SessionState.GetBool(Key,false)) return;
            SessionState.SetBool(Key,false);
            new GameObject("Solar trial").AddComponent<SolarFlightTrial>();
        }

        OrbitalView view;
        PlanetWorld world;
        MapPanel map;
        int cells;
        void Report(string stage)
        {
            Debug.Log($"[SolarTrial] {stage} frame={Time.frameCount} solar={view.SolarPosition:F5} home={view.Height:F1} lunar={view.LunarClearance:F2} explored={map.CellsExplored}");
            capture=stage;
        }

        string capture;
        void LateUpdate()
        {
            if (capture==null) return;
            // Batch play has no Game view to capture. Draw the normal two cameras in depth order.
            var camera=Camera.main;
            var before=RenderTexture.active;
            var target=camera.targetTexture;
            var output=target ? target : RenderTexture.GetTemporary(960,540,24);
            camera.targetTexture=output;
            foreach (var c in Camera.allCameras)
                if (c.name=="Celestial background")
                {
                    c.Render();
                    if (capture.EndsWith("Sun"))
                    {
                        var axis=(c.transform.parent.position-c.transform.position).normalized;
                        if (!view.InSolarFrame && Vector3.Distance(c.transform.position,c.transform.parent.position)>250)
                            Debug.LogError("[SolarTrial] sky displaced after origin shift");
                        Debug.Log($"[SolarTrial] {capture} viewport={c.WorldToViewportPoint(c.transform.parent.position):F3} altitude={camera.transform.TransformDirection(c.transform.InverseTransformDirection(axis)).y:F3} space={view.Space:F3} eye={camera.transform.position.y}");
                    }
                }
            if (capture=="GroundSun")
            {
                var moon=GameObject.Find("Lunar terrain").transform;
                foreach (var c in Camera.allCameras)
                {
                    if (c.name!="Celestial background") continue;
                    var tr=c.transform;
                    var pos=tr.position;
                    var rot=tr.rotation;
                    var sun=(tr.parent.position-moon.position).normalized;
                    foreach (int sign in new[]{1,-1})
                    {
                        var dir=(sign*sun+.3f*Vector3.up).normalized;
                        tr.SetPositionAndRotation(moon.position+dir*(moon.localScale.x*3),Quaternion.LookRotation(-dir));
                        c.Render();
                        RenderTexture.active=c.targetTexture;
                        var lunar=new Texture2D(c.pixelWidth,c.pixelHeight,TextureFormat.RGB24,false);
                        lunar.ReadPixels(new Rect(0,0,lunar.width,lunar.height),0,0);
                        File.WriteAllBytes(Path.GetFullPath(sign>0 ? "Logs/MoonLight.png" : "Logs/MoonDark.png"),lunar.EncodeToPNG());
                        Destroy(lunar);
                    }
                    tr.SetPositionAndRotation(pos,rot);
                    c.Render();
                }
            }
            camera.Render();
            RenderTexture.active=output;
            var image=new Texture2D(output.width,output.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,output.width,output.height),0,0);
            File.WriteAllBytes(Path.GetFullPath("Logs/"+capture+".png"),image.EncodeToPNG());
            Destroy(image);
            RenderTexture.active=before;
            camera.targetTexture=target;
            if (!target) RenderTexture.ReleaseTemporary(output);
            capture=null;
        }

        static void Finish(int result)
        {
            Debug.Log("[SolarTrial] result "+result);
            if (Application.isBatchMode) EditorApplication.Exit(result);
            else EditorApplication.ExitPlaymode();
        }

        void AimSun(string label)
        {
            foreach (var c in Camera.allCameras)
                if (c.name=="Celestial background")
                {
                    var axis = c.transform.parent.position-c.transform.position;
                    view.Look = Quaternion.LookRotation(Camera.main.transform.TransformDirection(c.transform.InverseTransformDirection(axis)))*Quaternion.Euler(0,14,0);
                    Report(label);
                }
        }

        void Update()
        {
            if (Time.timeSinceLevelLoad>210) { Debug.LogError("[SolarTrial] timeout"); Finish(2); }
        }

        IEnumerator Start()
        {
            while (!(world=FindObjectOfType<PlanetWorld>()) || world.Local?.Motor==null ||
                !world.Local.Motor.controlsReady || !(map=FindObjectOfType<MapPanel>())) yield return null;
            Time.captureDeltaTime=1f/30;
            FindObjectOfType<GameplaySession>().clock.SetPhase(.91);
            view=world.GetComponent<OrbitalView>();
            yield return new WaitForSeconds(2);
            view.ToggleFlight();
            var session=FindObjectOfType<GameplaySession>();
            foreach (int hour in new[]{0,6,18,12})
            {
                session.SetHour(hour);
                // Commands can run after Advance. Wait for the next complete pose.
                yield return null;
                yield return null;
                Debug.Log($"[SolarTrial] requested {hour}, local {(session.clock.LocalPhase*24+6)%24:F4}");
            }
            AimSun("GroundSun");
            yield return null;
            view.Look=Quaternion.identity;
            view.Autopilot=Vector3.up;
            while (view.Space<.4f && !view.InSolarFrame) yield return null;
            AimSun("AscentSun");
            yield return null;
            view.Look=Quaternion.identity;
            while (!view.InSolarFrame) yield return null;
            view.Autopilot=Vector3.zero;
            AimSun("SpaceSun");
            yield return null;
            view.Look=Quaternion.LookRotation(view.ToHome,Vector3.forward);
            view.Autopilot=Vector3.back;
            Report("Departure");
            cells=map.CellsExplored;
            while (view.ToHome.magnitude<5*view.Radius) yield return null;
            view.Look*=Quaternion.AngleAxis(67,Vector3.forward);
            view.Autopilot=Vector3.right;
            var start=view.SolarPosition;
            while ((view.SolarPosition-start).magnitude<1) yield return null;
            Report("RolledStrafe");
            yield return null;
            bool approach=false;
            view.Autopilot=Vector3.forward;
            while (view.LunarClearance>3)
            {
                var aim=view.ToMoon.normalized;
                if (Vector3.Dot(aim,view.ToHome.normalized)>.68f && view.ToHome.magnitude<view.ToMoon.magnitude)
                    aim=Vector3.ProjectOnPlane(aim,view.ToHome).normalized;
                view.Look=Quaternion.LookRotation(aim);
                if (!approach && view.LunarClearance<view.Radius*.5f) { Report("Approach"); approach=true; }
                yield return null;
            }
            view.Autopilot=Vector3.zero;
            view.Look=Quaternion.LookRotation(Vector3.ProjectOnPlane(view.ToHome,Vector3.up),Vector3.up);
            yield return new WaitForSeconds(.5f);
            view.ToggleFlight();
            yield return new WaitForSeconds(1);
            Report("Landed");
            yield return null;
            if (view.Flying || !world.Local.Motor.Grounded || cells!=map.CellsExplored)
            { Debug.LogError("[SolarTrial] landing or exploration failed"); Finish(3); yield break; }
            var motor=world.Local.Motor;
            var input=motor.GetComponent<LocalPlayerInput>();
            input.enabled=false;
            var foot=motor.transform.position;
            for (int i=0;i<45;i++)
            {
                motor.Simulate(new PlayerCommand {move=Vector2.up,cameraYaw=input.view.Yaw},Time.deltaTime);
                yield return null;
            }
            input.enabled=true;
            float walked=Vector3.Distance(foot,motor.transform.position);
            Debug.Log($"[SolarTrial] walked {walked:F2} m");
            if (walked<1 || cells!=map.CellsExplored) { Finish(5); yield break; }
            Report("MoonWalk");
            yield return null;
            var home=view.ToHome.normalized;
            input.view.Face(Mathf.Atan2(home.x,home.z)*Mathf.Rad2Deg,-Mathf.Asin(home.y)*Mathf.Rad2Deg);
            yield return null;
            Report("Parent");
            yield return null;
            view.ToggleFlight();
            view.Autopilot=Vector3.forward;
            while (view.InSolarFrame)
            {
                view.Look=Quaternion.LookRotation(view.ToHome);
                yield return null;
            }
            yield return null;
            Report("Return");
            yield return null;
            view.Look=Quaternion.identity;
            view.Autopilot=Vector3.down;
            while (view.Space>.55f) yield return null;
            view.Autopilot=Vector3.zero;
            session.SetHour(12);
            for (int wait=0;wait<8;wait++) yield return null;
            AimSun("DescentSun");
            yield return null;
            view.Look=Quaternion.identity;
            view.Autopilot=Vector3.down;
            while (view.Space>.2f) yield return null;
            AimSun("LowSun");
            yield return null;
            view.Look=Quaternion.identity;
            while (view.Height>185) yield return null;
            // The radial entry may be over ocean. Fly to the closest dry patch before touchdown.
            var player=world.Local;
            var frame=player.Region.Frame;
            var origin=frame.Plane(player.At);
            var target=player.Place;
            bool found=false;
            for (int r=0;r<2000 && !found;r+=20)
            for (int i=0;i<64 && !found;i++)
            {
                double x=origin.x+r*System.Math.Cos(i*Mathf.PI/32), z=origin.z+r*System.Math.Sin(i*Mathf.PI/32);
                double ground=world.Ground.Height(x,z,out double water);
                if (ground<8 || ground<water+3) continue;
                var p=world.Surface.Fold(x,z);
                target.x=p.x; target.z=p.z; found=true;
            }
            if (!found) { Finish(6); yield break; }
            while (true)
            {
                var delta=frame.Local(target,player.At,out _)-player.At;
                delta.y=0;
                if (delta.magnitude<4) break;
                view.Autopilot=Vector3.ClampMagnitude(delta/10,1);
                yield return null;
            }
            view.Autopilot=Vector3.down;
            while (view.Height>5 || !view.TilesShown)
            {
                if (Time.frameCount%180==0) Debug.Log($"[SolarTrial] descent {view.Height} tiles {view.TilesShown} solar {view.InSolarFrame}");
                yield return null;
            }
            view.Autopilot=Vector3.zero;
            view.ToggleFlight();
            yield return new WaitForSeconds(1);
            Report("Home");
            yield return null;
            Finish(view.Flying || !motor.Grounded ? 4 : 0);
        }
    }
}
#endif
