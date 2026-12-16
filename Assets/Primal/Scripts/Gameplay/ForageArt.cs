using System.Collections.Generic;
using UnityEngine;

namespace Primal.Gameplay
{
    /// <summary>Exported forage art, shared by world plants, inventory, and loose and held items.</summary>
    internal static class ForageArt
    {
        internal const string MushroomFolder = "Vegetation/Mushrooms/";
        const string HerbFolder = "Vegetation/Herbs/";
        const string HerbTexture = HerbFolder + "herbs_tex";
        const string FlowerTexture = "Vegetation/vegetation_tex";

        internal static readonly ItemId[] Flowers = { ItemId.Wildflower, ItemId.Buttercup, ItemId.Foxglove, ItemId.Harebell };
        internal static readonly ItemId[] Herbs = { ItemId.MedicinalHerb, ItemId.Plantain, ItemId.Comfrey };
        internal static readonly ItemId[] Mushrooms =
        {
            ItemId.Mushroom,
            ItemId.MushroomBun,
            ItemId.MushroomFieldCap,
            ItemId.MushroomPuffball,
            ItemId.MushroomTwin,
            ItemId.MedicinalFungus,
            ItemId.FungusFan,
            ItemId.FungusRosette,
            ItemId.FungusCoral,
            ItemId.FungusGoblet,
            ItemId.MushroomBell,
            ItemId.MushroomWitchHat,
            ItemId.MushroomNodding,
            ItemId.MushroomNeedle,
            ItemId.MushroomTriplet,
            ItemId.MushroomSpikedCrown,
            ItemId.MushroomShattered,
            ItemId.MushroomClaw,
            ItemId.MushroomThornstalk,
            ItemId.MushroomCorkscrew,
            ItemId.MushroomFloppy,
            ItemId.MushroomMelting,
            ItemId.MushroomOnionDome,
            ItemId.MushroomLoopy,
            ItemId.MushroomChandelier,
            ItemId.MushroomCrystalCrown,
            ItemId.MushroomLantern,
            ItemId.MushroomHaloPagoda,
            ItemId.MushroomAnemone,
        };

        internal sealed class View
        {
            internal readonly string model, texture, name, icon, mask;
            internal readonly ItemId family;
            internal bool Cutout => family == ItemId.Wildflower || family == ItemId.MedicinalHerb;
            internal View(ItemId family, string model, string texture, string name, string icon = null, string mask = null)
            {
                this.family = family; this.model = model; this.texture = texture;
                this.name = name; this.icon = icon; this.mask = mask;
            }
        }

        static View Mushroom(string stem, string pattern, string name, ItemId family = ItemId.Mushroom) =>
            new View(family, MushroomFolder + stem, MushroomFolder + "Textures/mush_" + pattern, name, stem,
                MushroomFolder + "Textures/mush_emit_" + pattern.Substring(pattern.IndexOf('_') + 1));

        static readonly Dictionary<ItemId, View> views = new Dictionary<ItemId, View>
        {
            [ItemId.Mushroom] = Mushroom("Edible_Button", "brown_plain", "Button mushroom"),
            [ItemId.MushroomBun] = Mushroom("Edible_Bun", "brown_cracked", "Bun mushroom"),
            [ItemId.MushroomFieldCap] = Mushroom("Edible_FieldCap", "white_plain", "Field cap"),
            [ItemId.MushroomPuffball] = Mushroom("Edible_Puffball", "white_speckled", "Puffball"),
            [ItemId.MushroomTwin] = Mushroom("Edible_Twin", "orange_plain", "Twin mushroom"),
            [ItemId.MedicinalFungus] = Mushroom("Medicinal_Bracket", "brown_ringed", "Bracket fungus", ItemId.MedicinalFungus),
            [ItemId.FungusFan] = Mushroom("Medicinal_Fan", "orange_ringed", "Fan fungus", ItemId.MedicinalFungus),
            [ItemId.FungusRosette] = Mushroom("Medicinal_Rosette", "green_striped", "Rosette fungus", ItemId.MedicinalFungus),
            [ItemId.FungusCoral] = Mushroom("Medicinal_Coral", "white_plain", "Coral fungus", ItemId.MedicinalFungus),
            [ItemId.FungusGoblet] = Mushroom("Medicinal_Goblet", "red_ringed", "Goblet fungus", ItemId.MedicinalFungus),
            [ItemId.MushroomBell] = Mushroom("Mild_Bell", "purple_plain", "Bell mushroom"),
            [ItemId.MushroomWitchHat] = Mushroom("Mild_WitchHat", "black_striped", "Witch hat"),
            [ItemId.MushroomNodding] = Mushroom("Mild_Nodding", "blue_speckled", "Nodding mushroom"),
            [ItemId.MushroomNeedle] = Mushroom("Mild_Needle", "green_ringed", "Needle mushroom"),
            [ItemId.MushroomTriplet] = Mushroom("Mild_Triplet", "white_plain", "Triplet mushroom"),
            [ItemId.MushroomSpikedCrown] = Mushroom("Deadly_SpikedCrown", "red_speckled", "Spiked crown"),
            [ItemId.MushroomShattered] = Mushroom("Deadly_Shattered", "black_cracked", "Shattered cap"),
            [ItemId.MushroomClaw] = Mushroom("Deadly_Claw", "purple_striped", "Claw mushroom"),
            [ItemId.MushroomThornstalk] = Mushroom("Deadly_Thornstalk", "green_cracked", "Thornstalk"),
            [ItemId.MushroomCorkscrew] = Mushroom("Psycho_Corkscrew", "blue_spiral", "Corkscrew mushroom"),
            [ItemId.MushroomFloppy] = Mushroom("Psycho_Floppy", "purple_ringed", "Floppy cap"),
            [ItemId.MushroomMelting] = Mushroom("Psycho_Melting", "orange_striped", "Melting cap"),
            [ItemId.MushroomOnionDome] = Mushroom("Psycho_OnionDome", "green_spiral", "Onion dome"),
            [ItemId.MushroomLoopy] = Mushroom("Psycho_Loopy", "red_spiral", "Loopy mushroom"),
            [ItemId.MushroomChandelier] = Mushroom("Anomalous_Chandelier", "blue_glowing", "Chandelier mushroom"),
            [ItemId.MushroomCrystalCrown] = Mushroom("Anomalous_CrystalCrown", "purple_cracked", "Crystal crown"),
            [ItemId.MushroomLantern] = Mushroom("Anomalous_Lantern", "orange_plain", "Lantern mushroom"),
            [ItemId.MushroomHaloPagoda] = Mushroom("Anomalous_HaloPagoda", "white_ringed", "Halo pagoda"),
            [ItemId.MushroomAnemone] = Mushroom("Anomalous_Anemone", "green_speckled", "Anemone mushroom"),
            [ItemId.Wildflower] = new View(ItemId.Wildflower, "Vegetation/FlowerDaisy", FlowerTexture, "Daisy"),
            [ItemId.Buttercup] = new View(ItemId.Wildflower, "Vegetation/FlowerButtercup", FlowerTexture, "Buttercup"),
            [ItemId.Foxglove] = new View(ItemId.Wildflower, "Vegetation/FlowerFoxglove", FlowerTexture, "Foxglove"),
            [ItemId.Harebell] = new View(ItemId.Wildflower, "Vegetation/FlowerHarebell", FlowerTexture, "Harebell"),
            [ItemId.MedicinalHerb] = new View(ItemId.MedicinalHerb, HerbFolder + "Harvest_Yarrow", HerbTexture, "Yarrow", "Harvest_Yarrow"),
            [ItemId.Plantain] = new View(ItemId.MedicinalHerb, HerbFolder + "Harvest_Plantain", HerbTexture, "Plantain", "Harvest_Plantain"),
            [ItemId.Comfrey] = new View(ItemId.MedicinalHerb, HerbFolder + "Harvest_Comfrey", HerbTexture, "Comfrey", "Harvest_Comfrey"),
        };

        internal static View Get(ItemId id) => views.TryGetValue(id, out var view) ? view : null;
        internal static ItemId Family(ItemId id) => Get(id)?.family ?? id;
        internal static bool IsMushroom(ItemId id) => Family(id) == ItemId.Mushroom || Family(id) == ItemId.MedicinalFungus;
        internal static string HerbPlant(ItemId id) => HerbFolder + "Herb_" + Get(id).name;
    }
}
