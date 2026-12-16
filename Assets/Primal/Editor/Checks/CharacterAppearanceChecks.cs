using System;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    public static class CharacterAppearanceChecks
    {
        [MenuItem("PRIMAL/Verify Character Variants")]
        public static void Run()
        {
            int count = 0;
            for (int gender = 0; gender < 2; gender++)
            for (int body = 0; body < 3; body++)
            for (int skin = 0; skin < 5; skin++)
            for (int face = 0; face < 3; face++)
            for (int hair = 0; hair < 4; hair++)
            {
                var look = new CharacterAppearance(skin, face, hair, body);
                var model = look.Model((CharacterKind)gender, null);
                Require(model && model.name.StartsWith(gender == 0 ? "Male_" : "Female_"), "Body model matches gender");
                var renderer = model.GetComponentInChildren<SkinnedMeshRenderer>();
                Require(renderer && renderer.sharedMesh.isReadable && renderer.sharedMesh.blendShapeCount >= 2, "Body supports gameplay skinning and hands");
                var texture = look.FaceMap((CharacterKind)gender);
                var palette = look.Palette((CharacterKind)gender);
                Require(palette && palette.filterMode == FilterMode.Point, "Missing character palette");
                Require(texture && texture.filterMode == FilterMode.Point && texture.mipmapCount == 1, "Missing or incorrectly imported variant");
                Require(CharacterAppearance.FromCode(look.Code).Code == look.Code, "Appearance code roundtrip");
                count++;
            }
            var world = new SaveData { appearance = new CharacterAppearance(3, 1, 2) };
            world.Remember("check", "Check", CharacterKind.Cavewoman, new CharacterAppearance(4, 2, 3, 2));
            var copy = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(world));
            Require(copy.appearance.Code == world.appearance.Code && copy.Find("check").appearance.Code == 179, "Saved body and appearance roundtrip");
            Require(new CharacterAppearance(-1, 99, 99).Code == 55, "Invalid selections clamp");
            var legacy = JsonUtility.FromJson<SaveData>("{\"character\":1}");
            Require(legacy.appearance.Code == 0, "Old saves have a valid default appearance");
            for (int gender = 0; gender < 2; gender++)
            for (int body = 0; body < 3; body++) CheckSeated((CharacterKind)gender, body);
            CheckClothes();
            Debug.Log("[Character variants] PASS: " + count + " appearance selections, import settings, appearance codes, save roundtrip, bounds and legacy saves.");
        }
        static void CheckClothes()
        {
            const Outfit both = Outfit.Loincloth | Outfit.HideDress;
            Require((int)Primal.Gameplay.ItemId.Bandage == 15 && (int)Primal.Gameplay.ItemId.Loincloth == 16 && (int)Primal.Gameplay.ItemId.HideDress == 17, "Item numbers are append-only");
            var old = JsonUtility.FromJson<SaveData>("{\"character\":1,\"version\":1,\"inventory\":[{\"item\":1,\"count\":3}],\"survivors\":[{\"id\":\"guest\",\"character\":0,\"inventory\":[]}]}");
            old.Upgrade();
            Require(old.version == 2 && CharacterOutfit.Of(old.inventory) == both && old.inventory[0].count == 3, "Old saves keep their items and are dressed");
            Require(CharacterOutfit.Of(old.Find("guest").inventory) == Outfit.Loincloth, "Old guests are dressed for their own character");
            int dress = Primal.Gameplay.Inventory.Carry + (int)Primal.Gameplay.Wear.Torso - 1;
            old.inventory[dress] = default;
            var again = JsonUtility.FromJson<SaveData>(JsonUtility.ToJson(old)); again.Upgrade(); again.Dress();
            Require(CharacterOutfit.Of(again.inventory) == Outfit.Loincloth && again.WornBy("local", true, CharacterKind.Cavewoman) == Outfit.Loincloth, "Clothes taken off stay off");
            var man = new SaveData { version = 2 }; man.Dress();
            Require(CharacterOutfit.Of(man.inventory) == Outfit.Loincloth, "A new man starts in a loincloth");
            man.inventory[Primal.Gameplay.Inventory.Carry + (int)Primal.Gameplay.Wear.Legs - 1] = default;
            man.character = CharacterKind.Cavewoman; man.Dress();
            Require(CharacterOutfit.Of(man.inventory) == Outfit.HideDress, "A changed character gets only what was never granted");
            var stranger = new SaveData { version = 2 };
            Require(stranger.WornBy("new", false, CharacterKind.Cavewoman) == both && stranger.inventory == null, "Previewing grants nothing");
            foreach (Primal.Gameplay.ItemId id in Enum.GetValues(typeof(Primal.Gameplay.ItemId)))
            {
                if (!Primal.Gameplay.ClothingArt.IsClothing(id)) continue;
                var piece = CharacterOutfit.PieceOf(id);
                Require(piece != Outfit.None, "Clothing shows when worn: " + id);
                var mesh = Primal.Gameplay.ClothingArt.Model(id);
                Require(mesh.vertexCount > 0, "Clothing has a model: " + id);
                UnityEngine.Object.DestroyImmediate(mesh);
                Require(Array.Exists(Primal.Gameplay.Recipe.All, r => r.outputs[0].Item == id), "Clothing is craftable: " + id);
                if (id == Primal.Gameplay.ItemId.Loincloth) continue; // its own modelled mesh, not tailored
                foreach (var gender in new[] { CharacterKind.Caveman, CharacterKind.Cavewoman })
                for (int body = 0; body < 3; body++)
                {
                    var garment = Primal.Gameplay.ClothingArt.Garment(new CharacterAppearance(0, 0, 0, body).BodyName(gender), piece);
                    Require(garment && garment.vertexCount > 0 && garment.boneWeights.Length == garment.vertexCount, "Clothing fits every body: " + id);
                }
            }
        }

        static void CheckSeated(CharacterKind gender, int body)
        {
            var seat = new GameObject("Seating check");
            try
            {
                var model = UnityEngine.Object.Instantiate(new CharacterAppearance(0, 0, 0, body).Model(gender, null), seat.transform);
                model.transform.localRotation = Quaternion.Euler(0, 180, 0);
                var renderer = model.GetComponentInChildren<SkinnedMeshRenderer>();
                var bind = renderer.sharedMesh.bindposes;
                var pose = model.AddComponent<SeatedPreviewPose>(); pose.Initialize(seat.transform, true);
                foreach (string side in new[] { ".L", ".R" })
                {
                    int hand = Array.FindIndex(renderer.bones, b => b.name == "Hand" + side);
                    int forearm = Array.FindIndex(renderer.bones, b => b.name == "LowerArm" + side);
                    var wrist = Quaternion.Inverse(bind[forearm].inverse.rotation) * bind[hand].inverse.rotation;
                    Require(Quaternion.Angle(renderer.bones[hand].localRotation, wrist) < .1f, "Seated wrist retains its bind rotation: " + model.name);
                    float length = Vector3.Distance(bind[forearm].inverse.GetColumn(3), bind[hand].inverse.GetColumn(3)) * renderer.transform.lossyScale.x;
                    Require(Mathf.Abs(Vector3.Distance(renderer.bones[forearm].position, renderer.bones[hand].position) - length) < .001f, "Seating preserves forearm length");
                }
                pose.SetEditing(false);
            }
            finally { UnityEngine.Object.DestroyImmediate(seat); }
        }
        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
