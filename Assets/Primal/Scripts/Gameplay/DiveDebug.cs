using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Draws what the jump button sees ahead (the console's "showdive"): blue where there is water, green for the bank it stands on, orange for land
    /// past the water, red for what is in the way or too shallow, white for the arc of the leap, and whether a jump from here would be a dive.</summary>
    public sealed class DiveDebug : MonoBehaviour
    {
        static readonly Color[] Colours = { new Color(.3f, .9f, .3f), new Color(.25f, .6f, 1), new Color(1, .6f, .1f), new Color(1, .2f, .2f), Color.white, new Color(.2f, 1, 1) };
        readonly List<PlayerMotor.DiveProbe> probes = new List<PlayerMotor.DiveProbe>(); PlayerMotor motor; Material lines; bool dive; string why = "";

        void OnEnable() => motor = GetComponent<PlayerMotor>();
        void Update()
        {
            if (!motor || motor.Diving || motor.Swimming) { if (motor) why = motor.Diving ? "diving" : "swimming"; return; }
            var going = Vector3.ProjectOnPlane(motor.MoveDirection, Vector3.up); var way = going.sqrMagnitude > .01f ? going.normalized : transform.forward;
            motor.diveProbes = probes; dive = motor.CanDive(transform.position, way); why = motor.DiveVerdict; motor.diveProbes = null;
        }
        void OnRenderObject()
        {
            if (Camera.current != Camera.main) return;
            if (!lines) { lines = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave }; lines.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.LessEqual); }
            lines.SetPass(0); GL.Begin(GL.LINES);
            foreach (var p in probes)
            {
                GL.Color(Colours[(int)p.mark]); GL.Vertex(p.from); GL.Vertex(p.to);
                GL.Vertex(p.to - Vector3.right * .12f); GL.Vertex(p.to + Vector3.right * .12f); GL.Vertex(p.to - Vector3.forward * .12f); GL.Vertex(p.to + Vector3.forward * .12f);
            }
            GL.End();
        }
        void OnGUI() { GUI.color = dive ? Color.cyan : Color.white; GUI.Label(new Rect(20, Screen.height * .4f, 600, 40), (dive ? "JUMP DIVES   " : "JUMP JUMPS   ") + why, new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(14, Screen.height / 50) }); }
        void OnDestroy() { if (lines) Destroy(lines); }
    }
}
