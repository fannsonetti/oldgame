using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>
    /// Artifacts and salvaged fragments: their own models (Modeling/Places/Artifacts/Artifacts_PS1.blend), made from the game's weapon,
    /// clothing and building models and atlases. Each lies at rest on its origin, with dirt and age in its vertex colours.
    /// </summary>
    public static class ArtifactModels
    {
        /// <summary>How a fragment is textured, carried and pictured. <c>hold</c> turns the model into the hand: its +z then runs
        /// through the fist, its +y away from the palm. <c>grip</c> is the point of the model held there.</summary>
        internal readonly struct Look
        {
            public readonly string atlas; public readonly Vector3 grip; public readonly Quaternion hold, icon; public readonly float curl, palm;
            public Look(string atlas, Vector3 grip, Vector3 hold, float curl, float palm, Vector3 icon)
            { this.atlas = atlas; this.grip = grip; this.hold = Quaternion.Euler(hold); this.curl = curl; this.palm = palm; this.icon = Quaternion.Euler(icon.x, icon.y, 0) * Quaternion.Euler(0, icon.z, 0); } // icon.z turns it where it lies
        }

        const string Weapons = "Weapons/weapons_tex", Building = "Camp/building_tex", Hide = "Items/items_tex";
        static readonly Dictionary<ItemId, Look> looks = new Dictionary<ItemId, Look>
        {
            { ItemId.OldFurVest, new Look(Hide, new Vector3(0, .03f, .28f), new Vector3(0, 90, 180), .8f, .02f, new Vector3(-60, 15, 0)) },
            { ItemId.TornFurVest, new Look(Hide, new Vector3(-.1f, .04f, .22f), new Vector3(0, 90, 180), .8f, .02f, new Vector3(-60, 15, 0)) },
            { ItemId.HideScrap, new Look(Hide, new Vector3(0, .01f, 0), new Vector3(0, 0, 0), .45f, .02f, new Vector3(-65, 20, 0)) },
            { ItemId.OldHaftedAxe, new Look(Weapons, new Vector3(-.034f, .042f, .17f), new Vector3(0, 180, 0), .85f, .025f, new Vector3(-75, 0, 225)) },
            { ItemId.LashedHead, new Look(Weapons, new Vector3(-.076f, .042f, .063f), new Vector3(0, -155, 0), .85f, .023f, new Vector3(-75, 0, 225)) },
            { ItemId.WeatheredBow, new Look(Weapons, new Vector3(.122f, .021f, 0), new Vector3(0, 180, 0), .9f, .022f, new Vector3(-75, 0, 225)) },
            { ItemId.ArrowShaft, new Look(Weapons, new Vector3(-.1f, .043f, .063f), new Vector3(0, -90, 0), 1, .01f, new Vector3(-75, 0, 315)) },
            { ItemId.BarbedPoint, new Look(Weapons, new Vector3(-.2f, .041f, -.019f), new Vector3(0, -90, 0), .95f, .018f, new Vector3(-75, 0, 315)) },
            { ItemId.LashedJoint, new Look(Building, new Vector3(-.149f, .166f, -.089f), new Vector3(0, -70, 0), .5f, .05f, new Vector3(-40, 20, 0)) },
            { ItemId.WattleFragment, new Look(Building, new Vector3(-.24f, .032f, 0), new Vector3(0, -90, 0), .85f, .02f, new Vector3(-60, 20, 0)) },
            { ItemId.ThatchSection, new Look(Building, new Vector3(0, .08f, .24f), new Vector3(0, 180, 0), .4f, .05f, new Vector3(-45, 30, 0)) },
            { ItemId.PalisadeFragment, new Look(Building, new Vector3(-.23f, .195f, -.007f), new Vector3(0, -90, 0), .65f, .035f, new Vector3(-50, 20, 0)) },
            { ItemId.BoxJoint, new Look(Building, new Vector3(0, .1f, -.14f), new Vector3(0, 0, 0), .5f, .05f, new Vector3(-30, 50, 0)) },
        };

        public static IEnumerable<ItemId> All => looks.Keys;
        public static bool Is(ItemId id) => looks.ContainsKey(id);
        internal static Look Of(ItemId id) => looks[id];
        public static Texture Texture(ItemId id) => Resources.Load<Texture2D>(looks[id].atlas);
        public static string Path(ItemId id) => "Items/" + id + "_PS1";
        public static Mesh Build(ItemId id) => ItemModels.Load(Path(id), true);
    }
}
