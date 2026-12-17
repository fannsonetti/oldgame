#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEngine;

namespace Primal.Gameplay
{
    public sealed class GameplayPlayModeChecks : MonoBehaviour
    {
        static void Check(bool condition, string message) { if (!condition) throw new System.InvalidOperationException("[Primal Check] " + message); }
        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            var menu = FindObjectOfType<MenuController>();
            SaveData testSave = null; var chosen = CharacterKind.Caveman;
            if (menu)
            {
                testSave = SaveSystem.Create("Foundation Play Test", "1997", 1); chosen = menu.lobby.Local.character;
                menu.StartGame(testSave);
                float deadline = Time.realtimeSinceStartup + 90; // a large world takes as long as it takes
                while (!(FindObjectOfType<GameplaySession>() is GameplaySession loading && loading.Ready) && Time.realtimeSinceStartup < deadline) yield return null;
                SaveSystem.Current = null; SaveSystem.Delete(testSave); // or the session would write it again
            }
            yield return new WaitForSeconds(.5f);
            var session = FindObjectOfType<GameplaySession>(); Check(session && session.Ready, "Gameplay scene ready");
            Check(session.Players.Count == 1, "One selected local player spawned");
            var player = session.Players[0]; var input = player.GetComponent<LocalPlayerInput>(); input.enabled = false;
            if (testSave != null) Check(player.name.EndsWith(chosen.ToString()), "Menu selection carried into world");
            var health = player.GetComponent<AnatomicalHealth>(); var stamina = player.GetComponent<PlayerStamina>();
            Check(player.controlsReady, "Controls enabled after load");
            session.ResetPlayer(0);
            var start = player.transform.position;
            for (int i=0;i<60;i++) player.Simulate(default,1f/60);
            Check(player.Grounded, "Ground detection and spawn grounding");
            Check(Mathf.Abs(player.transform.position.y-start.y)<.3f,"No spawn fall or floating");
            var origin=player.transform.position;
            for(int i=0;i<60;i++) player.Simulate(new PlayerCommand {move=Vector2.up,cameraYaw=90},1f/60);
            Check(player.transform.position.x>origin.x+1,"Camera relative walking");
            Check(Mathf.Abs(player.transform.position.z-origin.z)<.25f,"Camera relative direction");
            float distance60=player.transform.position.x-origin.x;
            session.ResetPlayer(0); origin=player.transform.position;
            for(int i=0;i<30;i++) player.Simulate(new PlayerCommand {move=Vector2.up,cameraYaw=90},1f/30);
            Check(Mathf.Abs(player.transform.position.x-origin.x-distance60)<.12f,"Movement consistent at 30/60 FPS");
            session.ResetPlayer(0);origin=player.transform.position;
            for(int i=0;i<144;i++) player.Simulate(new PlayerCommand {move=Vector2.up,cameraYaw=90},1f/144);
            Check(Mathf.Abs(player.transform.position.x-origin.x-distance60)<.12f,"Movement consistent at 144 FPS");
            // far from the world's centre a position is only good to a tenth of a millimetre, so a frame a hair longer than a step must not be measured over the hair
            var far=GameObject.CreatePrimitive(PrimitiveType.Cube);far.name="Temporary far ground";far.transform.position=new Vector3(1500,900,1500);far.transform.localScale=new Vector3(40,1,40);Physics.SyncTransforms();
            const float frame=1f/60+2e-5f; float wrong=0;
            player.Teleport(new Vector3(1500,900.55f,1500),Quaternion.identity);origin=player.transform.position;
            for(int i=0;i<60;i++)
            {
                var from=player.transform.position; player.Simulate(new PlayerCommand {move=Vector2.up,cameraYaw=90},frame);
                if(i>=30) wrong=Mathf.Max(wrong,Mathf.Abs(player.Speed-Vector3.ProjectOnPlane(player.transform.position-from,Vector3.up).magnitude/frame));
            }
            Check(wrong<.3f,$"The reported speed is the speed walked just below 60 FPS (off by {wrong:F2} m/s)");
            Check(Mathf.Abs(player.transform.position.x-origin.x-distance60)<.12f,"Movement consistent just below 60 FPS");Destroy(far);
            session.ResetPlayer(0);origin=player.transform.position;
            var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);obstacle.name="Temporary movement wall";obstacle.transform.position=origin+new Vector3(1,1.4f,0);obstacle.transform.localScale=new Vector3(.25f,3,3);Physics.SyncTransforms();
            for(int i=0;i<60;i++) player.Simulate(new PlayerCommand {move=Vector2.up,cameraYaw=90},1f/60);
            Check(player.transform.position.x<origin.x+.7f,"Movement capsule stops at solid wall");Destroy(obstacle);yield return null;
            session.ResetPlayer(0);
            for(int i=0;i<10;i++) player.Simulate(default,1f/60);
            player.Simulate(new PlayerCommand {jump=true},1f/60); for(int i=0;i<8;i++) player.Simulate(default,1f/60); Check(player.VerticalSpeed>0 && stamina.Current<stamina.Maximum,"Jump spends stamina");
            for(int i=0;i<100;i++) player.Simulate(default,1f/60);
            Check(player.Grounded,"Jump lands reliably");
            for(int i=0;i<12;i++) player.Simulate(new PlayerCommand {crouch=true},1f/60);
            Check(player.Crouching && player.GetComponent<CharacterController>().height<1.8f,"Crouch capsule");
            var ceiling=GameObject.CreatePrimitive(PrimitiveType.Cube);ceiling.name="Temporary crouch ceiling";ceiling.transform.position=player.transform.position+Vector3.up*1.6f;ceiling.transform.localScale=new Vector3(3,.2f,3);Physics.SyncTransforms();
            for(int i=0;i<12;i++)player.Simulate(default,1f/60);
            Check(player.Crouching,"Cannot stand inside overhead obstruction");Destroy(ceiling);yield return null;
            session.ResetPlayer(0);
            for(int i=0;i<90;i++) player.Simulate(new PlayerCommand {move=Vector2.up,sprint=true},1f/60);
            Check(stamina.Current<stamina.Maximum-10,"Sprint drains stamina");
            stamina.SetValue(0); float legBefore = health.GetHealth(BodyPart.LeftLeg); stamina.Simulate(1,true); Check(stamina.CanSprint && health.GetHealth(BodyPart.LeftLeg) < legBefore,"Sprinting while exhausted causes damage");
            stamina.Simulate(stamina.regenerationDelay,false); Check(stamina.Current==0,"Regeneration waits");
            stamina.Simulate(1,false); Check(stamina.Current > 0,"Stamina recovers after resting");
            health.ApplyDamage(BodyPart.Torso,50); Check(stamina.Maximum<100,"Torso limits stamina");
            health.ApplyDamage(BodyPart.LeftLeg,100); Check(!health.CanSprint && health.MovementMultiplier<1,"Leg destruction disables sprint");
            health.ApplyDamage(BodyPart.RightArm,75); Check(health.PhysicalEffectiveness<1,"Arm damage affects effectiveness");
            health.ApplyDamage(BodyPart.Head,90); Check(health.HeadImpairment>.5f && !health.IsDead,"Critical head impairment");
            health.ApplyDamage(BodyPart.Torso,50); Check(health.IsDead,"Torso death"); session.ResetPlayer(0);
            for(int i=1;i<5;i++) Check(session.SpawnPlayer(i,i%2==0?CharacterKind.Caveman:CharacterKind.Cavewoman,false,false),"Remote spawn slot "+i);
            Check(session.Players.Count==5 && session.SpawnPlayer(5,CharacterKind.Caveman,false,false)==null,"Five player limit");
            Check(FindObjectsOfType<ThirdPersonCamera>().Length==1 && FindObjectsOfType<GameplayHud>().Length==1,"Only local camera and HUD");
            Check(FindObjectOfType<AnatomyGraphic>().canvasRenderer,"Anatomical HUD has a CanvasRenderer");
            foreach(var entry in session.Players)
            {
                Check(entry.Value.walkSpeed==player.walkSpeed && entry.Value.GetComponent<AnatomicalHealth>().head.maximum==100,"Equal character stats");
                Check(entry.Value.GetComponentsInChildren<BodyPartHitbox>().Length==10,"Bone attached regional hitboxes");
                if(entry.Key>0) { var remote=entry.Value.GetComponent<AnatomicalHealth>();remote.ApplyDamage(BodyPart.Head,100);Check(!remote.IsDead,"Remote authority guard"); }
            }
            var camera=FindObjectOfType<ThirdPersonCamera>();
            // Let the pivot recover from the death/crouch poses before placing the obstruction.
            yield return new WaitForSeconds(.6f);
            Vector3 pivot=player.transform.position+new Vector3(GameSettings.Data.cameraShoulderOffset,camera.pivotOffset.y,camera.pivotOffset.z);
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube); wall.name="Temporary camera obstruction";wall.transform.position=pivot+(camera.transform.position-pivot).normalized*1.4f;wall.transform.localScale=new Vector3(2,3,.35f);Physics.SyncTransforms();
            yield return null;yield return null;
            Check(Vector3.Distance(camera.transform.position,pivot)<2,"Camera retracts at obstruction");
            Destroy(wall); yield return new WaitForSeconds(.6f);Check(Vector3.Distance(camera.transform.position,pivot)>GameSettings.Data.cameraDistance-.3f,"Camera restores after obstruction");
            session.ResetPlayer(0);input.enabled=true;
            Directory.CreateDirectory("Temp/PrimalValidation");File.WriteAllText("Temp/PrimalValidation/playmode-result.txt","PASS: menu selection, scene loading, grounding, camera-relative movement, jump/landing, crouch, sprint, stamina delay/recovery, regional injuries/death/reset, five slots, ownership, hitboxes, camera collision/restore.");
            Debug.Log("[Primal] Gameplay Play Mode checks PASSED.");Destroy(gameObject);
        }
    }
}
#endif
