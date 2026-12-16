namespace Primal.Gameplay
{
    /// <summary>
    /// What a weapon weighs and how it is built, in metres and kilograms, for working out what a landed blow does.
    /// All models share a +Y shaft and +X working face. The weapon itself is never simulated: it is held rigidly in the
    /// hand and moved by the swing's Blender clip.
    /// </summary>
    public readonly struct WeaponProperties
    {
        public readonly float mass, balance, resistance, radius;
        public WeaponProperties(float mass, float balance, float resistance, float radius)
        { this.mass = mass; this.balance = balance; this.resistance = resistance; this.radius = radius; }
        public static WeaponProperties For(ItemId id)
        {
            switch (id)
            {
                case ItemId.StoneAxe: return new WeaponProperties(1.8f, .78f, 75, .026f);
                case ItemId.Spear: return new WeaponProperties(1.4f, .45f, 55, .024f);
                case ItemId.Club: return new WeaponProperties(2.2f, .65f, 0, .031f);
                case ItemId.BoneKnife: case ItemId.FlintKnife: return new WeaponProperties(.25f, .5f, 35, .020f);
                case ItemId.StoneMaul: return new WeaponProperties(5.5f, .85f, 0, .036f);
                case ItemId.SpikedClub: return new WeaponProperties(2.8f, .7f, 85, .031f);
                case ItemId.JawboneClub: return new WeaponProperties(1.5f, .65f, 65, .027f);
                case ItemId.AntlerPick: return new WeaponProperties(.85f, .7f, 60, .024f);
                case ItemId.HandAxe: return new WeaponProperties(.65f, .55f, 50, .040f);
                case ItemId.Harpoon: return new WeaponProperties(1.7f, .5f, 110, .026f);
                case ItemId.Bow: return new WeaponProperties(.8f, 0, 0, .022f);
                case ItemId.Slingshot: return new WeaponProperties(.065f, 0, 0, .019f); // the mass of the pebble it flings: that is what lands
                case ItemId.WoodHammer: return new WeaponProperties(.9f, .75f, 0, .026f);
                case ItemId.StoneHoe: return new WeaponProperties(1.6f, .75f, 0, .024f);
                case ItemId.StoneSickle: return new WeaponProperties(.4f, .6f, 45, .022f);
                case ItemId.Torch: case ItemId.LitTorch: return new WeaponProperties(.5f, .7f, 0, .018f);
                case ItemId.Arrow: return new WeaponProperties(.065f, .5f, 25, .011f);
                default: return new WeaponProperties(1, .5f, 0, .025f);
            }
        }
    }
}
