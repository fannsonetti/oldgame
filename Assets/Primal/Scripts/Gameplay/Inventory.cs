using System;
using UnityEngine;

namespace Primal.Gameplay
{
    public enum ItemId { None, Wood, Stick, Stone, Flint, Fiber, Berries, Thatch, Cord, StoneAxe, Spear, Club, BoneKnife, StoneMaul, SpikedClub, Bandage, Loincloth, HideDress, Headband, HideVest, HandWraps, Leggings, HideBoots, RawMeat, JawboneClub, AntlerPick, HandAxe, Harpoon, Bow, Arrow, WoodHammer, Log, MeasuringCord, Carcass, Pelt, Bone, AnimalFat, SeveredLimb, FlintFlake, DriedMeat, DriedPelt, Leather, HideOffcut, Mushroom, Wildflower, Feather, Shears, Wool,
        OldFurVest, TornFurVest, HideScrap, OldHaftedAxe, LashedHead, WeatheredBow, ArrowShaft, BarbedPoint, LashedJoint, WattleFragment,
        ThatchSection, PalisadeFragment, BoxJoint, WoolTunic, FlintKnife, Slingshot,
        HeavyAssaultHelmet, HeavyAssaultChestplate, HeavyAssaultPauldrons, HeavyAssaultGauntlets, HeavyAssaultLeggings, HeavyAssaultBoots,
        FiberTop, FiberSkirt, FiberSandals, HideArmWraps, HideCap, WoodChest, WoodShoulders, WoodBracers, WoodLegGuards, WoodHelmet,
        FurJacket, FurLeggings, FurBoots, FurMitts, FurCap, Waterskin,
        WoolBandage, Splint, HerbPoultice, FungusSalve, MedicinalHerb, MedicinalFungus,
        BerriesBlue, BerriesBlack, BerriesWhite,
        MushroomBun, MushroomFieldCap, MushroomPuffball, MushroomTwin, FungusFan, FungusRosette, FungusCoral, FungusGoblet, MushroomBell,
        MushroomWitchHat, MushroomNodding, MushroomNeedle, MushroomTriplet, MushroomSpikedCrown, MushroomShattered, MushroomClaw, MushroomThornstalk, MushroomCorkscrew,
        MushroomFloppy, MushroomMelting, MushroomOnionDome, MushroomLoopy, MushroomChandelier, MushroomCrystalCrown, MushroomLantern, MushroomHaloPagoda, MushroomAnemone,
        Buttercup, Foxglove, Harebell, Plantain, Comfrey,
        Wheat, WheatSeeds, Carrot, CarrotSeeds, Potato, PoisonousPotato, Onion, OnionSeeds, StoneHoe, StoneSickle, WateringVessel, Torch, LitTorch, Antler,
        StonePick, HideSleepingBag, ThatchFoundation, ThatchWall, ThatchDoorframe, ThatchDoor, ThatchCeiling, SlopedThatchRoof, 
        SlopedThatchWallLeft, SlopedThatchWallRight, MortarAndPestle, Narcotic, Sparkpowder, StandingTorch, Spyglass, CookingPot, 
        Compass, Bola, SmallCropPlot, WoodenShield, WoodenRamp, WoodenLadder, CementingPaste, WoodenRaft, 
        FeedingTrough, LesserAntidote, LargeStorageBox, RefiningForge, MetalPick, MetalHatchet, TranquilizerArrow, WallTorch, 
        Scissors, Parachute, Crossbow, StoneFoundation, StoneWall, StoneDoorframe, StoneDoor, StoneWindow, 
        StoneCeiling, StonePillar, StoneStairs, BearTrap, LargeBearTrap, MetalSickle,
        Coal, CopperOre, GoldOre, IronOre, LeadOre, NickelOre, Obsidian, PlatinumOre, Quartz, SilverOre, Sulfur, TinOre, TitaniumOre, ZincOre,
        GreyStone, Sandstone, Basalt, Limestone, CoalShale, Tuff } // saved as numbers: append only

    /// <summary>Where a wearable item goes. Order matches the equipment slots after the pack: append only (saved by slot).</summary>
    public enum Wear { None, Head, Torso, Hands, Legs, Feet, Waist, Back, Neck }

    public static class Items
    {
        public struct Info { public string name, kind, about; public int maxStack; public Color tint; public Wear wear; }
        static readonly Info[] table =
        {
            new Info { name = "",        maxStack = 0,  tint = Color.clear },
            new Info { name = "Wood",    maxStack = 30, tint = new Color(.52f, .36f, .22f), kind = "Material", about = "A split length of deadwood, dry enough to burn." },
            new Info { name = "Stick",   maxStack = 40, tint = new Color(.66f, .52f, .34f), kind = "Material", about = "Straight, light and dry." },
            new Info { name = "Stone",   maxStack = 30, tint = new Color(.55f, .54f, .50f), kind = "Material", about = "A fist-sized stone, heavy enough to pound with." },
            new Info { name = "Flint",   maxStack = 30, tint = new Color(.30f, .32f, .36f), kind = "Material", about = "A dark, smooth stone, unlike the others around it." },
            new Info { name = "Fiber",   maxStack = 50, tint = new Color(.48f, .56f, .30f), kind = "Material", about = "Stripped plant fibre that twists into cord." },
            new Info { name = "Red berries", maxStack = 20, tint = new Color(.55f, .16f, .22f), kind = "Food",     about = "Sweet and watery." },
            new Info { name = "Thatch",  maxStack = 50, tint = new Color(.70f, .62f, .32f), kind = "Material", about = "Bundled dry grass." },
            new Info { name = "Cord",      maxStack = 20, tint = new Color(.62f, .55f, .34f), kind = "Material", about = "Twisted plant fibre. It binds a head to a haft." },
            new Info { name = "Stone axe", maxStack = 1,  tint = new Color(.55f, .54f, .50f), kind = "Tool",     about = "A quick overhead chop. The best tool for felling, and the only one that splits logs." },
            new Info { name = "Spear",     maxStack = 1,  tint = new Color(.66f, .52f, .34f), kind = "Weapon",   about = "A two-handed thrust with long reach." },
            new Info { name = "Club",      maxStack = 1,  tint = new Color(.52f, .36f, .22f), kind = "Weapon",   about = "A wide side swing." },
            new Info { name = "Bone knife",  maxStack = 1, tint = new Color(.78f, .73f, .58f), kind = "Weapon", about = "Light and fast. Short jabs and slashes." },
            new Info { name = "Stone maul",  maxStack = 1, tint = new Color(.50f, .49f, .46f), kind = "Weapon", about = "A slow two-handed overhead slam." },
            new Info { name = "Spiked club", maxStack = 1, tint = new Color(.36f, .28f, .22f), kind = "Weapon", about = "Flint teeth, swung down from the shoulder." },
            new Info { name = "Bandage",     maxStack = 10, tint = new Color(.80f, .74f, .60f), kind = "Treatment", about = "Holds a bleeding wound; does not restore health. Drag onto a bleeding body part, then rest to recover. It soaks up blood, holding less the wetter it gets, and gathers dirt: right-click the part to take an old one off." },
            new Info { name = "Loincloth",   maxStack = 1, tint = new Color(.46f, .29f, .16f), kind = "Clothing", about = "A strip of cured hide, tied at the waist.", wear = Wear.Legs },
            new Info { name = "Hide dress",  maxStack = 1, tint = new Color(.55f, .37f, .20f), kind = "Clothing", about = "A hide wrap slung over one shoulder.", wear = Wear.Torso },
            new Info { name = "Headband",    maxStack = 1, tint = new Color(.52f, .22f, .13f), kind = "Clothing", about = "A tied band of fibre that keeps hair from the eyes.", wear = Wear.Head },
            new Info { name = "Hide wrap",   maxStack = 1, tint = new Color(.40f, .27f, .17f), kind = "Clothing", about = "One hide hung from two straps over the shoulders and laced shut down the side.", wear = Wear.Torso },
            new Info { name = "Hand wraps",  maxStack = 1, tint = new Color(.66f, .55f, .38f), kind = "Clothing", about = "Wound cord that spares the wrists and palms.", wear = Wear.Hands },
            new Info { name = "Hide breeches", maxStack = 1, tint = new Color(.33f, .22f, .14f), kind = "Clothing", about = "Crude hide breeches from the waist to above the knee. Worn instead of a loincloth.", wear = Wear.Legs },
            new Info { name = "Hide boots",  maxStack = 1, tint = new Color(.27f, .17f, .10f), kind = "Clothing", about = "A hide bag round each foot and a strip wound up the shin, bound with thongs.", wear = Wear.Feet },
            new Info { name = "Meat",    maxStack = 1, tint = new Color(.66f, .24f, .22f), kind = "Food",     about = "Meat. Cook it over a fire; raw, it can make you ill." },
            new Info { name = "Jawbone club", maxStack = 1, tint = new Color(.80f, .75f, .62f), kind = "Weapon", about = "A toothed jaw that tears as it strikes." },
            new Info { name = "Antler pick",  maxStack = 1, tint = new Color(.76f, .70f, .55f), kind = "Weapon", about = "A long tine driven down point first." },
            new Info { name = "Hand axe",     maxStack = 1, tint = new Color(.30f, .32f, .36f), kind = "Weapon", about = "A knapped flint held in the fist. Quick and close." },
            new Info { name = "Harpoon",      maxStack = 1, tint = new Color(.55f, .42f, .28f), kind = "Weapon", about = "A barbed two-handed thrust." },
            new Info { name = "Bow",          maxStack = 1, tint = new Color(.62f, .44f, .26f), kind = "Weapon", about = "Looses an arrow where you look. Needs arrows and both arms." },
            new Info { name = "Arrow",        maxStack = 30, tint = new Color(.66f, .52f, .34f), kind = "Ammunition", about = "Flint-tipped and fletched. Shot from a bow." },
            new Info { name = "Wooden hammer", maxStack = 1, tint = new Color(.58f, .42f, .26f), kind = "Tool", about = "Builds. Hold right mouse to choose a structure and place it as a blueprint. Hold each material on it to set it in place, then strike it home with the hammer." },
            new Info { name = "Log",          maxStack = 4, tint = new Color(.50f, .36f, .22f), kind = "Material", about = "A trunk length cut from a felled tree. Carried in both hands, outside the pack. Slows walking and drains stamina; cannot run." },
            new Info { name = "Measuring cord", maxStack = 1, tint = new Color(.76f, .66f, .42f), kind = "Tool", about = "A marked wooden gauge with knotted cord. Equip it, look at settled timber and press Interact to measure length and midpoint diameter." },
            new Info { name = "Carcass",     maxStack = 1,  tint = new Color(.5f, .4f, .3f),   kind = "Carcass",  about = "Hang it on a skinning frame to skin it, or to pluck a bird. It can be cooked over a fire." },
            new Info { name = "Pelt",        maxStack = 1,  tint = new Color(.48f, .38f, .28f), kind = "Material", about = "A raw hide with the fur on." },
            new Info { name = "Bone",        maxStack = 20, tint = new Color(.82f, .77f, .64f), kind = "Material", about = "Clean-picked bone." },
            new Info { name = "Animal fat",  maxStack = 20, tint = new Color(.9f, .84f, .68f),  kind = "Material", about = "White fat trimmed from a carcass." },
            new Info { name = "Severed limb", maxStack = 1, tint = new Color(.72f, .5f, .38f), kind = "Remains", about = "What was once part of someone. It can be put down, or over a fire." },
            new Info { name = "Flint flake", maxStack = 30, tint = new Color(.52f, .51f, .47f), kind = "Material", about = "A sharp flake struck from a flint core." },
            new Info { name = "Dried meat", maxStack = 1, tint = new Color(.48f, .23f, .15f), kind = "Food", about = "A preserved cut ready to eat." },
            new Info { name = "Dried pelt", maxStack = 5, tint = new Color(.61f, .44f, .29f), kind = "Material", about = "A dried skin ready to dress at the workbench." },
            new Info { name = "Leather", maxStack = 20, tint = new Color(.57f, .38f, .25f), kind = "Material", about = "Dressed hide for clothing." },
            new Info { name = "Hide offcut", maxStack = 20, tint = new Color(.64f, .46f, .30f), kind = "Material", about = "A narrow strip left over from dressing hide." },
            new Info { name = "Mushroom", maxStack = 20, tint = new Color(.65f, .48f, .31f), kind = "Material", about = "A mushroom gathered in the wild." },
            new Info { name = "Wildflower", maxStack = 20, tint = new Color(.96f, .85f, .4f), kind = "Material", about = "A small bunch of wildflowers." },
            new Info { name = "Feather", maxStack = 50, tint = new Color(.55f, .4f, .26f), kind = "Material", about = "A feather plucked from a chicken." },
            new Info { name = "Shears", maxStack = 1, tint = new Color(.6f, .5f, .38f), kind = "Tool", about = "Two flint blades on a sprung bow. Hold on a sheep to take its fleece without hurting it." },
            new Info { name = "Wool", maxStack = 30, tint = new Color(.86f, .83f, .74f), kind = "Material", about = "Fleece, shorn or cut from a hide. Keeps the colour of the sheep it came from and takes dye." },
            // artifacts of older settlements: study them at a research table
            new Info { name = "Old fur chestpiece", maxStack = 1, tint = new Color(.42f, .31f, .2f), kind = "Artifact · intact", about = "A stiff, sun-faded garment of hide and fur, still in one piece. Someone made this to wear." },
            new Info { name = "Torn fur chestpiece", maxStack = 1, tint = new Color(.38f, .29f, .2f), kind = "Artifact · damaged", about = "A torn hide garment. Half its seams have given way." },
            new Info { name = "Stitched hide scrap", maxStack = 1, tint = new Color(.5f, .37f, .25f), kind = "Artifact · incomplete", about = "Two scraps of hide joined by a line of old thread." },
            new Info { name = "Broken hafted axe", maxStack = 1, tint = new Color(.45f, .4f, .34f), kind = "Artifact · damaged", about = "A stone head still bound to a snapped, weathered handle." },
            new Info { name = "Lashed flint head", maxStack = 1, tint = new Color(.33f, .34f, .36f), kind = "Artifact · incomplete", about = "A flint head with a stub of split wood and lashing still on it." },
            new Info { name = "Cracked bow stave", maxStack = 1, tint = new Color(.5f, .38f, .25f), kind = "Artifact · damaged", about = "A curved stave, split along its back, with a perished string." },
            new Info { name = "Broken arrow", maxStack = 1, tint = new Color(.58f, .47f, .32f), kind = "Artifact · incomplete", about = "A light shaft, cracked through but still held by its fibres: a flint point at one end, ragged feathers at the other." },
            new Info { name = "Barbed harpoon head", maxStack = 1, tint = new Color(.8f, .75f, .6f), kind = "Artifact · incomplete", about = "A barbed point still bound to the splintered end of its shaft. Every tooth faces back." },
            new Info { name = "Lashed timber joint", maxStack = 1, tint = new Color(.4f, .32f, .22f), kind = "Artifact · incomplete", about = "Two grey timbers notched together and bound square." },
            new Info { name = "Wattle panel fragment", maxStack = 1, tint = new Color(.48f, .4f, .28f), kind = "Artifact · damaged", about = "A section of rods woven between stakes, flattened and rotting." },
            new Info { name = "Bound thatch section", maxStack = 1, tint = new Color(.56f, .47f, .28f), kind = "Artifact · damaged", about = "Grey thatch tied to a pole in overlapping bundles. It came off a roof." },
            new Info { name = "Palisade fragment", maxStack = 1, tint = new Color(.4f, .33f, .24f), kind = "Artifact · damaged", about = "Three pointed stakes still bound to a piece of their rail." },
            new Info { name = "Wooden box corner", maxStack = 1, tint = new Color(.46f, .36f, .24f), kind = "Artifact · damaged", about = "Split boards meeting at a corner post, bound where they cross." },
            new Info { name = "Wool tunic", maxStack = 1, tint = new Color(.78f, .74f, .64f), kind = "Clothing", about = "A woven wool tunic for the chest and shoulders. It softens blows; a blade parts it easily.", wear = Wear.Torso },
            new Info { name = "Flint knife", maxStack = 1, tint = new Color(.30f, .32f, .36f), kind = "Tool", about = "A knapped flint blade with a bound grip. Cuts, skins and carves; the keen edge chips sooner than bone wears." },
            new Info { name = "Slingshot", maxStack = 1, tint = new Color(.6f, .4f, .22f), kind = "Weapon", about = "Flings a stone where you look. Weaker and shorter-ranged than a bow: it bruises rather than pierces. Needs stones and both arms." },
            // Age V heavy assault armour: developer commands only (no recipe, research, loot or spawn)
            new Info { name = "Heavy assault helmet", maxStack = 1, tint = new Color(.42f, .43f, .45f), kind = "Clothing", wear = Wear.Head,
                about = "A closed steel helm with a narrow visor slit. Stops almost any blow to the head, but it is heavy." },
            new Info { name = "Heavy assault chestplate", maxStack = 1, tint = new Color(.42f, .43f, .45f), kind = "Clothing", wear = Wear.Torso,
                about = "Overlapping riveted steel plates strapped over a quilted jacket. Turns blades, points and shot. Very heavy." },
            new Info { name = "", maxStack = 0, tint = Color.clear }, // retired: HeavyAssaultPauldrons, now part of the chestplate (id kept: saved as numbers)
            new Info { name = "Heavy assault gauntlets", maxStack = 1, tint = new Color(.3f, .3f, .31f), kind = "Clothing", wear = Wear.Hands,
                about = "Leather gloves with steel backs and long riveted forearm guards." },
            new Info { name = "Heavy assault leggings", maxStack = 1, tint = new Color(.36f, .38f, .26f), kind = "Clothing", wear = Wear.Legs,
                about = "Quilted trousers under steel thigh plates, knee cops and shin plates. Heavy and stiff." },
            new Info { name = "Heavy assault boots", maxStack = 1, tint = new Color(.3f, .22f, .15f), kind = "Clothing", wear = Wear.Feet,
                about = "Thick-soled leather boots with steel toe caps and shin plates." },
            // Age I modelled sets (Modeling/Gear/Clothing): woven fibre and thatch, hide, carved wood, fur. Stats in AgeIClothing.
            new Info { name = "Woven grass top", maxStack = 1, tint = new Color(.62f, .6f, .36f), kind = "Clothing", wear = Wear.Torso,
                about = "A sleeveless wrap of rough plant weave, held up by braided cords over the shoulders. Cool and light; it takes the sting out of a glancing blow." },
            new Info { name = "Thatch skirt", maxStack = 1, tint = new Color(.66f, .6f, .34f), kind = "Clothing", wear = Wear.Legs,
                about = "A wrap-skirt of plaited grass to mid-thigh, belted with cord and fringed with stems. Worn instead of a loincloth." },
            new Info { name = "Cord sandals", maxStack = 1, tint = new Color(.6f, .54f, .34f), kind = "Clothing", wear = Wear.Feet,
                about = "Coiled-cord soles tied on with braided thongs. They spare the feet, little more." },
            new Info { name = "Hide arm wraps", maxStack = 1, tint = new Color(.5f, .36f, .22f), kind = "Clothing", wear = Wear.Hands,
                about = "Strips of hide wound from wrist to elbow and bound with thongs." },
            new Info { name = "Hide cap", maxStack = 1, tint = new Color(.5f, .36f, .22f), kind = "Clothing", wear = Wear.Head,
                about = "A fitted skullcap sewn from two halves of hide, tied under the ears." },
            new Info { name = "Wooden chest plates", maxStack = 1, tint = new Color(.45f, .3f, .18f), kind = "Clothing", wear = Wear.Torso,
                about = "Carved wooden plates lashed onto a woven vest. Turns edges and points well; heavy, stiff and no warmer than the vest beneath." },
            new Info { name = "", maxStack = 0, tint = Color.clear }, // retired: WoodShoulders, now part of the chest plates
            new Info { name = "Wooden bracers", maxStack = 1, tint = new Color(.45f, .3f, .18f), kind = "Clothing", wear = Wear.Hands,
                about = "A curved plate lashed along the outside of each forearm, on a woven pad." },
            new Info { name = "Wooden leg guards", maxStack = 1, tint = new Color(.45f, .3f, .18f), kind = "Clothing", wear = Wear.Legs,
                about = "Woven knee breeches with carved thigh and shin plates. Worn instead of a loincloth." },
            new Info { name = "Wooden helmet", maxStack = 1, tint = new Color(.45f, .3f, .18f), kind = "Clothing", wear = Wear.Head,
                about = "Six carved gores lashed round a woven cap under a crown plate. Face and ears stay open." },
            new Info { name = "Fur jacket", maxStack = 1, tint = new Color(.5f, .42f, .34f), kind = "Clothing", wear = Wear.Torso,
                about = "Layered pelts worn fur-out, sewn and bound with sinew. Very warm, and keeps some of it when wet." },
            new Info { name = "Fur leggings", maxStack = 1, tint = new Color(.42f, .32f, .24f), kind = "Clothing", wear = Wear.Legs,
                about = "Fur breeches to the knee and fur shin tubes tied under it. Worn instead of a loincloth." },
            new Info { name = "Fur boots", maxStack = 1, tint = new Color(.4f, .3f, .22f), kind = "Clothing", wear = Wear.Feet,
                about = "Pelts gathered round the foot over a doubled leather sole, with a turned-down fur cuff." },
            new Info { name = "Fur mitts", maxStack = 1, tint = new Color(.42f, .32f, .24f), kind = "Clothing", wear = Wear.Hands,
                about = "Hide mittens on fur gauntlets that reach below the elbow." },
            new Info { name = "Fur cap", maxStack = 1, tint = new Color(.46f, .36f, .26f), kind = "Clothing", wear = Wear.Head,
                about = "A thick sewn fur cap with a rolled brim and flaps down over the ears." },
            new Info { name = "Waterskin", maxStack = 1, tint = new Color(.45f, .3f, .18f), kind = "Treatment",
                about = "A stitched leather bag. Right-click it in hand while standing in water to fill it, then drag it onto a wound to wash it. Running water fills it clean; pond water stays dirty." },
            new Info { name = "Wool bandage", maxStack = 10, tint = new Color(.86f, .84f, .78f), kind = "Treatment",
                about = "A pad of carded wool bound with cord. Clots a wound faster than fibre, soaks up more and stays cleaner. Drag onto a bleeding body part." },
            new Info { name = "Splint", maxStack = 5, tint = new Color(.56f, .42f, .26f), kind = "Treatment",
                about = "Split laths padded with fibre. Drag onto a broken arm or leg: it holds the bone, gives back some of the limb's use and lets it knit. It comes off once the bone has mended." },
            new Info { name = "Herb poultice", maxStack = 5, tint = new Color(.32f, .46f, .24f), kind = "Treatment",
                about = "Crushed healing herbs folded in a leaf. Drag onto a dirty or infected wound: it slowly fights the infection for a while. Keep the wound clean as well." },
            new Info { name = "Fungus salve", maxStack = 5, tint = new Color(.74f, .70f, .60f), kind = "Treatment",
                about = "Fat worked with a healing fungus. Drag onto a dirty or infected wound: it fights infection longer and harder than a poultice and keeps out some dirt." },
            new Info { name = "Healing herb", maxStack = 20, tint = new Color(.36f, .52f, .26f), kind = "Material", about = "A plant known to soothe festering wounds." },
            new Info { name = "Healing fungus", maxStack = 20, tint = new Color(.62f, .52f, .38f), kind = "Material", about = "A fungus known to keep wounds from festering." },
            new Info { name = "Blue berries", maxStack = 20, tint = new Color(.22f, .3f, .58f), kind = "Food", about = "Firm and filling. Better food than the red ones." },
            new Info { name = "Black berries", maxStack = 20, tint = new Color(.16f, .1f, .18f), kind = "Food", about = "Bitter. A few make the head swim; too many at once will drop you." },
            new Info { name = "White berries", maxStack = 20, tint = new Color(.86f, .87f, .8f), kind = "Material", about = "Not for eating. Healers press them for extracts." },
        };
        /// <summary>Items added after the forage kinds (which have no row of their own), in order from Wheat.</summary>
        static readonly Info[] farming =
        {
            new Info { name = "Wheat",        maxStack = 40, tint = new Color(.80f, .64f, .30f), kind = "Food", about = "Ripe ears on the stalk. Chewed raw, the grain fills little." },
            new Info { name = "Wheat seeds",  maxStack = 50, tint = new Color(.74f, .58f, .30f), kind = "Seed", about = "Loose grain, good for sowing in cultivated ground." },
            new Info { name = "Carrot",       maxStack = 20, tint = new Color(.82f, .42f, .16f), kind = "Food", about = "A crisp, sweet root. One left in the ground flowers and sets seed." },
            new Info { name = "Carrot seeds", maxStack = 50, tint = new Color(.52f, .40f, .24f), kind = "Seed", about = "Small ribbed seeds from a carrot left to flower." },
            new Info { name = "Potato",       maxStack = 20, tint = new Color(.62f, .46f, .28f), kind = "Food", about = "A starchy tuber. Set in cultivated ground, it grows into a new plant." },
            new Info { name = "Poisonous potato", maxStack = 20, tint = new Color(.46f, .52f, .26f), kind = "Material", about = "Green under the skin and bitter. Eating it brings on sickness, and it will not sprout. Perhaps it has some other use." },
            new Info { name = "Onion",        maxStack = 20, tint = new Color(.74f, .52f, .30f), kind = "Food", about = "A sharp, juicy bulb. One left in the ground flowers and sets seed." },
            new Info { name = "Onion seeds",  maxStack = 50, tint = new Color(.16f, .15f, .15f), kind = "Seed", about = "Black, angular seeds from an onion left to flower." },
            new Info { name = "Stone hoe",    maxStack = 1, tint = new Color(.52f, .46f, .38f), kind = "Tool", about = "Breaks grassland into cultivated soil, and lays it back again." },
            new Info { name = "Stone sickle", maxStack = 1, tint = new Color(.40f, .38f, .36f), kind = "Tool", about = "Reaps a whole stand of ripe wheat at one stroke and loses none of the grain." },
            new Info { name = "Watering vessel", maxStack = 1, tint = new Color(.56f, .40f, .24f), kind = "Tool", about = "A hollowed wooden vessel with a spout. Fill it standing in water and pour it over cultivated soil." },
            new Info { name = "Torch",        maxStack = 1, tint = new Color(.60f, .50f, .27f), kind = "Tool", about = "A stick with its end wound tight in dry fibre. Light it at a burning campfire." },
            new Info { name = "Lit torch",    maxStack = 1, tint = new Color(1f, .56f, .16f), kind = "Tool", about = "Gives light and a little warmth while held. It goes out in the pack, in deep water or on the ground." },
            new Info { name = "Antler",       maxStack = 10, tint = new Color(.66f, .54f, .38f), kind = "Material", about = "A stag's branching antler, tougher than bone. A long tine makes a good pick." },
        };
        /// <summary>What veins in caves are made of, in order from Coal: the ores, then the stones they sit in.</summary>
        static readonly Info[] mined =
        {
            new Info { name = "Coal",         maxStack = 30, tint = new Color(.13f, .13f, .14f), kind = "Material", about = "Black, light and brittle. It leaves soot on the fingers." },
            new Info { name = "Copper ore",   maxStack = 30, tint = new Color(.30f, .56f, .46f), kind = "Material", about = "Heavy rock crusted with green, with reddish metal showing where it broke." },
            new Info { name = "Gold ore",     maxStack = 30, tint = new Color(.84f, .66f, .22f), kind = "Material", about = "Rock threaded with soft yellow metal that never dulls." },
            new Info { name = "Iron ore",     maxStack = 30, tint = new Color(.58f, .28f, .18f), kind = "Material", about = "Dense, rust-red rock that marks whatever it rubs against." },
            new Info { name = "Lead ore",     maxStack = 30, tint = new Color(.42f, .44f, .50f), kind = "Material", about = "Dull grey cubes, far heavier than they look." },
            new Info { name = "Nickel ore",   maxStack = 30, tint = new Color(.62f, .60f, .46f), kind = "Material", about = "A pale, brassy rock, hard to break up." },
            new Info { name = "Obsidian",     maxStack = 30, tint = new Color(.12f, .11f, .15f), kind = "Material", about = "Black volcanic glass. A broken edge is keener than flint." },
            new Info { name = "Platinum ore", maxStack = 30, tint = new Color(.76f, .77f, .78f), kind = "Material", about = "Dark rock with heavy white grains. Rarely found." },
            new Info { name = "Quartz",       maxStack = 30, tint = new Color(.86f, .84f, .82f), kind = "Material", about = "Clear, hard crystal that sparks when struck." },
            new Info { name = "Silver ore",   maxStack = 30, tint = new Color(.70f, .71f, .74f), kind = "Material", about = "Rock veined with bright metal that blackens in the air." },
            new Info { name = "Sulfur",       maxStack = 30, tint = new Color(.84f, .76f, .24f), kind = "Material", about = "Yellow and crumbly. It burns with a choking smell." },
            new Info { name = "Tin ore",      maxStack = 30, tint = new Color(.46f, .40f, .36f), kind = "Material", about = "Dark, glossy crystals set in stone." },
            new Info { name = "Titanium ore", maxStack = 30, tint = new Color(.36f, .36f, .40f), kind = "Material", about = "Black, gleaming rock that shrugs off most blows." },
            new Info { name = "Zinc ore",     maxStack = 30, tint = new Color(.54f, .46f, .38f), kind = "Material", about = "Brown, resinous crystals with a faint shine." },
            new Info { name = "Grey stone",   maxStack = 30, tint = new Color(.46f, .46f, .45f), kind = "Material", about = "A blunt lump of common cave rock." },
            new Info { name = "Sandstone",    maxStack = 30, tint = new Color(.74f, .54f, .34f), kind = "Material", about = "Layered, gritty stone that wears away under the thumb." },
            new Info { name = "Basalt",       maxStack = 30, tint = new Color(.26f, .26f, .28f), kind = "Material", about = "Dark, heavy stone that once ran as fire." },
            new Info { name = "Limestone",    maxStack = 30, tint = new Color(.78f, .74f, .64f), kind = "Material", about = "Pale, soft stone, easily shaped." },
            new Info { name = "Coal shale",   maxStack = 30, tint = new Color(.20f, .20f, .22f), kind = "Material", about = "Thin black plates that split along their layers." },
            new Info { name = "Tuff",         maxStack = 30, tint = new Color(.52f, .46f, .42f), kind = "Material", about = "Light, pitted stone made of old ash." },
        };
        /// <summary>An ore or a cave stone.</summary>
        public static bool IsMined(ItemId id) => id >= ItemId.Coal && id - ItemId.Coal < mined.Length;
        public static Info Get(ItemId id)
        {
            if (DummyItems.Is(id)) return DummyItems.Get(id);
            if (IsMined(id)) return mined[id - ItemId.Coal];
            if (id >= ItemId.Wheat) return farming[id - ItemId.Wheat];
            var forage = ForageArt.Get(id);
            if (forage == null) return table[(int)id];
            var info = table[(int)forage.family];
            info.name = forage.name;
            if (ForageArt.IsMushroom(id))
            {
                info.name = "Mushroom"; info.kind = null; info.about = "A mushroom gathered in the wild.";
            }
            return info;
        }
        /// <summary>An <see cref="ItemStack.tint"/> as a colour (white for none), and back.</summary>
        public static Color Colour(int tint) => tint == 0 ? Color.white : (Color)new Color32((byte)(tint >> 16), (byte)(tint >> 8), (byte)tint, 255);
        public static int Tint(Color c) { Color32 k = c; int t = k.r << 16 | k.g << 8 | k.b; return t == 0xFFFFFF ? 0 : Mathf.Max(1, t); }
        /// <summary>The two knives: one size, one way of handling.</summary>
        public static bool IsKnife(ItemId id) => id == ItemId.BoneKnife || id == ItemId.FlintKnife;
        /// <summary>A torch, burning or not: two items, so a hand, a save and the other players all know which.</summary>
        public static bool IsTorch(ItemId id) => id == ItemId.Torch || id == ItemId.LitTorch;
        /// <summary>What a drawn weapon shoots; None for anything that is not aimed and drawn.</summary>
        public static ItemId Ammo(ItemId weapon) => weapon == ItemId.Bow ? ItemId.Arrow : weapon == ItemId.Slingshot ? ItemId.Stone : ItemId.None;
        public static bool Known(ItemId id) => DummyItems.Is(id) || IsMined(id) || ((uint)id < table.Length || ForageArt.Get(id) != null || id >= ItemId.Wheat && id - ItemId.Wheat < farming.Length) && id != ItemId.FlintFlake && id != ItemId.HeavyAssaultPauldrons && id != ItemId.WoodShoulders;
        /// <summary>Wear points a tool, weapon or garment takes before it breaks: crafting, blows, sharpening and absorbed hits all spend it. 0: never wears.</summary>
        public static int CraftDurability(ItemId id)
        {
            switch (id)
            {
                case ItemId.BoneKnife: case ItemId.WoodHammer: return 40;
                case ItemId.FlintKnife: return 40;
                case ItemId.HandAxe: return 80;
                case ItemId.Shears: return 30;     // shearings
                case ItemId.StoneAxe: return 240;
                case ItemId.AntlerPick: case ItemId.HideVest: return 120;
                case ItemId.Spear: case ItemId.Harpoon: case ItemId.HideBoots: case ItemId.WoolTunic: return 80;
                case ItemId.StoneSickle: return 80;
                case ItemId.Club: case ItemId.StoneHoe: return 150;
                case ItemId.StoneMaul: return 200;
                case ItemId.SpikedClub: case ItemId.Leggings: return 100;
                case ItemId.JawboneClub: case ItemId.HideDress: return 90;
                case ItemId.Headband: return 40;
                case ItemId.HandWraps: return 50;
                case ItemId.Loincloth: return 60;
                case ItemId.HeavyAssaultChestplate: return 600;
                case ItemId.HeavyAssaultLeggings: return 450;
                case ItemId.HeavyAssaultHelmet: return 400;
                case ItemId.HeavyAssaultBoots: return 350;
                case ItemId.HeavyAssaultGauntlets: return 300;
                default: return AgeIClothing.TryGet(id, out var piece) ? piece.durability : 0;
            }
        }
        /// <summary>A stack's name: food is named for the animal and cut it is.</summary>
        public static string Name(ItemStack s)
        {
            if (ForageArt.IsMushroom(s.item)) return MushroomResearch.Name(s); // only what this survivor has learned about the strain
            if (!FoodData.Has(s.food)) return Get(s.item).name;
            if (s.item == ItemId.Pelt) return s.food.species + " pelt";
            return s.item == ItemId.DriedMeat ? "Dried " + s.food.Name.ToLowerInvariant() : Capital(s.food.Name);
        }
        static string Capital(string text) => text.Length > 0 ? char.ToUpperInvariant(text[0]) + text.Substring(1) : text;
    }

    [Serializable] public struct ItemStack
    {
        public ItemId item;
        public int count, craftWear; // used durability, so legacy tools load at full condition
        /// <summary>Edge wear: 0 keen, up to <see cref="Anatomy.EdgeLife"/> fully blunt.</summary>
        public int dull;
        public TimberData timber;
        public FoodData food;
        public MushroomStrain mushroom;
        /// <summary>Wool's colour as 0xRRGGBB, natural or dyed; 0: the item's own. Only stacks of one colour merge.</summary>
        public int tint;
        /// <summary>A waterskin's washes or a watering vessel's pourings left (up to <see cref="PlayerInteraction.WaterCapacity"/>) and how clean that water is, 0..100.</summary>
        public int water, purity;
        internal bool CanMerge(ItemStack other) => !Empty && !other.Empty && item == other.item && tint == other.tint
            && !Inventory.HasData(item) && string.Equals(mushroom?.id ?? "", other.mushroom?.id ?? "", StringComparison.Ordinal);

        public bool Empty => item == ItemId.None || count <= 0;
    }

    /// <summary>Slots 0..HotbarSize-1 are the hotbar, then the pack up to Carry, then one equipment slot per Wear.</summary>
    public sealed class Inventory : MonoBehaviour
    {
        public const int HotbarSize = 6, PackSize = 25, Carry = HotbarSize + PackSize, EquipSize = 8, Size = Carry + EquipSize;
        const int OldCarry = 24, OldEquip = 5; // saves from the 18-slot pack; five-slot saves load as they are, the new slots come after
        public readonly ItemStack[] slots = new ItemStack[Size];
        ulong craftReservation;
        internal bool Reserved(int slot) => CraftPlan.Contains(craftReservation, slot);
        internal ulong CraftReservation => craftReservation;
        internal void Reserve(CraftPlan plan) => Reserve(plan.Mask);
        internal void Reserve(ulong mask) => craftReservation = mask;
        internal void ReleaseCraft() => craftReservation = 0;
        internal void CompleteCraft(ItemStack[] result, ulong mask)
        {
            CraftPlan.Apply(slots, result, mask);
            ReleaseCraft();
            Changed?.Invoke();
        }
        /// <summary>A saved array laid out for the 18-slot pack, with its equipment moved to today's slots; others as they are.</summary>
        public static ItemStack[] Migrate(ItemStack[] saved)
        {
            if (saved == null || saved.Length != OldCarry + OldEquip) return saved;
            var next = new ItemStack[Size];
            Array.Copy(saved, next, OldCarry);
            Array.Copy(saved, OldCarry, next, Carry, OldEquip);
            return next;
        }
        public bool CarryingLog { get; private set; }
        public TimberData CarriedTimber { get; private set; }
        public float LogMass => CarryingLog ? TimberData.Checked(CarriedTimber).Mass : 0;
        public float LogDiameter => CarryingLog ? TimberData.Checked(CarriedTimber).EffectiveDiameter : 0;
        public float LogEffort => Mathf.Max(.15f, LogMass / TimberData.Standard.Mass);
        /// <summary>A carcass over the shoulder: like a log, outside the pack.</summary>
        public FoodData Carcass { get; private set; }
        public bool CarryingCarcass => Carcass != null;
        bool carryingPlayer;
        /// <summary>A wounded companion is in the arms (PlayerCarry owns this).</summary>
        public bool CarryingPlayer { get => carryingPlayer; set { if (carryingPlayer == value) return; carryingPlayer = value; Changed?.Invoke(); } }
        /// <summary>Both arms are full: a log, a carcass or a companion.</summary>
        public bool Hauling => CarryingLog || CarryingCarcass || CarryingPlayer;
        PlayerMotor carrierMotor;
        public float HaulEffort => BaseHaulEffort / ((carrierMotor ? carrierMotor : (carrierMotor = GetComponent<PlayerMotor>())) ? carrierMotor.Strength : 1);
        float BaseHaulEffort => CarryingPlayer ? 1.3f : CarryingCarcass ? Mathf.Max(.15f, Carcass.Config.weight * Mathf.Lerp(.35f, 1, Carcass.TotalMeat / FullMeat(Carcass)) / TimberData.Standard.Mass) : LogEffort;
        static float FullMeat(FoodData d) { float m = 0; foreach (var p in d.Config.parts) m += p.meat; return Mathf.Max(.01f, m); }
        public bool CarryCarcass(FoodData food)
        {
            if (Hauling || FoodData.Checked(food) == null) return false;
            Carcass = food; Changed?.Invoke(); return true;
        }
        public bool ReleaseCarcass()
        {
            if (!CarryingCarcass) return false;
            Carcass = null; Changed?.Invoke(); return true;
        }
        /// <summary>Restores a saved shoulder load, if it is one.</summary>
        public void LoadCarcass(FoodData saved) { Carcass = CarryingLog ? null : FoodData.Checked(saved); Changed?.Invoke(); }
        /// <summary>A pack slot is free for one carcass or cut.</summary>
        public bool CanHold(FoodData food) { for (int i = HotbarSize; i < Carry; i++) if (!Reserved(i) && slots[i].Empty) return true; return false; }
        /// <summary>Puts one non-stackable item into the pack with its food data or remaining tool condition.</summary>
        public bool Add(ItemStack stack)
        {
            if (stack.Empty || stack.item == ItemId.Log) return false;
            stack.count = 1;
            if (Place(slots, stack, craftReservation) > 0) return false;
            Changed?.Invoke(); Added?.Invoke(stack.item, 1); return true;
        }
        internal static bool HasData(ItemId item) => item == ItemId.SeveredLimb || item == ItemId.Carcass || item == ItemId.Pelt || item == ItemId.RawMeat || item == ItemId.DriedMeat;
        /// <summary>What a bare give of a food item stands for.</summary>
        internal static FoodData DefaultFood(ItemId item) => item == ItemId.RawMeat || item == ItemId.DriedMeat ? FoodData.Cut("Wolf", FoodData.Chunk) : item == ItemId.Carcass ? FoodData.Carcass("Rabbit") : item == ItemId.Pelt ? new FoodData { species = "Rabbit", skinned = true } : null;
        public int LegacyLogs { get; private set; }
        public bool CarryLog(TimberData timber = null)
        {
            if (Hauling) return false;
            CarriedTimber = TimberData.Checked(timber);
            CarryingLog = true; Changed?.Invoke(); return true;
        }
        public bool ReleaseLog()
        {
            if (!CarryingLog) return false;
            CarryingLog = false; CarriedTimber = null; Changed?.Invoke(); return true;
        }
        public void ClearLegacyLogs() { LegacyLogs = 0; }
        public event Action Changed;
        public event Action<ItemId, int> Added;

        public static Wear SlotWear(int slot) => slot < Carry ? Wear.None : (Wear)(slot - Carry + 1);
        /// <summary>Hotbar and pack take anything; an equipment slot only takes items worn there.</summary>
        public static bool Accepts(int slot, ItemId item) => item == ItemId.None || item != ItemId.Log && (slot < Carry || Items.Get(item).wear == SlotWear(slot));

        /// <summary>Tops up matching hotbar stacks, then the pack. Returns the amount that did not fit.</summary>
        public int Add(ItemId item, int count, int tint = 0)
        {
            if (item == ItemId.None || count <= 0) return 0;
            return AddStack(new ItemStack { item = item, count = count, tint = tint });
        }

        internal int AddStack(ItemStack stack)
        {
            if (stack.Empty || stack.item == ItemId.SeveredLimb) return stack.count;
            int left = Place(slots, stack, craftReservation);
            if (left != stack.count) { Changed?.Invoke(); Added?.Invoke(stack.item, stack.count - left); }
            return left;
        }

        /// <summary>Restores saved slots, dropping unknown or misplaced items and clamping counts (save files are editable).</summary>
        public void Load(ItemStack[] saved, bool carryingLog = false, TimberData timber = null)
        {
            CarryingLog = carryingLog; LegacyLogs = 0; saved = Migrate(saved);
            if (saved != null) foreach (var stack in saved)
                if (stack.item == ItemId.Log && stack.count > 0) LegacyLogs += Mathf.Min(stack.count, 4);
            if (!CarryingLog && LegacyLogs > 0) { CarryingLog = true; LegacyLogs--; }
            CarriedTimber = CarryingLog ? TimberData.Checked(timber) : null;
            int oldMeat = 0;
            for (int i = 0; i < Size; i++)
            {
                var s = saved != null && i < saved.Length ? saved[i] : default;
                bool known = !s.Empty && Items.Known(s.item) && Accepts(i, s.item);
                var food = known && HasData(s.item) ? FoodData.Checked(s.food) : null;
                if (s.item == ItemId.RawMeat && known && food == null)
                {
                    // meat from before cuts existed: chunks of wolf, one a slot; the rest of the stack goes into free slots
                    food = FoodData.Cut("Wolf", FoodData.Chunk); oldMeat += Mathf.Min(s.count, 20) - 1; s.count = 1;
                }
                if (known && HasData(s.item) && (food == null || s.item == ItemId.DriedMeat && !CanBeDriedMeat(food))) known = false;
                slots[i] = known ? new ItemStack { item = s.item, count = Mathf.Min(s.count, Items.Get(s.item).maxStack), food = food,
                    craftWear = SafeWear(s), dull = Mathf.Clamp(s.dull, 0, Anatomy.EdgeLife(s.item)), tint = s.tint & 0xFFFFFF,
                    mushroom = s.mushroom?.Valid == true && s.mushroom.shape == s.item ? s.mushroom : null,
                    water = Mathf.Clamp(s.water, 0, PlayerInteraction.WaterCapacity(s.item)), purity = Mathf.Clamp(s.purity, 0, 100) } : default;
            }
            // ponytail: meat beyond the free pack slots is lost, once, on the first load of an old world
            for (int i = HotbarSize; i < Carry && oldMeat > 0; i++)
                if (slots[i].Empty) { slots[i] = new ItemStack { item = ItemId.RawMeat, count = 1, food = FoodData.Cut("Wolf", FoodData.Chunk) }; oldMeat--; }
            Changed?.Invoke();
        }

        internal static bool CanBeDriedMeat(FoodData food) =>
            FoodData.Has(food) && !food.Whole && food.cut != FoodData.Organs && food.cooking != null && food.Edible;
        internal static int SafeWear(ItemStack stack) => Mathf.Clamp(stack.craftWear, 0, Mathf.Max(0, Items.CraftDurability(stack.item) - 1));

        public bool CanFit(ItemId item) => CanFit(new ItemStack { item = item, count = 1 });

        internal bool CanFit(ItemStack stack)
        {
            if (stack.item == ItemId.Log) return false;
            for (int i = 0; i < Carry; i++)
            {
                var s = slots[i];
                if (!Reserved(i) && (s.Empty ? i >= HotbarSize : s.CanMerge(stack) && s.count < Items.Get(stack.item).maxStack))
                    return true;
            }
            return false;
        }

        /// <summary>Checks a complete reward without changing the inventory or notifying listeners.</summary>
        public bool CanFit(ItemStack[] reward)
        {
            var available = (ItemStack[])slots.Clone();
            foreach (var stack in reward)
                if (!stack.Empty && Place(available, stack, craftReservation) > 0) return false;
            return true;
        }

        // Existing hotbar stacks may be topped up. New stacks go into the pack.
        internal static int Place(ItemStack[] into, ItemStack stack, ulong reserved = 0, int first = 0, int end = Carry)
        {
            int count = stack.count;
            if (stack.item == ItemId.Log || stack.item == ItemId.SeveredLimb && !FoodData.Has(stack.food)) return count;
            int max = Items.Get(stack.item).maxStack;
            for (int pass = max == 1 ? 1 : 0; pass < 2 && count > 0; pass++)
                for (int i = pass == 0 ? first : Mathf.Max(first, HotbarSize); i < end && count > 0; i++)
                {
                    if (CraftPlan.Contains(reserved, i)) continue;
                    ref var s = ref into[i];
                    if (pass == 0 ? !s.CanMerge(stack) || s.count >= max : !s.Empty) continue;
                    if (s.Empty)
                    {
                        s = stack;
                        s.count = 0;
                        if (s.food == null && HasData(s.item)) s.food = DefaultFood(s.item);
                    }
                    int moved = Mathf.Min(count, max - s.count);
                    s.count += moved;
                    count -= moved;
                }
            return count;
        }

        /// <summary>A stack's own data changed (a bite taken): listeners redraw.</summary>
        public void Touch() => Changed?.Invoke();

        /// <summary>The hotbar slot in the hands, -1 none (set by the HUD).</summary>
        public int HeldSlot { get; set; } = -1;
        /// <summary>Sets a tool's or garment's wear and edge; at its durability it breaks and is gone. Not while reserved for a craft.</summary>
        public void Condition(int slot, int wear, int dull)
        {
            if (slot < 0 || slot >= Size || Reserved(slot) || slots[slot].Empty) return;
            if (wear == slots[slot].craftWear && dull == slots[slot].dull) return;
            int durability = Items.CraftDurability(slots[slot].item);
            if (durability > 0 && wear >= durability) { var gone = slots[slot].item; slots[slot] = default; Broke?.Invoke(gone); }
            else { slots[slot].craftWear = Mathf.Max(0, wear); slots[slot].dull = Mathf.Max(0, dull); }
            Changed?.Invoke();
        }
        /// <summary>A tool or garment wore through.</summary>
        public event Action<ItemId> Broke;

        /// <summary>Sets the torch in a slot alight, or puts it out. False if there is none to change.</summary>
        public bool SetTorch(int slot, bool lit)
        {
            if (slot < 0 || slot >= Size || Reserved(slot) || slots[slot].item != (lit ? ItemId.Torch : ItemId.LitTorch)) return false;
            slots[slot].item = lit ? ItemId.LitTorch : ItemId.Torch; Changed?.Invoke(); return true;
        }

        /// <summary>Removes one item from a slot.</summary>
        public bool Take(int slot)
        {
            if (slot < 0 || slot >= Size || Reserved(slot) || slots[slot].Empty) return false;
            if (--slots[slot].count <= 0) slots[slot] = default;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Removes up to <paramref name="count"/> items from a slot and returns them, data and all.</summary>
        public ItemStack Pull(int slot, int count = int.MaxValue)
        {
            if (slot < 0 || slot >= Size || Reserved(slot) || slots[slot].Empty || count <= 0) return default;
            var taken = slots[slot]; taken.count = Mathf.Min(count, taken.count);
            if (taken.item == ItemId.LitTorch) taken.item = ItemId.Torch; // let go of, it goes out
            if ((slots[slot].count -= taken.count) <= 0) slots[slot] = default;
            Changed?.Invoke();
            return taken;
        }

        public int Count(ItemId item) { int n = item == ItemId.Log && CarryingLog ? 1 : 0; foreach (var s in slots) if (s.item == item) n += s.count; return n; }
        public int Available(ItemId item)
        {
            int count = item == ItemId.Log && CarryingLog ? 1 : 0;
            for (int i = 0; i < Carry; i++)
                if (!Reserved(i) && slots[i].item == item) count += slots[i].count;
            return count;
        }

        /// <summary>Exchanges a pack slot with a hotbar slot, preserving both complete stacks.</summary>
        public bool SwapHotbar(int pack, int hotbar)
        {
            if (pack < HotbarSize || pack >= Carry || hotbar < 0 || hotbar >= HotbarSize || Reserved(pack) || Reserved(hotbar)) return false;
            var a = slots[pack]; var b = slots[hotbar];
            if (a.Empty && b.Empty) return false;
            slots[pack] = b; slots[hotbar] = a; Changed?.Invoke(); return true;
        }

        /// <summary>Takes up to <paramref name="count"/> of an item from the pack, then the hotbar (worn items stay). Returns how many were taken.</summary>
        public int Remove(ItemId item, int count)
        {
            int taken = item == ItemId.Log && count > 0 && ReleaseLog() ? 1 : 0;
            for (int i = Carry - 1; i >= 0 && taken < count; i--)
            {
                if (Reserved(i) || slots[i].item != item || slots[i].Empty) continue;
                int used = Mathf.Min(count - taken, slots[i].count);
                slots[i].count -= used; taken += used;
                if (slots[i].count == 0) slots[i] = default;
            }
            if (taken > 0) Changed?.Invoke();
            return taken;
        }

        /// <summary>
        /// Moves up to <paramref name="count"/> items onto another slot: fills an empty slot, merges into the same item up to
        /// the stack limit, or swaps whole stacks. A partial stack cannot land on a different item.
        /// Returns false, changing nothing, when the drop is not allowed; <paramref name="apply"/> false only checks.
        /// </summary>
        public bool Move(int from, int to, int count = int.MaxValue, bool apply = true)
        {
            if (from == to || from < 0 || to < 0 || from >= Size || to >= Size || Reserved(from) || Reserved(to) || slots[from].Empty) return false;
            var a = slots[from]; var b = slots[to]; count = Mathf.Clamp(count, 1, a.count);
            if (!Accepts(to, a.item)) return false;
            if (b.Empty || b.CanMerge(a))
            {
                int have = b.Empty ? 0 : b.count, moved = Mathf.Min(count, Items.Get(a.item).maxStack - have);
                if (moved <= 0) return false;
                if (!apply) return true;
                slots[to] = a;
                slots[to].count = have + moved;
                a.count -= moved; slots[from] = a.count > 0 ? a : default;
            }
            else
            {
                if (count < a.count || !Accepts(from, b.item)) return false;
                if (!apply) return true;
                slots[from] = b; slots[to] = a;
            }
            Changed?.Invoke();
            return true;
        }
    }
}
