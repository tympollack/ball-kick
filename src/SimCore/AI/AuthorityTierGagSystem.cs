using System;

namespace BallKick.SimCore.AI
{
    public enum AuthorityTierGagKind
    {
        None = 0,
        FoamSwap = 1,
        FenceFetch = 2,
        CautionCones = 3,
        Impound = 4
    }

    public readonly struct AuthorityGagOutcome
    {
        public AuthorityTierGagKind Kind { get; }
        public int DurationMs { get; }
        public int DamageScalePct { get; }
        public int MoveSpeedScalePct { get; }
        public bool ShouldRecallBall { get; }
        public bool BlocksKicking { get; }
        public string Headline { get; }

        public AuthorityGagOutcome(
            AuthorityTierGagKind kind,
            int durationMs,
            int damageScalePct,
            int moveSpeedScalePct,
            bool shouldRecallBall,
            bool blocksKicking,
            string headline)
        {
            Kind = kind;
            DurationMs = durationMs;
            DamageScalePct = damageScalePct;
            MoveSpeedScalePct = moveSpeedScalePct;
            ShouldRecallBall = shouldRecallBall;
            BlocksKicking = blocksKicking;
            Headline = headline ?? string.Empty;
        }
    }

    /// <summary>
    /// Signature room-tier hassles triggered when an authority figure tags the
    /// player during a chase (strictly gated off in calm Backyard Toy Mode).
    /// Zero UnityEngine dependencies.
    /// </summary>
    public sealed class AuthorityTierGagSystem
    {
        public AuthorityTierGagKind ActiveGag { get; private set; } = AuthorityTierGagKind.None;
        public int RemainingMs { get; private set; }
        public int CooldownMs { get; private set; }
        public int DamageScalePct { get; private set; } = 100;
        public int MoveSpeedScalePct { get; private set; } = 100;
        public bool BlocksKicking { get; private set; }
        public string ActiveHeadline { get; private set; } = string.Empty;

        public static AuthorityTierGagKind ResolveGagForAuthority(string authorityId)
        {
            switch (authorityId)
            {
                case "mom_den": return AuthorityTierGagKind.FoamSwap;
                case "pap_yard": return AuthorityTierGagKind.FenceFetch;
                case "watch_block": return AuthorityTierGagKind.CautionCones;
                case "ranger_park":
                case "bikecop_plaza": return AuthorityTierGagKind.Impound;
                default: return AuthorityTierGagKind.FoamSwap;
            }
        }

        public bool TryTriggerCatchGag(string authorityId, bool chaosEnabled, out AuthorityGagOutcome outcome)
        {
            outcome = default;
            if (!chaosEnabled || CooldownMs > 0) return false;

            var kind = ResolveGagForAuthority(authorityId);
            switch (kind)
            {
                case AuthorityTierGagKind.FoamSwap:
                    outcome = new AuthorityGagOutcome(kind, 8000, 20, 100, shouldRecallBall: false, blocksKicking: false, "FOAM BALL SWAP!");
                    break;
                case AuthorityTierGagKind.FenceFetch:
                    outcome = new AuthorityGagOutcome(kind, 3000, 100, 100, shouldRecallBall: true, blocksKicking: false, "GO FETCH IT!");
                    break;
                case AuthorityTierGagKind.CautionCones:
                    outcome = new AuthorityGagOutcome(kind, 5000, 100, 60, shouldRecallBall: false, blocksKicking: false, "CAUTION CONES!");
                    break;
                case AuthorityTierGagKind.Impound:
                    outcome = new AuthorityGagOutcome(kind, 4000, 100, 100, shouldRecallBall: true, blocksKicking: true, "BALL IMPOUNDED!");
                    break;
                default:
                    return false;
            }

            ActiveGag = outcome.Kind;
            RemainingMs = outcome.DurationMs;
            CooldownMs = outcome.DurationMs + 3500;
            DamageScalePct = outcome.DamageScalePct;
            MoveSpeedScalePct = outcome.MoveSpeedScalePct;
            BlocksKicking = outcome.BlocksKicking;
            ActiveHeadline = outcome.Headline;
            return true;
        }

        public void Step(int deltaMs)
        {
            if (deltaMs <= 0) return;
            if (CooldownMs > 0) CooldownMs = System.Math.Max(0, CooldownMs - deltaMs);
            if (RemainingMs > 0)
            {
                RemainingMs = System.Math.Max(0, RemainingMs - deltaMs);
                if (RemainingMs == 0)
                {
                    ClearActiveEffect();
                }
            }
        }

        public void ClearActiveEffect()
        {
            ActiveGag = AuthorityTierGagKind.None;
            RemainingMs = 0;
            DamageScalePct = 100;
            MoveSpeedScalePct = 100;
            BlocksKicking = false;
            ActiveHeadline = string.Empty;
        }

        public void Reset()
        {
            ClearActiveEffect();
            CooldownMs = 0;
        }
    }
}
