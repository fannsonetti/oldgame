using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Pixel-art pictures of findings, from Resources/Findings (drawn by Modeling/Pipeline/scripts/finding_icons.js): a sign for each
    /// category, and one picture per technique and concept, named by its id.</summary>
    internal static class FindingIcons
    {
        /// <summary>Pixels across a category's sign. Shown at this size or twice it, so its pixels stay even.</summary>
        public const int Size = 20;

        /// <summary>material (or property), artifact, technique or concept.</summary>
        public static Texture Category(string kind) => Resources.Load<Texture2D>("Findings/" + (kind == "property" ? "material" : kind));

        /// <summary>A technique's or concept's own picture; a property shows its material.</summary>
        public static Texture Of(Discovery d)
        {
            if (d.Property) return ItemIcons.Get(d.Material);
            var own = Resources.Load<Texture2D>("Findings/" + d.id.Replace('.', '_'));
            return own ? own : Category(d.kind);
        }
    }
}