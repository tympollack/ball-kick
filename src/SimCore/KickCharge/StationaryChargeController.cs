namespace BallKick.SimCore.KickCharge
{
    /// <summary>
    /// Integer-only stationary kick charge controller (gentle tap to full punt
    /// with soft peak wobble clamp). Always emits strictly dry feedback:
    /// tierId = 0, smackWord = "", heatSpikeInt = 0, releasePayload = None.
    /// </summary>
    public sealed class StationaryChargeController
    {
        // Integer curve table for "linear_then_firm" mapping deciles 0..10 to 0..100%.
        private static readonly int[] LinearThenFirmTable = { 0, 8, 16, 25, 35, 46, 58, 70, 82, 92, 100 };

        public StationaryChargeConfig Config { get; private set; }
        public bool IsCharging { get; private set; }
        public int HoldMs { get; private set; }
        public int PowerPct { get; private set; }
        public int WobbleOffsetPct { get; private set; }

        public StationaryChargeController(StationaryChargeConfig config)
        {
            Config = config;
        }

        public void UpdateConfig(StationaryChargeConfig config)
        {
            Config = config;
        }

        public void Begin()
        {
            IsCharging = true;
            HoldMs = 0;
            PowerPct = Config.MinPowerPct;
            WobbleOffsetPct = 0;
        }

        public void AdvanceMs(int deltaMs)
        {
            if (!IsCharging || deltaMs <= 0) return;
            HoldMs += deltaMs;
            PowerPct = ComputePowerPct(HoldMs);

            if (HoldMs > Config.FullChargeMs && Config.OverchargePolicy == "clamp_peak_wobble" && Config.PeakWobbleAmplitudePct > 0)
            {
                int over = HoldMs - Config.FullChargeMs;
                int phase = (over / 120) % 2;
                WobbleOffsetPct = phase == 0 ? Config.PeakWobbleAmplitudePct : -Config.PeakWobbleAmplitudePct;
            }
            else
            {
                WobbleOffsetPct = 0;
            }
        }

        public KickReleaseOutcome Cancel()
        {
            IsCharging = false;
            HoldMs = 0;
            PowerPct = 0;
            WobbleOffsetPct = 0;
            return new KickReleaseOutcome(
                KickContext.StationaryRegular,
                powerPct: 0,
                tierId: 0,
                smackWord: string.Empty,
                smackScalePct: 0,
                damageMultiplierInt: 1,
                hitstopTicks: 0,
                heatSpikeInt: 0,
                releasePayload: ReleasePayloadKind.None,
                wasCancelled: true);
        }

        public KickReleaseOutcome Release(bool inCancelZone = false)
        {
            if (!IsCharging || inCancelZone)
            {
                return Cancel();
            }

            int finalPower = ComputePowerPct(HoldMs);
            IsCharging = false;
            HoldMs = 0;
            PowerPct = 0;
            WobbleOffsetPct = 0;

            return new KickReleaseOutcome(
                KickContext.StationaryRegular,
                powerPct: finalPower,
                tierId: 0,
                smackWord: string.Empty,
                smackScalePct: 0,
                damageMultiplierInt: 1,
                hitstopTicks: 0,
                heatSpikeInt: 0,
                releasePayload: ReleasePayloadKind.None);
        }

        public int ComputePowerPct(int holdMs)
        {
            if (holdMs <= Config.QuickTapMaxMs)
            {
                return Config.MinPowerPct;
            }

            int span = Config.FullChargeMs - Config.QuickTapMaxMs;
            if (span <= 0)
            {
                return Config.MaxPowerPct;
            }

            int elapsed = holdMs - Config.QuickTapMaxMs;
            if (elapsed >= span)
            {
                return Config.MaxPowerPct;
            }

            int curvePct;
            if (Config.ChargeCurveMode == "linear")
            {
                curvePct = (elapsed * 100) / span;
            }
            else
            {
                int scaled = (elapsed * 1000) / span;
                int idx = scaled / 100;
                int rem = scaled % 100;
                if (idx >= 10)
                {
                    curvePct = 100;
                }
                else
                {
                    int a = LinearThenFirmTable[idx];
                    int b = LinearThenFirmTable[idx + 1];
                    curvePct = a + (((b - a) * rem) / 100);
                }
            }

            int range = Config.MaxPowerPct - Config.MinPowerPct;
            return Config.MinPowerPct + ((range * curvePct) / 100);
        }
    }
}
