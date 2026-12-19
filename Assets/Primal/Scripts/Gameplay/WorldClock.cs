using System;
using UnityEngine;

namespace Primal.Gameplay
{
    [Serializable]
    public sealed class WorldClock
    {
        public const float Afternoon = 142f / 360f;
        [Min(1)] public float dayMinutes = 16, nightMinutes = 8;
        [Range(1, 120)] public float maximumSleepSpeed = 24;
        // Dawn is 0, dusk is .5. The two halves can take different amounts of real time.
        public double Phase { get; private set; } = Afternoon;
        public int Day { get; private set; }
        internal float Rotation, LunarRotation;
        /// <summary>The planet's tide in percent (WorldSettings.tide); the host's is everyone's.</summary>
        internal int Tide = 100;
        internal double? SolarPhase;
        internal bool OnMoon;
        public double LocalPhase => SolarPhase ?? Phase;

        internal void SetLocalHour(float hour)
        {
            if (!SolarPhase.HasValue) { SetPhase((hour-6)/24.0); return; }
            double target = (hour+18.0)%24/24;
            float yaw = (float)((SolarPhase.Value-target)*360);
            if (OnMoon) LunarRotation = Mathf.DeltaAngle(0,LunarRotation+yaw);
            else Rotation = Mathf.DeltaAngle(0,Rotation+yaw);
            SolarPhase = target;
        }

        public bool IsNight => Phase >= .5;
        public float Speed { get; private set; } = 1;
        public float Delta { get; private set; }
        public double Elapsed { get; private set; }
        public long GrowthTicks => growthEpoch + (long)(Elapsed * TimeSpan.TicksPerSecond);
        // Persist the offset so existing UTC berry deadlines still age between sessions.
        public long ExtraGrowthTicks => GrowthTicks - DateTime.UtcNow.Ticks;
        long growthEpoch;
        float daySeconds, nightSeconds;

        public void Begin(SaveData save)
        {
            daySeconds = Mathf.Max(1, dayMinutes) * 60;
            nightSeconds = Mathf.Max(1, nightMinutes) * 60;
            Rotation = save?.solarRotation ?? 0;
            LunarRotation = save?.lunarRotation ?? 0;
            Tide = save?.world?.tide ?? 100;
            SolarPhase = null;
            OnMoon = false;
            Day = save?.daysSurvived ?? 0;
            SetPhase(save != null && save.hasWorldClock ? save.dayProgress : Afternoon + (save?.dayProgress ?? 0));
            Elapsed = 0; Delta = 0; Speed = 1;
            growthEpoch = DateTime.UtcNow.Ticks + (save?.extraGrowthTicks ?? 0);
        }

        public void SetPhase(double phase) => Phase = phase - Math.Floor(phase);

        // Returns the world seconds during which the current sleepers actually remained asleep.
        public float Tick(float dt, int sleeping, int living)
        {
            float targetSpeed = living > 0
                ? 1 + (Mathf.Clamp(maximumSleepSpeed, 1, 120) - 1) * Mathf.Clamp01((float)sleeping / living)
                : 1;
            Speed = targetSpeed < Speed ? targetSpeed : Mathf.MoveTowards(Speed, targetSpeed, dt * (Mathf.Clamp(maximumSleepSpeed, 1, 120) - 1) / 5);
            // at night the step stops at dawn, so the sleepers wake on it; by day sleep runs on until dusk and the night after
            float slept = sleeping > 0 ? (IsNight ? (float)Math.Min(dt * Speed, (1 - Phase) * 2 * nightSeconds) : dt * Speed) : 0;
            Delta = slept + Mathf.Max(0, dt - slept / Speed);
            Elapsed += Delta;
            Advance(Delta);
            return slept;
        }

        void Advance(double seconds)
        {
            double cycle = daySeconds + nightSeconds;
            double at = Phase < .5 ? Phase * 2 * daySeconds : daySeconds + (Phase - .5) * 2 * nightSeconds;
            at += seconds;
            // Keep an exact boundary when the night's remaining seconds were rounded to a float.
            if (Math.Abs(at - cycle) < .0001) at = cycle;
            Day += (int)(at / cycle);
            at %= cycle;
            Phase = at < daySeconds ? at / (2 * daySeconds) : .5 + (at - daySeconds) / (2 * nightSeconds);
        }

        public void Write(System.IO.BinaryWriter writer)
        {
            writer.Write(Day); writer.Write(Phase); writer.Write(Speed);
            writer.Write(daySeconds); writer.Write(nightSeconds); writer.Write(Elapsed);
        }

        public void Read(System.IO.BinaryReader reader)
        {
            int day = reader.ReadInt32(); double phase = reader.ReadDouble(); float speed = reader.ReadSingle();
            float daylight = reader.ReadSingle(), darkness = reader.ReadSingle();
            double elapsed = reader.ReadDouble();
            Day = day; SetPhase(phase); Speed = speed; daySeconds = daylight; nightSeconds = darkness; Elapsed = elapsed;
        }

        public void Predict(float dt)
        {
            // Stop accelerated prediction at dawn until the host confirms the wakeup.
            float step = Speed > 1 ? (IsNight ? (float)Math.Min(dt * Speed, (1 - Phase) * 2 * nightSeconds) : dt * Speed) : dt;
            Elapsed += step;
            int day = Day;
            Advance(step);
            if (Day != day) Speed = 1;
        }
    }
}
