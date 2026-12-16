using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Items registered for the unlock list but not built yet: one shared icon and description, no recipe or model.
    /// Replacing one with a real item means giving its ItemId a proper row and taking its name out of here.</summary>
    public static class DummyItems
    {
        public const ItemId First = ItemId.StonePick;
        // in ItemId order from First
        static readonly (string kind, string name)[] table =
        {
            ("Tool", "Stone Pick"),
            ("Tool", "Hide Sleeping Bag"),
            ("Structure", "Thatch Foundation"),
            ("Structure", "Thatch Wall"),
            ("Structure", "Thatch Doorframe"),
            ("Structure", "Thatch Door"),
            ("Structure", "Thatch Ceiling"),
            ("Structure", "Sloped Thatch Roof"),
            ("Structure", "Sloped Thatch Wall Left"),
            ("Structure", "Sloped Thatch Wall Right"),
            ("Tool", "Mortar and Pestle"),
            ("Material", "Narcotic"),
            ("Material", "Sparkpowder"),
            ("Structure", "Standing Torch"),
            ("Tool", "Spyglass"),
            ("Structure", "Cooking Pot"),
            ("Tool", "Compass"),
            ("Weapon", "Bola"),
            ("Structure", "Small Crop Plot"),
            ("Weapon", "Wooden Shield"),
            ("Structure", "Wooden Ramp"),
            ("Structure", "Wooden Ladder"),
            ("Material", "Cementing Paste"),
            ("Structure", "Wooden Raft"),
            ("Structure", "Feeding Trough"),
            ("Material", "Lesser Antidote"),
            ("Structure", "Large Storage Box"),
            ("Structure", "Refining Forge"),
            ("Tool", "Metal Pick"),
            ("Tool", "Metal Hatchet"),
            ("Weapon", "Tranquilizer Arrow"),
            ("Structure", "Wall Torch"),
            ("Tool", "Scissors"),
            ("Tool", "Parachute"),
            ("Weapon", "Crossbow"),
            ("Structure", "Stone Foundation"),
            ("Structure", "Stone Wall"),
            ("Structure", "Stone Doorframe"),
            ("Structure", "Stone Door"),
            ("Structure", "Stone Window"),
            ("Structure", "Stone Ceiling"),
            ("Structure", "Stone Pillar"),
            ("Structure", "Stone Stairs"),
            ("Weapon", "Bear Trap"),
            ("Weapon", "Large Bear Trap"),
            ("Tool", "Metal Sickle"),
        };
        static Texture2D icon;

        public static bool Is(ItemId id) => id >= First && id - First < table.Length;

        public static Items.Info Get(ItemId id) => new Items.Info { name = table[id - First].name, kind = table[id - First].kind,
            about = "Placeholder. Not implemented yet.", maxStack = 1, tint = new Color(.6f, .6f, .6f) };

        public static Texture2D Icon
        {
            get
            {
                if (icon) return icon;
                const int size = 32;
                icon = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Dummy item icon", filterMode = FilterMode.Point };
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        bool edge = x > 3 && x < 28 && y > 3 && y < 28 && (x < 6 || x > 25 || y < 6 || y > 25 || Mathf.Abs(x - y) < 2);
                        icon.SetPixel(x, y, edge ? new Color(.8f, .7f, .55f) : Color.clear);
                    }
                icon.Apply();
                return icon;
            }
        }
    }
}
