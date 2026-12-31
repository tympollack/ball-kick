using BallKick.SimCore.Math;

namespace BallKick.SimCore.Hazards
{
    public enum FenceBirdState
    {
        PerchedNoisy,
        StartledScatter,
        BonkedTumble,
        Returning,
    }

    public sealed class FenceBird
    {
        public string BirdId { get; }
        public SimVec3 PerchPosition { get; }
        public SimVec3 Position { get; set; }
        public FenceBirdState State { get; set; } = FenceBirdState.PerchedNoisy;
        public float CooldownSeconds { get; set; }

        public FenceBird(string birdId, SimVec3 perchPosition)
        {
            BirdId = birdId;
            PerchPosition = perchPosition;
            Position = perchPosition;
        }
    }

    /// <summary>
    /// Family-friendly noisy fence-bird flock FSM. Scatters in cartoon feather puffs
    /// on ball proximity/impact or shockwave noise and awards "Silence the Block" bonuses.
    /// </summary>
    public sealed class FenceBirdFlock
    {
        public FenceBird[] Birds { get; }
        public float ScatterRadiusMeters { get; }
        public float RespawnCooldownSeconds { get; }
        public int AmbientNoisePct { get; private set; }
        public int SilenceBonusCount { get; private set; }

        public FenceBirdFlock(FenceBird[] birds, float scatterRadiusMeters = 2.6f, float respawnCooldownSeconds = 8f)
        {
            Birds = birds;
            ScatterRadiusMeters = scatterRadiusMeters;
            RespawnCooldownSeconds = respawnCooldownSeconds;
            RecomputeNoise();
        }

        public bool NotifyNoiseOrImpact(SimVec3 origin, bool directHit, out bool awardedSilenceTheBlock)
        {
            int perchedBefore = 0;
            int scatteredNow = 0;
            for (int i = 0; i < Birds.Length; i++)
            {
                if (Birds[i].State != FenceBirdState.PerchedNoisy) continue;
                perchedBefore += 1;
                float dist = SimVec3.Distance(origin, Birds[i].Position);
                if (dist <= ScatterRadiusMeters)
                {
                    Birds[i].State = (directHit && dist < 0.85f)
                        ? FenceBirdState.BonkedTumble
                        : FenceBirdState.StartledScatter;
                    Birds[i].CooldownSeconds = RespawnCooldownSeconds;
                    scatteredNow += 1;
                }
            }

            RecomputeNoise();
            awardedSilenceTheBlock = perchedBefore > 0 && scatteredNow == perchedBefore && Birds.Length > 0;
            if (awardedSilenceTheBlock)
            {
                SilenceBonusCount += 1;
            }
            return scatteredNow > 0;
        }

        public void Step(float dt)
        {
            for (int i = 0; i < Birds.Length; i++)
            {
                var b = Birds[i];
                if (b.State == FenceBirdState.PerchedNoisy) continue;

                b.CooldownSeconds -= dt;
                if (b.State == FenceBirdState.StartledScatter || b.State == FenceBirdState.BonkedTumble)
                {
                    b.Position += new SimVec3(0f, 1.8f * dt, 0.4f * dt);
                    if (b.CooldownSeconds <= RespawnCooldownSeconds * 0.35f)
                    {
                        b.State = FenceBirdState.Returning;
                    }
                }
                else if (b.State == FenceBirdState.Returning)
                {
                    if (b.CooldownSeconds <= 0f)
                    {
                        b.State = FenceBirdState.PerchedNoisy;
                        b.Position = b.PerchPosition;
                        b.CooldownSeconds = 0f;
                    }
                }
            }
            RecomputeNoise();
        }

        public void Reset()
        {
            SilenceBonusCount = 0;
            for (int i = 0; i < Birds.Length; i++)
            {
                Birds[i].State = FenceBirdState.PerchedNoisy;
                Birds[i].Position = Birds[i].PerchPosition;
                Birds[i].CooldownSeconds = 0f;
            }
            RecomputeNoise();
        }

        private void RecomputeNoise()
        {
            if (Birds.Length == 0) { AmbientNoisePct = 0; return; }
            int perched = 0;
            for (int i = 0; i < Birds.Length; i++)
            {
                if (Birds[i].State == FenceBirdState.PerchedNoisy) perched += 1;
            }
            AmbientNoisePct = (perched * 100) / Birds.Length;
        }
    }
}
