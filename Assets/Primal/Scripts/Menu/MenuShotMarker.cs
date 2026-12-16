using UnityEngine;

namespace Primal
{
    /// <summary>A menu camera shot placed in the scene: the camera sits at this transform and looks along it, at a point lookDistance away.</summary>
    public sealed class MenuShotMarker : MonoBehaviour
    {
        public float fov = 43, lookDistance = 6;

        public MenuCameraRig.Shot ToShot() => new MenuCameraRig.Shot { position = transform.position, lookAt = transform.position + transform.forward * lookDistance, fov = fov };

        /// <summary>Takes a shot's numbers (as authored in code before it was placed in the scene).</summary>
        public void Set(MenuCameraRig.Shot shot)
        {
            transform.position = shot.position;
            transform.rotation = Quaternion.LookRotation(shot.lookAt - shot.position);
            fov = shot.fov; lookDistance = Vector3.Distance(shot.position, shot.lookAt);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, .7f, .3f, .9f);
            var old = Gizmos.matrix; Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
            Gizmos.DrawFrustum(Vector3.zero, fov, lookDistance, .1f, 16f / 9f);
            Gizmos.matrix = old;
        }
    }
}
