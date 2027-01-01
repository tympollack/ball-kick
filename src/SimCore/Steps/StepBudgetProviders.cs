namespace BallKick.SimCore.Steps
{
    public enum StepProviderKind
    {
        Mock = 0,
        DevicePedometer = 1,
        HealthOsOptIn = 2,
    }

    public enum StepPermissionState
    {
        Unknown = 0,
        Granted = 1,
        Denied = 2,
        NotOptedIn = 3,
    }

    public readonly struct StepReading
    {
        public int DailyBucketKey { get; }
        public int ReportedSteps { get; }
        public int Revision { get; }
        public string Source { get; }
        public StepPermissionState PermissionState { get; }
        public bool IsAvailable { get; }

        public StepReading(
            int dailyBucketKey,
            int reportedSteps,
            int revision,
            string source,
            StepPermissionState permissionState,
            bool isAvailable)
        {
            DailyBucketKey = dailyBucketKey;
            ReportedSteps = reportedSteps < 0 ? 0 : reportedSteps;
            Revision = revision < 1 ? 1 : revision;
            Source = string.IsNullOrWhiteSpace(source) ? "unknown" : source;
            PermissionState = permissionState;
            IsAvailable = isAvailable;
        }
    }

    /// <summary>
    /// Pluggable sensor/health step source contract. Zero background tracking unless
    /// explicitly enabled by the player; permission denial falls back gracefully so
    /// Room Trials remain freely playable. Zero UnityEngine dependencies.
    /// </summary>
    public interface IStepBudgetProvider
    {
        StepProviderKind Kind { get; }
        string SourceName { get; }
        StepPermissionState PermissionState { get; }
        bool BackgroundTrackingEnabled { get; }
        StepPermissionState RequestPermission(bool allowBackgroundTracking = false);
        StepReading ReadDailySteps(int dailyBucketKey);
    }

    /// <summary>
    /// Explicit offline sandbox / test step provider with deterministic step injection.
    /// </summary>
    public sealed class MockStepProvider : IStepBudgetProvider
    {
        private int _reportedSteps;
        private int _revision = 1;

        public StepProviderKind Kind => StepProviderKind.Mock;
        public string SourceName => "mock";
        public StepPermissionState PermissionState { get; private set; } = StepPermissionState.Granted;
        public bool BackgroundTrackingEnabled { get; private set; }

        public void SetSteps(int steps, int? revisionOverride = null)
        {
            _reportedSteps = steps < 0 ? 0 : steps;
            _revision = revisionOverride.HasValue && revisionOverride.Value >= 1
                ? revisionOverride.Value
                : _revision + 1;
        }

        public void AddSteps(int delta)
        {
            if (delta == 0) return;
            int next = _reportedSteps + delta;
            _reportedSteps = next < 0 ? 0 : next;
            _revision++;
        }

        public StepPermissionState RequestPermission(bool allowBackgroundTracking = false)
        {
            PermissionState = StepPermissionState.Granted;
            BackgroundTrackingEnabled = allowBackgroundTracking;
            return PermissionState;
        }

        public StepReading ReadDailySteps(int dailyBucketKey)
        {
            return new StepReading(
                dailyBucketKey,
                _reportedSteps,
                _revision,
                SourceName,
                PermissionState,
                isAvailable: PermissionState == StepPermissionState.Granted);
        }
    }

    /// <summary>
    /// Default low-friction device pedometer adapter. Falls back gracefully if denied
    /// so players can always enjoy Room Trials freely with zero background tracking.
    /// </summary>
    public sealed class DevicePedometerProvider : IStepBudgetProvider
    {
        private readonly bool _simulateDenied;
        private int _hardwareSteps;
        private int _revision = 1;

        public StepProviderKind Kind => StepProviderKind.DevicePedometer;
        public string SourceName => "pedometer";
        public StepPermissionState PermissionState { get; private set; } = StepPermissionState.Unknown;
        public bool BackgroundTrackingEnabled { get; private set; }

        public DevicePedometerProvider(bool simulateDenied = false)
        {
            _simulateDenied = simulateDenied;
        }

        public void IngestSensorSample(int dailyTotalSteps)
        {
            if (PermissionState != StepPermissionState.Granted) return;
            _hardwareSteps = dailyTotalSteps < 0 ? 0 : dailyTotalSteps;
            _revision++;
        }

        public StepPermissionState RequestPermission(bool allowBackgroundTracking = false)
        {
            PermissionState = _simulateDenied ? StepPermissionState.Denied : StepPermissionState.Granted;
            BackgroundTrackingEnabled = PermissionState == StepPermissionState.Granted && allowBackgroundTracking;
            return PermissionState;
        }

        public StepReading ReadDailySteps(int dailyBucketKey)
        {
            bool granted = PermissionState == StepPermissionState.Granted;
            return new StepReading(
                dailyBucketKey,
                granted ? _hardwareSteps : 0,
                _revision,
                SourceName,
                PermissionState,
                isAvailable: granted);
        }
    }

    /// <summary>
    /// Opt-in HealthKit / Health Connect adapter. Starts NotOptedIn with zero
    /// background tracking until explicitly enabled and granted by the player.
    /// </summary>
    public sealed class HealthOsSyncProvider : IStepBudgetProvider
    {
        private readonly bool _simulateDenied;
        private int _osSteps;
        private int _revision = 1;

        public StepProviderKind Kind => StepProviderKind.HealthOsOptIn;
        public string SourceName => "health_os";
        public StepPermissionState PermissionState { get; private set; } = StepPermissionState.NotOptedIn;
        public bool BackgroundTrackingEnabled { get; private set; }

        public HealthOsSyncProvider(bool simulateDenied = false)
        {
            _simulateDenied = simulateDenied;
        }

        public void OptOut()
        {
            PermissionState = StepPermissionState.NotOptedIn;
            BackgroundTrackingEnabled = false;
            _osSteps = 0;
            _revision++;
        }

        public void IngestHealthOsTotal(int dailyTotalSteps, int revision)
        {
            if (PermissionState != StepPermissionState.Granted) return;
            _osSteps = dailyTotalSteps < 0 ? 0 : dailyTotalSteps;
            if (revision >= 1) _revision = revision;
            else _revision++;
        }

        public StepPermissionState RequestPermission(bool allowBackgroundTracking = false)
        {
            PermissionState = _simulateDenied ? StepPermissionState.Denied : StepPermissionState.Granted;
            BackgroundTrackingEnabled = PermissionState == StepPermissionState.Granted && allowBackgroundTracking;
            return PermissionState;
        }

        public StepReading ReadDailySteps(int dailyBucketKey)
        {
            bool granted = PermissionState == StepPermissionState.Granted;
            return new StepReading(
                dailyBucketKey,
                granted ? _osSteps : 0,
                _revision,
                SourceName,
                PermissionState,
                isAvailable: granted);
        }
    }
}
