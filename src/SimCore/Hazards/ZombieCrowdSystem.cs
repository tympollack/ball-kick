using System.Collections.Generic;
using BallKick.SimCore.Math;

namespace BallKick.SimCore.Hazards
{
    public enum ZombieState
    {
        Shamble,
        NoiseLured,
        RagdollLaunched,
        StandUpGroan,
    }

    public sealed class ZombieAgent
    {
        public string ZombieId { get; }
        public SimVec3 Position { get; set; }
        public SimVec3 Velocity { get; set; }
        public ZombieState State { get; set; } = ZombieState.Shamble;
        public long CausedByKickId { get; set; }
        public float StateTimerSeconds { get; set; }

        public ZombieAgent(string zombieId, SimVec3 spawnPosition)
        {
            ZombieId = zombieId;
            Position = spawnPosition;
        }
    }

    /// <summary>
    /// Pooled shambling zombie crowd AI supporting 30+ active agents with
    /// bowling-pin knockback carrying CausedByKickId and automatic stand-up recovery.
    /// </summary>
    public sealed class ZombieCrowdSystem
    {
        public List<ZombieAgent> Zombies { get; } = new List<ZombieAgent>();
        public int BowlingPinBonusCount { get; private set; }

        public ZombieCrowdSystem(IEnumerable<ZombieAgent> agents)
        {
            Zombies.AddRange(agents);
        }

        public void LureAllToward(SimVec3 noiseOrigin, float lureRadiusMeters = 6f)
        {
            for (int i = 0; i < Zombies.Count; i++)
            {
                var z = Zombies[i];
                if (z.State != ZombieState.Shamble) continue;
                if (SimVec3.Distance(z.Position, noiseOrigin) <= lureRadiusMeters)
                {
                    z.State = ZombieState.NoiseLured;
                    z.StateTimerSeconds = 0f;
                }
            }
        }

        public bool LaunchZombie(int index, SimVec3 impulseVelocity, long causedByKickId)
        {
            if (index < 0 || index >= Zombies.Count) return false;
            var z = Zombies[index];
            z.State = ZombieState.RagdollLaunched;
            z.Velocity = impulseVelocity;
            z.CausedByKickId = causedByKickId;
            z.StateTimerSeconds = 0f;
            return true;
        }

        public void Step(float dt, SimVec3 targetOrigin)
        {
            for (int i = 0; i < Zombies.Count; i++)
            {
                var z = Zombies[i];
                z.StateTimerSeconds += dt;

                switch (z.State)
                {
                    case ZombieState.Shamble:
                    case ZombieState.NoiseLured:
                        SimVec3 dir = (targetOrigin - z.Position);
                        if (dir.SqrMagnitude > 0.25f)
                        {
                            float spd = z.State == ZombieState.NoiseLured ? 1.35f : 0.75f;
                            z.Position += dir.Normalized * (spd * dt);
                        }
                        break;
                    case ZombieState.RagdollLaunched:
                        z.Velocity = new SimVec3(z.Velocity.X * 0.96f, z.Velocity.Y - (12f * dt), z.Velocity.Z * 0.96f);
                        z.Position += z.Velocity * dt;
                        if (z.Position.Y < 0f)
                        {
                            z.Position = new SimVec3(z.Position.X, 0f, z.Position.Z);
                            z.Velocity = new SimVec3(z.Velocity.X * 0.55f, 0f, z.Velocity.Z * 0.55f);
                        }

                        // Bowling-pin knock-on check only while actively sliding/flying fast.
                        if (z.Velocity.SqrMagnitude > 1.5f)
                        {
                            for (int j = 0; j < Zombies.Count; j++)
                            {
                                if (i == j) continue;
                                var other = Zombies[j];
                                if (other.State != ZombieState.Shamble && other.State != ZombieState.NoiseLured) continue;
                                if (SimVec3.Distance(z.Position, other.Position) < 0.75f)
                                {
                                    other.State = ZombieState.RagdollLaunched;
                                    other.Velocity = z.Velocity * 0.7f;
                                    other.CausedByKickId = z.CausedByKickId;
                                    other.StateTimerSeconds = 0f;
                                    BowlingPinBonusCount += 1;
                                }
                            }
                        }

                        if (z.StateTimerSeconds >= 1.6f)
                        {
                            z.State = ZombieState.StandUpGroan;
                            z.Velocity = SimVec3.Zero;
                            z.StateTimerSeconds = 0f;
                        }
                        break;
                    case ZombieState.StandUpGroan:
                        if (z.StateTimerSeconds >= 0.8f)
                        {
                            z.State = ZombieState.Shamble;
                            z.CausedByKickId = 0;
                            z.StateTimerSeconds = 0f;
                        }
                        break;
                }
            }
        }
    }
}
