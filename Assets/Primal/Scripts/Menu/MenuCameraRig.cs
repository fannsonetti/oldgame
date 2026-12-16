using UnityEngine;

namespace Primal
{
    /// <summary>Eases between named shots and adds restrained mouse parallax plus a faint handheld drift.</summary>
    public class MenuCameraRig : MonoBehaviour
    {
        [System.Serializable]
        public struct Shot
        {
            public Vector3 position;
            public Vector3 lookAt;
            public float fov;
        }

        public Shot campfire = new Shot { position = new Vector3(-.2f, 1.5f, -4.8f), lookAt = new Vector3(-1.15f, .92f, 1.5f), fov = 43 };
        [Tooltip("World lobby: all five seats, framed to the right of the lobby column.")]
        public Shot lobby = new Shot { position = new Vector3(-.1f, 2.0f, -6.2f), lookAt = new Vector3(-1.25f, .75f, 1.2f), fov = 46 };
        [Tooltip("Character selection: close on the local player's seat.")]
        public Shot character = new Shot { position = new Vector3(-.85f, 1.35f, -3.0f), lookAt = new Vector3(-2.2f, .62f, .45f), fov = 36 };
        [Header("Shots placed in the scene (override the numbers above when set)")]
        public MenuShotMarker campfireMarker, lobbyMarker, characterMarker;
        public Vector2 parallax = new Vector2(.1f, .045f);   // metres of travel at the screen edge
        public float settle = 1.4f;                          // shot transition time constant (s)

        Camera cam;
        Shot from, to;
        float blend = 1;
        Vector3 pos, look; float fov;
        Vector2 mouse;
        bool faceDetail;

        void Awake()
        {
            cam = GetComponent<Camera>();
            if (campfireMarker) campfire = campfireMarker.ToShot();
            if (lobbyMarker) lobby = lobbyMarker.ToShot();
            if (characterMarker) character = characterMarker.ToShot();
            from = to = campfire;
            pos = to.position; look = to.lookAt; fov = to.fov;
            Apply(Vector3.zero);
        }

        public void GoTo(Shot shot, bool detail = false)
        {
            faceDetail = detail;
            from = new Shot { position = pos, lookAt = look, fov = fov };
            to = shot;
            blend = 0;
        }

        public Shot FaceShot(CharacterShowcase showcase)
        {
            Vector3 head = CampSeating.Position(0) + Vector3.up * 1.2f;
            if (showcase)
            {
                foreach (var bone in showcase.GetComponentsInChildren<Transform>())
                    if (bone.name == "Head") { head = bone.position + Vector3.up * .12f; break; }
                var renderer = showcase.GetComponentInChildren<SkinnedMeshRenderer>();
                if (renderer)
                {
                    int headBone = System.Array.FindIndex(renderer.bones, b => b && b.name == "Head");
                    var mesh = new Mesh(); renderer.BakeMesh(mesh);
                    var vertices = mesh.vertices; var weights = renderer.sharedMesh.boneWeights;
                    var bounds = new Bounds(); bool found = false;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        var w = weights[i];
                        float weight = (w.boneIndex0 == headBone ? w.weight0 : 0) + (w.boneIndex1 == headBone ? w.weight1 : 0)
                            + (w.boneIndex2 == headBone ? w.weight2 : 0) + (w.boneIndex3 == headBone ? w.weight3 : 0);
                        if (weight < .7f) continue;
                        var point = renderer.transform.position + renderer.transform.rotation * vertices[i];
                        if (!found) { bounds = new Bounds(point, Vector3.zero); found = true; } else bounds.Encapsulate(point);
                    }
                    if (found) head = bounds.center;
                    Destroy(mesh);
                }
            }
            Vector3 direction = CampSeating.Rotation(0) * Quaternion.Euler(0, 18, 0) * Vector3.forward;
            Vector3 eye = head + direction * 1.65f + Vector3.up * .04f;
            return new Shot { position = eye, lookAt = head, fov = 30 };
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            blend = Mathf.Min(1, blend + dt / settle);
            float k = Mathf.SmoothStep(0, 1, Mathf.SmoothStep(0, 1, blend)); // extra-soft ease in/out
            pos = Vector3.Lerp(from.position, to.position, k);
            look = Vector3.Lerp(from.lookAt, to.lookAt, k);
            fov = Mathf.Lerp(from.fov, to.fov, k);

            Vector2 target = Vector2.zero;
            if (GameSettings.Data.menuParallax && Application.isFocused)
            {
                var m = Input.mousePosition;
                target = new Vector2(m.x / Mathf.Max(1, Screen.width) * 2 - 1, m.y / Mathf.Max(1, Screen.height) * 2 - 1);
                target = Vector2.ClampMagnitude(target, 1.2f);
            }
            mouse = Vector2.Lerp(mouse, target, 1 - Mathf.Exp(-dt * 2.2f));

            float t = Time.unscaledTime;
            var drift = new Vector3(Mathf.PerlinNoise(t * 0.07f, 1.3f) - 0.5f, Mathf.PerlinNoise(4.1f, t * 0.06f) - 0.5f, 0) * 0.05f;
            Apply(faceDetail ? Vector3.zero : new Vector3(mouse.x * parallax.x, mouse.y * parallax.y, 0) + drift);
        }

        void Apply(Vector3 localOffset)
        {
            var rot = Quaternion.LookRotation(look - pos);
            transform.position = pos + rot * localOffset;
            // the look point moves less than the eye, so the scene appears to pivot around the fire
            transform.rotation = Quaternion.LookRotation(look + rot * (localOffset * 0.35f) - transform.position);
            if (cam) cam.fieldOfView = fov;
        }
    }
}


