using UnityEngine;
using UnityEngine.UI;

namespace Primal.Gameplay
{
    /// <summary>
    /// Keeps a point-filtered picture (the finding icons) at a whole number of screen pixels per texel, as near its intended size
    /// as that allows, so its pixels stay even at any canvas scale. Pictures that are not pixel art keep the intended size.
    /// </summary>
    [RequireComponent(typeof(RawImage))]
    internal sealed class PixelIcon : MonoBehaviour
    {
        RawImage image;
        float units, fitted = -1, scale;
        Texture texture;

        /// <summary>Fits <paramref name="image"/> about its centre to about <paramref name="units"/> canvas units across.</summary>
        public static void Fit(RawImage image, float units)
        {
            var fit = image.GetComponent<PixelIcon>();
            if (!fit)
            {
                fit = image.gameObject.AddComponent<PixelIcon>(); fit.image = image;
                var r = image.rectTransform; var shift = new Vector2(.5f, .5f) - r.pivot; // resize about the centre (point anchors)
                r.pivot = new Vector2(.5f, .5f); r.anchoredPosition += Vector2.Scale(shift, r.sizeDelta);
            }
            fit.units = units; fit.fitted = -1; fit.LateUpdate();
        }

        void LateUpdate()
        {
            var t = image.texture; float s = transform.lossyScale.x; // an overlay canvas: world units are screen pixels
            if (t == texture && s == scale && fitted == units) return;
            texture = t; scale = s; fitted = units;
            var size = new Vector2(units, units);
            if (t && t.filterMode == FilterMode.Point && s > 0)
            {
                float k = units * s / Mathf.Max(t.width, t.height); // screen pixels per texel
                k = k >= 1 ? Mathf.Round(k) : 1 / Mathf.Ceil(1 / k);
                size = new Vector2(t.width, t.height) * (k / s);
            }
            image.rectTransform.sizeDelta = size;
        }
    }
}
