using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Landscapes
{
    public enum LandscapeWindowState
    {
        Open = 0,
        ClosingWarning = 1,
        ClosedFinalizing = 2,
        Rotated = 3,
    }

    public sealed class EventStageConfig
    {
        public string StageId { get; }
        public string DisplayName { get; }
        public int OpenWindowSeconds { get; }
        public int MaxVisibleBalls { get; }
        public int StructureMaxHp { get; }
        public int SceneHpScalePct { get; }
        public int WobbleThresholdPct { get; }
        public string AuthorityProfileId { get; }
        public IReadOnlyList<int> SeedPoolIds { get; }

        public EventStageConfig(
            string stageId,
            string displayName,
            int openWindowSeconds,
            int maxVisibleBalls,
            int structureMaxHp,
            int sceneHpScalePct,
            int wobbleThresholdPct,
            string authorityProfileId,
            IReadOnlyList<int> seedPoolIds)
        {
            StageId = stageId;
            DisplayName = displayName;
            OpenWindowSeconds = openWindowSeconds < 10 ? 10 : openWindowSeconds;
            MaxVisibleBalls = maxVisibleBalls < 1 ? 1 : maxVisibleBalls;
            StructureMaxHp = structureMaxHp < 1 ? 1 : structureMaxHp;
            SceneHpScalePct = sceneHpScalePct < 10 ? 10 : sceneHpScalePct;
            WobbleThresholdPct = wobbleThresholdPct < 1 ? 1 : (wobbleThresholdPct > 99 ? 99 : wobbleThresholdPct);
            AuthorityProfileId = authorityProfileId;
            SeedPoolIds = seedPoolIds ?? Array.Empty<int>();
        }

        public static IReadOnlyList<EventStageConfig> DefaultStages() => new[]
        {
            new EventStageConfig("den",      "Living Room Den",   180, 24, 1200, 100, 25, "mom_den",       new[] { 104729, 108301, 112907 }),
            new EventStageConfig("yard",     "Backyard Fence",    240, 24, 1800, 120, 25, "pap_yard",      new[] { 221953, 226103, 231041 }),
            new EventStageConfig("culdesac", "Cul-de-Sac Garage", 240, 24, 2400, 140, 20, "watch_block",   new[] { 339101, 344017, 349213 }),
            new EventStageConfig("park",     "Community Park",    300, 32, 3600, 180, 20, "ranger_park",   new[] { 451207, 456011, 461009 }),
            new EventStageConfig("plaza",    "Town Plaza",        300, 36, 5000, 220, 15, "bikecop_plaza", new[] { 562111, 568003, 574109 }),
        };
    }

    public readonly struct GhostCheckpoint
    {
        public int TickInt { get; }
        public int XCm { get; }
        public int YCm { get; }
        public int ZCm { get; }
        public string BallProfileId { get; }
        public int DamageDealtInt { get; }

        public GhostCheckpoint(int tickInt, int xCm, int yCm, int zCm, string ballProfileId, int damageDealtInt)
        {
            TickInt = tickInt;
            XCm = xCm;
            YCm = yCm;
            ZCm = zCm;
            BallProfileId = ballProfileId ?? "soccer";
            DamageDealtInt = damageDealtInt < 0 ? 0 : damageDealtInt;
        }
    }

    public sealed class VisiblePresenceEntry
    {
        public string PlayerId { get; }
        public bool IsLive { get; set; }
        public bool IsFriend { get; set; }
        public int RecentDamageInt { get; set; }
        public GhostCheckpoint LatestCheckpoint { get; set; }

        public VisiblePresenceEntry(string playerId, bool isLive, bool isFriend, int recentDamageInt, GhostCheckpoint checkpoint)
        {
            PlayerId = playerId;
            IsLive = isLive;
            IsFriend = isFriend;
            RecentDamageInt = recentDamageInt;
            LatestCheckpoint = checkpoint;
        }
    }
}
