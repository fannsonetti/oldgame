using Primal.Gameplay;
using UnityEngine;

namespace Primal.Planet
{
    /// <summary>
    /// The game's records on a planet. In play they keep local positions, as on any world, and follow the origin when it moves (see
    /// <see cref="GameplaySession.RecordsMoved"/>). In the file each also keeps its canonical <see cref="Place"/>, written here just before
    /// the file is written and read back into local positions around the start when the planet opens. Whatever keeps its shape around a
    /// record's position (a carcass's limbs, an animal's home) moves with it.
    /// </summary>
    public static class PlanetRecords
    {
        /// <summary>Writes each record's canonical place from its local position.</summary>
        public static void Stamp(SaveData save, World world)
        {
            if (save == null) return;
            if (save.buildings != null) foreach (var r in save.buildings) if (r != null) world.Canonical(r.position, r.rotation.eulerAngles.y, out r.place);
            if (save.food != null) foreach (var r in save.food) if (r != null) world.Canonical(r.position, r.rotation.eulerAngles.y, out r.place);
            if (save.loose != null) foreach (var r in save.loose) if (r != null) world.Canonical(r.at, r.yaw, out r.place);
            if (save.timber != null) foreach (var r in save.timber) if (r != null) world.Canonical(r.at, r.turn.eulerAngles.y, out r.place);
            if (save.animals != null) foreach (var r in save.animals) if (r != null) world.Canonical(r.position, r.heading, out r.place);
            if (save.farm?.soil != null) foreach (var r in save.farm.soil) if (r != null) world.Canonical(FarmWorld.CentreOf(r.x, r.z), 0, out r.place);
            if (save.farm?.crops != null) foreach (var r in save.farm.crops) if (r != null) world.Canonical(new Vector3(r.x, 0, r.z), r.yaw, out r.place);
            save.planet ??= new PlanetState(); save.planet.placed = true;
        }

        /// <summary>Turns saved places back into local positions, each the copy nearest <paramref name="near"/>. Records written before
        /// they carried places are left as they are.</summary>
        public static void Restore(SaveData save, World world, Vector3 near)
        {
            if (save?.planet == null || !save.planet.placed) return;
            if (save.buildings != null) foreach (var r in save.buildings)
            {
                if (r == null) continue; var m = Back(world, r.place, r.position, r.rotation.eulerAngles.y, near);
                r.position = m.to; r.rotation = m.Rotation(r.rotation);
            }
            if (save.food != null) foreach (var r in save.food)
            {
                if (r == null) continue; var m = Back(world, r.place, r.position, r.rotation.eulerAngles.y, near);
                r.position = m.to; r.rotation = m.Rotation(r.rotation);
                if (r.at != null) for (int i = 0; i < r.at.Length; i++) r.at[i] = m.Point(r.at[i]);
                if (r.turns != null) for (int i = 0; i < r.turns.Length; i++) r.turns[i] = m.Rotation(r.turns[i]);
            }
            if (save.loose != null) foreach (var r in save.loose) { if (r == null) continue; var m = Back(world, r.place, r.at, r.yaw, near); r.at = m.to; r.yaw = m.Yaw(r.yaw); }
            if (save.timber != null) foreach (var r in save.timber) { if (r == null) continue; var m = Back(world, r.place, r.at, r.turn.eulerAngles.y, near); r.at = m.to; r.turn = m.Rotation(r.turn); }
            if (save.animals != null) foreach (var r in save.animals)
            {
                if (r == null) continue; var m = Back(world, r.place, r.position, r.heading, near);
                r.home = m.Point(r.home); r.position = m.to; r.heading = m.Yaw(r.heading);
            }
            if (save.farm?.soil != null) foreach (var r in save.farm.soil)
            {
                if (r == null) continue; var cell = FarmWorld.CellOf(Back(world, r.place, FarmWorld.CentreOf(r.x, r.z), 0, near).to); r.x = cell.x; r.z = cell.y;
            }
            if (save.farm?.crops != null) foreach (var r in save.farm.crops)
            {
                if (r == null) continue; var m = Back(world, r.place, new Vector3(r.x, 0, r.z), r.yaw, near);
                r.x = m.to.x; r.z = m.to.z; r.yaw = m.Yaw(r.yaw);
            }
        }

        /// <summary>From where a record was when it was saved to where its place appears now; half-turned when the copy chosen lies so.</summary>
        static Recopied Back(World world, in Place place, Vector3 was, float wasYaw, Vector3 near)
        {
            var to = world.Local(place, near, out float yaw);
            return new Recopied { from = was, to = to, turned = Mathf.Abs(Mathf.DeltaAngle(yaw, wasYaw)) > 90 };
        }
    }
}
