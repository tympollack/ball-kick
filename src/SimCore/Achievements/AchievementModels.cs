using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Achievements
{
    public enum AchievementComparison
    {
        Eq,
        Gte,
        Lte
    }

    public enum AchievementCriteriaType
    {
        Threshold,
        Cumulative
    }

    public sealed class AchievementDefinition
    {
        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public int Points { get; }
        public string Icon { get; }
        public string Category { get; }
        public string Rarity { get; }
        public string TrackId { get; }
        public bool AllowClientUnlock { get; }
        public AchievementCriteriaType CriteriaType { get; }
        public string Metric { get; }
        public AchievementComparison Operator { get; }
        public int TargetValue { get; }

        public AchievementDefinition(
            string id,
            string name,
            string description,
            int points,
            string icon,
            string category,
            string rarity,
            string trackId,
            bool allowClientUnlock,
            AchievementCriteriaType criteriaType,
            string metric,
            AchievementComparison op,
            int targetValue)
        {
            Id = id;
            Name = name;
            Description = description;
            Points = points;
            Icon = icon;
            Category = category;
            Rarity = rarity;
            TrackId = trackId;
            AllowClientUnlock = allowClientUnlock;
            CriteriaType = criteriaType;
            Metric = metric;
            Operator = op;
            TargetValue = targetValue;
        }
    }

    public sealed class AchievementUnlockEvent
    {
        public string AchievementId { get; }
        public string Name { get; }
        public string Rarity { get; }
        public int Points { get; }
        public string Metric { get; }
        public int ObservedValue { get; }
        public string IdempotencyKey { get; }
        public long UnlockedAtUtcMs { get; }

        public AchievementUnlockEvent(
            string achievementId,
            string name,
            string rarity,
            int points,
            string metric,
            int observedValue,
            string idempotencyKey,
            long unlockedAtUtcMs)
        {
            AchievementId = achievementId;
            Name = name;
            Rarity = rarity;
            Points = points;
            Metric = metric;
            ObservedValue = observedValue;
            IdempotencyKey = idempotencyKey;
            UnlockedAtUtcMs = unlockedAtUtcMs;
        }
    }

    /// <summary>
    /// Mirror of canonical server-verified achievements seeded in hub.achievements
    /// and aligned with @digitalcanopy/achievements schemas.
    /// </summary>
    public static class BallKickAchievementCatalog
    {
        public static IReadOnlyList<AchievementDefinition> CreateDefault() => new[]
        {
            new AchievementDefinition("ballkick:first_break", "Oops, My Bad", "Break your very first prop in any clean run.", 25, "sparkles", "milestone", "common", "wrecking_101", false, AchievementCriteriaType.Cumulative, "propsBroken", AchievementComparison.Gte, 1),
            new AchievementDefinition("ballkick:heavy_hitter", "Insurance Nightmare", "Rack up $2,500 or more in damage during a single clean run.", 100, "flame", "mastery", "rare", "wrecking_101", false, AchievementCriteriaType.Threshold, "runDamageUsd", AchievementComparison.Gte, 2500),
            new AchievementDefinition("ballkick:chain_starter", "Pinball Panic", "Reach a 3x bank-shot or destruction combo multiplier.", 75, "zap", "mastery", "uncommon", "trick_shots", false, AchievementCriteriaType.Threshold, "comboMultiplier", AchievementComparison.Gte, 3),
            new AchievementDefinition("ballkick:wall_breacher", "Open Concept", "Punch a clean breach hole right through a room wall.", 100, "hammer", "exploration", "rare", "wrecking_101", false, AchievementCriteriaType.Cumulative, "wallsBreached", AchievementComparison.Gte, 1),
            new AchievementDefinition("ballkick:smack_master", "KA-SMACK!", "Nail a Tier 4 live-ball skill check.", 150, "bolt", "speed", "epic", "trick_shots", false, AchievementCriteriaType.Threshold, "smackTierMax", AchievementComparison.Gte, 4),
            new AchievementDefinition("ballkick:air_combo_ace", "Bicycle Bandit", "Land a mid-air jump combo kick on a moving ball.", 100, "wind", "mastery", "rare", "trick_shots", false, AchievementCriteriaType.Cumulative, "aerialCombos", AchievementComparison.Gte, 1),
            new AchievementDefinition("ballkick:knee_capper", "Cardboard Shin Guards", "Tag a pursuing authority figure in the knees with a live ball.", 75, "shield-alert", "secret", "uncommon", "chaos_crew", false, AchievementCriteriaType.Cumulative, "kneeShots", AchievementComparison.Gte, 1),
            new AchievementDefinition("ballkick:eight_ball_oracle", "Signs Point to Chaos", "Trigger a Magic 8-Ball fortune reveal during a run.", 50, "orbit", "secret", "uncommon", "chaos_crew", false, AchievementCriteriaType.Threshold, "eightBallFortunes", AchievementComparison.Gte, 1),
            new AchievementDefinition("ballkick:final_straw", "Final Straw", "Deliver the collapsing blow to the shared Daily Event room structure.", 200, "trophy", "community", "legendary", "daily_events", false, AchievementCriteriaType.Cumulative, "finalStrawCount", AchievementComparison.Gte, 1),
            new AchievementDefinition("ballkick:daily_regular", "Neighborhood Regular", "Complete 3 clean runs inside the shared Daily Event room.", 100, "calendar-check", "community", "rare", "daily_events", false, AchievementCriteriaType.Cumulative, "dailyEventsCompleted", AchievementComparison.Gte, 3),
            new AchievementDefinition("ballkick:step_walker_1k", "Warm-Up Walk", "Sync 1,000 lifetime real-world steps into Ball-Kick.", 50, "footprints", "milestone", "common", "phygital_steps", false, AchievementCriteriaType.Cumulative, "lifetimeSteps", AchievementComparison.Gte, 1000),
            new AchievementDefinition("ballkick:step_runner_10k", "Block Captain", "Sync 10,000 lifetime real-world steps into Ball-Kick.", 150, "activity", "milestone", "epic", "phygital_steps", false, AchievementCriteriaType.Cumulative, "lifetimeSteps", AchievementComparison.Gte, 10000)
        };
    }
}
