using System;
using System.Collections.Generic;

namespace BallKick.SimCore.Broadcast
{
    public static class BallKickPrestigeTitles
    {
        public const string RicochetMenace = "RICOCHET_MENACE";
        public const string ZeroWaste = "ZERO_WASTE";
        public const string ChainReactor = "CHAIN_REACTOR";
        public const string SniperVolley = "SNIPER_VOLLEY";
    }

    public readonly struct MiracleSeedSnapshot
    {
        public readonly string RoomId;
        public readonly int DailyBucketYyyyMmDd;
        public readonly ulong Seed;
        public readonly int MinBankBounces;
        public readonly int TargetDamageUsdCents;
        public readonly string ChallengeUrl;

        public MiracleSeedSnapshot(
            string roomId,
            int dailyBucketYyyyMmDd,
            ulong seed,
            int minBankBounces,
            int targetDamageUsdCents,
            string challengeUrl)
        {
            RoomId = roomId;
            DailyBucketYyyyMmDd = dailyBucketYyyyMmDd;
            Seed = seed;
            MinBankBounces = minBankBounces;
            TargetDamageUsdCents = targetDamageUsdCents;
            ChallengeUrl = challengeUrl;
        }
    }

    /// <summary>
    /// Integrates @digitalcanopy/reels-engine daily challenge seeds, MiracleSeedSnapshot URLs,
    /// deterministic starting room layout selection, and prestige title unlocks.
    /// </summary>
    public static class DailyChallengeSeedBridge
    {
        public const string ProductionHost = "ballkick.sunshade.icu";
        public const string StagingHost = "ballkick-stag.sunshade.icu";

        /// <summary>
        /// Derives a globally shared deterministic 64-bit seed from a UTC date bucket (YYYYMMDD) and room id.
        /// Uses integer FNV-1a + SplitMix64 mixing so every client gets the exact same layout.
        /// </summary>
        public static ulong ComputeDailySeed(int utcBucketYyyyMmDd, string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId))
            {
                throw new ArgumentException("RoomId is required.", nameof(roomId));
            }

            ulong hash = 14695981039346656037UL;
            hash ^= (ulong)(uint)utcBucketYyyyMmDd;
            hash *= 1099511628211UL;

            string normalized = roomId.Trim().ToLowerInvariant();
            for (int i = 0; i < normalized.Length; i++)
            {
                hash ^= normalized[i];
                hash *= 1099511628211UL;
            }

            // SplitMix64 finalizer for strong avalanche across adjacent days.
            ulong z = hash + 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>
        /// Produces a deterministic prop-placement order from a room seed so two clients
        /// opening the same MiracleSeedSnapshot reproduce the exact starting room layout.
        /// </summary>
        public static int[] DerivePropLayoutOrder(ulong seed, int propCount)
        {
            if (propCount < 0) throw new ArgumentOutOfRangeException(nameof(propCount));
            var order = new int[propCount];
            for (int i = 0; i < propCount; i++) order[i] = i;

            ulong state = seed == 0 ? 0x517CC1B727220A95UL : seed;
            for (int i = propCount - 1; i > 0; i--)
            {
                state = NextUInt64(state);
                int j = (int)(state % (ulong)(i + 1));
                int tmp = order[i];
                order[i] = order[j];
                order[j] = tmp;
            }
            return order;
        }

        public static MiracleSeedSnapshot CreateMiracleSnapshot(
            string roomId,
            int utcBucketYyyyMmDd,
            ulong seed,
            int minBankBounces,
            int targetDamageUsdCents,
            bool isStaging = false)
        {
            if (string.IsNullOrWhiteSpace(roomId))
            {
                throw new ArgumentException("RoomId is required.", nameof(roomId));
            }
            string host = isStaging ? StagingHost : ProductionHost;
            string encodedRoom = Uri.EscapeDataString(roomId);
            string url =
                $"https://{host}/daily?seed={seed:X16}&room={encodedRoom}&day={utcBucketYyyyMmDd}&bounces={System.Math.Max(0, minBankBounces)}&dmg={System.Math.Max(0, targetDamageUsdCents)}";

            return new MiracleSeedSnapshot(
                roomId,
                utcBucketYyyyMmDd,
                seed,
                System.Math.Max(0, minBankBounces),
                System.Math.Max(0, targetDamageUsdCents),
                url);
        }

        public static bool TryParseMiracleSeedUrl(string challengeUrl, out MiracleSeedSnapshot snapshot)
        {
            snapshot = default;
            if (!Uri.TryCreate(challengeUrl, UriKind.Absolute, out Uri? uri)) return false;

            string query = uri.Query;
            if (string.IsNullOrEmpty(query) || query.Length < 2) return false;

            var parts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string pair in query.Substring(1).Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq <= 0) continue;
                string k = Uri.UnescapeDataString(pair.Substring(0, eq));
                string v = Uri.UnescapeDataString(pair.Substring(eq + 1));
                parts[k] = v;
            }

            if (!parts.TryGetValue("seed", out string seedHex)
                || !ulong.TryParse(seedHex, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out ulong seed))
            {
                return false;
            }

            if (!parts.TryGetValue("room", out string roomId) || string.IsNullOrWhiteSpace(roomId))
            {
                return false;
            }

            int day = 0;
            if (parts.TryGetValue("day", out string dayStr)) int.TryParse(dayStr, out day);
            int bounces = 0;
            if (parts.TryGetValue("bounces", out string bStr)) int.TryParse(bStr, out bounces);
            int dmg = 0;
            if (parts.TryGetValue("dmg", out string dStr)) int.TryParse(dStr, out dmg);

            snapshot = new MiracleSeedSnapshot(roomId, day, seed, System.Math.Max(0, bounces), System.Math.Max(0, dmg), challengeUrl);
            return true;
        }

        public static IReadOnlyList<string> EvaluatePrestigeTitles(
            int maxBankBouncesInOneShot,
            int kicksUsed,
            int totalProps,
            int propsBroken,
            int maxExplosionChainDepth,
            int airComboHits)
        {
            var unlocked = new List<string>();
            if (maxBankBouncesInOneShot >= 5) unlocked.Add(BallKickPrestigeTitles.RicochetMenace);
            if (totalProps > 0 && propsBroken >= totalProps && kicksUsed <= 1) unlocked.Add(BallKickPrestigeTitles.ZeroWaste);
            if (maxExplosionChainDepth >= 3) unlocked.Add(BallKickPrestigeTitles.ChainReactor);
            if (airComboHits >= 3) unlocked.Add(BallKickPrestigeTitles.SniperVolley);
            return unlocked;
        }

        private static ulong NextUInt64(ulong state)
        {
            state += 0x9E3779B97F4A7C15UL;
            ulong z = state;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }
}
