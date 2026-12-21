using System.Collections.Generic;
using System.IO;
using Primal.Gameplay;
using UnityEditor;
using UnityEngine;

namespace Primal.EditorTools
{
    /// <summary>
    /// Writes the placeholder building definitions into Resources/Building. Existing assets are left alone so hand edits
    /// survive; "Rebuild" overwrites them. Grid: 3 m cells, 2.4 m walls, 0.45 m foundations. Parts are listed in the order
    /// they are built; each takes the material it is made of: logs for long members, wood for short ones and decks,
    /// sticks for wattle and rails, thatch for roofs, stone for footings.
    /// </summary>
    public static class PrimalBuildingCatalog
    {
        const string Folder = "Assets/Primal/Resources/Building";
        const float S = 3, H = 2.4f, F = .45f, T = .16f;
        static readonly Color LogTint = new Color(.62f, .48f, .34f), Pole = new Color(.74f, .60f, .42f), Wattle = new Color(.70f, .62f, .44f),
            ThatchTint = new Color(1.0f, .86f, .52f), StoneTint = new Color(.62f, .62f, .60f), Dark = new Color(.42f, .34f, .26f), CordTint = new Color(.70f, .62f, .40f);
        const float PX = 1.37f, Slope = -26.57f; // wall posts: a .25 m log flush with the cell edge; roofs rise 1.5 m over 3 m

        [MenuItem("PRIMAL/Building/Create Missing Definitions")] public static void CreateMissing() => Write(false);
        [MenuItem("PRIMAL/Building/Rebuild All Definitions")] public static void Rebuild() => Write(true);

        /// <summary>Rewrites one definition from the catalog, leaving every other asset (and its hand edits) alone.</summary>
        public static void Rebuild(string id)
        {
            foreach (var d in Researched())
            {
                string path = Folder + "/" + d.id + ".asset"; var existing = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(path);
                if (d.id != id) { Object.DestroyImmediate(d); continue; }
                if (existing) { EditorUtility.CopySerialized(d, existing); Object.DestroyImmediate(d); EditorUtility.SetDirty(existing); } else AssetDatabase.CreateAsset(d, path);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>The engram each piece is learned with, where its definition below does not say.</summary>
        static readonly Dictionary<string, string> Engrams = new Dictionary<string, string>
        {
            ["foundation"] = "timber_framing", ["floor"] = "timber_framing", ["post"] = "timber_framing", ["beam"] = "timber_framing",
            ["stairs"] = "stairs", ["log_steps"] = "stairs", ["wall"] = "wattle_walls", ["half_wall"] = "wattle_walls", ["doorway"] = "doorways", ["door"] = "doorways",
            ["window_frame"] = "windows", ["roof_slope"] = "roofing", ["roof_flat"] = "roofing", ["roof_corner"] = "roofing", ["gable"] = "roofing", ["campfire"] = "campfire", ["bed"] = "bedding", ["lean_to"] = "lean_to",
        };

        static IEnumerable<BuildingDefinition> Researched()
        {
            foreach (var d in Definitions()) { if (Engrams.TryGetValue(d.id, out var engram)) d.research = engram; yield return d; }
        }

        /// <summary>Sets only the engram on existing definitions, leaving the rest of each asset as it is.</summary>
        [MenuItem("PRIMAL/Building/Update Definition Engrams")]
        public static void UpdateEngrams()
        {
            int changed = 0;
            foreach (var d in Researched())
            {
                var existing = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(Folder + "/" + d.id + ".asset");
                if (existing && existing.research != d.research && !string.IsNullOrEmpty(d.research)) { existing.research = d.research; EditorUtility.SetDirty(existing); changed++; }
                Object.DestroyImmediate(d);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Primal] Building engrams updated: " + changed);
        }

        static void Write(bool overwrite)
        {
            Directory.CreateDirectory(Folder);
            int made = 0;
            foreach (var d in Researched())
            {
                string path = Folder + "/" + d.id + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(path);
                if (existing && !overwrite) { Object.DestroyImmediate(d); continue; }
                if (existing) { EditorUtility.CopySerialized(d, existing); Object.DestroyImmediate(d); EditorUtility.SetDirty(existing); }
                else AssetDatabase.CreateAsset(d, path);
                made++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Primal] Building definitions written: " + made);
        }

        // ------------------------------------------------------------------ helpers
        /// <summary>A part that starts a component taking <paramref name="count"/> of <paramref name="item"/>.</summary>
        static BuildPart Box(Vector3 c, Vector3 s, Color col, ItemId item, int count, Vector3 e = default) => new BuildPart { shape = PartShape.Box, center = c, size = s, color = col, item = item, count = count, euler = e };
        /// <summary>A part that belongs to the component before it.</summary>
        static BuildPart Join(Vector3 c, Vector3 s, Color col, Vector3 e = default) => new BuildPart { shape = PartShape.Box, center = c, size = s, color = col, join = true, euler = e };
        static BuildPart Shape(PartShape shape, Vector3 c, Vector3 s, Color col, ItemId item, int count, Vector3 e = default) => new BuildPart { shape = shape, center = c, size = s, color = col, item = item, count = count, euler = e };
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        static BuildSocket Socket(SocketKind kind, SocketKind mates, Vector3 p, Vector3 e, bool anyYaw = false) => new BuildSocket { kind = kind, mates = mates, position = p, euler = e, anyYaw = anyYaw };
        // faces: up / down along x or z, or outward toward a side
        static readonly Vector3 UpX = V(-90, 0, 0), UpZ = V(-90, 90, 0), DownX = V(90, 0, 0), DownZ = V(90, 90, 0);
        static Vector3 Out(float yaw) => V(0, yaw, 0);

        /// <summary>The four edges of a square deck at height y: sideways joins, things standing on it, and its corners.</summary>
        static IEnumerable<BuildSocket> Deck(float top, float bottom, bool sits)
        {
            float h = S / 2;
            yield return Socket(SocketKind.FloorSide, SocketKind.FloorSide, V(0, top, h), Out(0)); yield return Socket(SocketKind.FloorSide, SocketKind.FloorSide, V(0, top, -h), Out(180));
            yield return Socket(SocketKind.FloorSide, SocketKind.FloorSide, V(h, top, 0), Out(90)); yield return Socket(SocketKind.FloorSide, SocketKind.FloorSide, V(-h, top, 0), Out(-90));
            yield return Socket(SocketKind.Edge, SocketKind.Edge, V(0, top, h), UpX); yield return Socket(SocketKind.Edge, SocketKind.Edge, V(0, top, -h), UpX);
            yield return Socket(SocketKind.Edge, SocketKind.Edge, V(h, top, 0), UpZ); yield return Socket(SocketKind.Edge, SocketKind.Edge, V(-h, top, 0), UpZ);
            for (int i = 0; i < 4; i++) yield return Socket(SocketKind.Corner, SocketKind.Corner, V(i % 2 == 0 ? -h : h, top, i < 2 ? -h : h), UpX, true);
            if (!sits) yield break;
            // a raised floor or flat roof rests its edges on wall tops and beams, its corners on posts
            yield return Socket(SocketKind.Edge, SocketKind.Edge, V(0, bottom, h), DownX); yield return Socket(SocketKind.Edge, SocketKind.Edge, V(0, bottom, -h), DownX);
            yield return Socket(SocketKind.Edge, SocketKind.Edge, V(h, bottom, 0), DownZ); yield return Socket(SocketKind.Edge, SocketKind.Edge, V(-h, bottom, 0), DownZ);
            for (int i = 0; i < 4; i++) yield return Socket(SocketKind.Corner, SocketKind.Corner, V(i % 2 == 0 ? -h : h, bottom, i < 2 ? -h : h), DownX, true);
        }

        /// <summary>A wall-like piece stands on an edge and offers its top as one.</summary>
        static BuildSocket[] WallSockets(float height, bool door = false)
        {
            var list = new List<BuildSocket> { Socket(SocketKind.Edge, SocketKind.Edge, V(0, 0, 0), DownX), Socket(SocketKind.Edge, SocketKind.Edge, V(0, height, 0), UpX) };
            if (door) list.Add(Socket(SocketKind.Door, SocketKind.Door, V(0, 0, 0), UpX));
            return list.ToArray();
        }

        /// <summary>The end posts every wall starts with, stopping under the wall plate: .25 m logs for a full wall (a .23 m box, so two walls meeting at a corner overlap less than the 12 cm placement tolerance), short wood for a low one.</summary>
        static List<BuildPart> Posts(float height)
        {
            bool full = height >= 2; float x = full ? PX : S / 2 - .1f, d = full ? .23f : .2f, top = height - Plate(height); var item = full ? ItemId.Log : ItemId.Wood;
            return new List<BuildPart> { Box(V(-x, top / 2, 0), V(d, top, d), LogTint, item, 1), Box(V(x, top / 2, 0), V(d, top, d), LogTint, item, 1) };
        }
        /// <summary>An upright log driven 5 cm below ground, <paramref name="width"/> across. count 0 joins it to the component before.
        /// Any log of 18 cm or more will do: the model shows the stake, whatever log was carried.</summary>
        static BuildPart Stake(float x, float width, float height, int count = 1)
        {
            var p = count > 0 ? Box(V(x, height / 2 - .05f, 0), V(width, height, width), LogTint, ItemId.Log, count) : Join(V(x, height / 2 - .05f, 0), V(width, height, width), LogTint);
            p.minLogDiameter = .18f; return p;
        }
        static float Plate(float height) => height >= 2 ? .22f : .2f;
        /// <summary>The wall plate: the log laid along the top across both posts once the infill is in.</summary>
        static BuildPart TopRail(float height) => Box(V(0, height - Plate(height) / 2, 0), V(S, Plate(height), Plate(height)), LogTint, ItemId.Log, 1);
        /// <summary>Fibre cord lashings: one binding at each point, all one component (the first point starts it).</summary>
        static IEnumerable<BuildPart> Ties(int count, Vector3 size, params Vector3[] at)
        {
            for (int i = 0; i < at.Length; i++) yield return i == 0 ? Box(at[i], size, CordTint, ItemId.Cord, count) : Join(at[i], size, CordTint);
        }
        /// <summary>The wall plate lashed onto both posts, and the cord binding the wattle to the posts below it.</summary>
        static IEnumerable<BuildPart> PlateTies(float height, int count, params Vector3[] more)
        {
            bool full = height >= 2; float x = full ? PX : S / 2 - .1f, y = height - Plate(height) * .7f, by = full ? 1.2f : .7f, bh = full ? 1.1f : .1f;
            foreach (var p in Ties(count, V(.2f, .3f, .2f), V(-x, y, 0), V(x, y, 0))) yield return p; // close round the post: a corner neighbour overlaps less than the 12 cm placement tolerance
            foreach (float s in new[] { -1f, 1f }) yield return Join(V(s * x, by, 0), V(.2f, bh, .2f), CordTint);
            foreach (var at in more) yield return Join(at, V(.28f, .28f, .28f), CordTint);
        }

        static BuildingDefinition Def(string id, string name, string about, BuildCategory category, int order, float health, IEnumerable<BuildPart> parts, IEnumerable<BuildSocket> sockets)
        {
            var d = ScriptableObject.CreateInstance<BuildingDefinition>();
            d.id = id; d.name = id; d.displayName = name; d.description = about; d.category = category; d.order = order;
            d.maxHealth = health; d.parts = new List<BuildPart>(parts).ToArray();
            d.sockets = sockets == null ? new BuildSocket[0] : new List<BuildSocket>(sockets).ToArray();
            // the modelled piece, when Modeling/Places/Camp has exported one (Camp/<id>_PS1, one <id>_c<N> child per component)
            if (File.Exists("Assets/Primal/Resources/Camp/" + id + "_PS1.fbx"))
            {
                d.model = "Camp/" + id + "_PS1";
                bool structural = category == BuildCategory.Foundations || category == BuildCategory.Walls || category == BuildCategory.Frames || category == BuildCategory.Roofs;
                d.modelTexture = structural ? "Camp/building_tex" : "Camp/camp_tex";
            }
            return d;
        }

        // ------------------------------------------------------------------ the catalog
        static IEnumerable<BuildingDefinition> Definitions()
        {
            float h = S / 2, x = h - .1f;

            // foundations and floors: footing, then the sill logs, then split half-logs (puncheons) across them
            var found = Def("foundation", "Log foundation", "Heavy sill logs on two courses of dry stone, decked with split half-logs. Levels uneven ground and carries walls.", BuildCategory.Foundations, 0, 500,
                new[]
                {
                    Box(V(0, -.35f, 0), V(S - .1f, .9f, S - .1f), StoneTint, ItemId.Stone, 6),
                    Box(V(0, .25f, h - .15f), V(S, .3f, .3f), LogTint, ItemId.Log, 1), Box(V(0, .25f, -h + .15f), V(S, .3f, .3f), LogTint, ItemId.Log, 1),
                    Box(V(h - .15f, .25f, 0), V(.3f, .3f, S - .6f), LogTint, ItemId.Log, 1), Box(V(-h + .15f, .25f, 0), V(.3f, .3f, S - .6f), LogTint, ItemId.Log, 1),
                    Box(V(0, F - .06f, 0), V(S, .12f, S), Pole, ItemId.Wood, 8),
                }, Deck(F, 0, false));
            found.maxGap = .8f; found.maxSlope = 35; found.supportCost = .1f; found.allowOnFloors = false; found.shelter = 0; found.insulation = .2f;
            yield return found;

            var floor = Def("floor", "Puncheon floor", "Split half-logs laid flat side up across two edge logs. Joins other floors, rests on walls, beams and posts, or lies on flat ground.", BuildCategory.Foundations, 1, 250,
                new[] { Box(V(0, .1f, h - .1f), V(S, .2f, .2f), LogTint, ItemId.Log, 1), Box(V(0, .1f, -h + .1f), V(S, .2f, .2f), LogTint, ItemId.Log, 1), Box(V(0, .17f, 0), V(S, .06f, S), Pole, ItemId.Wood, 5) },
                Deck(.2f, 0, true));
            floor.maxGap = .2f; floor.maxSlope = 12; floor.supportCost = .35f; floor.shelter = 1; floor.insulation = .2f;
            yield return floor;

            // walls: posts, dense wattle woven between them from the bottom up, the wall plate, then the cord that binds it all
            float top = H - Plate(H);
            var wall = Posts(H);
            wall.Add(Box(V(0, .575f, 0), V(2.49f, 1.15f, T), Wattle, ItemId.Stick, 6)); wall.Add(Box(V(0, (1.15f + top) / 2, 0), V(2.49f, top - 1.15f, T), Wattle, ItemId.Stick, 6));
            wall.Add(TopRail(H)); wall.AddRange(PlateTies(H, 2));
            var full = Def("wall", "Wattle wall", "Log posts and plate with tight-woven wattle between, lashed with cord.", BuildCategory.Walls, 0, 300, wall, WallSockets(H));
            full.supportCost = .15f; full.shelter = 1; full.insulation = .5f; yield return full;

            var half = Posts(1.2f); half.Add(Box(V(0, .5f, 0), V(2.6f, 1.0f, T), Wattle, ItemId.Stick, 5)); half.Add(TopRail(1.2f)); half.AddRange(PlateTies(1.2f, 1));
            var halfWall = Def("half_wall", "Half wall", "Waist-high wattle under a lashed rail. A railing, a pen, or the base of a taller wall.", BuildCategory.Walls, 1, 200, half, WallSockets(1.2f));
            halfWall.supportCost = .15f; halfWall.shelter = .5f; halfWall.insulation = .3f; yield return halfWall;

            var door = Posts(H);
            door.Add(Box(V(-.6f, top / 2, 0), V(.2f, top, .2f), LogTint, ItemId.Log, 1)); door.Add(Box(V(.6f, top / 2, 0), V(.2f, top, .2f), LogTint, ItemId.Log, 1));
            door.Add(Box(V(-.97f, top / 2, 0), V(.54f, top, T), Wattle, ItemId.Stick, 3)); door.Add(Box(V(.97f, top / 2, 0), V(.54f, top, T), Wattle, ItemId.Stick, 3));
            door.Add(Box(V(0, 2.075f, .02f), V(1.56f, .17f, .17f), LogTint, ItemId.Wood, 1)); door.Add(TopRail(H));
            door.AddRange(PlateTies(H, 3, V(-.6f, 2.075f, .02f), V(.6f, 2.075f, .02f), V(-.6f, 2.2f, 0), V(.6f, 2.2f, 0)));
            var doorway = Def("doorway", "Doorway", "A wall with a 1 m opening between log jambs under a lashed lintel. Hang a door in it.", BuildCategory.Walls, 2, 300, door, WallSockets(H, true));
            doorway.supportCost = .15f; doorway.shelter = .8f; doorway.insulation = .4f; yield return doorway;

            var window = Posts(H);
            window.Add(Box(V(0, .495f, 0), V(2.49f, .99f, T), Wattle, ItemId.Stick, 4)); window.Add(Box(V(0, 1.05f, .02f), V(1.56f, .12f, .12f), LogTint, ItemId.Wood, 1));
            window.Add(Box(V(-.8725f, (.99f + top) / 2, 0), V(.745f, top - .99f, T), Wattle, ItemId.Stick, 2)); window.Add(Box(V(.8725f, (.99f + top) / 2, 0), V(.745f, top - .99f, T), Wattle, ItemId.Stick, 2));
            window.Add(Box(V(0, 1.86f, .02f), V(1.56f, .12f, .12f), LogTint, ItemId.Wood, 1)); window.Add(Box(V(0, (1.92f + top) / 2, 0), V(1.0f, top - 1.92f, T), Wattle, ItemId.Stick, 1));
            window.Add(TopRail(H)); window.AddRange(PlateTies(H, 2, V(-.53f, 1.05f, .02f), V(.53f, 1.05f, .02f), V(-.53f, 1.86f, .02f), V(.53f, 1.86f, .02f)));
            var windowFrame = Def("window_frame", "Window frame", "A wall with an opening at chest height, framed by a lashed sill and lintel, for light and smoke.", BuildCategory.Walls, 3, 280, window, WallSockets(H));
            windowFrame.supportCost = .15f; windowFrame.shelter = .8f; windowFrame.insulation = .4f; yield return windowFrame;

            var leaf = Def("door", "Door", "Split poles on two ledges and a brace, lashed with cord and hung on rope loops. Hangs in a doorway; press Interact to open it.", BuildCategory.Walls, 4, 150,
                new[] { Box(V(0, .975f, 0), V(.95f, 1.95f, .11f), Wattle, ItemId.Stick, 8), Box(V(0, .975f, .085f), V(.9f, 1.25f, .07f), LogTint, ItemId.Stick, 3), Box(V(-.36f, .4f, .065f), V(.14f, .14f, .12f), CordTint, ItemId.Cord, 2), Join(V(.36f, .4f, .065f), V(.14f, .14f, .12f), CordTint),
                        Join(V(-.36f, 1.55f, .065f), V(.14f, .14f, .12f), CordTint), Join(V(.36f, 1.55f, .065f), V(.14f, .14f, .12f), CordTint), Join(V(-.42f, 1.0f, .02f), V(.2f, 1.25f, .2f), CordTint) },
                new[] { Socket(SocketKind.Door, SocketKind.Door, V(0, 0, 0), DownX) });
            leaf.requireSnap = true; leaf.groundContact = false; leaf.supportCost = .1f; leaf.openable = true; leaf.hinge = V(-.475f, 0, 0); leaf.shelter = .8f; leaf.insulation = .3f;
            yield return leaf;

            // framing
            var post = Def("post", "Support post", "A heavy upright log. Stands on corners, the ground, or another post; carries beams and floors.", BuildCategory.Frames, 0, 200,
                new[] { Box(V(0, H / 2, 0), V(.24f, H, .24f), LogTint, ItemId.Log, 1) },
                new[] { Socket(SocketKind.Corner, SocketKind.Corner, V(0, 0, 0), DownX, true), Socket(SocketKind.Corner, SocketKind.Corner, V(0, H, 0), UpX, true) });
            post.supportCost = .1f; post.maxGap = .3f; yield return post;

            var beamParts = new List<BuildPart> { Box(V(0, .11f, 0), V(S, .22f, .22f), LogTint, ItemId.Log, 1) }; beamParts.AddRange(Ties(1, V(.18f, .28f, .28f), V(-1.38f, .11f, 0), V(1.38f, .11f, 0)));
            var beam = Def("beam", "Support beam", "A horizontal log spanning a cell between posts or along a wall top, lashed at both ends.", BuildCategory.Frames, 1, 200, beamParts,
                new[] { Socket(SocketKind.Edge, SocketKind.Edge, V(0, 0, 0), DownX), Socket(SocketKind.Edge, SocketKind.Edge, V(0, .22f, 0), UpX),
                        Socket(SocketKind.Corner, SocketKind.Corner, V(-h, 0, 0), DownX, true), Socket(SocketKind.Corner, SocketKind.Corner, V(h, 0, 0), DownX, true) });
            beam.groundContact = false; beam.supportCost = .3f; yield return beam;

            // roofs: rafters, battens across them, the lashings, then thick thatch laid in courses
            Vector3 rafter = V(.16f, .16f, 3.63f), tilt = V(Slope, 0, 0);
            var slope = Def("roof_slope", "Sloped roof", "Coursed thatch on lashed battens and three rafters, rising 1.5 m over a cell. Its low edge sits on a wall or beam.", BuildCategory.Roofs, 0, 200,
                new[] { Box(V(-1.38f, .7575f, 1.375f), rafter, LogTint, ItemId.Wood, 2, tilt), Box(V(1.38f, .7575f, 1.375f), rafter, LogTint, ItemId.Wood, 2, tilt), Box(V(0, .7575f, 1.375f), rafter, LogTint, ItemId.Wood, 2, tilt),
                        Box(V(0, .865f, 1.35f), V(S - .04f, .06f, 2.68f), Pole, ItemId.Stick, 5, tilt), Box(V(0, .86f, 1.35f), V(S - .1f, .05f, 2.68f), CordTint, ItemId.Cord, 2, tilt),
                        Shape(PartShape.Ramp, V(0, .75f, h), V(S - .02f, 1.5f, S), ThatchTint, ItemId.Thatch, 12) },
                new[] { Socket(SocketKind.Edge, SocketKind.Edge, V(0, 0, 0), DownX), Socket(SocketKind.Edge, SocketKind.Edge, V(0, 0, S), DownX),
                        Socket(SocketKind.RoofSide, SocketKind.RoofSide, V(h, .75f, h), Out(90)), Socket(SocketKind.RoofSide, SocketKind.RoofSide, V(-h, .75f, h), Out(-90)) });
            slope.groundContact = false; slope.allowTerrain = false; slope.allowOnFloors = false; slope.supportCost = .25f; slope.shelter = 1; slope.insulation = .6f; yield return slope;

            var flat = Def("roof_flat", "Flat roof", "Packed thatch on a deck of poles, held down by sways lashed through to the deck. Joins other flat roofs and rests on walls, beams and posts.", BuildCategory.Roofs, 1, 200,
                new[] { Box(V(0, .07f, 0), V(S, .14f, S), Pole, ItemId.Wood, 5), Box(V(0, .22f, 0), V(S, .16f, S), ThatchTint, ItemId.Thatch, 10),
                        Box(V(0, .32f, 0), V(1.56f, .06f, 2.6f), Pole, ItemId.Stick, 2), Box(V(0, .32f, 0), V(1.6f, .09f, 2.3f), CordTint, ItemId.Cord, 2) },
                Deck(.28f, 0, true));
            flat.groundContact = false; flat.allowTerrain = false; flat.supportCost = .3f; flat.shelter = 1; flat.insulation = .5f; yield return flat;

            // the hip runs from the front-left corner up to the apex over (+h, +h); its rafters and battens are mirrored across it. The hip box stops short
            // of the apex, so four corners meeting there overlap less than the 12 cm placement tolerance
            var hipTilt = V(-19.46f, 45, 0); var leftTilt = V(Slope, 90, 0);
            var corner = Def("roof_corner", "Roof corner", "A hipped corner: two coursed slopes meeting over a corner cell under a straw hip roll.", BuildCategory.Roofs, 2, 200,
                new[] { Box(V(-.125f, .7275f, -.125f), V(.18f, .18f, 4.8f), LogTint, ItemId.Wood, 2, hipTilt),
                        Box(V(1.38f, .7575f, -.125f), rafter, LogTint, ItemId.Wood, 2, tilt), Join(V(0, .3625f, -.915f), V(.16f, .16f, 1.87f), LogTint, tilt),
                        Box(V(-.125f, .7575f, 1.38f), rafter, LogTint, ItemId.Wood, 2, leftTilt), Join(V(-.915f, .3625f, 0), V(.16f, .16f, 1.87f), LogTint, leftTilt),
                        Box(V(.5f, .79f, -.3f), V(1.9f, .06f, 2.7f), Pole, ItemId.Stick, 5, tilt), Join(V(-.3f, .79f, .5f), V(1.9f, .06f, 2.7f), Pole, leftTilt),
                        Box(V(.7f, .8f, -.3f), V(1.6f, .06f, 2.4f), CordTint, ItemId.Cord, 2, tilt), Join(V(-.3f, .8f, .7f), V(1.6f, .06f, 2.4f), CordTint, leftTilt),
                        Shape(PartShape.Corner, V(0, .75f, 0), V(S, 1.5f, S), ThatchTint, ItemId.Thatch, 12) },
                new[] { Socket(SocketKind.Edge, SocketKind.Edge, V(0, 0, -h), DownX), Socket(SocketKind.Edge, SocketKind.Edge, V(-h, 0, 0), DownZ) });
            corner.groundContact = false; corner.allowTerrain = false; corner.allowOnFloors = false; corner.supportCost = .25f; corner.shelter = 1; corner.insulation = .6f; yield return corner;

            // the triangle beside a sloped roof: rises toward +x with the roof, R turns it round for the opposite slope
            var gable = Def("gable", "Gable", "A wattle triangle that closes the open side under a sloped roof. Stands on the side wall's top; turn it so its tall end meets the ridge.", BuildCategory.Roofs, 3, 200,
                new[] { Box(V(PX, .82f, 0), V(.22f, 1.64f, .22f), LogTint, ItemId.Log, 1), Shape(PartShape.Ramp, V(0, .85f, 0), V(T, 1.7f, S), Wattle, ItemId.Stick, 4, V(0, 90, 0)),
                        Box(V(PX, 1.56f, 0), V(.2f, .2f, .2f), CordTint, ItemId.Cord, 1), Join(V(PX, .6f, 0), V(.2f, .1f, .2f), CordTint) },
                new[] { Socket(SocketKind.Edge, SocketKind.Edge, V(0, 0, 0), DownX) });
            gable.requireSnap = true; gable.groundContact = false; gable.allowTerrain = false; gable.allowOnFloors = false; gable.supportCost = .15f; gable.shelter = 1; gable.insulation = .5f; yield return gable;

            // access: steps are laid in pairs, bottom first
            var steps = new List<BuildPart>(); const int count = 10; const float rise = H / count, run = .28f;
            for (int i = 0; i < count; i++)
            {
                var c = V(0, rise * (i + 1) / 2, run * (i + .5f)); var s = V(1.4f, rise * (i + 1), run); var tint = i % 2 == 0 ? LogTint : Pole;
                steps.Add(i % 2 == 0 ? Box(c, s, tint, ItemId.Wood, 2) : Join(c, s, tint));
            }
            var stairs = Def("stairs", "Stairs", "A stacked-log stair rising 2.4 m: from the ground or a floor to a floor above.", BuildCategory.Access, 0, 250, steps,
                new[] { Socket(SocketKind.FloorSide, SocketKind.FloorSide, V(0, H, run * count), Out(0)), Socket(SocketKind.Edge, SocketKind.Edge, V(0, 0, 0), DownX) });
            stairs.supportCost = .2f; stairs.maxGap = .3f; stairs.model = "Camp/stairs_PS1"; stairs.modelTexture = "Camp/camp_tex"; yield return stairs;

            var stepUp = Def("log_steps", "Log steps", "Two steps up onto a foundation.", BuildCategory.Access, 1, 150,
                new[] { Box(V(0, .1125f, .2f), V(1.4f, .225f, .4f), LogTint, ItemId.Wood, 1), Box(V(0, .225f, .6f), V(1.4f, .45f, .4f), Pole, ItemId.Wood, 2) },
                new[] { Socket(SocketKind.FloorSide, SocketKind.FloorSide, V(0, F, .8f), Out(0)) });
            stepUp.supportCost = .1f; stepUp.maxGap = .3f; stepUp.model = "Camp/log_steps_PS1"; stepUp.modelTexture = "Camp/camp_tex"; yield return stepUp;

            // fencing
            var fenceParts = new List<BuildPart> { Box(V(-1.43f, .6f, 0), V(.13f, 1.3f, .14f), LogTint, ItemId.Wood, 1), Box(V(1.43f, .6f, 0), V(.13f, 1.3f, .14f), LogTint, ItemId.Wood, 1),
                Box(V(0, .4f, .06f), V(S, .1f, .1f), Pole, ItemId.Stick, 2), Box(V(0, .91f, .06f), V(S, .1f, .1f), Pole, ItemId.Stick, 2) };
            var ends = new[] { Socket(SocketKind.Edge, SocketKind.Edge, V(0, 0, 0), DownX), Socket(SocketKind.FenceEnd, SocketKind.FenceEnd, V(h, 0, 0), Out(90)), Socket(SocketKind.FenceEnd, SocketKind.FenceEnd, V(-h, 0, 0), Out(-90)) };
            var fence = Def("fence", "Fence", "Two rails between posts. Ends join other fences and gates.", BuildCategory.Fencing, 0, 120, fenceParts, ends);
            fence.maxGap = .35f; fence.maxSlope = 35; fence.model = "Camp/fence_PS1"; fence.modelTexture = "Camp/camp_tex"; yield return fence;

            var gate = Def("gate", "Gate", "A fence-length gate that swings open with Interact.", BuildCategory.Fencing, 1, 120,
                new[] { fenceParts[0], fenceParts[1],
                        Box(V(0, .3f, .06f), V(2.84f, .06f, .06f), Pole, ItemId.Stick, 6), Join(V(0, .7f, .06f), V(2.84f, .06f, .06f), Pole), Join(V(0, 1.05f, .06f), V(2.84f, .06f, .06f), Pole),
                        Join(V(0, .68f, .1f), V(2.6f, .76f, .05f), Pole) }, ends);
            gate.maxGap = .35f; gate.maxSlope = 35; gate.openable = true; gate.hinge = V(-1.43f, 0, 0); gate.model = "Camp/gate_PS1"; gate.modelTexture = "Camp/camp_tex"; yield return gate;

            // palisade: eight sharpened logs driven in across the fence span (end logs shared like fence posts), two rails lashed inside
            const float pitch = 2.86f / 7;
            var pal = new List<BuildPart> { Stake(-1.43f, .32f, 2.6f), Stake(1.43f, .32f, 2.6f) };
            for (int i = 1; i < 7; i++) pal.Add(Stake(-1.43f + pitch * i, .32f, 2.5f));
            pal.Add(Box(V(0, .59f, .235f), V(2.86f, .12f, .1f), Pole, ItemId.Wood, 2)); pal.Add(Box(V(0, 1.86f, .235f), V(2.86f, .12f, .1f), Pole, ItemId.Wood, 2));
            pal.Add(Box(V(0, .59f, .235f), V(2.86f, .14f, .12f), Pole, ItemId.Cord, 2));
            var palisade = Def("palisade", "Palisade", "A wall of sharpened logs driven into the ground. Taller and far stronger than a fence; joins fences and gates.", BuildCategory.Fencing, 2, 600, pal, ends);
            palisade.maxGap = .35f; palisade.maxSlope = 35; palisade.research = "palisade"; yield return palisade;

            var palLeaf = new List<BuildPart> { Stake(-1.43f, .35f, 2.8f), Stake(1.43f, .35f, 2.8f) };
            for (int i = 1; i < 7; i++) { var log = Stake(-1.43f + pitch * i, .29f, 2.3f, i == 1 ? 6 : 0); log.center.y = 1.2f; palLeaf.Add(log); }
            palLeaf.Add(Box(V(0, 1.1f, .2f), V(2.24f, 1.4f, .1f), Pole, ItemId.Wood, 3)); palLeaf.Add(Box(V(0, .45f, .2f), V(2.24f, .12f, .12f), Pole, ItemId.Cord, 2));
            var palGate = Def("palisade_gate", "Palisade gate", "A braced leaf of sharpened logs between two tall gate posts. Swings open with Interact.", BuildCategory.Fencing, 3, 450, palLeaf, ends);
            palGate.maxGap = .35f; palGate.maxSlope = 35; palGate.openable = true; palGate.hinge = V(-1.43f, 0, 0); palGate.research = "palisade"; yield return palGate;

            // camp structures: predefined pieces through the same system
            // the fire ring and starter fuel are separate from either spit
            var fireParts = new List<BuildPart>();
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2 / 9; var c = V(Mathf.Cos(a) * .33f, .08f, Mathf.Sin(a) * .33f); var e = V(0, -a * Mathf.Rad2Deg, 0);
                fireParts.Add(i == 0 ? Box(c, V(.2f, .16f, .2f), StoneTint, ItemId.Stone, 6, e) : Join(c, V(.2f, .16f, .2f), StoneTint, e));
            }
            fireParts.Add(Box(V(0, .09f, 0), V(.4f, .13f, .28f), LogTint, ItemId.Wood, 2));
            var fire = Def("campfire", "Campfire", "A ring of stones and firewood. Light it for warmth or build a spit over it for cooking.", BuildCategory.Camp, 0, 100, fireParts,
                new[] { new BuildSocket { kind = SocketKind.Campfire, anyYaw = true } });
            fire.alignToSurface = true; fire.maxSlope = 20; fire.allowOnFloors = false; fire.maxGap = .15f;
            fire.model = "Camp/Campfire_PS1"; fire.modelTexture = "Camp/camp_tex"; fire.fuelled = true; yield return fire;

            for (int tier = 1; tier <= 2; tier++)
            {
                // tier 2: 2.40 m between the supports' inner faces; the longest wolf (whole, unskinned) is 2.246 m
                float supportX = tier == 1 ? .58f : 1.27f, y = tier == 1 ? .71f : .97f, supportWidth = tier == 1 ? .09f : .14f;
                yield return Def("cooking_spit_" + tier, "Cooking spit (Tier " + tier + ")",
                    tier == 1 ? "A short spit for small carcasses and cuts of meat." : "A wide spit with room for a whole wolf.",
                    BuildCategory.Camp, 8 + tier, 100,
                    new[] { Box(V(-supportX, y * .5f, 0), V(supportWidth, y, supportWidth), LogTint, ItemId.Stick, 2),
                            Join(V(supportX, y * .5f, 0), V(supportWidth, y, supportWidth), LogTint),
                            Box(V(0, y, 0), V(supportX * 2 + .3f, supportWidth * .65f, supportWidth * .65f), Pole, ItemId.Stick, 2) },
                    new[] { new BuildSocket { kind = SocketKind.CookingSpit, mates = SocketKind.Campfire, anyYaw = true } });
            }

            var lean = Def("lean_to", "Lean-to shelter", "Thatch on a pole frame against the wind and rain. Lay a bed under it.", BuildCategory.Camp, 1, 150,
                new[] { Box(V(-1.1f, .76f, 1f), V(.13f, 1.57f, .15f), LogTint, ItemId.Wood, 1), Box(V(1.1f, .76f, 1f), V(.13f, 1.57f, .15f), LogTint, ItemId.Wood, 1), Box(V(0, 1.6f, 1f), V(2.6f, .13f, .13f), LogTint, ItemId.Log, 1),
                        Join(V(0, .8f, 0), V(2.4f, .08f, 2.56f), LogTint, V(-38.7f, 0, 0)), Box(V(0, .95f, -.03f), V(2.64f, .14f, 2.7f), ThatchTint, ItemId.Thatch, 10, V(-42.4f, 0, 0)) }, null);
            lean.maxSlope = 20; lean.maxGap = .3f; lean.shelter = .6f; lean.insulation = .3f; lean.model = "Camp/lean_to_PS1"; lean.modelTexture = "Camp/camp_tex"; yield return lean;

            var bed = Def("bed", "Straw bed", "A pole frame heaped with dry grass. A dry place to sleep the night.", BuildCategory.Camp, 2, 100,
                new[] { Box(V(0, .11f, 0), V(1.04f, .2f, 2.0f), LogTint, ItemId.Stick, 4), Box(V(0, .29f, 0), V(1.0f, .16f, 1.88f), ThatchTint, ItemId.Thatch, 8) }, null);
            bed.maxSlope = 15; bed.maxGap = .2f; bed.insulation = .4f; bed.sleepQuality = .85f; bed.model = "Camp/bed_PS1"; bed.modelTexture = "Camp/camp_tex"; yield return bed;

            // the drying rack (Modeling/Places/Camp, drying_rack_c0..c3): crossed posts at each end, the ridge pole in their forks, the bars and
            // foot rail that brace them, then the hooks. The hooks stay last and under 2 m: a longer last component takes another
            // blow, and racks finished in older saves would come back loose. Hook positions are in DryingRack.
            BuildPart Rod(Vector3 from, Vector3 to, float girth, Color col, int sticks = 0)
            {
                var e = Quaternion.FromToRotation(Vector3.up, to - from).eulerAngles; var size = V(girth, (to - from).magnitude, girth);
                return sticks > 0 ? Box((from + to) / 2, size, col, ItemId.Stick, sticks, e) : Join((from + to) / 2, size, col, e);
            }
            var rackParts = new List<BuildPart>();
            for (int i = 0; i < 4; i++)
            {
                float end = i % 2 == 0 ? -1 : 1, front = i < 2 ? -1 : 1;
                var leg = Rod(V(end * 1.38f, -.05f, front * .5f), V(end * (front < 0 ? 1.172f : 1.302f), 2.03f, front * -.15f), .09f, LogTint);
                if (i == 0) { leg.join = false; leg.item = ItemId.Wood; leg.count = 4; }
                rackParts.Add(leg);
            }
            rackParts.Add(Rod(V(-1.5f, 1.835f, 0), V(1.48f, 1.835f, 0), .085f, Pole, 3));
            rackParts.Add(Rod(V(-1.53f, .358f, 0), V(1.52f, .358f, 0), .06f, Pole, 3));
            foreach (float end in new[] { -1f, 1f })
            {
                rackParts.Add(Rod(V(end * 1.418f, .3f, -.53f), V(end * 1.44f, .3f, .55f), .058f, Pole));
                rackParts.Add(Rod(V(end * 1.34f, .98f, -.29f), V(end * 1.42f, .98f, .31f), .05f, Pole));
            }
            for (int i = -1; i <= 1; i++)
                rackParts.Add(i < 0 ? Box(V(i * .74f, 1.71f, 0), V(.1f, .17f, .04f), Pole, ItemId.Stick, 3) : Join(V(i * .74f, 1.71f, 0), V(.1f, .17f, .04f), Pole));
            var drying = Def("drying_rack", "Drying rack", "Hang fresh meat and pelts on its three hooks to air-dry.", BuildCategory.Camp, 3, 120, rackParts, null);
            drying.maxSlope = 15; drying.maxGap = .2f; drying.research = "hide_curing"; yield return drying;

            // the shelved frame (Modeling/Places/Camp, storage_rack_c0..c3): four leaning posts, then a shelf each. Shelves and clearances
            // for what lies on them are the asset's `bay`.
            float postLean = Mathf.Atan2(.1f, 1.62f) * Mathf.Rad2Deg;
            var shelfParts = new List<BuildPart>();
            for (int i = 0; i < 4; i++)
            {
                float postX = i % 2 == 0 ? -.7f : .7f, front = i < 2 ? -1 : 1;
                var at = V(postX, .785f, front * .25f); var girth = V(.096f, 1.673f, .096f); var tiltIn = V(-front * postLean, 0, 0);
                shelfParts.Add(i == 0 ? Box(at, girth, LogTint, ItemId.Wood, 4, tiltIn) : Join(at, girth, LogTint, tiltIn));
            }
            foreach (float shelfTop in new[] { .363f, .863f, 1.363f }) shelfParts.Add(Box(V(0, shelfTop - .0465f, 0), V(1.56f, .093f, .622f), Pole, ItemId.Stick, 4));
            var rack = Def("storage_rack", "Storage rack", "Lay logs and carcasses on its shelves, as many as will fit.", BuildCategory.Camp, 11, 150, shelfParts, null);
            rack.maxSlope = 15; rack.maxGap = .2f; rack.research = "storage_rack"; yield return rack;

            // the log holder (Modeling/Places/Camp, log_holder_c0..c5): two sleepers, four bearers across them, a row of stakes driven in
            // along each side, a rail lashed outside each row, the lashings. Logs lie along x on the bearers (LogHolder, `bay`).
            var holderParts = new List<BuildPart> { Box(V(0, .075f, -.66f), V(1.84f, .15f, .17f), LogTint, ItemId.Log, 1), Box(V(0, .075f, .66f), V(1.84f, .15f, .17f), LogTint, ItemId.Log, 1) };
            float[] stakeX = { -.72f, -.2f, .2f, .72f };
            foreach (float hx in stakeX) holderParts.Add(hx == stakeX[0] ? Box(V(hx, .205f, 0), V(.12f, .115f, 1.47f), LogTint, ItemId.Wood, 4) : Join(V(hx, .205f, 0), V(.12f, .115f, 1.47f), LogTint));
            for (int i = 0; i < 8; i++) { var c = V(stakeX[i % 4], .73f, i < 4 ? -.79f : .79f); holderParts.Add(i == 0 ? Box(c, V(.1f, 1.46f, .1f), LogTint, ItemId.Wood, 4) : Join(c, V(.1f, 1.46f, .1f), LogTint)); }
            holderParts.Add(Box(V(0, 1.18f, -.877f), V(1.78f, .08f, .08f), Pole, ItemId.Stick, 4)); holderParts.Add(Join(V(0, 1.18f, .877f), V(1.78f, .08f, .08f), Pole));
            for (int i = 0; i < 8; i++) { var c = V(stakeX[i % 4], .1f, i < 4 ? -.74f : .74f); holderParts.Add(i == 0 ? Box(c, V(.16f, .18f, .2f), CordTint, ItemId.Cord, 4) : Join(c, V(.16f, .18f, .2f), CordTint)); }
            var holder = Def("log_holder", "Log holder", "Bearers between two rows of lashed stakes. Stacks felled logs of any length and thickness, far more than a rack holds.", BuildCategory.Camp, 12, 250, holderParts, null);
            holder.bay = new StorageBay { shelves = new[] { .262f }, topClear = 1.15f, shelfHalfDepth = .735f, maxLength = 2.05f };
            holder.maxSlope = 10; holder.maxGap = .2f; holder.research = "log_holder"; yield return holder;

            var benchParts = new List<BuildPart>();
            for (int i = 0; i < 4; i++) { var c = V(i % 2 == 0 ? -.6f : .6f, .37f, i < 2 ? -.3f : .3f); benchParts.Add(i == 0 ? Box(c, V(.13f, .75f, .14f), LogTint, ItemId.Wood, 2) : Join(c, V(.13f, .75f, .14f), LogTint)); }
            benchParts.Add(Box(V(0, .79f, 0), V(1.42f, .13f, .8f), Pole, ItemId.Wood, 3)); benchParts.Add(Box(V(.3f, .92f, 0), V(.45f, .13f, .4f), StoneTint, ItemId.Stone, 3));
            var bench = Def("crafting_station", "Smithy", "A work surface with an anvil stone for knapping flint, shaping tools and dressing hides.", BuildCategory.Camp, 4, 150, benchParts, null);
            bench.maxSlope = 15; bench.maxGap = .2f; bench.model = "Camp/crafting_station_PS1"; bench.modelTexture = "Camp/camp_tex"; yield return bench;

            // the primitive workbench: a flat stone on a plank across four sticks, the Smithy's lesser forerunner
            var roughParts = new List<BuildPart>();
            for (int i = 0; i < 4; i++) { var c = V(i % 2 == 0 ? -.45f : .45f, .36f, i < 2 ? -.22f : .22f); roughParts.Add(i == 0 ? Box(c, V(.1f, .72f, .1f), Pole, ItemId.Stick, 4) : Join(c, V(.1f, .72f, .1f), Pole)); }
            roughParts.Add(Box(V(0, .76f, 0), V(1.08f, .09f, .6f), LogTint, ItemId.Wood, 2)); roughParts.Add(Box(V(0, .85f, 0), V(.55f, .09f, .4f), StoneTint, ItemId.Stone, 2));
            var rough = Def("primitive_workbench", "Primitive workbench", "A flat stone on a rough plank. Enough to knap and bind the first hafted tools.", BuildCategory.Camp, 4, 90, roughParts, null);
            rough.maxSlope = 15; rough.maxGap = .2f; rough.research = "primitive_workbench"; yield return rough;

            // an A-frame at each end under a crossbar; the corded bars and hooks the carcass hangs from go in last
            var frameParts = new List<BuildPart>();
            foreach (float fx in new[] { -.85f, .85f })
            {
                frameParts.Add(Box(V(fx, 1.31f, -.27f), V(.09f, 2.72f, .09f), LogTint, ItemId.Wood, 3, V(12.5f, 0, 0)));
                frameParts.Add(Join(V(fx, 1.31f, .27f), V(.09f, 2.72f, .09f), LogTint, V(-12.5f, 0, 0)));
            }
            frameParts.Add(Box(V(0, 2.6f, 0), V(2.1f, .13f, .1f), LogTint, ItemId.Log, 1));
            frameParts.Add(Box(V(0, 2.05f, 0), V(.48f, .04f, .04f), Pole, ItemId.Cord, 2));
            var frame = Def("skinning_frame", "Skinning frame", "Hang a carcass from it by the hocks, then skin it with a knife or hand axe. Birds are plucked by hand.", BuildCategory.Camp, 5, 150, frameParts, null);
            frame.maxSlope = 15; frame.maxGap = .2f; frame.model = "Camp/skinning_frame_PS1"; frame.modelTexture = "Items/items_tex"; yield return frame;

            var tableParts = new List<BuildPart>();
            foreach (float tx in new[] { -.9f, .9f })
            {
                tableParts.Add(Box(V(tx, .36f, -.28f), V(.11f, .73f, .12f), LogTint, ItemId.Wood, 2));
                tableParts.Add(Join(V(tx, .36f, .28f), V(.11f, .73f, .12f), LogTint));
            }
            tableParts.Add(Box(V(0, .22f, 0), V(1.8f, .06f, .07f), Pole, ItemId.Stick, 2));
            tableParts.Add(Box(V(0, .76f, 0), V(2.1f, .06f, .73f), Pole, ItemId.Wood, 4));
            var table = Def("butchering_table", "Butchering table", "A heavy board for cutting carcasses into joints and joints into portions.", BuildCategory.Camp, 6, 180, tableParts, null);
            table.maxSlope = 10; table.maxGap = .15f; table.model = "Camp/butchering_table_PS1"; table.modelTexture = "Items/items_tex"; yield return table;

            // storage chest (Modeling/Places/Camp/storage_chest.py): corner posts, the plank body, the lashings, then the lid, which
            // swings about its back edge (hinge) when someone opens the chest; the front faces the builder (-z)
            var chestParts = new List<BuildPart>();
            for (int i = 0; i < 4; i++) { var c = V(i % 2 == 0 ? -.47f : .47f, .25f, i < 2 ? -.27f : .27f); chestParts.Add(i == 0 ? Box(c, V(.1f, .5f, .1f), LogTint, ItemId.Wood, 2) : Join(c, V(.1f, .5f, .1f), LogTint)); }
            chestParts.Add(Box(V(0, .28f, 0), V(.94f, .44f, .54f), Pole, ItemId.Wood, 4));
            for (int i = 0; i < 4; i++) { var c = V(i % 2 == 0 ? -.47f : .47f, .28f, i < 2 ? -.27f : .27f); chestParts.Add(i == 0 ? Box(c, V(.12f, .34f, .12f), CordTint, ItemId.Cord, 2) : Join(c, V(.12f, .34f, .12f), CordTint)); }
            chestParts.Add(Box(V(0, .535f, 0), V(1.06f, .07f, .66f), Pole, ItemId.Wood, 2));
            var chest = Def("storage_chest", "Storage chest", "Split boards lashed between four posts under a hinged lid. Holds fifteen stacks of anything you carry.", BuildCategory.Camp, 7, 150, chestParts, null);
            chest.maxSlope = 15; chest.maxGap = .2f; chest.hinge = V(0, .5f, .33f); chest.research = "storage_chest";
            chest.model = "Camp/storage_chest_PS1"; chest.modelTexture = "Camp/camp_tex"; yield return chest;
        }
    }
}
