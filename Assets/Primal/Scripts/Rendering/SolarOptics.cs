using UnityEngine;

namespace Primal
{
    /// <summary>Built-in pipeline optical effects, applied after the pixelated world image.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class SolarOptics : MonoBehaviour
    {
        public static float SolarProximity = 1;
        Material material;
        Vector3 sun = new Vector3(-1, -1, -1);
        float transmission, proximity = 1;

        public void SetSun(Vector3 viewport, float visibility, float distanceGain)
        {
            sun = viewport;
            transmission = Mathf.Clamp01(visibility);
            proximity = Mathf.Clamp(distanceGain, 1, 2.5f);
        }

        void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!material)
            {
                var shader = Resources.Load<Shader>("SolarOptics");
                if (shader && shader.isSupported) material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (!material) { Graphics.Blit(source, destination); return; }
            int w = Mathf.Max(1, source.width / 4), h = Mathf.Max(1, source.height / 4);
            var format = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf) ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
            var a = RenderTexture.GetTemporary(w, h, 0, format);
            var b = RenderTexture.GetTemporary(w, h, 0, format);
            a.filterMode = b.filterMode = FilterMode.Bilinear;
            Graphics.Blit(source, a, material, 0);
            material.SetVector("_BlurDirection", new Vector4(1f / w, 0, 0, 0));
            Graphics.Blit(a, b, material, 1);
            material.SetVector("_BlurDirection", new Vector4(0, 1f / h, 0, 0));
            Graphics.Blit(b, a, material, 1);
            material.SetTexture("_Bloom", a);
            material.SetVector("_Sun", new Vector4(sun.x, sun.y, sun.z > 0 ? transmission : 0, proximity));
            Graphics.Blit(source, destination, material, 2);
            RenderTexture.ReleaseTemporary(a);
            RenderTexture.ReleaseTemporary(b);
        }

        void OnDestroy() { if (material) Destroy(material); }
    }
}
