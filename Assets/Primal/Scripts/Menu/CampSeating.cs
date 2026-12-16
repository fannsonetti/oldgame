using UnityEngine;

namespace Primal
{
    /// <summary>What a survivor is doing at their spot in the menu camp.</summary>
    public enum CampActivity { Sit, Sleep, Craft, Chop }

    /// <summary>
    /// Where everyone works, sits and sleeps in the menu camp, fire at the origin, seen from the menu camera (which sits on -Z).
    /// The left of the screen stays clear for the menu; the camp lies centre and right. Seat 0 is the local player, seated near the
    /// camera (the character-selection shots frame it). The others take <see cref="FillOrder"/>: a second survivor works at the
    /// bench, a third sits across the fire, a fourth chops wood, a fifth sleeps in the tent.
    /// The tent is two lean-tos back to back, a bed under each; the front one opens toward the camera.
    /// </summary>
    public static class CampSeating
    {
        public const int Count = 5;
        public const float SeatTop = 0.40f;
        public static readonly int[] FillOrder = { 0, 2, 4, 1, 3 };

        // lean-to: 2.64 x 2.15 m; a lean-to at yaw y opens toward (sin y, cos y). Back to back, their centres sit TentHalfDepth either side of the ridge.
        public const float TentYaw = 160f, TentHalfDepth = 1.0f;
        public static readonly Vector3 TentCenter = new Vector3(1.7f, 0, 4.9f);
        public static Vector3 Open(float yaw) => new Vector3(Mathf.Sin(yaw * Mathf.Deg2Rad), 0, Mathf.Cos(yaw * Mathf.Deg2Rad));
        public static Vector3 FrontLeanTo => TentCenter + Open(TentYaw) * TentHalfDepth;
        public static Vector3 BackLeanTo => TentCenter - Open(TentYaw) * TentHalfDepth;
        public const float FrontBedYaw = TentYaw - 90f, BackBedYaw = TentYaw + 90f; // beds lie along the ridge

        public static readonly Vector3 BenchAt = new Vector3(-0.9f, 0, 3.87f);
        public const float BenchYaw = 125f;
        public static readonly Vector3 ChopTarget = new Vector3(1.6f, 0, 1.0f);

        static Vector3 SleepSpot() => TentCenter + Open(TentYaw) * TentHalfDepth + Quaternion.Euler(0, FrontBedYaw, 0) * Vector3.right * .58f; // beside the front bed's camera-side edge

        static readonly Vector3[] spots =
        {
            new Vector3(-1.70f, 0, 0.45f),   // 0 sit: near left, three-quarter to camera
            SleepSpot(),                     // 1 sleep
            new Vector3(-1.50f, 0, 4.30f),   // 2 craft: at the workbench, behind the fire
            new Vector3( 2.40f, 0, 1.30f),   // 3 chop: right of the fire, at the wood
            new Vector3( 0.60f, 0, 2.30f),   // 4 sit: across the fire
        };
        static readonly CampActivity[] activities = { CampActivity.Sit, CampActivity.Sleep, CampActivity.Craft, CampActivity.Chop, CampActivity.Sit };
        // Seated survivors turn to the fire (with a little slack); workers face their work.
        static readonly float[] yaw = { 0, 0, BenchYaw, 250f, 0 };
        static readonly float[] sitJitter = { 14f, 0, 0, 0, -9f };

        // The scene's seat markers (CampSeatMarker) win over the built-in layout above, so the camp can be rearranged by hand.
        static readonly CampSeatMarker[] marks = new CampSeatMarker[Count];
        static CampSeatMarker Mark(int i)
        {
            if (!marks[i])
                foreach (var m in Object.FindObjectsOfType<CampSeatMarker>()) if (m.slot >= 0 && m.slot < Count) marks[m.slot] = m;
            return marks[i];
        }

        public static CampActivity Activity(int i) { i = Mathf.Clamp(i, 0, Count - 1); var m = Mark(i); return m ? m.activity : activities[i]; }
        public static Vector3 Position(int i) { i = Mathf.Clamp(i, 0, Count - 1); var m = Mark(i); return m ? m.transform.position : spots[i]; }
        public static Quaternion Rotation(int i)
        {
            i = Mathf.Clamp(i, 0, Count - 1);
            var marker = Mark(i);
            if (marker) return Quaternion.Euler(0, marker.transform.eulerAngles.y, 0);
            switch (activities[i])
            {
                case CampActivity.Sit: { var p = spots[i]; return Quaternion.LookRotation(new Vector3(-p.x, 0, -p.z)) * Quaternion.Euler(0, sitJitter[i], 0); }
                case CampActivity.Sleep: return Quaternion.LookRotation(Quaternion.Euler(0, FrontBedYaw, 0) * Vector3.right); // faces away from the bed, then lies back onto it
                default: return Quaternion.Euler(0, yaw[i], 0);
            }
        }
    }
}
