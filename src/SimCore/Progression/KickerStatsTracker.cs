using BallKick.SimCore.Math;

namespace BallKick.SimCore.Progression
{
    /// <summary>
    /// Pure-C# real-session gameplay stats tracker (zero fake data).
    /// Accumulates kicks, player/ball distance traveled, destruction counts,
    /// aerial combos, target practice accuracy hits, and authority subversions
    /// across rooms until explicitly reset. Zero UnityEngine dependencies.
    /// </summary>
    public sealed class KickerStatsTracker
    {
        public int TotalKicks { get; private set; }
        public int AerialCombos { get; private set; }
        public int PropsBroken { get; private set; }
        public int WindowsShattered { get; private set; }
        public int OutOfBoundsCount { get; private set; }
        public int ShanksCount { get; private set; }
        public int AuthoritySubverted { get; private set; }
        public int AuthorityEscaped { get; private set; }
        public int TargetHits { get; private set; }
        public int TargetBullseyes { get; private set; }
        public int PeakCombo { get; private set; }
        public int TotalDamageUsd { get; private set; }
        public float PlayerDistanceMeters { get; private set; }
        public float BallDistanceMeters { get; private set; }

        public float TotalDistanceMeters => PlayerDistanceMeters + BallDistanceMeters;

        public void RecordKick(bool isShank = false)
        {
            TotalKicks++;
            if (isShank) ShanksCount++;
        }

        public void RecordShank()
        {
            ShanksCount++;
        }

        public void RecordAerialCombo()
        {
            AerialCombos++;
        }

        public void RecordPropBroken(int damageUsd, int combo)
        {
            PropsBroken++;
            if (damageUsd > 0) TotalDamageUsd += damageUsd;
            if (combo > PeakCombo) PeakCombo = combo;
        }

        public void RecordWindowShattered(int damageUsd = 450)
        {
            WindowsShattered++;
            if (damageUsd > 0) TotalDamageUsd += damageUsd;
        }

        public void RecordOutOfBounds()
        {
            OutOfBoundsCount++;
        }

        public void RecordAuthoritySubverted()
        {
            AuthoritySubverted++;
        }

        public void RecordAuthorityEscaped()
        {
            AuthorityEscaped++;
        }

        public void RecordTargetHit(bool isBullseye)
        {
            TargetHits++;
            if (isBullseye) TargetBullseyes++;
        }

        public void AddPlayerStep(SimVec3 prevPos, SimVec3 nextPos)
        {
            float dx = nextPos.X - prevPos.X;
            float dz = nextPos.Z - prevPos.Z;
            float step = (float)System.Math.Sqrt((dx * dx) + (dz * dz));
            if (step > 0.0005f && step < 5.0f)
            {
                PlayerDistanceMeters += step;
            }
        }

        public void AddBallStep(SimVec3 prevPos, SimVec3 nextPos)
        {
            float step = SimVec3.Distance(prevPos, nextPos);
            if (step > 0.0005f && step < 12.0f)
            {
                BallDistanceMeters += step;
            }
        }

        public void Reset()
        {
            TotalKicks = 0;
            AerialCombos = 0;
            PropsBroken = 0;
            WindowsShattered = 0;
            OutOfBoundsCount = 0;
            ShanksCount = 0;
            AuthoritySubverted = 0;
            AuthorityEscaped = 0;
            TargetHits = 0;
            TargetBullseyes = 0;
            PeakCombo = 0;
            TotalDamageUsd = 0;
            PlayerDistanceMeters = 0f;
            BallDistanceMeters = 0f;
        }
    }
}
