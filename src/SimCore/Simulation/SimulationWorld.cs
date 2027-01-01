using System;
using System.Collections.Generic;
using BallKick.SimCore.Ball;
using BallKick.SimCore.Clock;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Config;
using BallKick.SimCore.Destruction;
using BallKick.SimCore.KickCharge;
using BallKick.SimCore.Materials;
using BallKick.SimCore.Math;
using BallKick.SimCore.Modifiers;
using BallKick.SimCore.Progression;
using BallKick.SimCore.Random;

namespace BallKick.SimCore.Simulation
{
    public sealed class RoomBounds
    {
        public SimVec3 Min { get; }
        public SimVec3 Max { get; }
        public string FloorMaterialId { get; }
        public string WallMaterialId { get; }

        public RoomBounds(SimVec3 min, SimVec3 max, string floorMaterialId = "wood", string wallMaterialId = "drywall")
        {
            Min = min;
            Max = max;
            FloorMaterialId = floorMaterialId;
            WallMaterialId = wallMaterialId;
        }
    }

    /// <summary>
    /// Pure-C# fixed-timestep simulation world driving Ball-Kick rooms.
    /// Zero UnityEngine or platform UI dependencies.
    /// </summary>
    public sealed class SimulationWorld
    {
        public FixedTimestepClock Clock { get; }
        public IDeterministicRng Rng { get; }
        public SurfaceMaterialMatrix Materials { get; }
        public BallPhysicsConfig BallConfig { get; }
        public BallModifierPipeline ActiveModifiers { get; private set; } = new BallModifierPipeline();
        public EnvironmentSurfaceDamageSystem EnvironmentDamage { get; } = new EnvironmentSurfaceDamageSystem();
        public BallHitstopCoordinator Hitstop { get; } = new BallHitstopCoordinator();
        public KickTelemetryRingBuffer KickTelemetry { get; } = new KickTelemetryRingBuffer();
        public KickerSkillProgression Skill { get; } = new KickerSkillProgression();
        public bool EnforceSkillProgression { get; set; }
        public float LastKickShankDeg { get; private set; }
        public bool IsOpenFenceArena { get; set; }
        public float FenceTopHeightMeters { get; set; } = 2.20f;
        public bool HasBreakableWindow { get; set; }
        public bool WindowShattered { get; private set; }
        public float WindowHalfWidthMeters { get; set; } = 2.15f;
        public float WindowMinYMeters { get; set; } = 1.45f;
        public float WindowMaxYMeters { get; set; } = 3.25f;
        public bool IsBallOutOfBounds { get; private set; }
        public float OutOfBoundsReturnRemainingSec { get; private set; }
        public string OutOfBoundsReason { get; private set; } = string.Empty;
        public const float OobReturnDurationSeconds = 10.0f;
        public bool HasPriorSetupKick { get; private set; }
        public int MsSinceLastBounce { get; private set; } = -1;
        public BankPhysicsTuning? ActiveBankTuning { get; private set; }
        public bool IsEndlessMode { get; set; }
        public float DamageScale { get; set; } = 1.0f;
        public RoomBounds Bounds { get; }
        public SimVec3 TeePosition { get; private set; }
        public float RoundDurationSeconds { get; }

        public RunState RunState { get; private set; } = RunState.Ready;
        public int TotalCostCents { get; private set; }
        public int ComboMultiplier { get; private set; }
        public int PeakComboMultiplier { get; private set; }
        public int KicksTaken { get; private set; }
        public float TimeRemainingSeconds { get; private set; }
        public BallState Ball => _ball;
        public long ActiveKickId => _activeKickId;
        public const int MaxExtraLiveBalls = 7;
        public int ExtraLiveBallCount => _extraLiveBalls.Count;
        public int ActiveLiveBallCount => (_ball.IsInFlight && !IsBallOutOfBounds ? 1 : 0) + _extraLiveBalls.Count;

        public BallState GetExtraLiveBall(int index) => _extraLiveBalls[index].State;
        public int GetExtraLiveBallId(int index) => _extraLiveBalls[index].Id;
        public BallModifierPipeline GetExtraLiveBallModifiers(int index) => _extraLiveBalls[index].Modifiers;

        private sealed class ExtraLiveBall
        {
            public int Id;
            public BallState State;
            public int MsSinceLastBounce;
            public long LastKickId;
            public BallModifierPipeline Modifiers = new BallModifierPipeline();
        }

        private readonly List<PropDefinition> _definitions;
        private readonly bool[] _shattered;
        private readonly List<SimEvent> _pendingEvents = new List<SimEvent>();
        private readonly List<SurfaceHitOutcome> _pendingSurfaceHits = new List<SurfaceHitOutcome>();
        private readonly List<ExtraLiveBall> _extraLiveBalls = new List<ExtraLiveBall>();
        private int _nextExtraBallId = 1;
        private BallState _ball;
        private long _activeKickId;
        private readonly int _initialSeed;
        private readonly int _breakableTotal;

        public SimulationWorld(
            int seed,
            RoomBounds bounds,
            SimVec3 teePosition,
            IEnumerable<PropDefinition> props,
            float roundDurationSeconds = 45f,
            SurfaceMaterialMatrix? materials = null,
            BallPhysicsConfig? ballConfig = null)
        {
            _initialSeed = seed;
            Bounds = bounds;
            TeePosition = teePosition;
            RoundDurationSeconds = roundDurationSeconds > 5f ? roundDurationSeconds : 45f;
            Materials = materials ?? SurfaceMaterialMatrix.CreateDefault();
            BallConfig = ballConfig ?? new BallPhysicsConfig();
            Clock = new FixedTimestepClock();
            Rng = new DeterministicRng(seed);

            _definitions = new List<PropDefinition>(props);
            _shattered = new bool[_definitions.Count];

            int breakable = 0;
            for (int i = 0; i < _definitions.Count; i++)
            {
                if (_definitions[i].IsBreakable) breakable += 1;
            }
            _breakableTotal = breakable;

            Reset();
        }

        public static SimulationWorld CreateLivingRoomDemo(int seed = 104729)
        {
            // Mirrors prop_ids from fixtures/mock/living_room_props.json.
            var bounds = new RoomBounds(
                min: new SimVec3(-3.8f, 0f, -1.2f),
                max: new SimVec3(3.8f, 3.6f, 7.2f),
                floorMaterialId: "wood",
                wallMaterialId: "drywall");

            var tee = new SimVec3(0f, 0.18f, 0.2f);

            var props = new[]
            {
                new PropDefinition(
                    "lr_sofa_cushion_wall",
                    "Sectional Sofa Bounce Back",
                    "fabric",
                    new SimVec3(-2.65f, 0.55f, 2.75f),
                    new SimVec3(0.45f, 0.55f, 1.35f),
                    120000,
                    isBreakable: false),
                new PropDefinition(
                    "lr_coffee_table_glass",
                    "Tempered Glass Coffee Table",
                    "glass",
                    new SimVec3(0.0f, 0.61f, 3.1f),
                    new SimVec3(0.85f, 0.05f, 0.52f),
                    24000,
                    isBreakable: true),
                new PropDefinition(
                    "lr_lamp_ceramic",
                    "Ceramic Floor Lamp",
                    "ceramic",
                    new SimVec3(1.85f, 0.85f, 3.65f),
                    new SimVec3(0.32f, 0.85f, 0.32f),
                    8500,
                    isBreakable: true),
                new PropDefinition(
                    "lr_vase_heirloom",
                    "Mantelpiece Heirloom Vase",
                    "porcelain",
                    new SimVec3(-1.35f, 1.05f, 5.45f),
                    new SimVec3(0.28f, 0.45f, 0.28f),
                    42000,
                    isBreakable: true),
                new PropDefinition(
                    "lr_tv_flatscreen",
                    "Living Room Flat-Screen TV",
                    "electronics",
                    new SimVec3(0.1f, 1.2f, 6.2f),
                    new SimVec3(1.05f, 0.58f, 0.18f),
                    69900,
                    isBreakable: true),
            };

            return new SimulationWorld(seed, bounds, tee, props, roundDurationSeconds: 45f);
        }

        public void Reset()
        {
            Clock.Reset();
            Rng.Reset(unchecked((uint)_initialSeed));
            Array.Clear(_shattered, 0, _shattered.Length);
            _pendingEvents.Clear();
            _pendingSurfaceHits.Clear();
            EnvironmentDamage.Reset();
            Hitstop.Clear();
            KickTelemetry.Clear();
            HasPriorSetupKick = false;
            MsSinceLastBounce = -1;
            WindowShattered = false;
            IsBallOutOfBounds = false;
            OutOfBoundsReturnRemainingSec = 0f;
            OutOfBoundsReason = string.Empty;
            LastKickShankDeg = 0f;

            RunState = RunState.Ready;
            TotalCostCents = 0;
            ComboMultiplier = 0;
            PeakComboMultiplier = 0;
            KicksTaken = 0;
            _activeKickId = 0;
            TimeRemainingSeconds = RoundDurationSeconds;
            ActiveModifiers.ResetFlightState();
            _extraLiveBalls.Clear();
            _nextExtraBallId = 1;
            _ball = new BallState(TeePosition, SimVec3.Zero, SimVec3.Zero, false, 0f, 0f);
        }

        public void StartRun()
        {
            if (RunState == RunState.Ready)
            {
                RunState = RunState.Running;
                Emit(SimEventType.RunStarted, null, TeePosition, 0f, 0, 0);
            }
        }

        public bool ApplyKick(KickCommand command)
        {
            if (RunState == RunState.Won || RunState == RunState.Lost || IsBallOutOfBounds)
            {
                return false;
            }

            if (command.IsCancelled)
            {
                Emit(SimEventType.KickCancelled, null, _ball.Position, 0f, ComboMultiplier, 0);
                return false;
            }

            if (RunState == RunState.Ready)
            {
                StartRun();
            }

            if (_ball.IsInFlight)
            {
                RecallBall();
            }

            KickCommand effectiveCmd = command;
            float overcapMult = 1.0f;
            LastKickShankDeg = 0f;
            if (EnforceSkillProgression)
            {
                var skillRes = Skill.ApplyToKick(command, Rng);
                effectiveCmd = skillRes.AdjustedCommand;
                overcapMult = Skill.OvercapVelocityMultiplier;
                LastKickShankDeg = skillRes.ShankAngleDeg;
                Skill.AddXp(12);
                if (skillRes.WasShanked)
                {
                    Emit(SimEventType.KickShanked, null, TeePosition, skillRes.ShankAngleDeg, ComboMultiplier, 0, command.KickId);
                }
            }

            SimVec3 launchVel = BallPhysicsModel.ComputeLaunchVelocity(effectiveCmd, BallConfig) * overcapMult;
            launchVel = ActiveModifiers.OnLaunch(launchVel, isSkillCheckOrSkinTriggered: ActiveModifiers.ActiveModifiers.Count > 0);
            SimVec3 spin = effectiveCmd.SpinVec * 8.0f;
            _ball = new BallState(TeePosition, launchVel, spin, true, 0f, 0f);
            _activeKickId = command.KickId;
            KicksTaken += 1;
            HasPriorSetupKick = true;
            ComboMultiplier = 0;

            Emit(SimEventType.KickLaunched, null, TeePosition, launchVel.Magnitude, 0, 0, command.KickId);
            return true;
        }

        /// <summary>
        /// Kicks a targeted live ball from its current position without recalling it to the tee
        /// and without granting aerial combo multiplier bonuses (for grounded live-ball kicks).
        /// </summary>
        public bool ApplyLiveBallKick(KickCommand command)
        {
            if (RunState == RunState.Won || RunState == RunState.Lost || !_ball.IsInFlight || IsBallOutOfBounds)
            {
                return false;
            }
            if (command.IsCancelled)
            {
                Emit(SimEventType.KickCancelled, null, _ball.Position, 0f, ComboMultiplier, 0);
                return false;
            }
            if (RunState == RunState.Ready)
            {
                StartRun();
            }

            KickCommand effectiveCmd = command;
            float overcapMult = 1.0f;
            LastKickShankDeg = 0f;
            if (EnforceSkillProgression)
            {
                var skillRes = Skill.ApplyToKick(command, Rng);
                effectiveCmd = skillRes.AdjustedCommand;
                overcapMult = Skill.OvercapVelocityMultiplier;
                LastKickShankDeg = skillRes.ShankAngleDeg;
                Skill.AddXp(12);
                if (skillRes.WasShanked)
                {
                    Emit(SimEventType.KickShanked, null, _ball.Position, skillRes.ShankAngleDeg, ComboMultiplier, 0, command.KickId);
                }
            }

            SimVec3 origin = _ball.Position;
            SimVec3 launchVel = BallPhysicsModel.ComputeLaunchVelocity(effectiveCmd, BallConfig) * overcapMult;
            launchVel = ActiveModifiers.OnLaunch(launchVel, isSkillCheckOrSkinTriggered: ActiveModifiers.ActiveModifiers.Count > 0);
            SimVec3 spin = effectiveCmd.SpinVec * 8.0f;
            _ball = new BallState(origin, launchVel, spin, true, 0f, 0f);
            _activeKickId = command.KickId;
            KicksTaken += 1;
            HasPriorSetupKick = true;

            Emit(SimEventType.KickLaunched, null, origin, launchVel.Magnitude, ComboMultiplier, 0, command.KickId);
            return true;
        }

        /// <summary>
        /// Fires an airborne combo volley from the live ball's current mid-air position
        /// without resetting it to the tee, boosting combo multiplier and volley snap speed.
        /// </summary>
        public bool ApplyAerialComboKick(KickCommand command, int bonusMultiplierInt = 1)
        {
            if (RunState == RunState.Won || RunState == RunState.Lost || !_ball.IsInFlight || IsBallOutOfBounds)
            {
                return false;
            }
            if (command.IsCancelled)
            {
                Emit(SimEventType.KickCancelled, null, _ball.Position, 0f, ComboMultiplier, 0);
                return false;
            }
            if (RunState == RunState.Ready)
            {
                StartRun();
            }

            KickCommand effectiveCmd = command;
            float overcapMult = 1.0f;
            LastKickShankDeg = 0f;
            if (EnforceSkillProgression)
            {
                var skillRes = Skill.ApplyToKick(command, Rng);
                effectiveCmd = skillRes.AdjustedCommand;
                overcapMult = Skill.OvercapVelocityMultiplier;
                LastKickShankDeg = skillRes.ShankAngleDeg;
                Skill.AddXp(28);
                if (skillRes.WasShanked)
                {
                    Emit(SimEventType.KickShanked, null, _ball.Position, skillRes.ShankAngleDeg, ComboMultiplier, 0, command.KickId);
                }
            }

            SimVec3 origin = _ball.Position;
            SimVec3 launchVel = BallPhysicsModel.ComputeLaunchVelocity(effectiveCmd, BallConfig) * (1.18f * overcapMult);
            launchVel = ActiveModifiers.OnLaunch(launchVel, isSkillCheckOrSkinTriggered: ActiveModifiers.ActiveModifiers.Count > 0);
            SimVec3 spin = effectiveCmd.SpinVec * 9.5f;
            _ball = new BallState(origin, launchVel, spin, true, 0f, 0f);
            _activeKickId = command.KickId;
            KicksTaken += 1;
            HasPriorSetupKick = true;
            int bonus = bonusMultiplierInt < 1 ? 1 : bonusMultiplierInt;
            ComboMultiplier += bonus;
            if (ComboMultiplier > PeakComboMultiplier) PeakComboMultiplier = ComboMultiplier;

            Emit(SimEventType.KickLaunched, null, origin, launchVel.Magnitude, ComboMultiplier, 0, command.KickId);
            return true;
        }

        public void ApplyBankPhysicsTuning(BankPhysicsTuning tuning)
        {
            ActiveBankTuning = tuning;
            BallConfig.AirDrag = tuning.LinearDragPerSec;
            BallConfig.SpinDecay = tuning.AngularDragPerSec;
            BallConfig.RestSpeedThresholdMps = tuning.RestSpeedThresholdMps;
        }

        public bool IsPropShattered(int index) => index >= 0 && index < _shattered.Length && _shattered[index];

        public void SetTeePosition(SimVec3 teePosition)
        {
            float pad = BallConfig.RadiusMeters + 0.04f;
            TeePosition = new SimVec3(
                SimVec3.ClampFloat(teePosition.X, Bounds.Min.X + pad, Bounds.Max.X - pad),
                SimVec3.ClampFloat(teePosition.Y, Bounds.Min.Y + BallConfig.RadiusMeters, Bounds.Max.Y - BallConfig.RadiusMeters),
                SimVec3.ClampFloat(teePosition.Z, Bounds.Min.Z + pad, Bounds.Max.Z - pad));

            if (!_ball.IsInFlight)
            {
                _ball = new BallState(TeePosition, SimVec3.Zero, SimVec3.Zero, false, 0f, 0f);
            }
        }

        public BallEligibilitySnapshot GetEligibilitySnapshot()
        {
            if (IsBallOutOfBounds)
            {
                return new BallEligibilitySnapshot(0, 0, -1, false);
            }
            int heightCm = (int)System.Math.Max(0, System.Math.Round((_ball.Position.Y - (Bounds.Min.Y + BallConfig.RadiusMeters)) * 100f));
            float groundSpeed = (float)System.Math.Sqrt((_ball.Velocity.X * _ball.Velocity.X) + (_ball.Velocity.Z * _ball.Velocity.Z));
            int speedCm = (int)System.Math.Round(groundSpeed * 100f);
            return new BallEligibilitySnapshot(heightCm, speedCm, MsSinceLastBounce, HasPriorSetupKick);
        }

        public void SpawnLiveBouncingBall(SimVec3 velocity, SimVec3? spawnOffset = null)
        {
            SimVec3 offset = spawnOffset ?? SimVec3.Zero;
            float pad = BallConfig.RadiusMeters + 0.08f;
            SimVec3 spawnPos = new SimVec3(
                SimVec3.ClampFloat(TeePosition.X + offset.X, Bounds.Min.X + pad, Bounds.Max.X - pad),
                SimVec3.ClampFloat(Bounds.Min.Y + BallConfig.RadiusMeters + 0.9f + offset.Y, Bounds.Min.Y + BallConfig.RadiusMeters + 0.1f, Bounds.Max.Y - pad),
                SimVec3.ClampFloat(TeePosition.Z + offset.Z, Bounds.Min.Z + pad, Bounds.Max.Z - pad));

            if (!_ball.IsInFlight && !IsBallOutOfBounds)
            {
                _ball = new BallState(spawnPos, velocity, SimVec3.Zero, true, 0f, 0f);
                HasPriorSetupKick = true;
                MsSinceLastBounce = 0;
                return;
            }

            if (_extraLiveBalls.Count >= MaxExtraLiveBalls)
            {
                _extraLiveBalls.RemoveAt(0);
            }
            _extraLiveBalls.Add(new ExtraLiveBall
            {
                Id = _nextExtraBallId++,
                State = new BallState(spawnPos, velocity, SimVec3.Zero, true, 0f, 0f),
                MsSinceLastBounce = 0,
                LastKickId = 0,
            });
            HasPriorSetupKick = true;
        }

        public void ClearExtraLiveBalls()
        {
            _extraLiveBalls.Clear();
        }

        /// <summary>
        /// Read-only proximity lookup across the primary ball and all extra live balls.
        /// Uses the player's chest height (Y + 0.9m) to match PlayerMover.IsWithinComboKickRadius.
        /// </summary>
        public bool TryGetClosestLiveBallPosition(
            SimVec3 playerPos,
            float maxRadiusMeters,
            out SimVec3 ballPos,
            out bool isExtraBall,
            out float distanceMeters)
        {
            ballPos = _ball.Position;
            isExtraBall = false;
            distanceMeters = float.MaxValue;
            SimVec3 chest = new SimVec3(playerPos.X, playerPos.Y + 0.9f, playerPos.Z);
            bool hasLimit = maxRadiusMeters > 0f;

            if (_ball.IsInFlight && !IsBallOutOfBounds)
            {
                float d = SimVec3.Distance(chest, _ball.Position);
                if (!hasLimit || d <= maxRadiusMeters)
                {
                    distanceMeters = d;
                    ballPos = _ball.Position;
                    isExtraBall = false;
                }
            }

            for (int i = 0; i < _extraLiveBalls.Count; i++)
            {
                var ex = _extraLiveBalls[i];
                if (!ex.State.IsInFlight) continue;
                float d = SimVec3.Distance(chest, ex.State.Position);
                if (d < distanceMeters && (!hasLimit || d <= maxRadiusMeters))
                {
                    distanceMeters = d;
                    ballPos = ex.State.Position;
                    isExtraBall = true;
                }
            }

            return distanceMeters < float.MaxValue;
        }

        /// <summary>
        /// Promotes whichever live bouncing ball is closest to the player (within maxRadiusMeters)
        /// into the primary engaged <see cref="Ball"/> slot so kicks, skill checks, and aerial
        /// combos target it seamlessly while other balls stay in flight.
        /// </summary>
        public bool TrySelectClosestLiveBall(SimVec3 playerPos, float maxRadiusMeters, out float distanceMeters)
        {
            distanceMeters = float.MaxValue;
            SimVec3 chest = new SimVec3(playerPos.X, playerPos.Y + 0.9f, playerPos.Z);
            bool hasLimit = maxRadiusMeters > 0f;

            int bestExtraIdx = -1;
            if (_ball.IsInFlight && !IsBallOutOfBounds)
            {
                float d = SimVec3.Distance(chest, _ball.Position);
                if (!hasLimit || d <= maxRadiusMeters)
                {
                    distanceMeters = d;
                }
            }

            for (int i = 0; i < _extraLiveBalls.Count; i++)
            {
                var ex = _extraLiveBalls[i];
                if (!ex.State.IsInFlight) continue;
                float d = SimVec3.Distance(chest, ex.State.Position);
                if (d < distanceMeters && (!hasLimit || d <= maxRadiusMeters))
                {
                    distanceMeters = d;
                    bestExtraIdx = i;
                }
            }

            if (bestExtraIdx >= 0 && !IsBallOutOfBounds)
            {
                var target = _extraLiveBalls[bestExtraIdx];
                if (_ball.IsInFlight)
                {
                    var previousPrimary = new ExtraLiveBall
                    {
                        Id = _nextExtraBallId++,
                        State = _ball,
                        MsSinceLastBounce = MsSinceLastBounce < 0 ? 0 : MsSinceLastBounce,
                        LastKickId = _activeKickId,
                        Modifiers = ActiveModifiers,
                    };
                    _extraLiveBalls[bestExtraIdx] = previousPrimary;
                }
                else
                {
                    _extraLiveBalls.RemoveAt(bestExtraIdx);
                }

                _ball = target.State;
                MsSinceLastBounce = target.MsSinceLastBounce;
                _activeKickId = target.LastKickId;
                ActiveModifiers = target.Modifiers ?? new BallModifierPipeline();
                HasPriorSetupKick = true;
            }

            return distanceMeters < float.MaxValue;
        }

        public void RecallBall()
        {
            ActiveModifiers.ResetFlightState();
            HasPriorSetupKick = false;
            MsSinceLastBounce = -1;
            _ball = new BallState(TeePosition, SimVec3.Zero, SimVec3.Zero, false, 0f, 0f);
            ComboMultiplier = 0;
            Emit(SimEventType.BallRecalled, null, TeePosition, 0f, 0, 0);
        }

        public int AdvanceFrame(float frameDeltaSeconds)
        {
            int steps = Clock.Advance(frameDeltaSeconds);
            for (int i = 0; i < steps; i++)
            {
                StepInternal(Clock.FixedDeltaSeconds);
            }
            return steps;
        }

        public void StepTicks(int tickCount)
        {
            for (int i = 0; i < tickCount; i++)
            {
                Clock.RecordManualTick();
                StepInternal(Clock.FixedDeltaSeconds);
            }
        }

        public List<SimEvent> DrainEvents()
        {
            var copy = new List<SimEvent>(_pendingEvents);
            _pendingEvents.Clear();
            return copy;
        }

        public List<SurfaceHitOutcome> DrainSurfaceHits()
        {
            var copy = new List<SurfaceHitOutcome>(_pendingSurfaceHits);
            _pendingSurfaceHits.Clear();
            return copy;
        }

        public int GetShatteredCount()
        {
            int count = 0;
            for (int i = 0; i < _shattered.Length; i++)
            {
                if (_shattered[i]) count += 1;
            }
            return count;
        }

        public WorldSnapshot CaptureSnapshot()
        {
            var props = new PropSnapshot[_definitions.Count];
            for (int i = 0; i < _definitions.Count; i++)
            {
                var def = _definitions[i];
                props[i] = new PropSnapshot(
                    def.PropId,
                    def.MaterialId,
                    def.Center,
                    def.HalfExtents,
                    _shattered[i],
                    def.IsBreakable,
                    def.ReplacementCostCents);
            }

            return new WorldSnapshot(
                Clock.TickCount,
                RunState,
                _ball,
                TotalCostCents,
                ComboMultiplier,
                PeakComboMultiplier,
                KicksTaken,
                GetShatteredCount(),
                _breakableTotal,
                TimeRemainingSeconds,
                props);
        }

        /// <summary>
        /// Predicts initial flight plus up to maxBounces wall/floor reflections
        /// for the charge aim arc preview.
        /// </summary>
        public SimVec3[] PredictAimArc(KickCommand command, int maxPoints = 32, int maxBounces = 2)
        {
            if (command.IsCancelled || maxPoints <= 0)
            {
                return Array.Empty<SimVec3>();
            }

            var points = new List<SimVec3>(maxPoints);
            var modParams = ActiveModifiers.ComputeEffectiveParams(isSkillCheckOrSkinTriggered: ActiveModifiers.ActiveModifiers.Count > 0);
            KickCommand effectiveCmd = command;
            float overcapMult = 1.0f;
            if (EnforceSkillProgression)
            {
                // Side-effect-free nominal preview (no RNG consumed, no XP awarded).
                float maxScale = Skill.MaxPowerPct / 100f;
                effectiveCmd = new KickCommand(command.AimDir, SimVec3.Clamp01(command.Charge01 * maxScale), command.SpinVec, command.TimestampMs, command.KickId, false);
                overcapMult = Skill.OvercapVelocityMultiplier;
            }
            SimVec3 pos = TeePosition;
            SimVec3 vel = BallPhysicsModel.ComputeLaunchVelocity(effectiveCmd, BallConfig) * ((modParams.SpeedMultiplierPct / 100f) * overcapMult);
            SimVec3 spin = effectiveCmd.SpinVec * 8.0f;
            float effectiveDrag = BallConfig.AirDrag * (modParams.DragMultiplierPct / 100f);
            float dt = Clock.FixedDeltaSeconds;
            float r = BallConfig.RadiusMeters;
            int bounces = 0;

            for (int step = 0; step < 240 && points.Count < maxPoints && bounces <= maxBounces; step++)
            {
                if (step % 2 == 0)
                {
                    points.Add(pos);
                }

                SimVec3 accel = BallPhysicsModel.ComputeMagnusAcceleration(vel, spin, BallConfig);
                accel = new SimVec3(accel.X, accel.Y - BallConfig.GravityMps2, accel.Z);
                vel = (vel + (accel * dt)) * System.Math.Max(0f, 1f - (effectiveDrag * dt));
                spin *= System.Math.Max(0f, 1f - (BallConfig.SpinDecay * dt));
                pos += vel * dt;

                // Stop aim preview cleanly when exiting over the fence or through the open window.
                if (pos.Z > Bounds.Max.Z - r && vel.Z > 0f)
                {
                    if (IsOpenFenceArena && pos.Y >= FenceTopHeightMeters)
                    {
                        points.Add(pos);
                        break;
                    }
                    if (HasBreakableWindow && WindowShattered &&
                        System.Math.Abs(pos.X) <= WindowHalfWidthMeters &&
                        pos.Y >= WindowMinYMeters && pos.Y <= WindowMaxYMeters)
                    {
                        points.Add(pos);
                        break;
                    }
                }

                bool rebound = ResolveRoomBounds(ref pos, ref vel, dt, emitEvents: false);
                if (rebound)
                {
                    bounces += 1;
                }
            }

            return points.ToArray();
        }

        private bool ResolveRoomBounds(ref SimVec3 pos, ref SimVec3 vel, float dt, bool emitEvents, bool allowOutOfBounds = true)
        {
            float r = BallConfig.RadiusMeters;
            var floorMat = Materials.Get(Bounds.FloorMaterialId);
            var wallMat = Materials.Get(Bounds.WallMaterialId);
            float wallRestitution = ActiveBankTuning.HasValue ? ActiveBankTuning.Value.WallRestitution : wallMat.Restitution;
            float floorFriction = ActiveBankTuning.HasValue ? ActiveBankTuning.Value.FloorFriction : floorMat.RollingFriction;
            bool rebound = false;

            if (pos.Y < Bounds.Min.Y + r)
            {
                float impact = System.Math.Abs(vel.Y);
                pos = new SimVec3(pos.X, Bounds.Min.Y + r, pos.Z);
                float nextVy = impact > 1.0f ? impact * floorMat.Restitution : 0f;
                float damp = System.Math.Max(0f, 1f - (floorFriction * dt * 2.4f));
                vel = new SimVec3(vel.X * damp, nextVy, vel.Z * damp);
                if (impact > 1.0f)
                {
                    rebound = true;
                    if (emitEvents && impact > 2.0f)
                    {
                        Emit(SimEventType.WallBounce, null, pos, impact, ComboMultiplier, 0);
                        RecordSurfaceImpact(EnvironmentSurfaceKind.Floor, Bounds.FloorMaterialId, new SimVec3(pos.X, Bounds.Min.Y, pos.Z), new SimVec3(0f, 1f, 0f), impact);
                    }
                }
            }
            else if (pos.Y > Bounds.Max.Y - r)
            {
                if (!IsOpenFenceArena)
                {
                    float impact = System.Math.Abs(vel.Y);
                    pos = new SimVec3(pos.X, Bounds.Max.Y - r, pos.Z);
                    vel = new SimVec3(vel.X, -impact * wallRestitution, vel.Z);
                    rebound = true;
                    if (emitEvents)
                    {
                        Emit(SimEventType.WallBounce, null, pos, impact, ComboMultiplier, 0);
                        RecordSurfaceImpact(EnvironmentSurfaceKind.Ceiling, Bounds.WallMaterialId, new SimVec3(pos.X, Bounds.Max.Y, pos.Z), new SimVec3(0f, -1f, 0f), impact);
                    }
                }
            }

            if (pos.X < Bounds.Min.X + r)
            {
                float impact = System.Math.Abs(vel.X);
                pos = new SimVec3(Bounds.Min.X + r, pos.Y, pos.Z);
                vel = new SimVec3(impact * wallRestitution, vel.Y, vel.Z);
                rebound = true;
                if (emitEvents)
                {
                    Emit(SimEventType.WallBounce, null, pos, impact, ComboMultiplier, 0);
                    RecordSurfaceImpact(EnvironmentSurfaceKind.WallLeft, Bounds.WallMaterialId, new SimVec3(Bounds.Min.X, pos.Y, pos.Z), new SimVec3(1f, 0f, 0f), impact);
                }
            }
            else if (pos.X > Bounds.Max.X - r)
            {
                float impact = System.Math.Abs(vel.X);
                pos = new SimVec3(Bounds.Max.X - r, pos.Y, pos.Z);
                vel = new SimVec3(-impact * wallRestitution, vel.Y, vel.Z);
                rebound = true;
                if (emitEvents)
                {
                    Emit(SimEventType.WallBounce, null, pos, impact, ComboMultiplier, 0);
                    RecordSurfaceImpact(EnvironmentSurfaceKind.WallRight, Bounds.WallMaterialId, new SimVec3(Bounds.Max.X, pos.Y, pos.Z), new SimVec3(-1f, 0f, 0f), impact);
                }
            }

            if (pos.Z < Bounds.Min.Z + r)
            {
                float impact = System.Math.Abs(vel.Z);
                pos = new SimVec3(pos.X, pos.Y, Bounds.Min.Z + r);
                vel = new SimVec3(vel.X, vel.Y, impact * wallRestitution);
                rebound = true;
                if (emitEvents)
                {
                    Emit(SimEventType.WallBounce, null, pos, impact, ComboMultiplier, 0);
                    RecordSurfaceImpact(EnvironmentSurfaceKind.WallFront, Bounds.WallMaterialId, new SimVec3(pos.X, pos.Y, Bounds.Min.Z), new SimVec3(0f, 0f, 1f), impact);
                }
            }
            else if (pos.Z > Bounds.Max.Z - r)
            {
                float impact = System.Math.Abs(vel.Z);
                if (emitEvents && allowOutOfBounds && IsOpenFenceArena && pos.Y >= FenceTopHeightMeters && vel.Z > 0f)
                {
                    TriggerOutOfBounds("OVER THE FENCE! — I GOT IT!", pos, impact);
                    return false;
                }
                if (emitEvents && HasBreakableWindow &&
                    System.Math.Abs(pos.X) <= WindowHalfWidthMeters &&
                    pos.Y >= WindowMinYMeters && pos.Y <= WindowMaxYMeters &&
                    vel.Z > 0f)
                {
                    if (!WindowShattered && impact >= 4.5f)
                    {
                        WindowShattered = true;
                        TotalCostCents += 45000;
                        Skill.AddXp(80);
                        Emit(SimEventType.WindowShattered, "lr_picture_window", pos, impact, ComboMultiplier, 45000, _activeKickId);
                        if (allowOutOfBounds && impact >= 8.5f)
                        {
                            TriggerOutOfBounds("OUT THE WINDOW! — I GOT IT!", pos, impact);
                            return false;
                        }
                    }
                    else if (WindowShattered && allowOutOfBounds)
                    {
                        TriggerOutOfBounds("OUT THE WINDOW! — I GOT IT!", pos, impact);
                        return false;
                    }
                }
                pos = new SimVec3(pos.X, pos.Y, Bounds.Max.Z - r);
                vel = new SimVec3(vel.X, vel.Y, -impact * wallRestitution);
                rebound = true;
                if (emitEvents)
                {
                    Emit(SimEventType.WallBounce, null, pos, impact, ComboMultiplier, 0);
                    RecordSurfaceImpact(EnvironmentSurfaceKind.WallBack, Bounds.WallMaterialId, new SimVec3(pos.X, pos.Y, Bounds.Max.Z), new SimVec3(0f, 0f, -1f), impact);
                }
            }

            return rebound;
        }

        private void TriggerOutOfBounds(string reason, SimVec3 pos, float impactSpeed)
        {
            IsBallOutOfBounds = true;
            OutOfBoundsReturnRemainingSec = OobReturnDurationSeconds;
            OutOfBoundsReason = reason;
            Skill.AddXp(65);
            _ball = new BallState(pos, SimVec3.Zero, SimVec3.Zero, false, 0f, 0f);
            Emit(SimEventType.BallOutOfBounds, null, pos, impactSpeed, ComboMultiplier, 0, _activeKickId);
        }

        private void StepInternal(float dt)
        {
            if (!IsEndlessMode && RunState == RunState.Running)
            {
                TimeRemainingSeconds = System.Math.Max(0f, TimeRemainingSeconds - dt);
                if (TimeRemainingSeconds <= 0f && GetShatteredCount() < _breakableTotal)
                {
                    RunState = RunState.Lost;
                    Emit(SimEventType.RunLost, null, _ball.Position, 0f, ComboMultiplier, 0);
                }
            }

            // Always advance the 10-second OOB retrieval timer even after a timed round expires!
            if (IsBallOutOfBounds)
            {
                OutOfBoundsReturnRemainingSec = System.Math.Max(0f, OutOfBoundsReturnRemainingSec - dt);
                if (OutOfBoundsReturnRemainingSec <= 0f)
                {
                    IsBallOutOfBounds = false;
                    OutOfBoundsReason = string.Empty;
                    RecallBall();
                    Emit(SimEventType.BallReturnedFromOob, null, TeePosition, 0f, ComboMultiplier, 0);
                }
                return;
            }

            if (RunState == RunState.Won || RunState == RunState.Lost)
            {
                return;
            }

            if (_extraLiveBalls.Count > 0)
            {
                StepExtraLiveBalls(dt);
            }

            if (!_ball.IsInFlight)
            {
                return;
            }

            if (Hitstop.ConsumeFrozenTick(0))
            {
                return;
            }

            if (MsSinceLastBounce >= 0)
            {
                MsSinceLastBounce += (int)System.Math.Round(dt * 1000f);
            }

            SimVec3 pos = _ball.Position;
            SimVec3 vel = _ball.Velocity;
            SimVec3 spin = _ball.Spin;
            float flightSec = _ball.FlightSeconds + dt;
            float restSec = _ball.RestSeconds;

            var modParams = ActiveModifiers.ComputeEffectiveParams(isSkillCheckOrSkinTriggered: ActiveModifiers.ActiveModifiers.Count > 0);
            float effectiveDrag = BallConfig.AirDrag * (modParams.DragMultiplierPct / 100f);

            SimVec3 accel = BallPhysicsModel.ComputeMagnusAcceleration(vel, spin, BallConfig);
            accel = new SimVec3(accel.X, accel.Y - BallConfig.GravityMps2, accel.Z);
            vel = (vel + (accel * dt)) * System.Math.Max(0f, 1f - (effectiveDrag * dt));
            spin *= System.Math.Max(0f, 1f - (BallConfig.SpinDecay * dt));
            pos += vel * dt;

            // Room bounds collisions (shared with PredictAimArc).
            float r = BallConfig.RadiusMeters;
            bool bouncedRoom = ResolveRoomBounds(ref pos, ref vel, dt, emitEvents: true);
            if (IsBallOutOfBounds)
            {
                // Preserve stopped OOB ball state immediately without overwriting below.
                return;
            }
            if (bouncedRoom)
            {
                MsSinceLastBounce = 0;
            }
            if (bouncedRoom && ActiveModifiers.ActiveModifiers.Count > 0 && ActiveModifiers.OnBounce())
            {
                TriggerExplosion(pos, modParams);
            }

            // Prop AABB vs sphere collisions.
            for (int i = 0; i < _definitions.Count; i++)
            {
                if (_shattered[i]) continue;
                var prop = _definitions[i];

                SimVec3 min = prop.Center - prop.HalfExtents;
                SimVec3 max = prop.Center + prop.HalfExtents;
                SimVec3 closest = SimVec3.Clamp(pos, min, max);
                SimVec3 delta = pos - closest;
                float sqrDist = delta.SqrMagnitude;

                float effRadius = EnforceSkillProgression ? r * (Skill.HitboxScalePct / 100f) : r;
                if (sqrDist > effRadius * effRadius) continue;

                SimVec3 normal = sqrDist > 1e-6f ? delta / (float)System.Math.Sqrt(sqrDist) : ComputeFallbackNormal(pos, prop.Center);
                float impactSpeed = System.Math.Max(0f, -SimVec3.Dot(vel, normal));
                float totalSpeed = vel.Magnitude;
                var mat = Materials.Get(prop.MaterialId);

                // Armored heavy kicks and DamageScale lower effective break threshold and boost impact.
                float damageScale = SimVec3.ClampFloat(DamageScale, 0.25f, 2.0f);
                float armorFactor = modParams.MassMultiplierPct > 100 ? (modParams.MassMultiplierPct / 130f) : 1.0f;
                float effectiveSpeed = totalSpeed * (modParams.KnockbackMultiplierPct / 100f) * damageScale;
                float baseBreakSpeed = prop.BreakSpeedMps ?? mat.ShatterSpeedMps;
                float breakSpeed = baseBreakSpeed / (armorFactor * damageScale);
                bool isBrittle = mat.Id == "glass" || mat.Id == "ceramic" || mat.Id == "porcelain" || mat.Id == "plastic";

                if (prop.IsBreakable && (totalSpeed >= breakSpeed || effectiveSpeed >= baseBreakSpeed * 1.15f))
                {
                    BreakPropAtIndex(i, effectiveSpeed);

                    bool pierced = ActiveModifiers.OnImpactEntity(isBrittle, ref vel, out _);
                    if (!pierced)
                    {
                        if (mat.PassThroughOnShatter || modParams.MassMultiplierPct >= 180)
                        {
                            // Heavy armored balls plow straight through shattered props.
                            float retain = modParams.MassMultiplierPct >= 180 ? 0.86f : mat.ShatterSpeedRetention;
                            vel *= retain;
                        }
                        else
                        {
                            vel = Reflect(vel, normal, mat.Restitution) * mat.ShatterSpeedRetention;
                            pos = closest + (normal * (r + 0.01f));
                        }
                    }

                    if (modParams.ExplosiveRadiusCm > 0 && !ActiveModifiers.FuseDetonated && ActiveModifiers.OnFuseExpire(out _, out _))
                    {
                        TriggerExplosion(prop.Center, modParams);
                    }
                }
                else
                {
                    pos = closest + (normal * (r + 0.005f));
                    vel = Reflect(vel, normal, mat.Restitution);
                    if (mat.Id == "fabric")
                    {
                        spin = new SimVec3(spin.X, spin.Y + (0.6f * mat.SpinGrip), spin.Z);
                    }
                    Emit(SimEventType.PropBounced, prop.PropId, closest, impactSpeed, ComboMultiplier, 0);

                    if (modParams.ExplosiveRadiusCm > 0 && !ActiveModifiers.FuseDetonated && ActiveModifiers.OnFuseExpire(out _, out _))
                    {
                        TriggerExplosion(closest, modParams);
                    }
                }
            }

            // Out-of-bounds or rest-timeout safeguard prevents deadlocks.
            bool outOfBounds =
                pos.Y < Bounds.Min.Y - 2f || pos.Y > Bounds.Max.Y + (IsOpenFenceArena ? 12f : 4f) ||
                pos.X < Bounds.Min.X - 2f || pos.X > Bounds.Max.X + 2f ||
                pos.Z < Bounds.Min.Z - 2f || pos.Z > Bounds.Max.Z + 2f;

            if (vel.Magnitude < BallConfig.RestSpeedThresholdMps && pos.Y <= Bounds.Min.Y + r + 0.06f)
            {
                restSec += dt;
            }
            else
            {
                restSec = 0f;
            }

            _ball = new BallState(pos, vel, spin, true, flightSec, restSec);

            if (outOfBounds || restSec >= BallConfig.RestRecallSeconds || flightSec >= BallConfig.MaxFlightRecallSeconds)
            {
                RecallBall();
            }
        }

        private void StepExtraLiveBalls(float dt)
        {
            float r = BallConfig.RadiusMeters;
            float effectiveDrag = BallConfig.AirDrag;
            float damageScale = SimVec3.ClampFloat(DamageScale, 0.25f, 2.0f);

            for (int bi = _extraLiveBalls.Count - 1; bi >= 0; bi--)
            {
                var ex = _extraLiveBalls[bi];
                if (!ex.State.IsInFlight)
                {
                    _extraLiveBalls.RemoveAt(bi);
                    continue;
                }

                if (ex.MsSinceLastBounce >= 0)
                {
                    ex.MsSinceLastBounce += (int)System.Math.Round(dt * 1000f);
                }

                SimVec3 pos = ex.State.Position;
                SimVec3 vel = ex.State.Velocity;
                SimVec3 spin = ex.State.Spin;
                float flightSec = ex.State.FlightSeconds + dt;
                float restSec = ex.State.RestSeconds;
                var mods = ex.Modifiers;
                var modParams = mods.ComputeEffectiveParams(isSkillCheckOrSkinTriggered: mods.ActiveModifiers.Count > 0);
                float ballDrag = effectiveDrag * (modParams.DragMultiplierPct / 100f);

                SimVec3 accel = BallPhysicsModel.ComputeMagnusAcceleration(vel, spin, BallConfig);
                accel = new SimVec3(accel.X, accel.Y - BallConfig.GravityMps2, accel.Z);
                vel = (vel + (accel * dt)) * System.Math.Max(0f, 1f - (ballDrag * dt));
                spin *= System.Math.Max(0f, 1f - (BallConfig.SpinDecay * dt));
                pos += vel * dt;

                // Bounce extra balls safely inside room bounds without triggering single-ball OOB lockout.
                bool wasOob = IsBallOutOfBounds;
                bool bouncedRoom = ResolveRoomBounds(ref pos, ref vel, dt, emitEvents: true, allowOutOfBounds: false);
                if (bouncedRoom)
                {
                    ex.MsSinceLastBounce = 0;
                    if (mods.ActiveModifiers.Count > 0 && mods.OnBounce())
                    {
                        TriggerExplosion(pos, modParams);
                    }
                }

                // Prop collisions for extra balls (preserving active modifiers such as armor/explosive).
                for (int i = 0; i < _definitions.Count; i++)
                {
                    if (_shattered[i]) continue;
                    var prop = _definitions[i];
                    SimVec3 min = prop.Center - prop.HalfExtents;
                    SimVec3 max = prop.Center + prop.HalfExtents;
                    SimVec3 closest = SimVec3.Clamp(pos, min, max);
                    SimVec3 delta = pos - closest;
                    float sqrDist = delta.SqrMagnitude;
                    float effRadius = EnforceSkillProgression ? r * (Skill.HitboxScalePct / 100f) : r;
                    if (sqrDist > effRadius * effRadius) continue;

                    SimVec3 normal = sqrDist > 1e-6f ? delta / (float)System.Math.Sqrt(sqrDist) : ComputeFallbackNormal(pos, prop.Center);
                    float impactSpeed = System.Math.Max(0f, -SimVec3.Dot(vel, normal));
                    float totalSpeed = vel.Magnitude;
                    var mat = Materials.Get(prop.MaterialId);
                    float armorFactor = modParams.MassMultiplierPct > 100 ? (modParams.MassMultiplierPct / 130f) : 1.0f;
                    float effectiveSpeed = totalSpeed * (modParams.KnockbackMultiplierPct / 100f) * damageScale;
                    float baseBreakSpeed = prop.BreakSpeedMps ?? mat.ShatterSpeedMps;
                    float breakSpeed = baseBreakSpeed / (armorFactor * damageScale);
                    bool isBrittle = mat.Id == "glass" || mat.Id == "ceramic" || mat.Id == "porcelain" || mat.Id == "plastic";

                    if (prop.IsBreakable && (totalSpeed >= breakSpeed || effectiveSpeed >= baseBreakSpeed * 1.15f))
                    {
                        BreakPropAtIndex(i, effectiveSpeed);
                        bool pierced = mods.OnImpactEntity(isBrittle, ref vel, out _);
                        if (!pierced)
                        {
                            if (mat.PassThroughOnShatter || modParams.MassMultiplierPct >= 180)
                            {
                                float retain = modParams.MassMultiplierPct >= 180 ? 0.86f : mat.ShatterSpeedRetention;
                                vel *= retain;
                            }
                            else
                            {
                                vel = Reflect(vel, normal, mat.Restitution) * mat.ShatterSpeedRetention;
                                pos = closest + (normal * (r + 0.01f));
                            }
                        }
                        if (modParams.ExplosiveRadiusCm > 0 && !mods.FuseDetonated && mods.OnFuseExpire(out _, out _))
                        {
                            TriggerExplosion(prop.Center, modParams);
                        }
                    }
                    else
                    {
                        pos = closest + (normal * (r + 0.005f));
                        vel = Reflect(vel, normal, mat.Restitution);
                        Emit(SimEventType.PropBounced, prop.PropId, closest, impactSpeed, ComboMultiplier, 0);
                        if (modParams.ExplosiveRadiusCm > 0 && !mods.FuseDetonated && mods.OnFuseExpire(out _, out _))
                        {
                            TriggerExplosion(closest, modParams);
                        }
                    }
                }

                if (vel.Magnitude < BallConfig.RestSpeedThresholdMps && pos.Y <= Bounds.Min.Y + r + 0.06f)
                {
                    restSec += dt;
                }
                else
                {
                    restSec = 0f;
                }

                bool oob =
                    pos.Y < Bounds.Min.Y - 2f || pos.Y > Bounds.Max.Y + (IsOpenFenceArena ? 12f : 4f) ||
                    pos.X < Bounds.Min.X - 2f || pos.X > Bounds.Max.X + 2f ||
                    pos.Z < Bounds.Min.Z - 2f || pos.Z > Bounds.Max.Z + 2f;

                if (oob || restSec >= BallConfig.RestRecallSeconds || flightSec >= BallConfig.MaxFlightRecallSeconds || (!wasOob && IsBallOutOfBounds))
                {
                    _extraLiveBalls.RemoveAt(bi);
                    continue;
                }

                ex.State = new BallState(pos, vel, spin, true, flightSec, restSec);
            }
        }

        private void BreakPropAtIndex(int index, float impactSpeed)
        {
            if (_shattered[index]) return;
            var prop = _definitions[index];
            _shattered[index] = true;
            ComboMultiplier += 1;
            if (ComboMultiplier > PeakComboMultiplier) PeakComboMultiplier = ComboMultiplier;

            int costDelta = prop.ReplacementCostCents * ComboMultiplier;
            TotalCostCents += costDelta;
            if (EnforceSkillProgression) Skill.AddXp(35);
            Emit(SimEventType.PropShattered, prop.PropId, prop.Center, impactSpeed, ComboMultiplier, costDelta, _activeKickId);

            if (!IsEndlessMode && RunState == RunState.Running && GetShatteredCount() >= _breakableTotal)
            {
                RunState = RunState.Won;
                Emit(SimEventType.RunWon, null, prop.Center, impactSpeed, ComboMultiplier, 0, _activeKickId);
            }
        }

        private void TriggerExplosion(SimVec3 origin, EffectiveBallParams modParams)
        {
            float damageScale = SimVec3.ClampFloat(DamageScale, 0.25f, 2.0f);
            float radiusM = (modParams.ExplosiveRadiusCm / 100f) * damageScale;
            float baseImpulse = 16f * (modParams.ExplosiveImpulsePct / 100f) * damageScale;
            Emit(SimEventType.ExplosionDetonated, null, origin, radiusM, ComboMultiplier, 0, _activeKickId);

            var nodes = new List<ExplosiveHazardNode>();
            var indexById = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < _definitions.Count; i++)
            {
                if (_shattered[i] || !_definitions[i].IsBreakable) continue;
                var prop = _definitions[i];
                nodes.Add(new ExplosiveHazardNode(prop.PropId, prop.Center, triggerRadiusMeters: 0f));
                indexById[prop.PropId] = i;
            }

            // Direct shockwave only for standard breakable props (volatile chain hazards can opt in later).
            var hits = BallModifierPipeline.ResolveChainDetonations(
                origin,
                radiusM,
                baseImpulse,
                nodes,
                maxChainDepth: 0,
                maxDetonationsPerFrame: 12);

            for (int i = 0; i < hits.Count; i++)
            {
                if (indexById.TryGetValue(hits[i].HazardId, out int propIdx))
                {
                    BreakPropAtIndex(propIdx, hits[i].ImpulseMagnitude);
                }
            }

            // Blast nearby room floor and walls inside the shockwave radius.
            float blastReach = radiusM * 1.15f;
            if (origin.Y - Bounds.Min.Y <= blastReach)
            {
                RecordSurfaceImpact(EnvironmentSurfaceKind.Floor, Bounds.FloorMaterialId, new SimVec3(origin.X, Bounds.Min.Y, origin.Z), new SimVec3(0f, 1f, 0f), baseImpulse * 0.9f, forceTag: "explosive", forceModPct: 220);
            }
            if (origin.X - Bounds.Min.X <= blastReach)
            {
                RecordSurfaceImpact(EnvironmentSurfaceKind.WallLeft, Bounds.WallMaterialId, new SimVec3(Bounds.Min.X, origin.Y, origin.Z), new SimVec3(1f, 0f, 0f), baseImpulse * 0.85f, forceTag: "explosive", forceModPct: 220);
            }
            if (Bounds.Max.X - origin.X <= blastReach)
            {
                RecordSurfaceImpact(EnvironmentSurfaceKind.WallRight, Bounds.WallMaterialId, new SimVec3(Bounds.Max.X, origin.Y, origin.Z), new SimVec3(-1f, 0f, 0f), baseImpulse * 0.85f, forceTag: "explosive", forceModPct: 220);
            }
            if (Bounds.Max.Z - origin.Z <= blastReach)
            {
                RecordSurfaceImpact(EnvironmentSurfaceKind.WallBack, Bounds.WallMaterialId, new SimVec3(origin.X, origin.Y, Bounds.Max.Z), new SimVec3(0f, 0f, -1f), baseImpulse * 0.85f, forceTag: "explosive", forceModPct: 220);
            }
            if (origin.Z - Bounds.Min.Z <= blastReach)
            {
                RecordSurfaceImpact(EnvironmentSurfaceKind.WallFront, Bounds.WallMaterialId, new SimVec3(origin.X, origin.Y, Bounds.Min.Z), new SimVec3(0f, 0f, 1f), baseImpulse * 0.85f, forceTag: "explosive", forceModPct: 220);
            }
        }

        private void RecordSurfaceImpact(
            EnvironmentSurfaceKind surface,
            string materialId,
            SimVec3 position,
            SimVec3 normal,
            float impactSpeedMps,
            string forceTag = null,
            int forceModPct = 0)
        {
            string tag = forceTag;
            int modPct = forceModPct;
            if (string.IsNullOrEmpty(tag))
            {
                tag = "plain";
                modPct = 100;
                for (int i = 0; i < ActiveModifiers.ActiveModifiers.Count; i++)
                {
                    string id = ActiveModifiers.ActiveModifiers[i].ModifierId;
                    if (id == "armored_heavy" && modPct < 260) { tag = "armored"; modPct = 260; }
                    else if (id == "explosive_release" && modPct < 220) { tag = "explosive"; modPct = 220; }
                    else if (id == "ballistic_drive" && modPct < 125) { tag = "ballistic"; modPct = 125; }
                }
            }

            if (EnvironmentDamage.ApplyImpact(surface, materialId, position, normal, impactSpeedMps, modPct, DamageScale, tag, out var outcome))
            {
                if (outcome.DeltaCostUsd > 0)
                {
                    TotalCostCents += outcome.DeltaCostUsd * 100;
                }
                if (outcome.Escalated)
                {
                    _pendingSurfaceHits.Add(outcome);
                    Emit(SimEventType.EnvironmentDamaged, $"env_{outcome.MarkId}", outcome.Position, impactSpeedMps, (int)outcome.NewStage, outcome.DeltaCostUsd * 100, _activeKickId);
                }
            }
        }

        private static SimVec3 Reflect(SimVec3 v, SimVec3 normal, float restitution)
        {
            float vn = SimVec3.Dot(v, normal);
            if (vn >= 0f) return v;
            SimVec3 tangent = v - (normal * vn);
            return tangent - (normal * (vn * restitution));
        }

        private static SimVec3 ComputeFallbackNormal(SimVec3 pos, SimVec3 center)
        {
            SimVec3 diff = pos - center;
            return diff.SqrMagnitude > 1e-6f ? diff.Normalized : SimVec3.Up;
        }

        private void Emit(
            SimEventType type,
            string? propId,
            SimVec3 pos,
            float impactSpeed,
            int combo,
            int costDelta,
            long kickId = 0)
        {
            _pendingEvents.Add(new SimEvent(Clock.TickCount, type, propId, pos, impactSpeed, combo, costDelta, kickId));
        }
    }
}
