using BallKick.SimCore.Math;

namespace BallKick.SimCore.Hazards
{
    public enum AngryDogState
    {
        Patrol,
        BarkWarn,
        Chase,
        GrabBall,
        DizzyRetreat,
    }

    /// <summary>
    /// Comedic neighborhood dog FSM (cartoon dizzy-stars retreat, zero harm).
    /// Auto-releases grabbed balls after GrabTimeoutSeconds so Time Trials never soft-lock.
    /// </summary>
    public sealed class AngryDogAgent
    {
        public string DogId { get; }
        public SimVec3 HomePosition { get; }
        public SimVec3 Position { get; private set; }
        public AngryDogState State { get; private set; } = AngryDogState.Patrol;
        public bool HasGrabbedBall { get; private set; }
        public float StateTimerSeconds { get; private set; }
        public float GrabTimeoutSeconds { get; }
        public float RetreatDurationSeconds { get; }
        public int RecoveryBonusCount { get; private set; }

        public AngryDogAgent(
            string dogId,
            SimVec3 homePosition,
            float grabTimeoutSeconds = 2.5f,
            float retreatDurationSeconds = 4.0f)
        {
            DogId = dogId;
            HomePosition = homePosition;
            Position = homePosition;
            GrabTimeoutSeconds = grabTimeoutSeconds;
            RetreatDurationSeconds = retreatDurationSeconds;
        }

        public void Step(float dt, SimVec3 ballPosition, float ballSpeedMps, bool ballInFlight)
        {
            StateTimerSeconds += dt;
            float dist = SimVec3.Distance(Position, ballPosition);

            switch (State)
            {
                case AngryDogState.Patrol:
                    if (ballInFlight && dist < 3.6f)
                    {
                        State = AngryDogState.BarkWarn;
                        StateTimerSeconds = 0f;
                    }
                    break;
                case AngryDogState.BarkWarn:
                    if (StateTimerSeconds >= 0.35f)
                    {
                        State = AngryDogState.Chase;
                        StateTimerSeconds = 0f;
                    }
                    break;
                case AngryDogState.Chase:
                    if (ballSpeedMps >= 8.0f && dist < 0.85f)
                    {
                        BonkDizzyRetreat(awardRecovery: HasGrabbedBall);
                        return;
                    }
                    if (!ballInFlight && dist < 0.85f && ballSpeedMps < 1.2f)
                    {
                        State = AngryDogState.GrabBall;
                        HasGrabbedBall = true;
                        StateTimerSeconds = 0f;
                        return;
                    }
                    if (dist > 0.05f)
                    {
                        SimVec3 dir = (ballPosition - Position).Normalized;
                        Position += dir * (3.2f * dt);
                    }
                    break;
                case AngryDogState.GrabBall:
                    // Guarantee zero soft-locks: dog always drops the ball after GrabTimeoutSeconds.
                    if (StateTimerSeconds >= GrabTimeoutSeconds)
                    {
                        HasGrabbedBall = false;
                        State = AngryDogState.Patrol;
                        StateTimerSeconds = 0f;
                    }
                    break;
                case AngryDogState.DizzyRetreat:
                    if (StateTimerSeconds >= RetreatDurationSeconds)
                    {
                        Position = HomePosition;
                        State = AngryDogState.Patrol;
                        StateTimerSeconds = 0f;
                    }
                    break;
            }
        }

        public bool ForceHitByKick(float impactSpeedMps)
        {
            if (impactSpeedMps < 5.0f) return false;
            BonkDizzyRetreat(awardRecovery: HasGrabbedBall);
            return true;
        }

        public void ForceRecallSpareBall()
        {
            HasGrabbedBall = false;
            if (State == AngryDogState.GrabBall)
            {
                State = AngryDogState.Patrol;
                StateTimerSeconds = 0f;
            }
        }

        public void Reset()
        {
            Position = HomePosition;
            State = AngryDogState.Patrol;
            HasGrabbedBall = false;
            StateTimerSeconds = 0f;
            RecoveryBonusCount = 0;
        }

        private void BonkDizzyRetreat(bool awardRecovery)
        {
            if (awardRecovery) RecoveryBonusCount += 1;
            HasGrabbedBall = false;
            State = AngryDogState.DizzyRetreat;
            StateTimerSeconds = 0f;
        }
    }
}
