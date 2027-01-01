using System;
using System.Collections.Generic;
using BallKick.Game.Client.AI;
using BallKick.Game.Client.Audio;
using BallKick.Game.Client.Avatar;
using BallKick.Game.Client.CameraRig;
using BallKick.SimCore.Achievements;
using BallKick.SimCore.AI;
using BallKick.SimCore.Audio;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Config;
using BallKick.SimCore.Destruction;
using BallKick.SimCore.DevTriggers;
using BallKick.SimCore.Feedback;
using BallKick.SimCore.Hazards;
using BallKick.SimCore.Hub;
using BallKick.SimCore.KickCharge;
using BallKick.SimCore.Landscapes;
using BallKick.SimCore.Levels;
using BallKick.SimCore.Math;
using BallKick.SimCore.Modifiers;
using BallKick.SimCore.Movement;
using BallKick.SimCore.Multiplayer;
using BallKick.SimCore.Progression;
using BallKick.SimCore.Random;
using BallKick.SimCore.Scoring;
using BallKick.SimCore.Simulation;
using BallKick.SimCore.Skins;
using BallKick.SimCore.Steps;
using BallKick.SimCore.Trials;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BallKick.Game
{
    /// <summary>
    /// Thin Unity presentation driver for Ball-Kick's 3-room vertical slice
    /// (Living Room, Backyard Fence, Suburban Garage). Connects pure-C# SimCore,
    /// DestructionSolver, DestructionLedgerReducer, and TimeTrialSessionController
    /// with zero raw binaries and explicit BALLKICK_MOCK_MODE=true opt-in.
    /// </summary>
    public sealed class BallKickDemoController : MonoBehaviour
    {
        private const int ShardPoolSize = 96;
        private const int ArcDotCount = 26;

        public SimulationWorld World { get; private set; }
        public ConfigRegistry Config { get; private set; }
        public PlayerMover Player { get; private set; }
        public AuthorityChaseFSM Authority { get; private set; }
        public bool ChaosEnabled { get; set; } = true;
        public StationaryChargeController StationaryCharge { get; private set; }
        public LiveBallSkillCheckStateMachine SkillCheck { get; private set; }
        public LiveBallGateConfig LiveBallGate { get; private set; } = LiveBallGateConfig.Default;
        public DestructionSolver Solver { get; private set; }
        public DestructionLedgerReducer Ledger { get; private set; }
        public TimeTrialSessionController Trial { get; private set; }
        public BallModifierPipeline Modifiers { get; private set; }
        public FenceBirdFlock BackyardBirds { get; private set; }
        public LoadoutProgression Progression { get; private set; }
        public RoomDefinition CurrentRoom { get; private set; }
        public AppScreen CurrentScreen { get; private set; } = AppScreen.MainMenu;
        public GamePlayMode CurrentPlayMode { get; private set; } = GamePlayMode.DailyEvent;
        public int ActiveDailyBucketKey { get; private set; }
        public string ActiveModifierPreset { get; private set; } = "plain";
        public bool MagicEightBallEquipped { get; private set; }
        public MagicEightBallConfig EightBallConfig { get; private set; }
        public ShellWearTracker EightBallWear { get; private set; }
        public EightBallFortuneResolver EightBallFortunes { get; private set; }
        public GhostModifierState GhostMod { get; private set; }
        public SkinTelemetryRingBuffer SkinTelemetry { get; private set; }
        public LandscapeWindowController WindowController { get; private set; }
        public StructureHealthResolver SharedStructure { get; private set; }
        public RoomPresenceBridge Presence { get; private set; }
        public RoomTriggerBus TriggerBus { get; private set; }
        public AchievementEvaluator Achievements { get; private set; }
        public SharedRoomSessionController SharedSession { get; private set; }
        public DailyEventHighlightsService DailyHighlights { get; private set; }
        public AuthorityTierGagSystem TierGags { get; private set; }
        public TargetPracticeController TargetPractice { get; private set; } = new TargetPracticeController();
        public KickerStatsTracker SessionStats { get; private set; } = new KickerStatsTracker();
        public HubApiService HubApi { get; private set; }
        private OfflineMockHubApiTransport _hubMockTransport;
        public IStepBudgetProvider StepProvider { get; private set; }
        public StepBudgetLedger StepLedger { get; private set; }
        public CadenceChapterGovernor CadenceGovernor { get; private set; }
        public AudioImpactController ImpactAudio { get; private set; }
        public JuiceFeedbackController Juice { get; private set; }
        private ProceduralAudioBackend _audioBackend;
        public KickerSkillProgression PlayerSkill { get; private set; } = new KickerSkillProgression();
        public bool UsingRealtimeTransport { get; private set; }
        public bool IsDevOverlayOpen { get; set; }
        private bool _showHighlightsPanel;
        private bool _showStatsPanel;
        private bool _hasPrevPlayerPos;
        private SimVec3 _prevPlayerPos;
        private bool _hasPrevBallPos;
        private SimVec3 _prevBallPos;
        private GameObject _backWindowGlassGo;
        private GameObject _backWindowOpenGo;
        private int _runDailyBucketKey;
        private bool _runWasEverTuningDirty;
        private bool _sessionSkillTaintedByDev;
        public float DamageScale { get; set; } = 1.0f;
        public int CurrentRoomIndex { get; private set; }
        public bool ReduceMotion { get; set; }
        public bool IsCharging { get; private set; }
        public bool IsInCancelZone { get; private set; }
        public float CurrentCharge01 { get; private set; }
        public float CurrentAimX { get; private set; }
        public float CurrentSpin { get; private set; }

        private IReadOnlyList<RoomDefinition> _rooms;
        private Transform _worldRoot;
        private GameObject _roomContainer;
        private Transform _ballVisual;
        private Camera _cam;
        private Vector3 _baseCamPos;
        private Quaternion _baseCamRot;
        private float _baseFov = 58f;

        private readonly Dictionary<string, GameObject> _propObjects = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, Material> _shardMaterials = new Dictionary<string, Material>();
        private readonly List<GameObject> _arcDots = new List<GameObject>();
        private readonly List<GameObject> _birdVisuals = new List<GameObject>();
        private readonly List<GameObject> _extraBallVisuals = new List<GameObject>();
        private Material _extraBallBodyMat;
        private Material _extraBallStripeMat;
        private int _spawnedBallCounter;
        private readonly List<GameObject> _practiceTargetVisuals = new List<GameObject>();
        private Material _targetOuterMat;
        private Material _targetMidMat;
        private Material _targetBullseyeMat;
        private readonly List<ShardInstance> _shardPool = new List<ShardInstance>();
        private Renderer _ballRimRenderer;
        private Material _ballRimMat;
        private GameObject _shockwaveRing;
        private Material _shockwaveMat;
        private readonly Dictionary<int, GameObject> _envDecals = new Dictionary<int, GameObject>();
        private Transform _envDecalRoot;
        private Material _envHoleCoreMat;
        private Material _envRimLightMat;
        private Material _envDentMat;
        private Material _envScorchMat;
        private float _shockwaveTimer;
        private float _shockwaveDuration = 0.42f;
        private float _shockwaveMaxDiameter = 5.6f;
        private readonly List<Material> _runtimeMaterials = new List<Material>();
        private readonly List<Material> _roomMaterials = new List<Material>();
        private readonly HoldAimKickBuilder _kickBuilder = new HoldAimKickBuilder(cancelThreshold: 0.08f, maxDragUnits: 165f);
        private NormalizedDragAimBuilder _dragAim;
        private KickerAvatarRig _avatarRig;
        private AuthorityFigureView _authorityView;
        private OverShoulderFollowCamera _followCam;
        private GameObject _groundAimArrow;
        private Material _groundAimArrowMat;
        private Vector3 _currentAimDirXZ = Vector3.forward;
        private AppScreen _settingsReturnScreen = AppScreen.MainMenu;
        private bool _showTuningDrawer;
        private bool _comboArmedThisCharge;
        private bool _liveBallTargetArmedThisCharge;
        private string _activeSmackBanner = string.Empty;
        private float _smackBannerTimer;
        private int _smackBannerScalePct = 100;
        private string _fortunePopupText = string.Empty;
        private float _fortunePopupTimer;
        private bool _isCriticalFailBanner;
        private string _achievementToastText = string.Empty;
        private float _achievementToastTimer;
        private bool _actionSlowMoEngaged;
        private bool _awaitingChainInput;
        private int _actionComboChainCount;

        public bool IsActionSlowMoActive => CurrentScreen == AppScreen.Playing && SkillCheck != null && SkillCheck.IsActive && _actionSlowMoEngaged;
        // True bullet-time suspension (0.04x) keeps ball & player locked together across chained air combos.
        public float ActionSlowMoScale => IsActionSlowMoActive ? 0.04f : 1.0f;
        public int ActionComboChainCount => _actionComboChainCount;
        private LoopbackSharedRoomHub _loopbackHub;
        private ISharedRoomTransport _localTransport;
        private sealed class PeerBotAgent
        {
            public SharedRoomSessionController Session;
            public float Phase;
            public float OrbitRadius;
            public int NextDamageMs;
            public int TotalDamage;
            public string SkinId;
        }
        private readonly List<PeerBotAgent> _peerBots = new List<PeerBotAgent>();
        private readonly Dictionary<string, GameObject> _remotePeerVisuals = new Dictionary<string, GameObject>(StringComparer.Ordinal);
        private int _botCounter;
        private readonly HashSet<KeyCode> _guiHeldKeys = new HashSet<KeyCode>();
        private readonly HashSet<KeyCode> _guiPressedKeys = new HashSet<KeyCode>();
        private readonly Dictionary<KeyCode, float> _lastToggleUnscaledTime = new Dictionary<KeyCode, float>();
        private bool _guiJumpQueued;
        private bool _guiKickDownQueued;
        private bool _guiKickUpQueued;
        private float _lastUiScale = 1f;

        private Material _arcDotActiveMat;
        private Material _arcDotCancelMat;
        private Light _keyLight;

        private bool _mockModeEnabled;
        private string _activeRunId = string.Empty;
        private int _currentChainDepth;
        private TrialMode _selectedMode = TrialMode.ClearAllTargets;

        private Vector2 _dragStartScreen;
        private Vector2 _currentPointerDrag;
        private bool _pointerCharging;
        private bool _keyboardCharging;
        private float _keyboardCharge01;
        private float _hitstopRemaining;
        private float _shakeTrauma;
        private float _fovKick;
        private long _kickCounter = 1;
        private string _lastToast = string.Empty;
        private float _toastTimer;
        private Shader _litShader;
        private Shader _unlitShader;
        private Material _litMatTemplate;
        private Material _litTransparentMatTemplate;
        private Material _litEmissiveMatTemplate;
        private Material _litTransparentEmissiveMatTemplate;
        private Material _unlitMatTemplate;

        private GUIStyle _headerStyle;
        private GUIStyle _valueStyle;
        private GUIStyle _smallStyle;
        private GUIStyle _receiptStyle;
        private GUIStyle _bannerTitleStyle;
        private GUIStyle _buttonStyle;
        private Texture2D _whiteTex;

        private struct ShardInstance
        {
            public GameObject Go;
            public Renderer Rend;
            public long BurstId;
            public Vector3 Velocity;
            public Vector3 AngularVel;
            public float LifeRemaining;
            public float MaxLife;
            public Vector3 BaseScale;
            public bool Active;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (FindAnyObjectByType<BallKickDemoController>() != null)
            {
                return;
            }
            var host = new GameObject("BallKickDemo");
            host.AddComponent<BallKickDemoController>();
        }

        public bool TouchControlsVisible { get; set; }
        private float _touchMoveRight;
        private float _touchMoveForward;
        private bool _touchJumpQueued;
        private bool _touchKickDownQueued;
        private bool _touchKickHold;
        private bool _touchKickUpQueued;
        private bool _touchKickWasActive;
        private bool _pointerConsumedByUi;

        private sealed class GuiHitZone
        {
            public Rect Rect;
            public string Key;
            public Action OnClick;
            public Action OnHold;
        }
        private readonly List<GuiHitZone> _guiHitZones = new List<GuiHitZone>(64);
        private readonly Dictionary<string, float> _lastZoneClickTime = new Dictionary<string, float>(StringComparer.Ordinal);

        private void TryFireZone(string key, Action action)
        {
            if (action == null) return;
            float now = Time.unscaledTime;
            if (!string.IsNullOrEmpty(key) && _lastZoneClickTime.TryGetValue(key, out float last) && (now - last) < 0.12f)
            {
                return;
            }
            if (!string.IsNullOrEmpty(key)) _lastZoneClickTime[key] = now;
            action();
        }

        private void UiButton(Rect rect, string text, GUIStyle style, Action onClick)
        {
            string key = $"{text}:{Mathf.RoundToInt(rect.x)}:{Mathf.RoundToInt(rect.y)}";
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                _guiHitZones.Add(new GuiHitZone { Rect = rect, Key = key, OnClick = onClick });
            }
            if (GUI.Button(rect, text, style))
            {
                TryFireZone(key, onClick);
            }
        }

        private void UiHoldButton(Rect rect, string text, GUIStyle style, Action onHold)
        {
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                _guiHitZones.Add(new GuiHitZone { Rect = rect, OnHold = onHold });
            }
            if (GUI.RepeatButton(rect, text, style))
            {
                onHold?.Invoke();
            }
        }

        private void ProcessInputSystemUiTouches()
        {
            _pointerConsumedByUi = false;
            if (_guiHitZones.Count == 0) return;
            float scale = Mathf.Max(0.5f, _lastUiScale);

            var touch = Touchscreen.current;
            if (touch != null)
            {
                var touches = touch.touches;
                for (int t = 0; t < touches.Count; t++)
                {
                    var tc = touches[t];
                    bool pressed = tc.press.isPressed;
                    bool justPressed = tc.press.wasPressedThisFrame;
                    if (!pressed && !justPressed) continue;

                    Vector2 sp = tc.position.ReadValue();
                    Vector2 gp = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                    for (int i = _guiHitZones.Count - 1; i >= 0; i--)
                    {
                        var z = _guiHitZones[i];
                        if (!z.Rect.Contains(gp)) continue;
                        _pointerConsumedByUi = true;
                        if (pressed && z.OnHold != null) z.OnHold();
                        if (justPressed && z.OnClick != null) TryFireZone(z.Key, z.OnClick);
                        break;
                    }
                }
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool held = mouse.leftButton.isPressed;
                bool down = mouse.leftButton.wasPressedThisFrame;
                if (held || down)
                {
                    Vector2 sp = mouse.position.ReadValue();
                    Vector2 gp = new Vector2(sp.x / scale, (Screen.height - sp.y) / scale);
                    for (int i = _guiHitZones.Count - 1; i >= 0; i--)
                    {
                        var z = _guiHitZones[i];
                        if (!z.Rect.Contains(gp)) continue;
                        _pointerConsumedByUi = true;
                        if (held && z.OnHold != null) z.OnHold();
                        if (down && z.OnClick != null) TryFireZone(z.Key, z.OnClick);
                        break;
                    }
                }
            }
        }

        private static bool IsMockModeOptedIn()
        {
#if BALLKICK_WEBGL_DEMO
            return true;
#elif UNITY_WEBGL && !UNITY_EDITOR
            string absUrl = Application.absoluteURL ?? string.Empty;
            if (absUrl.IndexOf("mock=1", StringComparison.OrdinalIgnoreCase) >= 0 ||
                absUrl.IndexOf("BALLKICK_MOCK_MODE=true", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            return false;
#else
            string envVal = Environment.GetEnvironmentVariable("BALLKICK_MOCK_MODE");
            if (!string.IsNullOrWhiteSpace(envVal))
            {
                string norm = envVal.Trim().ToLowerInvariant();
                return norm == "true" || norm == "1";
            }

            try
            {
                string repoEnvPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "..", ".env"));
                if (System.IO.File.Exists(repoEnvPath))
                {
                    foreach (string line in System.IO.File.ReadAllLines(repoEnvPath))
                    {
                        string trimmed = line.Trim();
                        if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith("#")) continue;
                        int eq = trimmed.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = trimmed.Substring(0, eq).Trim();
                        if (!string.Equals(key, "BALLKICK_MOCK_MODE", StringComparison.Ordinal)) continue;
                        string val = trimmed.Substring(eq + 1).Trim().ToLowerInvariant();
                        return val == "true" || val == "1";
                    }
                }
            }
            catch (Exception)
            {
                // Fail closed when local .env cannot be read (e.g., WebGL/mobile sandboxes).
            }

            return false;
#endif
        }

        private void Awake()
        {
            TouchControlsVisible = Application.isMobilePlatform || Application.platform == RuntimePlatform.WebGLPlayer || Touchscreen.current != null;
            LoadRuntimeShaderTemplates();
            _mockModeEnabled = IsMockModeOptedIn();

            if (!_mockModeEnabled)
            {
                _cam = Camera.main;
                if (_cam != null)
                {
                    _cam.clearFlags = CameraClearFlags.SolidColor;
                    _cam.backgroundColor = Palette.ShadowDeep;
                }
                RenderSettings.skybox = null;
                return;
            }

            _worldRoot = new GameObject("BallKickWorld").transform;
            Config = new ConfigRegistry();
            Config.Changed += OnConfigChanged;
            _dragAim = new NormalizedDragAimBuilder(Config.DragAim);
            StationaryCharge = new StationaryChargeController(StationaryChargeConfig.Default);
            SkillCheck = new LiveBallSkillCheckStateMachine(SkillCheckConfig.Default);
            EightBallConfig = new MagicEightBallConfig();
            EightBallWear = new ShellWearTracker(EightBallConfig);
            EightBallFortunes = new EightBallFortuneResolver(EightBallConfig);
            GhostMod = new GhostModifierState();
            SkinTelemetry = new SkinTelemetryRingBuffer();
            WindowController = new LandscapeWindowController();
            var st = WindowController.CurrentStage;
            SharedStructure = new StructureHealthResolver(st.StructureMaxHp, st.SceneHpScalePct, st.WobbleThresholdPct);
            Presence = new RoomPresenceBridge(st.MaxVisibleBalls);
            Presence.JoinSharedRoom(WindowController.WindowId);
            Achievements = new AchievementEvaluator();
            _loopbackHub = new LoopbackSharedRoomHub();
            if (SupabaseRealtimeRoomTransport.TryCreateFromEnv(out var rtTransport))
            {
                _localTransport = rtTransport;
                UsingRealtimeTransport = true;
            }
            else
            {
                _localTransport = _loopbackHub.CreateClient();
                UsingRealtimeTransport = false;
            }
            SharedSession = new SharedRoomSessionController("local_player", "You", Presence, _localTransport);
            SharedSession.JoinRoom(WindowController.WindowId);
            _hubMockTransport = new OfflineMockHubApiTransport();
            HubApi = new HubApiService(_hubMockTransport);
            StepProvider = new DevicePedometerProvider();
            StepLedger = new StepBudgetLedger(StepLedgerConfig.Default);
            CadenceGovernor = new CadenceChapterGovernor();
            _audioBackend = gameObject.AddComponent<ProceduralAudioBackend>();
            _audioBackend.Initialize();
            ImpactAudio = new AudioImpactController(_audioBackend);
            Juice = new JuiceFeedbackController();
            TriggerBus = new RoomTriggerBus(Config);
            RegisterRoomTriggers();
            _followCam = new OverShoulderFollowCamera();
            _rooms = RoomCatalog.GetVerticalSliceRooms();
            Solver = new DestructionSolver(maxActiveDebris: ShardPoolSize);
            Ledger = new DestructionLedgerReducer(maxMultiplier: 5.0f);
            Trial = new TimeTrialSessionController(_rooms[0].RoomId, _selectedMode, _rooms[0].Par);
            Modifiers = new BallModifierPipeline();
            Progression = new LoadoutProgression();
            BackyardBirds = new FenceBirdFlock(new[]
            {
                new FenceBird("bird_0", new SimVec3(-1.8f, 2.68f, 7.65f)),
                new FenceBird("bird_1", new SimVec3(-0.6f, 2.68f, 7.65f)),
                new FenceBird("bird_2", new SimVec3(0.6f, 2.68f, 7.65f)),
                new FenceBird("bird_3", new SimVec3(1.8f, 2.68f, 7.65f)),
            });

            SetupLightingAndCamera();
            BuildBallVisual();
            BuildAvatarRig();
            BuildAuthorityView();
            BuildGroundAimArrow();
            BuildAimArcDots();
            BuildShardPool();
            BuildShockwaveRing();
            BuildEnvDecalSystem();
            ActiveDailyBucketKey = DailyEventSelector.ComputeBucketKey(DateTime.UtcNow, Config.DailyEventRules.ResetUtcHour);
            DailyHighlights = new DailyEventHighlightsService(ActiveDailyBucketKey, Config.DailyEventRules.ResetUtcHour, Config.DailyEventRules.EmptyBoardParScoreInt);
            TierGags = new AuthorityTierGagSystem();
            int dailyRoom = DailyEventSelector.SelectStageIndex(ActiveDailyBucketKey, _rooms.Count);
            LoadRoom(dailyRoom, _selectedMode);
            CurrentScreen = AppScreen.MainMenu;
        }

        public void StartPlayMode(GamePlayMode mode, int roomIndex = -1)
        {
            CurrentPlayMode = mode;
            if (mode == GamePlayMode.DailyEvent)
            {
                ActiveDailyBucketKey = DailyEventSelector.ComputeBucketKey(DateTime.UtcNow, Config != null ? Config.DailyEventRules.ResetUtcHour : 0);
                DailyHighlights?.CheckRollover(DateTime.UtcNow);
                _runDailyBucketKey = ActiveDailyBucketKey;
                int dailyRoom = DailyEventSelector.SelectStageIndex(ActiveDailyBucketKey, _rooms.Count);
                int chosenRoom = roomIndex >= 0 ? roomIndex : dailyRoom;
                LoadRoom(chosenRoom, TrialMode.ClearAllTargets);
                int dailySeed = DailyEventSelector.DeriveEventSeed(ActiveDailyBucketKey, CurrentRoom.Seed);
                World.Rng.Reset(unchecked((uint)dailySeed));
                World.IsEndlessMode = false;
                ShowToast($"Daily Event {DailyEventSelector.FormatBucketDate(ActiveDailyBucketKey)}");
            }
            else if (mode == GamePlayMode.TargetPractice)
            {
                _runDailyBucketKey = ActiveDailyBucketKey;
                int chosenRoom = roomIndex >= 0 ? roomIndex : CurrentRoomIndex;
                LoadRoom(chosenRoom, TrialMode.ClearAllTargets);
                World.IsEndlessMode = true;
                TargetPractice?.Reset(World.Bounds, World.Rng);
                SyncTargetPracticeVisuals();
                ShowToast("Target Practice — Hit bullseyes for XP!");
            }
            else if (mode == GamePlayMode.OpenPlay)
            {
                _runDailyBucketKey = ActiveDailyBucketKey;
                int chosenRoom = roomIndex >= 0 ? roomIndex : CurrentRoomIndex;
                LoadRoom(chosenRoom, TrialMode.ClearAllTargets);
                World.IsEndlessMode = true;
                SyncTargetPracticeVisuals();
                ShowToast("Open Play — Free Destruction!");
            }
            else
            {
                _runDailyBucketKey = ActiveDailyBucketKey;
                int chosenRoom = roomIndex >= 0 ? roomIndex : CurrentRoomIndex;
                LoadRoom(chosenRoom, _selectedMode);
                World.IsEndlessMode = false;
                SyncTargetPracticeVisuals();
                ShowToast($"Time Trial — {CurrentRoom.DisplayName}");
            }
            _runWasEverTuningDirty = Config != null && Config.IsTuningDirty;
            CurrentScreen = AppScreen.Playing;
            ClearGuiKeyboardFocusAndState();
        }

        public void ResetSkillExperience()
        {
            PlayerSkill?.Reset();
            World?.Skill?.Reset();
            ShowToast("Experience reset to Lv 1 (0 XP)");
        }

        private void EndActionComboSlowMo()
        {
            _actionSlowMoEngaged = false;
            _awaitingChainInput = false;
            _actionComboChainCount = 0;
            _liveBallTargetArmedThisCharge = false;
            SkillCheck?.Reset();
        }

        private void HandleComboChainRelease(KickCommand cmd, bool isAerial)
        {
            bool fireLive = _liveBallTargetArmedThisCharge && World.Ball.IsInFlight;
            if (SkillCheck == null || !SkillCheck.IsActive)
            {
                EndActionComboSlowMo();
                _liveBallTargetArmedThisCharge = false;
                if (fireLive) World.ApplyLiveBallKick(cmd);
                else World.ApplyKick(cmd);
                ProcessSimEvents(World.DrainEvents());
                return;
            }

            bool hit = SkillCheck.TryAdvanceChainStep(chaosEnabled: true, out var outcome, out bool chainCompleted);
            if (hit)
            {
                _actionComboChainCount++;
                ApplySkillCheckOutcome(outcome);
                if (!chainCompleted)
                {
                    _actionSlowMoEngaged = true;
                    _awaitingChainInput = true;
                    _comboArmedThisCharge = isAerial;
                    _avatarRig?.TriggerKickSwing(aerial: isAerial);
                    SpawnShatterBurst(ToUnity(World.Ball.Position), Palette.HudAccentGold, 0, 8);
                    ShowToast($"{outcome.SmackWord} CHAIN x{_actionComboChainCount}! NEXT RING!");
                    return;
                }

                // Completed full successive skill-check chain!
                _actionSlowMoEngaged = false;
                _awaitingChainInput = false;
                _comboArmedThisCharge = false;
                _liveBallTargetArmedThisCharge = false;
                if (isAerial && World.Ball.IsInFlight)
                {
                    int bonus = Config != null ? Config.PlayerMove.AirComboBonusMultiplierInt : 1;
                    World.ApplyAerialComboKick(cmd, bonusMultiplierInt: bonus);
                    RecordAchievementMetric("aerialCombos", 1, isCumulativeDelta: true);
                    SessionStats?.RecordAerialCombo();
                    _avatarRig?.TriggerKickSwing(aerial: true);
                }
                else if (fireLive)
                {
                    World.ApplyLiveBallKick(cmd);
                }
                else
                {
                    World.ApplyKick(cmd);
                }
                SpawnShatterBurst(ToUnity(World.Ball.Position), Palette.HudSuccessGreen, 0, 18);
                ShowToast($"COMBO COMPLETE! {outcome.SmackWord} ({World.ComboMultiplier}x)");
                ProcessSimEvents(World.DrainEvents());
                return;
            }

            // Missed skill check -> exit super-slo-mo immediately with forgiving dry kick.
            _actionSlowMoEngaged = false;
            _awaitingChainInput = false;
            _comboArmedThisCharge = false;
            _liveBallTargetArmedThisCharge = false;
            ApplySkillCheckOutcome(outcome);
            if (fireLive) World.ApplyLiveBallKick(cmd);
            else World.ApplyKick(cmd);
            ProcessSimEvents(World.DrainEvents());
            ShowToast("MISS — COMBO ENDED");
        }

        private void ClearGuiKeyboardFocusAndState()
        {
            GUIUtility.keyboardControl = 0;
            _guiHeldKeys.Clear();
            _guiPressedKeys.Clear();
            _guiJumpQueued = false;
            _guiKickDownQueued = false;
            _guiKickUpQueued = false;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus)
            {
                _guiHeldKeys.Clear();
                _guiPressedKeys.Clear();
                _guiJumpQueued = false;
                _guiKickDownQueued = false;
                _guiKickUpQueued = false;
            }
        }

        private bool TryAllowToggle(KeyCode code)
        {
            float now = Time.unscaledTime;
            if (_lastToggleUnscaledTime.TryGetValue(code, out float last) && (now - last) < 0.06f)
            {
                return false;
            }
            _lastToggleUnscaledTime[code] = now;
            return true;
        }

        private Keyboard ResolveKeyboard() =>
            Keyboard.current ?? InputSystem.GetDevice<Keyboard>();

        private void CaptureGuiKeyboardEvent(Event ev)
        {
            if (ev == null) return;
            if (ev.type == EventType.KeyDown && ev.keyCode != KeyCode.None)
            {
                bool isFirstDown = _guiHeldKeys.Add(ev.keyCode);
                if (isFirstDown)
                {
                    _guiPressedKeys.Add(ev.keyCode);
                    if (ev.keyCode == KeyCode.Space) _guiJumpQueued = true;
                    else if (ev.keyCode == KeyCode.K) _guiKickDownQueued = true;
                }

                if (ev.keyCode == KeyCode.BackQuote || ev.keyCode == KeyCode.F1 || ev.keyCode == KeyCode.Escape ||
                    (CurrentScreen == AppScreen.Playing && (ev.keyCode == KeyCode.Space || ev.keyCode == KeyCode.K ||
                     ev.keyCode == KeyCode.R || ev.keyCode == KeyCode.M || ev.keyCode == KeyCode.C ||
                     ev.keyCode == KeyCode.Alpha1 || ev.keyCode == KeyCode.Alpha2 || ev.keyCode == KeyCode.Alpha3 ||
                     ev.keyCode == KeyCode.W || ev.keyCode == KeyCode.A || ev.keyCode == KeyCode.S || ev.keyCode == KeyCode.D ||
                     ev.keyCode == KeyCode.UpArrow || ev.keyCode == KeyCode.DownArrow ||
                     ev.keyCode == KeyCode.LeftArrow || ev.keyCode == KeyCode.RightArrow)))
                {
                    ev.Use();
                }
            }
            else if (ev.type == EventType.KeyUp && ev.keyCode != KeyCode.None)
            {
                _guiHeldKeys.Remove(ev.keyCode);
                if (ev.keyCode == KeyCode.K) _guiKickUpQueued = true;
            }
        }

        public void OpenSettings(AppScreen returnScreen)
        {
            _settingsReturnScreen = returnScreen;
            CurrentScreen = AppScreen.Settings;
        }

        public void OpenMainMenu()
        {
            IsCharging = false;
            _pointerCharging = false;
            _keyboardCharging = false;
            EndActionComboSlowMo();
            _dragAim?.Cancel();
            CurrentScreen = AppScreen.MainMenu;
        }

        public void TogglePause()
        {
            if (CurrentScreen == AppScreen.Playing)
            {
                IsCharging = false;
                _pointerCharging = false;
                _keyboardCharging = false;
                EndActionComboSlowMo();
                _dragAim?.Cancel();
                CurrentScreen = AppScreen.Paused;
            }
            else if (CurrentScreen == AppScreen.Paused)
            {
                CurrentScreen = AppScreen.Playing;
                ClearGuiKeyboardFocusAndState();
            }
        }

        private void OnConfigChanged()
        {
            if (Config == null) return;
            if (Config.IsTuningDirty) _runWasEverTuningDirty = true;
            _dragAim?.UpdateConfig(Config.DragAim);
            Player?.UpdateConfig(Config.PlayerMove);
            if (World != null && Config.IsTuningDirty)
            {
                World.ApplyBankPhysicsTuning(Config.BankPhysics);
            }
        }

        private void RegisterRoomTriggers()
        {
            TriggerBus.Register(RoomTriggerCommand.RotateSeed, _ =>
            {
                WindowController.RotateSeedOnly();
                var st = WindowController.CurrentStage;
                SharedStructure.Reset(st.StructureMaxHp, st.SceneHpScalePct, st.WobbleThresholdPct);
                Presence.JoinSharedRoom(WindowController.WindowId);
                ShowToast($"Seed rotated: {WindowController.CurrentSeedInt}");
            });
            TriggerBus.Register(RoomTriggerCommand.ToggleWindowPause, _ =>
            {
                WindowController.IsPaused = !WindowController.IsPaused;
                ShowToast(WindowController.IsPaused ? "Window clock paused" : "Window clock resumed");
            });
            TriggerBus.Register(RoomTriggerCommand.AddWindowSeconds, _ => WindowController.AdjustSeconds(30));
            TriggerBus.Register(RoomTriggerCommand.CloseRoomNow, _ =>
            {
                WindowController.CloseWindowNow();
                var st = WindowController.CurrentStage;
                SharedStructure.Reset(st.StructureMaxHp, st.SceneHpScalePct, st.WobbleThresholdPct);
                Presence.JoinSharedRoom(WindowController.WindowId);
                ShowToast($"Rotated stage: {st.DisplayName}");
            });
            TriggerBus.Register(RoomTriggerCommand.SetHpToOne, _ =>
            {
                SharedStructure.SetHpDirect(1);
                ShowToast("Structure HP set to 1 (Final Straw!)");
            });
            TriggerBus.Register(RoomTriggerCommand.ResetYard, _ => RestartDemo());
            TriggerBus.Register(RoomTriggerCommand.SpawnDummyGhost, _ =>
            {
                string id = $"ghost_{Presence.TotalEntrants + 1}";
                Presence.RecordGhostOrLiveEntry(id, isLive: false, isFriend: false, recentDamageInt: 150 + Presence.TotalEntrants * 20, new GhostCheckpoint(0, 0, 50, 200, "soccer", 120));
                ShowToast($"Ghost added ({Presence.TotalEntrants} in shared room)");
            });
            TriggerBus.Register(RoomTriggerCommand.SimulateDisconnect, _ =>
            {
                Presence.SimulateDisconnectFallback();
                ShowToast("Offline ghost fallback active");
            });
            TriggerBus.Register(RoomTriggerCommand.ToggleChaosMode, _ =>
            {
                ChaosEnabled = !ChaosEnabled;
                ShowToast(ChaosEnabled ? "Chaos Mode: ON" : "Calm Mode: ON");
            });
            TriggerBus.Register(RoomTriggerCommand.ForceWarn, _ => Authority?.AddHeat(60, true));
            TriggerBus.Register(RoomTriggerCommand.ForceChase, _ =>
            {
                Authority?.AddHeat(80, true);
                if (Authority != null) for (int i = 0; i < 16; i++) Authority.Step(0.1f, Player.Position, true);
            });
            TriggerBus.Register(RoomTriggerCommand.ForceKneeStagger, _ =>
            {
                Authority?.AddHeat(80, true);
                Authority?.TryHitKnees("soccer", "local_player");
            });
        }

        private void BuildAvatarRig()
        {
            var avatarGo = new GameObject("KickerAvatarRig");
            avatarGo.transform.SetParent(_worldRoot, false);
            _avatarRig = avatarGo.AddComponent<KickerAvatarRig>();
            _avatarRig.Initialize(_litShader);
        }

        private void BuildAuthorityView()
        {
            var go = new GameObject("AuthorityFigure");
            go.transform.SetParent(_worldRoot, false);
            _authorityView = go.AddComponent<AuthorityFigureView>();
            _authorityView.Initialize(_litShader);
        }

        private void BuildGroundAimArrow()
        {
            _groundAimArrow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _groundAimArrow.name = "GroundAimArrow";
            _groundAimArrow.transform.SetParent(_worldRoot, false);
            Destroy(_groundAimArrow.GetComponent<Collider>());
            _groundAimArrowMat = MakeUnlitMat("GroundAimArrowMat", Palette.ArcActive);
            var rend = _groundAimArrow.GetComponent<Renderer>();
            rend.sharedMaterial = _groundAimArrowMat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            _groundAimArrow.SetActive(false);
        }

        private void DisposeRoomMaterials()
        {
            for (int i = 0; i < _roomMaterials.Count; i++)
            {
                if (_roomMaterials[i] != null)
                {
                    Destroy(_roomMaterials[i]);
                }
            }
            _roomMaterials.Clear();
        }

        private void OnDestroy()
        {
            if (SharedSession != null)
            {
                SharedSession.LeaveRoom(GetSessionNowMs());
            }
            if (_localTransport is IDisposable disp)
            {
                disp.Dispose();
            }
            ClearPeerBots();
            if (Config != null) Config.Changed -= OnConfigChanged;
            DisposeRoomMaterials();
            for (int i = 0; i < _runtimeMaterials.Count; i++)
            {
                if (_runtimeMaterials[i] != null)
                {
                    Destroy(_runtimeMaterials[i]);
                }
            }
            _runtimeMaterials.Clear();
            _shardMaterials.Clear();
            if (_whiteTex != null) Destroy(_whiteTex);
        }

        public void SetModifierPreset(string preset)
        {
            ActiveModifierPreset = preset ?? "plain";
            Modifiers.Clear();
            Color rimColor = Palette.KickballStripe;
            if (ActiveModifierPreset == "ballistic")
            {
                Modifiers.AddModifier(BallModifierConfig.CreateBallisticDrive());
                rimColor = Palette.TvScreenGlow;
            }
            else if (ActiveModifierPreset == "armored")
            {
                Modifiers.AddModifier(BallModifierConfig.CreateArmoredHeavy());
                rimColor = Palette.HudAccentGold;
            }
            else if (ActiveModifierPreset == "explosive")
            {
                Modifiers.AddModifier(BallModifierConfig.CreateExplosiveRelease());
                rimColor = Palette.ConeOrange;
            }
            if (_ballRimMat != null)
            {
                if (_ballRimMat.HasProperty("_BaseColor")) _ballRimMat.SetColor("_BaseColor", rimColor);
                if (_ballRimMat.HasProperty("_Color")) _ballRimMat.SetColor("_Color", rimColor);
            }
            ApplyModifierToWorldConfig();
            ShowToast($"Ball Mod: {ActiveModifierPreset.ToUpperInvariant()}");
        }

        private void BuildEnvDecalSystem()
        {
            _envDecalRoot = new GameObject("EnvironmentDamageDecals").transform;
            _envDecalRoot.SetParent(_worldRoot, false);
            _envHoleCoreMat = MakeLitMat("EnvHoleCore", new Color(0.06f, 0.05f, 0.05f, 1f), smoothness: 0.05f);
            _envRimLightMat = MakeLitMat("EnvRimLight", new Color(0.76f, 0.70f, 0.60f, 0.92f), smoothness: 0.1f, transparent: true);
            _envDentMat = MakeLitMat("EnvDent", new Color(0.18f, 0.16f, 0.15f, 0.62f), smoothness: 0.12f, transparent: true);
            _envScorchMat = MakeLitMat("EnvScorch", new Color(0.14f, 0.09f, 0.06f, 0.85f), smoothness: 0.08f, transparent: true, emission: Palette.ConeOrange * 0.25f);
        }

        private void ClearEnvDecals()
        {
            foreach (var kv in _envDecals)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _envDecals.Clear();
        }

        private static int GetSessionNowMs() => Mathf.RoundToInt(Time.unscaledTime * 1000f);

        private void RecordAchievementMetric(string metric, int value, bool isCumulativeDelta)
        {
            if (Achievements == null) return;
            bool dirty = _sessionSkillTaintedByDev || (Config != null && Config.IsTuningDirty);
            long utcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var unlocked = Achievements.RecordMetric(metric, value, isCumulativeDelta, dirty, utcMs, SharedSession != null ? SharedSession.LocalClientId : "local_player");
            if (unlocked.Count > 0)
            {
                var latest = unlocked[unlocked.Count - 1];
                _achievementToastText = $"ACHIEVEMENT: {latest.Name} (+{latest.Points} pts)";
                _achievementToastTimer = 3.2f;
                ShowToast(_achievementToastText);
            }
        }

        public void SpawnPeerBot()
        {
            if (_loopbackHub == null || SharedSession == null) return;
            _botCounter++;
            string id = $"peer_bot_{_botCounter}";
            string name = $"Bot #{_botCounter}";
            string skin = (_botCounter % 2 == 0) ? "eight_ball" : "classic_soccer";
            var session = new SharedRoomSessionController(id, name, new RoomPresenceBridge(24), _loopbackHub.CreateClient());
            session.JoinRoom(WindowController != null ? WindowController.WindowId : "daily_event_shared");
            var bot = new PeerBotAgent
            {
                Session = session,
                Phase = _botCounter * 1.4f,
                OrbitRadius = 2.1f + (_botCounter % 3) * 0.9f,
                NextDamageMs = GetSessionNowMs() + 1800,
                TotalDamage = 0,
                SkinId = skin
            };
            _peerBots.Add(bot);
            StepSinglePeerBot(bot, GetSessionNowMs(), 0f);
            ShowToast($"{name} joined the shared room!");
        }

        public void ClearPeerBots()
        {
            int nowMs = GetSessionNowMs();
            for (int i = 0; i < _peerBots.Count; i++)
            {
                _peerBots[i].Session?.LeaveRoom(nowMs);
            }
            _peerBots.Clear();
            foreach (var kv in _remotePeerVisuals)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _remotePeerVisuals.Clear();
        }

        private void StepSinglePeerBot(PeerBotAgent bot, int nowMs, float dt)
        {
            bot.Phase += dt * 1.15f;
            float px = Mathf.Cos(bot.Phase) * bot.OrbitRadius;
            float pz = Mathf.Sin(bot.Phase) * (bot.OrbitRadius * 0.7f) + 1.5f;
            float ballArc = Mathf.Abs(Mathf.Sin(bot.Phase * 2.3f)) * 1.6f + 0.25f;
            SimVec3 pPos = new SimVec3(px, 0f, pz);
            SimVec3 bPos = new SimVec3(px + Mathf.Sin(bot.Phase * 2.0f) * 1.2f, ballArc, pz + 1.1f);
            bot.Session.PublishPresenceIfDue(nowMs, pPos, bPos, ballInFlight: ballArc > 0.4f, bot.TotalDamage, bot.SkinId, isTuningDirty: false, force: dt <= 0f);
            if (dt > 0f && nowMs >= bot.NextDamageMs)
            {
                bot.NextDamageMs = nowMs + 2200;
                int dmg = 35 + ((nowMs / 100) % 45);
                bot.TotalDamage += dmg;
                bot.Session.PublishSharedDamage(nowMs, dmg, bot.TotalDamage, bPos, bot.SkinId, isTuningDirty: false);
            }
        }

        private void SyncRemotePeerVisuals()
        {
            if (SharedSession == null || _worldRoot == null) return;
            var visible = SharedSession.GetVisibleRemotePeers();
            var keepIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < visible.Count; i++)
            {
                var peer = visible[i];
                keepIds.Add(peer.ClientId);
                if (!_remotePeerVisuals.TryGetValue(peer.ClientId, out var root) || root == null)
                {
                    root = new GameObject($"RemotePeer_{peer.ClientId}");
                    root.transform.SetParent(_worldRoot, false);
                    var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    body.name = "Body";
                    body.transform.SetParent(root.transform, false);
                    body.transform.localScale = new Vector3(0.46f, 0.72f, 0.46f);
                    body.transform.localPosition = new Vector3(0f, 0.72f, 0f);
                    Destroy(body.GetComponent<Collider>());
                    var bodyMat = MakeLitMat($"PeerBody_{peer.ClientId}", peer.IsLive ? Palette.HudSuccessGreen : Palette.ArcCancel, smoothness: 0.4f);
                    body.GetComponent<Renderer>().sharedMaterial = bodyMat;

                    var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    ball.name = "PeerBall";
                    ball.transform.SetParent(root.transform, false);
                    ball.transform.localScale = Vector3.one * 0.34f;
                    Destroy(ball.GetComponent<Collider>());
                    var ballMat = MakeLitMat($"PeerBall_{peer.ClientId}", peer.SkinId == "eight_ball" ? Palette.ShadowDeep : Palette.HudAccentGold, smoothness: 0.55f);
                    ball.GetComponent<Renderer>().sharedMaterial = ballMat;

                    // Vulnerable target hitbox ring/frame for targeting another active player.
                    var targetRoot = new GameObject("PeerTargetBox");
                    targetRoot.transform.SetParent(root.transform, false);
                    var frameMat = MakeLitMat($"PeerTargetMat_{peer.ClientId}", new Color(Palette.TvScreenGlow.r, Palette.TvScreenGlow.g, Palette.TvScreenGlow.b, 0.28f), smoothness: 0.2f);
                    var fill = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    fill.name = "TargetFrame";
                    fill.transform.SetParent(targetRoot.transform, false);
                    fill.transform.localPosition = new Vector3(0f, 0.78f, 0f);
                    fill.transform.localScale = new Vector3(0.72f, 1.38f, 0.06f);
                    Destroy(fill.GetComponent<Collider>());
                    fill.GetComponent<Renderer>().sharedMaterial = frameMat;
                    var bull = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    bull.name = "TargetCore";
                    bull.transform.SetParent(targetRoot.transform, false);
                    bull.transform.localPosition = new Vector3(0f, 0.78f, 0.06f);
                    bull.transform.localScale = new Vector3(0.26f, 0.26f, 0.08f);
                    bull.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    Destroy(bull.GetComponent<Collider>());
                    bull.GetComponent<Renderer>().sharedMaterial = MakeLitMat($"PeerBullMat_{peer.ClientId}", Palette.HudAccentGold, smoothness: 0.5f);

                    _remotePeerVisuals[peer.ClientId] = root;
                }
                root.transform.localPosition = ToUnity(peer.PlayerPosition);
                var targetBoxChild = root.transform.Find("PeerTargetBox");
                if (targetBoxChild != null)
                {
                    targetBoxChild.gameObject.SetActive(peer.IsLive);
                    if (peer.IsLive && _cam != null)
                    {
                        Vector3 look = _cam.transform.position - targetBoxChild.position;
                        look.y = 0f;
                        if (look.sqrMagnitude > 0.01f) targetBoxChild.rotation = Quaternion.LookRotation(look);
                    }
                }
                var ballChild = root.transform.Find("PeerBall");
                if (ballChild != null)
                {
                    ballChild.localPosition = ToUnity(peer.BallPosition) - ToUnity(peer.PlayerPosition);
                }
                var bodyChild = root.transform.Find("Body");
                if (bodyChild != null)
                {
                    var rend = bodyChild.GetComponent<Renderer>();
                    if (rend != null && rend.sharedMaterial != null)
                    {
                        Color col = peer.IsLive ? Palette.HudSuccessGreen : Palette.ArcCancel;
                        if (rend.sharedMaterial.HasProperty("_BaseColor")) rend.sharedMaterial.SetColor("_BaseColor", col);
                        if (rend.sharedMaterial.HasProperty("_Color")) rend.sharedMaterial.SetColor("_Color", col);
                    }
                }
            }
            var toRemove = new List<string>();
            foreach (var kv in _remotePeerVisuals)
            {
                if (!keepIds.Contains(kv.Key)) toRemove.Add(kv.Key);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                string key = toRemove[i];
                if (_remotePeerVisuals[key] != null) Destroy(_remotePeerVisuals[key]);
                _remotePeerVisuals.Remove(key);
            }
        }

        private void ProcessSurfaceHits(List<SurfaceHitOutcome> hits)
        {
            if (hits == null || hits.Count == 0) return;
            for (int i = 0; i < hits.Count; i++)
            {
                var hit = hits[i];
                UpsertEnvDecal(hit);

                if (hit.DeltaCostUsd > 0)
                {
                    string label = hit.BuildLabel();
                    string instanceId = $"env_{hit.MarkId}_s{(int)hit.NewStage}";
                    var ev = new PropBreakEvent(
                        _activeRunId,
                        instanceId,
                        $"env_{hit.MaterialId}",
                        label,
                        hit.MaterialId,
                        hit.DeltaCostUsd * 100,
                        _kickCounter - 1,
                        chainDepth: 0,
                        position: hit.Position,
                        impactSpeedMps: 0f,
                        shardsAllocated: 0,
                        burstId: 0);
                    Ledger.RecordBreak(ev);
                    ShowToast($"{label} +{HudFormatter.FormatCurrencyUsd(hit.DeltaCostUsd)}");
                }

                if (hit.NewStage == SurfaceDamageStage.BreachHole)
                {
                    RecordAchievementMetric("wallsBreached", 1, isCumulativeDelta: true);
                    Color burstColor = hit.SourceTag == "explosive" ? Palette.ConeOrange : Palette.WallPlaster;
                    SpawnShatterBurst(ToUnity(hit.Position) + ToUnity(hit.Normal) * 0.12f, burstColor, 0, 10);
                    _shakeTrauma = ReduceMotion ? 0f : Mathf.Min(1f, _shakeTrauma + 0.45f);
                    _hitstopRemaining = ReduceMotion ? 0f : Mathf.Max(_hitstopRemaining, 0.03f);
                }
            }
        }

        private void UpsertEnvDecal(SurfaceHitOutcome hit)
        {
            if (_envDecalRoot == null) return;
            if (!_envDecals.TryGetValue(hit.MarkId, out var root) || root == null)
            {
                root = new GameObject($"EnvMark_{hit.MarkId}");
                root.transform.SetParent(_envDecalRoot, false);
                var rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                rim.name = "Rim";
                rim.transform.SetParent(root.transform, false);
                Destroy(rim.GetComponent<Collider>());
                rim.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

                var core = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                core.name = "Core";
                core.transform.SetParent(root.transform, false);
                Destroy(core.GetComponent<Collider>());
                core.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

                _envDecals[hit.MarkId] = root;
            }

            Vector3 n = ToUnity(hit.Normal).normalized;
            root.transform.localPosition = ToUnity(hit.Position) + n * 0.016f;
            root.transform.localRotation = Quaternion.FromToRotation(Vector3.up, n);

            float diameter = Mathf.Max(0.32f, (hit.RadiusCm / 100f) * 2.0f);
            var rimTr = root.transform.Find("Rim");
            var coreTr = root.transform.Find("Core");

            bool isHole = hit.NewStage == SurfaceDamageStage.BreachHole;
            bool isScorch = hit.SourceTag == "explosive";

            rimTr.localScale = new Vector3(diameter, 0.008f, diameter);
            rimTr.localPosition = Vector3.zero;
            rimTr.GetComponent<Renderer>().sharedMaterial = isScorch ? _envScorchMat : (isHole ? _envRimLightMat : _envDentMat);

            if (isHole || hit.NewStage == SurfaceDamageStage.Crack)
            {
                coreTr.gameObject.SetActive(true);
                float coreD = isHole ? diameter * 0.72f : diameter * 0.48f;
                coreTr.localScale = new Vector3(coreD, 0.012f, coreD);
                coreTr.localPosition = new Vector3(0f, 0.006f, 0f);
                coreTr.GetComponent<Renderer>().sharedMaterial = isHole ? _envHoleCoreMat : _envScorchMat;
            }
            else
            {
                coreTr.gameObject.SetActive(false);
            }
        }

        private void BuildShockwaveRing()
        {
            _shockwaveRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _shockwaveRing.name = "ShockwaveRing";
            _shockwaveRing.transform.SetParent(_worldRoot, false);
            Destroy(_shockwaveRing.GetComponent<Collider>());
            _shockwaveMat = MakeLitMat("ShockwaveOrange", new Color(Palette.ConeOrange.r, Palette.ConeOrange.g, Palette.ConeOrange.b, 0.55f), smoothness: 0.4f, transparent: true, emission: Palette.ConeOrange * 0.9f);
            var rend = _shockwaveRing.GetComponent<Renderer>();
            rend.sharedMaterial = _shockwaveMat;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            _shockwaveRing.SetActive(false);
        }

        private void TriggerShockwaveVisual(Vector3 pos, float radiusMeters)
        {
            if (_shockwaveRing == null) return;
            _shockwaveRing.SetActive(true);
            _shockwaveRing.transform.localPosition = new Vector3(pos.x, Mathf.Max(0.12f, pos.y), pos.z);
            _shockwaveMaxDiameter = Mathf.Max(0.8f, radiusMeters * 2.0f);
            _shockwaveTimer = _shockwaveDuration;
            _shockwaveRing.transform.localScale = new Vector3(0.4f, 0.08f, 0.4f);
        }

        private void ApplyModifierToWorldConfig()
        {
            if (World == null) return;
            World.ActiveModifiers.Clear();
            foreach (var mod in Modifiers.ActiveModifiers)
            {
                World.ActiveModifiers.AddModifier(mod);
            }
            World.BallConfig.MinLaunchSpeedMps = 5.5f;
            World.BallConfig.MaxLaunchSpeedMps = 21.0f;
            World.BallConfig.AirDrag = 0.16f;
            World.DamageScale = Mathf.Clamp(DamageScale, 0.25f, 2.0f);
        }

        public void LoadRoom(int roomIndex, TrialMode mode)
        {
            if (_rooms == null || _rooms.Count == 0) return;

            CurrentRoomIndex = Mathf.Clamp(roomIndex, 0, _rooms.Count - 1);
            CurrentRoom = _rooms[CurrentRoomIndex];
            _selectedMode = mode;

            float duration = mode == TrialMode.MaxDamageIn60s ? 60f : CurrentRoom.RoundDurationSeconds;
            World = new SimulationWorld(CurrentRoom.Seed, CurrentRoom.Bounds, CurrentRoom.TeePosition, CurrentRoom.Props, duration);
            World.IsEndlessMode = CurrentPlayMode == GamePlayMode.OpenPlay || CurrentPlayMode == GamePlayMode.TargetPractice;
            World.EnforceSkillProgression = true;
            // Sync persistent character skill progression across room switches.
            if (PlayerSkill == null) PlayerSkill = new KickerSkillProgression();
            if (PlayerSkill.Level > 1) World.Skill.SetLevelDirect(PlayerSkill.Level);
            if (PlayerSkill.TotalXp > World.Skill.TotalXp) World.Skill.AddXp(PlayerSkill.TotalXp - World.Skill.TotalXp);
            PlayerSkill = World.Skill;
            World.IsOpenFenceArena = CurrentRoom.Theme == "backyard";
            World.FenceTopHeightMeters = 2.20f;
            World.HasBreakableWindow = CurrentRoom.Theme == "living_room";
            if (Player == null)
            {
                Player = new PlayerMover(Config != null ? Config.PlayerMove : PlayerMoveConfig.Default, CurrentRoom.TeePosition);
            }
            else
            {
                Player.UpdateConfig(Config != null ? Config.PlayerMove : PlayerMoveConfig.Default);
            }
            Player.Reset(CurrentRoom.TeePosition, SimVec3.Forward);
            _currentAimDirXZ = Vector3.forward;
            var authHome = new SimVec3(CurrentRoom.Bounds.Max.X - 1.15f, 0f, CurrentRoom.Bounds.Max.Z - 1.25f);
            var authProfile = AuthorityProfile.ForRoomTheme(CurrentRoom.Theme);
            if (Authority == null) Authority = new AuthorityChaseFSM(authProfile, authHome);
            else Authority.Configure(authProfile, authHome, CurrentRoom.RoomId);
            if (Config != null && Config.IsTuningDirty)
            {
                World.ApplyBankPhysicsTuning(Config.BankPhysics);
            }
            ApplyModifierToWorldConfig();
            Trial.Configure(CurrentRoom.RoomId, mode, CurrentRoom.Par);
            _followCam?.SnapToRoom(_cam, Config != null ? Config.CameraFollow : CameraFollowConfig.Default, CurrentRoom.TeePosition, CurrentRoom.Bounds);

            if (_roomContainer != null)
            {
                Destroy(_roomContainer);
            }
            DisposeRoomMaterials();
            _propObjects.Clear();
            _birdVisuals.Clear();
            _backWindowGlassGo = null;
            _backWindowOpenGo = null;
            _roomContainer = new GameObject($"Room_{CurrentRoom.RoomId}");
            _roomContainer.transform.SetParent(_worldRoot, false);

            if (CurrentRoom.Theme == "backyard")
            {
                BackyardBirds.Reset();
            }

            ApplyThemeLighting(CurrentRoom.Theme);
            BuildRoomEnvironment(CurrentRoom);
            BuildPropVisuals();
            if (CurrentRoom.Theme == "backyard")
            {
                BuildBackyardBirds();
            }
            ResetRunStateInternal();
            ShowToast($"{CurrentRoom.DisplayName} ({(mode == TrialMode.MaxDamageIn60s ? "60s Max Damage" : "Clear All")})");
        }

        private void ApplyThemeLighting(string theme)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 12f;
            RenderSettings.fogEndDistance = 28f;

            if (theme == "backyard")
            {
                _cam.backgroundColor = Palette.SkyDaylight;
                RenderSettings.ambientSkyColor = Palette.SkyDaylight;
                RenderSettings.ambientEquatorColor = Palette.FenceCedar * 0.72f;
                RenderSettings.ambientGroundColor = Palette.TurfGreen * 0.65f;
                RenderSettings.fogColor = Palette.SkyDaylight * 0.92f;
                _keyLight.intensity = 1.85f;
                _keyLight.transform.rotation = Quaternion.Euler(52f, -32f, 0f);
            }
            else if (theme == "garage")
            {
                _cam.backgroundColor = Palette.GarageCeiling;
                RenderSettings.ambientSkyColor = Palette.SkyBounce * 0.85f;
                RenderSettings.ambientEquatorColor = Palette.GarageConcrete * 0.8f;
                RenderSettings.ambientGroundColor = Palette.ShadowDeep;
                RenderSettings.fogColor = Palette.GarageConcrete * 0.85f;
                _keyLight.intensity = 1.45f;
                _keyLight.transform.rotation = Quaternion.Euler(44f, 28f, 0f);
            }
            else
            {
                _cam.backgroundColor = Palette.SkyBounce;
                RenderSettings.ambientSkyColor = Palette.SkyBounce;
                RenderSettings.ambientEquatorColor = Palette.WallPlaster * 0.68f;
                RenderSettings.ambientGroundColor = Palette.FloorOak * 0.55f;
                RenderSettings.fogColor = Palette.WallPlaster * 0.92f;
                _keyLight.intensity = 1.65f;
                _keyLight.transform.rotation = Quaternion.Euler(46f, -38f, 0f);
            }
        }

        private void LoadRuntimeShaderTemplates()
        {
            // Resources/ templates prevent Unity from stripping URP shaders & variants in WebGL/mobile builds.
            _litMatTemplate = Resources.Load<Material>("BallKickLit");
            _litTransparentMatTemplate = Resources.Load<Material>("BallKickLitTransparent");
            _litEmissiveMatTemplate = Resources.Load<Material>("BallKickLitEmissive");
            _litTransparentEmissiveMatTemplate = Resources.Load<Material>("BallKickLitTransparentEmissive");
            _unlitMatTemplate = Resources.Load<Material>("BallKickUnlit");

            _litShader = _litMatTemplate != null ? _litMatTemplate.shader : null;
            if (_litShader == null)
            {
                _litShader = Shader.Find("Universal Render Pipeline/Lit")
                    ?? Shader.Find("Standard")
                    ?? Shader.Find("Legacy Shaders/Diffuse")
                    ?? GetPrimitiveFallbackShader();
            }

            _unlitShader = _unlitMatTemplate != null ? _unlitMatTemplate.shader : null;
            if (_unlitShader == null)
            {
                _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? _litShader;
            }
        }

        private static Shader GetPrimitiveFallbackShader()
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var shader = probe.GetComponent<Renderer>()?.sharedMaterial?.shader;
            Destroy(probe);
            return shader ?? Shader.Find("Sprites/Default");
        }

        private Material MakeLitMat(string name, Color color, float smoothness = 0.25f, float metallic = 0f, bool transparent = false, Color? emission = null, bool roomScoped = false)
        {
            Material template = transparent
                ? (emission.HasValue ? (_litTransparentEmissiveMatTemplate ?? _litTransparentMatTemplate) : _litTransparentMatTemplate)
                : (emission.HasValue ? (_litEmissiveMatTemplate ?? _litMatTemplate) : _litMatTemplate);

            if (_litShader == null) LoadRuntimeShaderTemplates();
            var mat = template != null
                ? new Material(template) { name = name }
                : new Material(_litShader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);

            if (transparent)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.renderQueue = (int)RenderQueue.Transparent;
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            }

            if (emission.HasValue && mat.HasProperty("_EmissionColor"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }

            (roomScoped ? _roomMaterials : _runtimeMaterials).Add(mat);
            return mat;
        }

        private Material MakeUnlitMat(string name, Color color, bool roomScoped = false)
        {
            if (_unlitShader == null) LoadRuntimeShaderTemplates();
            var mat = _unlitMatTemplate != null
                ? new Material(_unlitMatTemplate) { name = name }
                : new Material(_unlitShader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            (roomScoped ? _roomMaterials : _runtimeMaterials).Add(mat);
            return mat;
        }

        private void SetupLightingAndCamera()
        {
            _cam = Camera.main;
            if (_cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _cam = camGo.AddComponent<Camera>();
            }

            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = Palette.SkyBounce;
            _cam.fieldOfView = _baseFov;
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 60f;
            _baseCamPos = new Vector3(0f, 2.35f, -0.92f);
            _baseCamRot = Quaternion.Euler(14.5f, 0f, 0f);
            _cam.transform.SetPositionAndRotation(_baseCamPos, _baseCamRot);

            _keyLight = FindAnyObjectByType<Light>();
            if (_keyLight == null)
            {
                var lightGo = new GameObject("SunKeyLight");
                _keyLight = lightGo.AddComponent<Light>();
                _keyLight.type = LightType.Directional;
            }
            _keyLight.color = Palette.SunKeyLight;
            _keyLight.shadows = LightShadows.Soft;
        }

        private GameObject CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat, bool shadow = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            var rend = go.GetComponent<Renderer>();
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        private GameObject CreateCylinder(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private GameObject CreateSphere(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private void BuildRoomEnvironment(RoomDefinition room)
        {
            var p = _roomContainer.transform;
            var min = room.Bounds.Min;
            var max = room.Bounds.Max;
            float w = max.X - min.X;
            float h = max.Y - min.Y;
            float d = max.Z - min.Z;
            float cx = (min.X + max.X) * 0.5f;
            float cz = (min.Z + max.Z) * 0.5f;

            if (room.Theme == "backyard")
            {
                var turfMat = MakeLitMat("TurfGreen", Palette.TurfGreen, smoothness: 0.08f, roomScoped: true);
                var fenceMat = MakeLitMat("FenceCedar", Palette.FenceCedar, smoothness: 0.16f, roomScoped: true);
                var postMat = MakeLitMat("FencePost", Palette.TrimWalnut, smoothness: 0.18f, roomScoped: true);

                CreateBox("Lawn", p, new Vector3(cx, -0.05f, cz), new Vector3(w + 0.6f, 0.1f, d + 0.6f), turfMat, shadow: false);
                CreateBox("BackFence", p, new Vector3(cx, 1.1f, max.Z + 0.08f), new Vector3(w + 0.4f, 2.2f, 0.16f), fenceMat);
                CreateBox("LeftFence", p, new Vector3(min.X - 0.08f, 1.3f, cz), new Vector3(0.16f, 2.6f, d + 0.4f), fenceMat);
                CreateBox("RightFence", p, new Vector3(max.X + 0.08f, 1.3f, cz), new Vector3(0.16f, 2.6f, d + 0.4f), fenceMat);
                for (int i = -1; i <= 1; i++)
                {
                    CreateBox($"FencePost_{i}", p, new Vector3(cx + i * 2.6f, 1.15f, max.Z - 0.02f), new Vector3(0.18f, 2.3f, 0.18f), postMat);
                }
            }
            else if (room.Theme == "garage")
            {
                var floorMat = MakeLitMat("GarageConcrete", Palette.GarageConcrete, smoothness: 0.2f, roomScoped: true);
                var brickMat = MakeLitMat("GarageBrick", Palette.GarageBrick, smoothness: 0.12f, roomScoped: true);
                var ceilMat = MakeLitMat("GarageCeiling", Palette.GarageCeiling, smoothness: 0.08f, roomScoped: true);
                var trimMat = MakeLitMat("GarageTrim", Palette.TrimWalnut, smoothness: 0.22f, roomScoped: true);

                CreateBox("ConcreteFloor", p, new Vector3(cx, -0.05f, cz), new Vector3(w + 0.4f, 0.1f, d + 0.4f), floorMat, shadow: false);
                CreateBox("Ceiling", p, new Vector3(cx, max.Y + 0.05f, cz), new Vector3(w + 0.4f, 0.1f, d + 0.4f), ceilMat, shadow: false);
                CreateBox("BackWall", p, new Vector3(cx, h * 0.5f, max.Z + 0.08f), new Vector3(w + 0.4f, h, 0.16f), brickMat);
                CreateBox("LeftWall", p, new Vector3(min.X - 0.08f, h * 0.5f, cz), new Vector3(0.16f, h, d + 0.4f), brickMat);
                CreateBox("RightWall", p, new Vector3(max.X + 0.08f, h * 0.5f, cz), new Vector3(0.16f, h, d + 0.4f), brickMat);
                CreateBox("Workbench", p, new Vector3(0f, 0.34f, 5.65f), new Vector3(5.2f, 0.68f, 1.1f), trimMat);
            }
            else
            {
                var floorMat = MakeLitMat("FloorOak", Palette.FloorOak, smoothness: 0.28f, roomScoped: true);
                var rugMat = MakeLitMat("RugWarmOat", Palette.RugWarmOat, smoothness: 0.08f, roomScoped: true);
                var wallMat = MakeLitMat("WallPlaster", Palette.WallPlaster, smoothness: 0.1f, roomScoped: true);
                var trimMat = MakeLitMat("TrimWalnut", Palette.TrimWalnut, smoothness: 0.25f, roomScoped: true);
                var ceilingMat = MakeLitMat("CeilingCream", Palette.CeilingCream, smoothness: 0.05f, roomScoped: true);
                var windowMat = MakeUnlitMat("WindowSun", Palette.WindowSun, roomScoped: true);

                CreateBox("Floor", p, new Vector3(cx, -0.05f, cz), new Vector3(w + 0.4f, 0.1f, d + 0.4f), floorMat, shadow: false);
                CreateBox("Rug", p, new Vector3(0f, 0.008f, 3.25f), new Vector3(4.1f, 0.016f, 2.9f), rugMat, shadow: false);
                CreateBox("Ceiling", p, new Vector3(cx, max.Y + 0.05f, cz), new Vector3(w + 0.4f, 0.1f, d + 0.4f), ceilingMat, shadow: false);
                CreateBox("BackWall", p, new Vector3(cx, h * 0.5f, max.Z + 0.08f), new Vector3(w + 0.4f, h, 0.16f), wallMat);
                CreateBox("LeftWall", p, new Vector3(min.X - 0.08f, h * 0.5f, cz), new Vector3(0.16f, h, d + 0.4f), wallMat);
                CreateBox("RightWall", p, new Vector3(max.X + 0.08f, h * 0.5f, cz), new Vector3(0.16f, h, d + 0.4f), wallMat);
                CreateBox("TrimBack", p, new Vector3(cx, 0.1f, max.Z - 0.02f), new Vector3(w, 0.2f, 0.06f), trimMat);
                CreateBox("TrimLeft", p, new Vector3(min.X + 0.02f, 0.1f, cz), new Vector3(0.06f, 0.2f, d), trimMat);
                CreateBox("TrimRight", p, new Vector3(max.X - 0.02f, 0.1f, cz), new Vector3(0.06f, 0.2f, d), trimMat);
                CreateBox("WindowFrame", p, new Vector3(max.X - 0.02f, 1.85f, 3.6f), new Vector3(0.08f, 1.5f, 2.2f), trimMat);
                CreateBox("WindowGlass", p, new Vector3(max.X - 0.045f, 1.85f, 3.6f), new Vector3(0.04f, 1.32f, 2.0f), windowMat, shadow: false);
                // Breakable back-wall picture window (matching SimulationWorld WindowHalfWidth=2.15, Y=1.45..3.25).
                var openExtMat = MakeUnlitMat("BackWindowOpen", new Color(0.10f, 0.18f, 0.28f), roomScoped: true);
                var backGlassMat = MakeLitMat("BackWindowGlass", new Color(0.62f, 0.88f, 1.0f, 0.55f), smoothness: 0.9f, transparent: true, roomScoped: true);
                CreateBox("BackWindowFrameTop", p, new Vector3(0f, 3.25f, max.Z - 0.02f), new Vector3(4.5f, 0.12f, 0.12f), trimMat);
                CreateBox("BackWindowFrameBot", p, new Vector3(0f, 1.45f, max.Z - 0.02f), new Vector3(4.5f, 0.12f, 0.12f), trimMat);
                CreateBox("BackWindowFrameL", p, new Vector3(-2.18f, 2.35f, max.Z - 0.02f), new Vector3(0.12f, 1.9f, 0.12f), trimMat);
                CreateBox("BackWindowFrameR", p, new Vector3(2.18f, 2.35f, max.Z - 0.02f), new Vector3(0.12f, 1.9f, 0.12f), trimMat);
                _backWindowGlassGo = CreateBox("BackWindowGlass", p, new Vector3(0f, 2.35f, max.Z - 0.03f), new Vector3(4.24f, 1.72f, 0.04f), backGlassMat, shadow: false);
                _backWindowOpenGo = CreateBox("BackWindowOpen", p, new Vector3(0f, 2.35f, max.Z - 0.01f), new Vector3(4.24f, 1.72f, 0.03f), openExtMat, shadow: false);
                _backWindowOpenGo.SetActive(false);
                CreateBox("TvCredenza", p, new Vector3(0.1f, 0.3f, 6.2f), new Vector3(2.45f, 0.6f, 0.55f), trimMat);
                CreateBox("VasePedestal", p, new Vector3(-1.35f, 0.3f, 5.45f), new Vector3(0.72f, 0.6f, 0.72f), trimMat);
                CreateBox("GlobeShelf", p, new Vector3(1.65f, 0.33f, 5.6f), new Vector3(0.68f, 0.66f, 0.68f), trimMat);
            }

            var teeRing = CreateCylinder("KickTeeMark", p, new Vector3(room.TeePosition.X, 0.012f, room.TeePosition.Z), new Vector3(0.54f, 0.008f, 0.54f), MakeUnlitMat("TeeMark", Palette.ArcActive, roomScoped: true));
            teeRing.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private void BuildBallVisual()
        {
            var ballRoot = new GameObject("Kickball");
            ballRoot.transform.SetParent(_worldRoot, false);

            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "BallShell";
            sphere.transform.SetParent(ballRoot.transform, false);
            float d = 0.36f;
            sphere.transform.localScale = new Vector3(d, d, d);
            Destroy(sphere.GetComponent<Collider>());
            sphere.GetComponent<Renderer>().sharedMaterial = MakeLitMat("KickballCoral", Palette.KickballCoral, smoothness: 0.62f);

            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stripe.name = "SpinStripe";
            stripe.transform.SetParent(ballRoot.transform, false);
            stripe.transform.localScale = new Vector3(d * 1.015f, d * 0.14f, d * 1.015f);
            Destroy(stripe.GetComponent<Collider>());
            _ballRimMat = MakeLitMat("KickballStripe", Palette.KickballStripe, smoothness: 0.4f);
            _ballRimRenderer = stripe.GetComponent<Renderer>();
            _ballRimRenderer.sharedMaterial = _ballRimMat;

            _ballVisual = ballRoot.transform;
        }

        private void BuildPropVisuals()
        {
            var snap = World.CaptureSnapshot();
            var sofaMat = MakeLitMat("SofaSage", Palette.SofaSage, smoothness: 0.12f, roomScoped: true);
            var sofaLightMat = MakeLitMat("SofaSageLight", Palette.SofaSageLight, smoothness: 0.14f, roomScoped: true);
            var glassMat = MakeLitMat("TableGlass", Palette.GlassTint, smoothness: 0.9f, transparent: true, roomScoped: true);
            var walnutMat = MakeLitMat("PropWalnut", Palette.TrimWalnut, smoothness: 0.3f, roomScoped: true);
            var brassMat = MakeLitMat("LampBrass", Palette.LampBrass, smoothness: 0.72f, metallic: 0.8f, roomScoped: true);
            var shadeMat = MakeLitMat("LampAmber", Palette.LampAmber, smoothness: 0.25f, emission: Palette.LampAmber * 0.55f, roomScoped: true);
            var vaseMat = MakeLitMat("VaseTerracotta", Palette.VaseTerracotta, smoothness: 0.48f, roomScoped: true);
            var tvMat = MakeLitMat("TvSlate", Palette.TvBodySlate, smoothness: 0.55f, metallic: 0.2f, roomScoped: true);
            var tvGlowMat = MakeUnlitMat("TvGlow", Palette.TvScreenGlow, roomScoped: true);
            var flamingoMat = MakeLitMat("FlamingoPink", Palette.FlamingoPink, smoothness: 0.5f, roomScoped: true);
            var gnomeMat = MakeLitMat("GnomeRed", Palette.GnomeRed, smoothness: 0.35f, roomScoped: true);
            var grillMat = MakeLitMat("GrillCharcoal", Palette.GrillCharcoal, smoothness: 0.65f, metallic: 0.6f, roomScoped: true);
            var stoneMat = MakeLitMat("BirdbathStone", Palette.BirdbathStone, smoothness: 0.12f, roomScoped: true);
            var mailboxMat = MakeLitMat("MailboxNavy", Palette.MailboxNavy, smoothness: 0.5f, metallic: 0.5f, roomScoped: true);
            var toolboxMat = MakeLitMat("ToolboxRed", Palette.ToolboxRed, smoothness: 0.55f, metallic: 0.4f, roomScoped: true);
            var coneMat = MakeLitMat("ConeOrange", Palette.ConeOrange, smoothness: 0.4f, roomScoped: true);
            var paintMat = MakeLitMat("PaintTeal", Palette.PaintCanTeal, smoothness: 0.45f, metallic: 0.35f, roomScoped: true);
            var boomboxMat = MakeLitMat("BoomboxGraphite", Palette.BoomboxGraphite, smoothness: 0.35f, roomScoped: true);

            for (int i = 0; i < snap.Props.Length; i++)
            {
                var p = snap.Props[i];
                var root = new GameObject($"Prop_{p.PropId}");
                root.transform.SetParent(_roomContainer.transform, false);
                root.transform.localPosition = ToUnity(p.Center);
                Vector3 size = ToUnity(p.HalfExtents) * 2f;

                switch (p.PropId)
                {
                    case "lr_sofa_cushion_wall":
                        CreateBox("Base", root.transform, new Vector3(0f, -size.y * 0.26f, 0f), new Vector3(size.x, size.y * 0.48f, size.z), sofaMat);
                        CreateBox("Backrest", root.transform, new Vector3(-size.x * 0.32f, size.y * 0.18f, 0f), new Vector3(size.x * 0.36f, size.y * 0.64f, size.z), sofaLightMat);
                        break;
                    case "lr_coffee_table_glass":
                        CreateBox("GlassTop", root.transform, Vector3.zero, size, glassMat, shadow: false);
                        float lx = size.x * 0.42f;
                        float lz = size.z * 0.4f;
                        float legH = p.Center.Y - (size.y * 0.5f);
                        float legY = -(size.y * 0.5f) - (legH * 0.5f);
                        CreateBox("LegFL", root.transform, new Vector3(-lx, legY, -lz), new Vector3(0.08f, legH, 0.08f), walnutMat);
                        CreateBox("LegFR", root.transform, new Vector3(lx, legY, -lz), new Vector3(0.08f, legH, 0.08f), walnutMat);
                        CreateBox("LegBL", root.transform, new Vector3(-lx, legY, lz), new Vector3(0.08f, legH, 0.08f), walnutMat);
                        CreateBox("LegBR", root.transform, new Vector3(lx, legY, lz), new Vector3(0.08f, legH, 0.08f), walnutMat);
                        break;
                    case "lr_lamp_ceramic":
                        CreateCylinder("Foot", root.transform, new Vector3(0f, -size.y * 0.46f, 0f), new Vector3(0.46f, 0.06f, 0.46f), brassMat);
                        CreateCylinder("Stem", root.transform, new Vector3(0f, -size.y * 0.02f, 0f), new Vector3(0.09f, size.y * 0.45f, 0.09f), brassMat);
                        CreateCylinder("Shade", root.transform, new Vector3(0f, size.y * 0.32f, 0f), new Vector3(0.56f, 0.24f, 0.56f), shadeMat);
                        break;
                    case "lr_vase_heirloom":
                        CreateCylinder("Belly", root.transform, new Vector3(0f, -size.y * 0.14f, 0f), new Vector3(size.x * 0.92f, size.y * 0.36f, size.z * 0.92f), vaseMat);
                        CreateCylinder("Neck", root.transform, new Vector3(0f, size.y * 0.26f, 0f), new Vector3(size.x * 0.46f, size.y * 0.18f, size.z * 0.46f), vaseMat);
                        CreateCylinder("Rim", root.transform, new Vector3(0f, size.y * 0.44f, 0f), new Vector3(size.x * 0.6f, 0.03f, size.z * 0.6f), brassMat);
                        break;
                    case "lr_tv_flatscreen":
                        CreateBox("ScreenBody", root.transform, Vector3.zero, new Vector3(size.x, size.y, size.z * 0.48f), tvMat);
                        CreateBox("GlowStrip", root.transform, new Vector3(0f, -size.y * 0.43f, -size.z * 0.26f), new Vector3(size.x * 0.88f, 0.045f, 0.03f), tvGlowMat, shadow: false);
                        CreateBox("Stand", root.transform, new Vector3(0f, -size.y * 0.54f, 0f), new Vector3(size.x * 0.42f, 0.06f, 0.22f), brassMat);
                        break;
                    case "lr_snow_globe":
                        CreateCylinder("Base", root.transform, new Vector3(0f, -size.y * 0.36f, 0f), new Vector3(size.x * 0.72f, size.y * 0.16f, size.z * 0.72f), brassMat);
                        CreateSphere("Globe", root.transform, new Vector3(0f, size.y * 0.1f, 0f), Vector3.one * (size.x * 0.95f), glassMat);
                        break;
                    case "by_patio_grill":
                        CreateCylinder("Legs", root.transform, new Vector3(0f, -size.y * 0.24f, 0f), new Vector3(size.x * 0.55f, size.y * 0.32f, size.z * 0.55f), grillMat);
                        CreateSphere("Kettle", root.transform, new Vector3(0f, size.y * 0.12f, 0f), new Vector3(size.x, size.y * 0.66f, size.z), grillMat);
                        break;
                    case "by_flamingo_plastic":
                        CreateCylinder("Legs", root.transform, new Vector3(0f, -size.y * 0.28f, 0f), new Vector3(0.08f, size.y * 0.28f, 0.08f), brassMat);
                        CreateSphere("Body", root.transform, new Vector3(0f, size.y * 0.06f, 0f), new Vector3(0.32f, 0.24f, 0.46f), flamingoMat);
                        CreateCylinder("Neck", root.transform, new Vector3(0f, size.y * 0.32f, 0.12f), new Vector3(0.08f, 0.24f, 0.08f), flamingoMat);
                        break;
                    case "by_lawn_gnome":
                        CreateCylinder("Coat", root.transform, new Vector3(0f, -size.y * 0.18f, 0f), new Vector3(size.x * 0.78f, size.y * 0.32f, size.z * 0.78f), mailboxMat);
                        CreateSphere("Hat", root.transform, new Vector3(0f, size.y * 0.28f, 0f), new Vector3(size.x * 0.65f, size.y * 0.44f, size.z * 0.65f), gnomeMat);
                        break;
                    case "by_greenhouse_pane":
                    case "gr_windshield_spare":
                    case "gr_window_bank":
                        CreateBox("Pane", root.transform, Vector3.zero, size, glassMat, shadow: false);
                        CreateBox("FrameBottom", root.transform, new Vector3(0f, -size.y * 0.5f, 0f), new Vector3(size.x + 0.08f, 0.07f, size.z + 0.04f), walnutMat);
                        break;
                    case "by_ceramic_planter":
                        CreateCylinder("Pot", root.transform, Vector3.zero, new Vector3(size.x * 0.92f, size.y * 0.5f, size.z * 0.92f), vaseMat);
                        break;
                    case "by_birdbath":
                        CreateCylinder("Column", root.transform, new Vector3(0f, -size.y * 0.15f, 0f), new Vector3(size.x * 0.35f, size.y * 0.4f, size.z * 0.35f), stoneMat);
                        CreateCylinder("Bowl", root.transform, new Vector3(0f, size.y * 0.32f, 0f), new Vector3(size.x, size.y * 0.16f, size.z), stoneMat);
                        break;
                    case "by_mailbox":
                        CreateBox("Box", root.transform, new Vector3(0f, size.y * 0.2f, 0f), new Vector3(size.x, size.y * 0.52f, size.z), mailboxMat);
                        CreateBox("Post", root.transform, new Vector3(0f, -size.y * 0.35f, 0f), new Vector3(0.1f, size.y * 0.7f, 0.1f), walnutMat);
                        break;
                    case "gr_paint_can_stack":
                        CreateCylinder("CanBottom", root.transform, new Vector3(0f, -size.y * 0.24f, 0f), new Vector3(size.x * 0.92f, size.y * 0.24f, size.z * 0.92f), paintMat);
                        CreateCylinder("CanTop", root.transform, new Vector3(0f, size.y * 0.24f, 0f), new Vector3(size.x * 0.85f, size.y * 0.24f, size.z * 0.85f), shadeMat);
                        break;
                    case "gr_traffic_cone":
                        CreateBox("Base", root.transform, new Vector3(0f, -size.y * 0.44f, 0f), new Vector3(size.x, 0.08f, size.z), boomboxMat);
                        CreateCylinder("Cone", root.transform, new Vector3(0f, 0.02f, 0f), new Vector3(size.x * 0.65f, size.y * 0.48f, size.z * 0.65f), coneMat);
                        break;
                    case "gr_toolbox_red":
                        CreateBox("Box", root.transform, Vector3.zero, size, toolboxMat);
                        CreateBox("Handle", root.transform, new Vector3(0f, size.y * 0.56f, 0f), new Vector3(size.x * 0.5f, 0.06f, 0.08f), brassMat);
                        break;
                    case "gr_mason_jar_bolts":
                        CreateCylinder("Jar", root.transform, Vector3.zero, new Vector3(size.x * 0.82f, size.y * 0.5f, size.z * 0.82f), glassMat);
                        CreateCylinder("Lid", root.transform, new Vector3(0f, size.y * 0.46f, 0f), new Vector3(size.x * 0.72f, 0.06f, size.z * 0.72f), brassMat);
                        break;
                    case "gr_boombox":
                        CreateBox("Body", root.transform, Vector3.zero, size, boomboxMat);
                        CreateCylinder("SpeakerL", root.transform, new Vector3(-size.x * 0.28f, 0f, -size.z * 0.52f), new Vector3(0.24f, 0.03f, 0.24f), tvGlowMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                        CreateCylinder("SpeakerR", root.transform, new Vector3(size.x * 0.28f, 0f, -size.z * 0.52f), new Vector3(0.24f, 0.03f, 0.24f), tvGlowMat).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                        break;
                    default:
                        CreateBox("Body", root.transform, Vector3.zero, size, vaseMat);
                        break;
                }

                _propObjects[p.PropId] = root;
            }
        }

        private void BuildAimArcDots()
        {
            _arcDotActiveMat = MakeUnlitMat("ArcActive", Palette.ArcActive);
            _arcDotCancelMat = MakeUnlitMat("ArcCancel", Palette.ArcCancel);

            for (int i = 0; i < ArcDotCount; i++)
            {
                var dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = $"ArcDot_{i}";
                dot.transform.SetParent(_worldRoot, false);
                float t = i / (float)ArcDotCount;
                float s = Mathf.Lerp(0.11f, 0.055f, t);
                dot.transform.localScale = new Vector3(s, s, s);
                Destroy(dot.GetComponent<Collider>());
                var rend = dot.GetComponent<Renderer>();
                rend.sharedMaterial = _arcDotActiveMat;
                rend.shadowCastingMode = ShadowCastingMode.Off;
                dot.SetActive(false);
                _arcDots.Add(dot);
            }
        }

        private void BuildShardPool()
        {
            var defaultShardMat = MakeLitMat("ShardPoolMat", Palette.LampAmber, smoothness: 0.35f);
            for (int i = 0; i < ShardPoolSize; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"Shard_{i}";
                go.transform.SetParent(_worldRoot, false);
                Destroy(go.GetComponent<Collider>());
                var rend = go.GetComponent<Renderer>();
                rend.sharedMaterial = defaultShardMat;
                go.SetActive(false);

                _shardPool.Add(new ShardInstance { Go = go, Rend = rend, Active = false });
            }
        }

        private void BuildBackyardBirds()
        {
            var birdMat = MakeLitMat("FenceBirdMat", Palette.MailboxNavy, smoothness: 0.3f, roomScoped: true);
            for (int i = 0; i < BackyardBirds.Birds.Length; i++)
            {
                var bird = BackyardBirds.Birds[i];
                var go = CreateSphere($"FenceBird_{bird.BirdId}", _roomContainer.transform, ToUnity(bird.Position), new Vector3(0.24f, 0.2f, 0.32f), birdMat);
                _birdVisuals.Add(go);
            }
        }

        private void Update()
        {
            if (!_mockModeEnabled || World == null) return;
            if (_toastTimer > 0f) _toastTimer -= Time.unscaledDeltaTime;
            if (_smackBannerTimer > 0f) _smackBannerTimer -= Time.unscaledDeltaTime;
            if (_fortunePopupTimer > 0f) _fortunePopupTimer -= Time.unscaledDeltaTime;
            if (_achievementToastTimer > 0f) _achievementToastTimer -= Time.unscaledDeltaTime;
            int nowSessionMs = GetSessionNowMs();
            for (int i = 0; i < _peerBots.Count; i++)
            {
                StepSinglePeerBot(_peerBots[i], nowSessionMs, Time.deltaTime);
            }
            if (SharedSession != null && Player != null)
            {
                bool dirty = _sessionSkillTaintedByDev || (Config != null && Config.IsTuningDirty);
                SharedSession.PublishPresenceIfDue(
                    nowSessionMs,
                    Player.Position,
                    World.Ball.Position,
                    World.Ball.IsInFlight,
                    Mathf.RoundToInt(Ledger != null ? Ledger.TotalDamageUsd : 0f),
                    MagicEightBallEquipped ? "eight_ball" : "classic_soccer",
                    dirty);
                SharedSession.Tick(nowSessionMs, SharedStructure);
                if (CurrentPlayMode == GamePlayMode.DailyEvent && DailyHighlights != null)
                {
                    var stageId = WindowController != null ? WindowController.CurrentStage.StageId : "den";
                    foreach (var peer in SharedSession.RemotePeers)
                    {
                        if (peer.RecentDamageInt > 0)
                        {
                            DailyHighlights.UpsertPeerBest(new DailyHighlightEntry(
                                peer.ClientId,
                                peer.DisplayName,
                                stageId,
                                peer.RecentDamageInt,
                                0,
                                1,
                                false,
                                DailyHighlights.ActiveBucketKey), isTuningDirty: false);
                        }
                    }
                }
                SyncRemotePeerVisuals();
            }
            if (CurrentPlayMode == GamePlayMode.DailyEvent && CurrentScreen == AppScreen.Playing && WindowController != null)
            {
                WindowController.AdvanceMs(Mathf.RoundToInt(Time.deltaTime * 1000f));
            }
            if (EightBallFortunes != null) EightBallFortunes.AdvanceMs(Mathf.RoundToInt(Time.deltaTime * 1000f));
            if (GhostMod != null && GhostMod.IsActive)
            {
                GhostMod.AdvanceMs(Mathf.RoundToInt(Time.deltaTime * 1000f), out bool ghostExpired);
                if (ghostExpired)
                {
                    SkinTelemetry?.Record(SkinTelemetryEventKind.V2GhostExpired, EightBallConfig.SkinId, 0);
                    ShowToast("Ghost modifier expired");
                }
            }

            HandleGlobalHotkeys();
            ProcessInputSystemUiTouches();
            float simDt = Time.deltaTime * ActionSlowMoScale;
            ImpactAudio?.AdvanceTime(Time.unscaledDeltaTime);
            if (Juice != null)
            {
                Juice.ReduceMotion = ReduceMotion;
                Juice.Step(Time.unscaledDeltaTime);
            }
            if (CurrentScreen == AppScreen.Playing)
            {
                HandleInput();
            }
            UpdateShards(simDt);
            if (_shockwaveTimer > 0f && _shockwaveRing != null)
            {
                _shockwaveTimer -= simDt;
                if (_shockwaveTimer <= 0f)
                {
                    _shockwaveRing.SetActive(false);
                }
                else
                {
                    float t = 1f - (_shockwaveTimer / _shockwaveDuration);
                    float d = Mathf.Lerp(0.4f, _shockwaveMaxDiameter, t);
                    _shockwaveRing.transform.localScale = new Vector3(d, Mathf.Lerp(0.16f, 0.02f, t), d);
                    Color c = new Color(Palette.ConeOrange.r, Palette.ConeOrange.g, Palette.ConeOrange.b, Mathf.Lerp(0.75f, 0f, t));
                    if (_shockwaveMat.HasProperty("_BaseColor")) _shockwaveMat.SetColor("_BaseColor", c);
                    if (_shockwaveMat.HasProperty("_Color")) _shockwaveMat.SetColor("_Color", c);
                }
            }
            UpdateAimArc();
            if (_avatarRig != null && Player != null)
            {
                _avatarRig.ApplyVisualPose(
                    ToUnity(Player.Position),
                    _currentAimDirXZ,
                    Player.IsMoving,
                    Player.IsSprinting,
                    IsCharging || _awaitingChainInput,
                    CurrentCharge01,
                    ReduceMotion,
                    simDt);
            }
            UpdateCamera(Time.unscaledDeltaTime);
            if (CurrentRoom != null && CurrentRoom.Theme == "backyard")
            {
                BackyardBirds.Step(simDt);
                for (int i = 0; i < _birdVisuals.Count && i < BackyardBirds.Birds.Length; i++)
                {
                    if (_birdVisuals[i] != null)
                    {
                        _birdVisuals[i].transform.localPosition = ToUnity(BackyardBirds.Birds[i].Position);
                    }
                }
            }
            if (Authority != null && Player != null)
            {
                if (CurrentScreen == AppScreen.Playing)
                {
                    if (Config != null && Config.IsTuningDirty) _runWasEverTuningDirty = true;
                    if (DailyHighlights != null && DailyHighlights.CheckRollover(DateTime.UtcNow))
                    {
                        ActiveDailyBucketKey = DailyHighlights.ActiveBucketKey;
                        ShowToast($"Daily Event rolled over: {DailyEventSelector.FormatBucketDate(ActiveDailyBucketKey)}");
                    }
                    if (TierGags != null)
                    {
                        TierGags.Step(Mathf.RoundToInt(simDt * 1000f));
                        if (World != null)
                        {
                            World.DamageScale = DamageScale * (TierGags.DamageScalePct / 100f);
                        }
                    }
                    Authority.IsHiddenBehindCover = CoverVolumeResolver.IsLineOfSightBlocked(
                        Authority.Position,
                        Player.Position,
                        CurrentRoom?.Props,
                        World.IsPropShattered);
                    bool authorityActive = CurrentPlayMode != GamePlayMode.TargetPractice;
                    AuthorityState prevAuth = Authority.State;
                    if (authorityActive)
                    {
                        Authority.Step(simDt, Player.Position, ChaosEnabled);
                        if ((prevAuth == AuthorityState.Chase || prevAuth == AuthorityState.Warn) && Authority.State == AuthorityState.Patrol)
                        {
                            SessionStats?.RecordAuthorityEscaped();
                        }
                    }
                    if (authorityActive && Authority.State == AuthorityState.Chase && ChaosEnabled && TierGags != null)
                    {
                        float catchDist = SimVec3.Distance(
                            new SimVec3(Authority.Position.X, 0f, Authority.Position.Z),
                            new SimVec3(Player.Position.X, 0f, Player.Position.Z));
                        if (catchDist <= 1.25f && TierGags.TryTriggerCatchGag(Authority.Profile.AuthorityId, ChaosEnabled, out var gag))
                        {
                            if (gag.ShouldRecallBall)
                            {
                                World.RecallBall();
                                SyncVisualsFromWorld();
                            }
                            ShowToast($"{Authority.Profile.DisplayName}: {gag.Headline}");
                        }
                    }
                    if ((Authority.State == AuthorityState.Warn || Authority.State == AuthorityState.Chase) && World.ActiveLiveBallCount > 0)
                    {
                        float hitScale = World.EnforceSkillProgression ? (World.Skill.HitboxScalePct / 100f) : 1.0f;
                        bool anyBallHit = false;
                        if (World.Ball.IsInFlight && !World.IsBallOutOfBounds)
                        {
                            float dist = SimVec3.Distance(
                                new SimVec3(World.Ball.Position.X, 0f, World.Ball.Position.Z),
                                new SimVec3(Authority.Position.X, 0f, Authority.Position.Z));
                            anyBallHit = dist <= 0.85f * hitScale && World.Ball.Position.Y <= 1.35f * Mathf.Max(1.0f, hitScale);
                        }
                        if (!anyBallHit)
                        {
                            for (int bi = 0; bi < World.ExtraLiveBallCount; bi++)
                            {
                                var exBall = World.GetExtraLiveBall(bi);
                                if (!exBall.IsInFlight) continue;
                                float dist = SimVec3.Distance(
                                    new SimVec3(exBall.Position.X, 0f, exBall.Position.Z),
                                    new SimVec3(Authority.Position.X, 0f, Authority.Position.Z));
                                if (dist <= 0.85f * hitScale && exBall.Position.Y <= 1.35f * Mathf.Max(1.0f, hitScale))
                                {
                                    anyBallHit = true;
                                    break;
                                }
                            }
                        }
                        if (anyBallHit)
                        {
                            string bType = ActiveModifierPreset == "armored" ? "heavy" : (ActiveModifierPreset == "explosive" ? "explosive" : "soccer");
                            bool knocked = Authority.TryHitKnees(bType, kickerPlayerId: "local_player");
                            RecordAchievementMetric("kneeShots", 1, isCumulativeDelta: true);
                            if (knocked)
                            {
                                SessionStats?.RecordAuthoritySubverted();
                                ImpactAudio?.TriggerImpact(AudioCueId.AuthorityBonk, 16f, priority: 4);
                                Juice?.TriggerCustomTag(Authority.Position, "BONK!", isHighlight: true);
                            }
                            ShowToast($"{Authority.Profile.DisplayName}: {Authority.LastPopup}");
                            if (knocked)
                            {
                                SpawnShatterBurst(ToUnity(Authority.Position) + Vector3.up * 0.9f, Palette.HudAccentGold, 0, 10);
                                _hitstopRemaining = ReduceMotion ? 0f : 0.045f;
                                _shakeTrauma = ReduceMotion ? 0f : Mathf.Min(1f, _shakeTrauma + 0.55f);
                            }
                        }
                    }
                }
                _authorityView?.ApplySnapshot(Authority, ToUnity(Player.Position), ReduceMotion, simDt);
            }
        }

        private void FixedUpdate()
        {
            if (!_mockModeEnabled || World == null) return;
            if (CurrentScreen != AppScreen.Playing) return;
            if (_hitstopRemaining > 0f)
            {
                _hitstopRemaining -= Time.fixedDeltaTime;
                return;
            }

            World.AdvanceFrame(Time.fixedDeltaTime * ActionSlowMoScale);
            if (World.Ball.IsInFlight && !World.IsBallOutOfBounds)
            {
                if (_hasPrevBallPos) SessionStats?.AddBallStep(_prevBallPos, World.Ball.Position);
                _prevBallPos = World.Ball.Position;
                _hasPrevBallPos = true;
            }
            else
            {
                _hasPrevBallPos = false;
            }
            if (Player != null)
            {
                if (_hasPrevPlayerPos) SessionStats?.AddPlayerStep(_prevPlayerPos, Player.Position);
                _prevPlayerPos = Player.Position;
                _hasPrevPlayerPos = true;
            }
            ProcessSimEvents(World.DrainEvents());
            ProcessSurfaceHits(World.DrainSurfaceHits());
            if (CurrentPlayMode == GamePlayMode.TargetPractice && TargetPractice != null)
            {
                CheckTargetPracticeHits();
            }
            SyncVisualsFromWorld();
        }

        private void CheckTargetPracticeHits()
        {
            if (World == null || TargetPractice == null) return;
            float r = World.BallConfig.RadiusMeters;
            bool hitAny = false;
            TargetHitResult hit = default;

            if (World.Ball.IsInFlight && !World.IsBallOutOfBounds)
            {
                int primaryKickId = (int)(World.ActiveKickId & 0x7FFFFFFF);
                if (TargetPractice.TryCheckBallHit(World.Ball.Position, r, World.Bounds, World.Rng, primaryKickId, out hit))
                {
                    hitAny = true;
                }
            }
            if (!hitAny)
            {
                for (int bi = 0; bi < World.ExtraLiveBallCount; bi++)
                {
                    var ex = World.GetExtraLiveBall(bi);
                    if (!ex.IsInFlight) continue;
                    // Extra balls pass kickId = 0 so they award bonus XP without inflating shot accuracy.
                    if (TargetPractice.TryCheckBallHit(ex.Position, r, World.Bounds, World.Rng, 0, out hit))
                    {
                        hitAny = true;
                        break;
                    }
                }
            }

            if (hitAny)
            {
                bool leveled = World.Skill.AddXp(hit.XpAwarded);
                SessionStats?.RecordTargetHit(hit.IsBullseye);
                ImpactAudio?.TriggerImpact(hit.IsBullseye ? AudioCueId.TargetBullseye : AudioCueId.TargetHit, hit.IsBullseye ? 20f : 14f, priority: 3);
                if (leveled) ImpactAudio?.TriggerImpact(AudioCueId.LevelUp, 22f, priority: 4);
                Juice?.TriggerCustomTag(hit.HitPosition, hit.IsBullseye ? $"BULLSEYE +{hit.XpAwarded} XP" : $"+{hit.XpAwarded} XP", hit.IsBullseye);
                SpawnShatterBurst(ToUnity(hit.HitPosition), hit.IsBullseye ? Palette.HudAccentGold : Palette.HudSuccessGreen, 0, hit.IsBullseye ? 16 : 9);
                _shakeTrauma = ReduceMotion ? 0f : Mathf.Min(1f, _shakeTrauma + (hit.IsBullseye ? 0.35f : 0.16f));
                string tag = hit.IsBullseye ? "BULLSEYE!" : "TARGET HIT!";
                string lvlTag = leveled ? $" • LV {World.Skill.Level}!" : "";
                ShowToast($"{tag} +{hit.XpAwarded} XP (x{hit.StreakCount}){lvlTag}");
                SyncTargetPracticeVisuals();
            }
        }

        private void SyncTargetPracticeVisuals()
        {
            if (_worldRoot == null) return;
            bool show = CurrentScreen == AppScreen.Playing && CurrentPlayMode == GamePlayMode.TargetPractice && TargetPractice != null;
            int count = show ? TargetPractice.Targets.Count : 0;

            while (_practiceTargetVisuals.Count < count)
            {
                if (_targetOuterMat == null) _targetOuterMat = MakeLitMat("PracticeTargetRed", Palette.HudDangerRed, smoothness: 0.25f);
                if (_targetMidMat == null) _targetMidMat = MakeLitMat("PracticeTargetCream", Palette.HudTextLight, smoothness: 0.2f);
                if (_targetBullseyeMat == null) _targetBullseyeMat = MakeLitMat("PracticeTargetGold", Palette.HudAccentGold, smoothness: 0.45f, emission: Palette.HudAccentGold * 0.35f);

                var root = new GameObject($"PracticeTarget_{_practiceTargetVisuals.Count + 1}");
                root.transform.SetParent(_worldRoot, false);

                var outer = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                outer.name = "OuterRing";
                outer.transform.SetParent(root.transform, false);
                outer.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                outer.transform.localScale = new Vector3(2f, 0.05f, 2f);
                Destroy(outer.GetComponent<Collider>());
                outer.GetComponent<Renderer>().sharedMaterial = _targetOuterMat;

                var mid = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                mid.name = "MidRing";
                mid.transform.SetParent(root.transform, false);
                mid.transform.localPosition = new Vector3(0f, 0f, -0.025f);
                mid.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                mid.transform.localScale = new Vector3(1.32f, 0.055f, 1.32f);
                Destroy(mid.GetComponent<Collider>());
                mid.GetComponent<Renderer>().sharedMaterial = _targetMidMat;

                var bull = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                bull.name = "Bullseye";
                bull.transform.SetParent(root.transform, false);
                bull.transform.localPosition = new Vector3(0f, 0f, -0.05f);
                bull.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                bull.transform.localScale = new Vector3(0.84f, 0.06f, 0.84f);
                Destroy(bull.GetComponent<Collider>());
                bull.GetComponent<Renderer>().sharedMaterial = _targetBullseyeMat;

                _practiceTargetVisuals.Add(root);
            }

            for (int i = 0; i < _practiceTargetVisuals.Count; i++)
            {
                bool active = i < count;
                var go = _practiceTargetVisuals[i];
                if (go.activeSelf != active) go.SetActive(active);
                if (!active) continue;
                var t = TargetPractice.Targets[i];
                go.transform.localPosition = ToUnity(t.Center);
                go.transform.localScale = Vector3.one * t.RadiusMeters;
            }
        }

        private void HandleGlobalHotkeys()
        {
            var kb = ResolveKeyboard();
            bool devToggle = _guiPressedKeys.Remove(KeyCode.BackQuote) | _guiPressedKeys.Remove(KeyCode.F1) |
                (kb != null && (kb.backquoteKey.wasPressedThisFrame || kb.f1Key.wasPressedThisFrame));
            if (devToggle && TryAllowToggle(KeyCode.F1))
            {
                IsDevOverlayOpen = !IsDevOverlayOpen;
                _guiPressedKeys.Clear();
                return;
            }

            bool escPressed = _guiPressedKeys.Remove(KeyCode.Escape) | (kb != null && kb.escapeKey.wasPressedThisFrame);
            if (escPressed && !IsCharging && TryAllowToggle(KeyCode.Escape))
            {
                if (CurrentScreen == AppScreen.Playing || CurrentScreen == AppScreen.Paused)
                {
                    TogglePause();
                    _guiPressedKeys.Clear();
                    return;
                }
                if (CurrentScreen == AppScreen.Settings)
                {
                    CurrentScreen = _settingsReturnScreen;
                    _guiPressedKeys.Clear();
                    return;
                }
            }

            if (CurrentScreen != AppScreen.Playing)
            {
                _guiPressedKeys.Clear();
                return;
            }

            bool rPressed = _guiPressedKeys.Remove(KeyCode.R) | (kb != null && kb.rKey.wasPressedThisFrame);
            bool mPressed = _guiPressedKeys.Remove(KeyCode.M) | (kb != null && kb.mKey.wasPressedThisFrame);
            bool cPressed = _guiPressedKeys.Remove(KeyCode.C) | (kb != null && kb.cKey.wasPressedThisFrame);
            bool d1Pressed = _guiPressedKeys.Remove(KeyCode.Alpha1) | (kb != null && kb.digit1Key.wasPressedThisFrame);
            bool d2Pressed = _guiPressedKeys.Remove(KeyCode.Alpha2) | (kb != null && kb.digit2Key.wasPressedThisFrame);
            bool d3Pressed = _guiPressedKeys.Remove(KeyCode.Alpha3) | (kb != null && kb.digit3Key.wasPressedThisFrame);
            _guiPressedKeys.Clear();

            if (rPressed && TryAllowToggle(KeyCode.R)) RestartDemo();
            if (mPressed && TryAllowToggle(KeyCode.M))
            {
                ReduceMotion = !ReduceMotion;
                ShowToast(ReduceMotion ? "Reduce Motion: ON" : "Reduce Motion: OFF");
            }
            if (cPressed && TryAllowToggle(KeyCode.C))
            {
                World.RecallBall();
                SyncVisualsFromWorld();
            }
            if (d1Pressed && TryAllowToggle(KeyCode.Alpha1)) LoadRoom(0, _selectedMode);
            if (d2Pressed && TryAllowToggle(KeyCode.Alpha2)) LoadRoom(1, _selectedMode);
            if (d3Pressed && TryAllowToggle(KeyCode.Alpha3)) LoadRoom(2, _selectedMode);
        }

        private void HandleInput()
        {
            if (World.RunState == RunState.Won || World.RunState == RunState.Lost)
            {
                IsCharging = false;
                _pointerCharging = false;
                _keyboardCharging = false;
                return;
            }

            var kb = ResolveKeyboard();
            var camFwd = _cam != null ? new SimVec3(_cam.transform.forward.x, 0f, _cam.transform.forward.z) : SimVec3.Forward;
            var camRight = _cam != null ? new SimVec3(_cam.transform.right.x, 0f, _cam.transform.right.z) : new SimVec3(1f, 0f, 0f);

            float moveRight = 0f;
            float moveForward = 0f;
            bool leftPressed = _touchMoveRight < -0.1f || _guiHeldKeys.Contains(KeyCode.A) || _guiHeldKeys.Contains(KeyCode.LeftArrow) || (kb != null && (kb.aKey.isPressed || kb.leftArrowKey.isPressed));
            bool rightPressed = _touchMoveRight > 0.1f || _guiHeldKeys.Contains(KeyCode.D) || _guiHeldKeys.Contains(KeyCode.RightArrow) || (kb != null && (kb.dKey.isPressed || kb.rightArrowKey.isPressed));
            bool backPressed = _touchMoveForward < -0.1f || _guiHeldKeys.Contains(KeyCode.S) || _guiHeldKeys.Contains(KeyCode.DownArrow) || (kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed));
            bool fwdPressed = _touchMoveForward > 0.1f || _guiHeldKeys.Contains(KeyCode.W) || _guiHeldKeys.Contains(KeyCode.UpArrow) || (kb != null && (kb.wKey.isPressed || kb.upArrowKey.isPressed));
            _touchMoveRight = 0f;
            _touchMoveForward = 0f;
            if (leftPressed) moveRight -= 1f;
            if (rightPressed) moveRight += 1f;
            if (backPressed) moveForward -= 1f;
            if (fwdPressed) moveForward += 1f;
            bool sprint = _guiHeldKeys.Contains(KeyCode.LeftShift) || _guiHeldKeys.Contains(KeyCode.RightShift) || (kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed));
            bool jumpPressed = _touchJumpQueued || _guiJumpQueued || (kb != null && kb.spaceKey.wasPressedThisFrame);
            _touchJumpQueued = false;
            _guiJumpQueued = false;

            if (Player != null)
            {
                if (jumpPressed && Player.TryJump())
                {
                    _shakeTrauma = ReduceMotion ? 0f : Mathf.Max(_shakeTrauma, 0.08f);
                }
                bool airHang = Player.IsAirborne && (IsCharging || IsActionSlowMoActive) && _comboArmedThisCharge;
                float gagSpeedMult = TierGags != null ? (TierGags.MoveSpeedScalePct / 100f) : 1f;
                Player.Step(moveRight, moveForward, sprint, camFwd, camRight, World.Bounds, CurrentRoom.Props, World.IsPropShattered, Time.deltaTime * ActionSlowMoScale * gagSpeedMult, airHangActive: airHang);
                if (Player.IsMoving)
                {
                    if (!IsCharging)
                    {
                        _currentAimDirXZ = new Vector3(Player.FacingDirXZ.X, 0f, Player.FacingDirXZ.Z).normalized;
                    }
                    World.SetTeePosition(Player.GetKickOrigin(World.Bounds, World.BallConfig.RadiusMeters, CurrentRoom.TeePosition.Y));
                }
            }

            if (World.IsBallOutOfBounds)
            {
                // Suppress kick charging and live-ball skill checks during OOB retrieval (movement stays open!).
                _keyboardCharging = false;
                _pointerCharging = false;
                _comboArmedThisCharge = false;
                if (IsActionSlowMoActive || (SkillCheck != null && SkillCheck.IsActive))
                {
                    EndActionComboSlowMo();
                }
                IsCharging = false;
                CurrentCharge01 = 0f;
                IsInCancelZone = false;
                return;
            }

            float spinDelta = 0f;
            if (_guiHeldKeys.Contains(KeyCode.Q) || (kb != null && kb.qKey.isPressed)) spinDelta -= 1f;
            if (_guiHeldKeys.Contains(KeyCode.E) || (kb != null && kb.eKey.isPressed)) spinDelta += 1f;
            CurrentSpin = Mathf.Clamp(CurrentSpin + spinDelta * Time.deltaTime * 1.6f, -1f, 1f);

            if (_touchKickHold && !_touchKickWasActive) _touchKickDownQueued = true;
            if (!_touchKickHold && _touchKickWasActive) _touchKickUpQueued = true;
            _touchKickWasActive = _touchKickHold;
            bool kickDown = _touchKickDownQueued || _guiKickDownQueued || (kb != null && kb.kKey.wasPressedThisFrame);
            bool kickHeld = _touchKickHold || _guiHeldKeys.Contains(KeyCode.K) || (kb != null && kb.kKey.isPressed);
            bool kickUp = _touchKickUpQueued || _guiKickUpQueued || (kb != null && kb.kKey.wasReleasedThisFrame);
            _touchKickDownQueued = false;
            _touchKickUpQueued = false;
            _touchKickHold = false;
            _guiKickDownQueued = false;
            _guiKickUpQueued = false;

            // Advance chained skill-check ring in real-time while world runs in super-slo-mo.
            if (IsActionSlowMoActive && _awaitingChainInput)
            {
                SkillCheck.AdvanceChainMs(Mathf.RoundToInt(Time.unscaledDeltaTime * 1000f), out bool missedCycle);
                CurrentCharge01 = SkillCheck.RingProgressPct / 100f;
                if (missedCycle)
                {
                    var missCmd = BuildCurrentKeyboardKick(cancelled: false, consumeId: true);
                    EndActionComboSlowMo();
                    World.ApplyKick(missCmd);
                    ProcessSimEvents(World.DrainEvents());
                    CurrentCharge01 = 0f;
                    ShowToast("TOO LATE — COMBO ENDED");
                }
                else if (kickDown)
                {
                    var nextCmd = BuildCurrentKeyboardKick(cancelled: false, consumeId: true);
                    HandleComboChainRelease(nextCmd, isAerial: _comboArmedThisCharge);
                    return;
                }
            }

            if (kickDown && !_awaitingChainInput)
            {
                if (TierGags != null && TierGags.BlocksKicking)
                {
                    ShowToast($"{TierGags.ActiveHeadline} ({Mathf.CeilToInt(TierGags.RemainingMs / 1000f)}s)");
                    return;
                }
                _liveBallTargetArmedThisCharge = Player != null && World.TrySelectClosestLiveBall(Player.Position, Player.Config.ComboKickRadiusM, out _);
                _keyboardCharging = true;
                _keyboardCharge01 = 0.08f;
                _comboArmedThisCharge = Player != null && Player.IsAirborne && _liveBallTargetArmedThisCharge;
                var ctx = LiveBallEligibilityGate.Evaluate(World.GetEligibilitySnapshot(), LiveBallGate, out var gateReason);
                if ((_comboArmedThisCharge || ctx == KickContext.LiveBallSkillCheck) && SkillCheck != null && SkillCheck.Begin(gateReason == LiveBallTriggerReason.None ? LiveBallTriggerReason.Airborne : gateReason, chaosEnabled: true))
                {
                    _actionSlowMoEngaged = true;
                    _actionComboChainCount = 0;
                    World.KickTelemetry.Record(KickTelemetryEventKind.SkillCheckOpened, 0, SkillCheck.CurrentTier.TierId, 0, 0, ReleasePayloadKind.None, gateReason);
                }
                else
                {
                    StationaryCharge?.Begin();
                }
            }
            if (_keyboardCharging && kickHeld)
            {
                int deltaMs = Mathf.RoundToInt((SkillCheck != null && SkillCheck.IsActive ? Time.unscaledDeltaTime : Time.deltaTime) * 1000f);
                if (SkillCheck != null && SkillCheck.IsActive)
                {
                    SkillCheck.AdvanceChainMs(deltaMs, out bool missedCycle);
                    CurrentCharge01 = SkillCheck.RingProgressPct / 100f;
                    if (missedCycle)
                    {
                        _keyboardCharging = false;
                        _comboArmedThisCharge = false;
                        var missCmd = BuildCurrentKeyboardKick(cancelled: false, consumeId: true);
                        EndActionComboSlowMo();
                        World.ApplyKick(missCmd);
                        ProcessSimEvents(World.DrainEvents());
                        CurrentCharge01 = 0f;
                        IsInCancelZone = false;
                        ShowToast("TOO LATE — COMBO ENDED");
                    }
                }
                else
                {
                    StationaryCharge?.AdvanceMs(deltaMs);
                    _keyboardCharge01 = StationaryCharge != null ? StationaryCharge.PowerPct / 100f : Mathf.Clamp01(_keyboardCharge01 + Time.deltaTime * 0.92f);
                    CurrentCharge01 = _keyboardCharge01;
                }
                bool escCancelKb = _guiHeldKeys.Contains(KeyCode.Escape) || (kb != null && kb.escapeKey.wasPressedThisFrame);
                IsInCancelZone = escCancelKb;
                if (escCancelKb)
                {
                    _keyboardCharging = false;
                    _comboArmedThisCharge = false;
                    EndActionComboSlowMo();
                    StationaryCharge?.Cancel();
                    IsInCancelZone = false;
                    ShowToast("Kick cancelled");
                }
            }
            if (_keyboardCharging && kickUp)
            {
                _keyboardCharging = false;
                bool fireAerial = _comboArmedThisCharge && World.Ball.IsInFlight;
                bool fireLive = _liveBallTargetArmedThisCharge && World.Ball.IsInFlight;
                var cmd = BuildCurrentKeyboardKick(cancelled: false, consumeId: true);
                if (SkillCheck != null && SkillCheck.IsActive && _actionSlowMoEngaged)
                {
                    HandleComboChainRelease(cmd, isAerial: fireAerial);
                }
                else
                {
                    _comboArmedThisCharge = false;
                    _liveBallTargetArmedThisCharge = false;
                    var outcome = StationaryCharge != null ? StationaryCharge.Release() : default;
                    World.KickTelemetry.Record(KickTelemetryEventKind.KickStationaryCharged, 0, 0, outcome.PowerPct, 0, ReleasePayloadKind.None, LiveBallTriggerReason.None);
                    if (fireAerial)
                    {
                        int bonus = Config != null ? Config.PlayerMove.AirComboBonusMultiplierInt : 1;
                        World.ApplyAerialComboKick(cmd, bonusMultiplierInt: bonus);
                        _avatarRig?.TriggerKickSwing(aerial: true);
                        ShowToast($"AIR COMBO! ({World.ComboMultiplier}x)");
                    }
                    else if (fireLive)
                    {
                        World.ApplyLiveBallKick(cmd);
                    }
                    else
                    {
                        World.ApplyKick(cmd);
                    }
                    ProcessSimEvents(World.DrainEvents());
                }
                CurrentCharge01 = 0f;
                IsInCancelZone = false;
            }

            bool pointerDown = false;
            bool pointerHeld = false;
            bool pointerUp = false;
            bool rightCancel = false;
            Vector2 pointerPos = Vector2.zero;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                pointerPos = mouse.position.ReadValue();
                pointerDown |= mouse.leftButton.wasPressedThisFrame;
                pointerHeld |= mouse.leftButton.isPressed;
                pointerUp |= mouse.leftButton.wasReleasedThisFrame;
                rightCancel |= mouse.rightButton.wasPressedThisFrame;
            }

            var touch = Touchscreen.current;
            if (touch != null && touch.primaryTouch.press.isPressed)
            {
                pointerPos = touch.primaryTouch.position.ReadValue();
                pointerDown |= touch.primaryTouch.press.wasPressedThisFrame;
                pointerHeld |= true;
            }
            else if (touch != null && touch.primaryTouch.press.wasReleasedThisFrame)
            {
                pointerPos = touch.primaryTouch.position.ReadValue();
                pointerUp |= true;
            }

            bool escCancel = kb != null && kb.escapeKey.wasPressedThisFrame;

            if (pointerDown && _awaitingChainInput && IsActionSlowMoActive && !_pointerConsumedByUi && !IsPointerOverOverlay(pointerPos))
            {
                var nextCmd = BuildCurrentKeyboardKick(cancelled: false, consumeId: true);
                HandleComboChainRelease(nextCmd, isAerial: _comboArmedThisCharge);
                return;
            }

            if (pointerDown && !_pointerCharging && !_pointerConsumedByUi && !IsPointerOverOverlay(pointerPos))
            {
                _liveBallTargetArmedThisCharge = Player != null && World.TrySelectClosestLiveBall(Player.Position, Player.Config.ComboKickRadiusM, out _);
                _pointerCharging = true;
                _comboArmedThisCharge = Player != null && Player.IsAirborne && _liveBallTargetArmedThisCharge;
                _dragStartScreen = pointerPos;
                _currentPointerDrag = Vector2.zero;
                _dragAim?.BeginDrag(pointerPos.x, pointerPos.y, Screen.height);
                if (_comboArmedThisCharge && SkillCheck != null)
                {
                    SkillCheck.Begin(LiveBallTriggerReason.Airborne, chaosEnabled: true);
                    _actionSlowMoEngaged = true;
                    _actionComboChainCount = 0;
                }
                IsInCancelZone = true;
                CurrentCharge01 = 0f;
            }

            if (_pointerCharging && (rightCancel || escCancel))
            {
                _pointerCharging = false;
                _comboArmedThisCharge = false;
                _currentPointerDrag = Vector2.zero;
                _dragAim?.Cancel();
                EndActionComboSlowMo();
                CurrentCharge01 = 0f;
                IsInCancelZone = false;
                ShowToast("Kick cancelled");
            }
            else if (_pointerCharging && pointerHeld)
            {
                _currentPointerDrag = pointerPos - _dragStartScreen;
                _dragAim?.UpdateDrag(pointerPos.x, pointerPos.y);
                if (SkillCheck != null && SkillCheck.IsActive)
                {
                    SkillCheck.AdvanceChainMs(Mathf.RoundToInt(Time.unscaledDeltaTime * 1000f), out bool missedCycle);
                    if (missedCycle)
                    {
                        _pointerCharging = false;
                        _comboArmedThisCharge = false;
                        var missCmd = BuildCurrentKeyboardKick(cancelled: false, consumeId: true);
                        EndActionComboSlowMo();
                        World.ApplyKick(missCmd);
                        ProcessSimEvents(World.DrainEvents());
                        CurrentCharge01 = 0f;
                        IsInCancelZone = false;
                        ShowToast("TOO LATE — COMBO ENDED");
                    }
                }
                var preview = _dragAim != null
                    ? _dragAim.Preview(camFwd, camRight, CurrentSpin, 0)
                    : _kickBuilder.PreviewFromDrag(_currentPointerDrag.x, _currentPointerDrag.y, CurrentSpin, explicitCancel: false, 0);
                float vh = Mathf.Max(1f, Screen.height);
                float fullPct = Config != null ? Config.DragAim.FullPowerDragViewportHeightPct : 28f;
                CurrentCharge01 = Mathf.Clamp01(((_currentPointerDrag.magnitude / vh) * 100f) / Mathf.Max(5f, fullPct));
                IsInCancelZone = preview.IsCancelled;
                if (!preview.IsCancelled)
                {
                    CurrentAimX = preview.AimDir.X;
                    _currentAimDirXZ = new Vector3(preview.AimDir.X, 0f, preview.AimDir.Z).normalized;
                }
            }
            else if (_pointerCharging && pointerUp)
            {
                _pointerCharging = false;
                bool fireAerial = _comboArmedThisCharge && World.Ball.IsInFlight;
                bool fireLive = _liveBallTargetArmedThisCharge && World.Ball.IsInFlight;
                _comboArmedThisCharge = false;
                _currentPointerDrag = Vector2.zero;
                var cmd = _dragAim != null
                    ? _dragAim.Release(pointerPos.x, pointerPos.y, camFwd, camRight, CurrentSpin, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), _kickCounter++)
                    : _kickBuilder.PreviewFromDrag((pointerPos - _dragStartScreen).x, (pointerPos - _dragStartScreen).y, CurrentSpin, explicitCancel: false, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), _kickCounter++);
                if (!cmd.IsCancelled)
                {
                    _currentAimDirXZ = new Vector3(cmd.AimDir.X, 0f, cmd.AimDir.Z).normalized;
                    if (SkillCheck != null && SkillCheck.IsActive && _actionSlowMoEngaged)
                    {
                        HandleComboChainRelease(cmd, isAerial: fireAerial);
                    }
                    else
                    {
                        _liveBallTargetArmedThisCharge = false;
                        if (fireAerial)
                        {
                            int bonus = Config != null ? Config.PlayerMove.AirComboBonusMultiplierInt : 1;
                            World.ApplyAerialComboKick(cmd, bonusMultiplierInt: bonus);
                            RecordAchievementMetric("aerialCombos", 1, isCumulativeDelta: true);
                            SessionStats?.RecordAerialCombo();
                            _avatarRig?.TriggerKickSwing(aerial: true);
                            ShowToast($"AIR COMBO! ({World.ComboMultiplier}x)");
                        }
                        else if (fireLive)
                        {
                            World.ApplyLiveBallKick(cmd);
                        }
                        else
                        {
                            World.ApplyKick(cmd);
                        }
                        ProcessSimEvents(World.DrainEvents());
                    }
                }
                else
                {
                    _liveBallTargetArmedThisCharge = false;
                    EndActionComboSlowMo();
                    ShowToast("Cancelled (short drag)");
                }
                CurrentCharge01 = 0f;
                IsInCancelZone = false;
            }

            IsCharging = _pointerCharging || _keyboardCharging;
        }

        public void ToggleMagicEightBall(bool enabled)
        {
            MagicEightBallEquipped = enabled;
            EightBallWear?.Reset();
            EightBallFortunes?.Reset();
            ApplyBallShellVisual();
            ShowToast(enabled ? "Magic 8-Ball Equipped!" : "Classic Kickball Equipped!");
        }

        private void ApplyBallShellVisual()
        {
            if (_ballVisual == null) return;
            var rend = _ballVisual.GetComponent<Renderer>();
            if (rend != null && rend.sharedMaterial != null)
            {
                Color body = (MagicEightBallEquipped && EightBallWear != null && !EightBallWear.BurstFired)
                    ? new Color(0.08f, 0.08f, 0.12f, 1f)
                    : Palette.KickballCoral;
                if (rend.sharedMaterial.HasProperty("_BaseColor")) rend.sharedMaterial.SetColor("_BaseColor", body);
                if (rend.sharedMaterial.HasProperty("_Color")) rend.sharedMaterial.SetColor("_Color", body);
            }
            if (_ballRimMat != null && MagicEightBallEquipped && EightBallWear != null && !EightBallWear.BurstFired)
            {
                Color sheen = EightBallWear.Stage == ShellWearStage.SeepingGoo ? new Color(0.35f, 0.25f, 0.85f, 1f)
                    : (EightBallWear.Stage == ShellWearStage.HairlineCracks ? new Color(0.55f, 0.65f, 0.95f, 1f) : new Color(0.28f, 0.42f, 0.92f, 1f));
                if (_ballRimMat.HasProperty("_BaseColor")) _ballRimMat.SetColor("_BaseColor", sheen);
                if (_ballRimMat.HasProperty("_Color")) _ballRimMat.SetColor("_Color", sheen);
            }
        }

        private void HandleEightBallBurst()
        {
            if (EightBallConfig == null || EightBallWear == null) return;
            var rep = ShellReplacementSpawner.SpawnReplacement(EightBallConfig, EightBallFortunes != null ? EightBallFortunes.LastRolledFortuneId : string.Empty, GhostMod);
            SkinTelemetry?.Record(SkinTelemetryEventKind.ShellBurst, EightBallConfig.SkinId, rep.GhostActive ? 2 : 1);
            SpawnShatterBurst(ToUnity(World.Ball.Position), new Color(0.18f, 0.16f, 0.45f), 0, 16);
            ApplyBallShellVisual();
            ShowToast(rep.GhostActive ? "8-BALL BURST! V2 Ghost Soccer!" : "8-BALL BURST! Swapped to Soccer!");
        }

        private void ApplySkillCheckOutcome(KickReleaseOutcome outcome)
        {
            if (MagicEightBallEquipped && EightBallWear != null && !EightBallWear.BurstFired && outcome.TierId > 0)
            {
                var crit = CriticalFailQuirkResolver.Evaluate(EightBallConfig.SkillKickFakeout, isLiveBallSkillKick: true, ChaosEnabled, World.Rng);
                if (crit.Triggered)
                {
                    World.Hitstop.Trigger(0, crit.BallHitstopTicks);
                    _fortunePopupText = crit.HeadlineText;
                    _fortunePopupTimer = crit.CinematicDurationMs / 1000f;
                    _isCriticalFailBanner = true;
                    SkinTelemetry?.Record(SkinTelemetryEventKind.CriticalFailQuirk, EightBallConfig.SkinId, 0);
                    ShowToast(crit.HeadlineText);
                    return; // zero multiplier, zero chaos payload, zero do-over!
                }
            }
            if (outcome.TierId > 0)
            {
                RecordAchievementMetric("smackTierMax", outcome.TierId, isCumulativeDelta: false);
                World.Hitstop.Trigger(0, outcome.HitstopTicks);
                _activeSmackBanner = outcome.SmackWord;
                _smackBannerScalePct = outcome.SmackScalePct;
                _smackBannerTimer = 0.65f;
                var mod = KickReleasePayloadDispatcher.ResolveModifier(outcome.ReleasePayload, chaosEnabled: true);
                if (mod != null)
                {
                    World.ActiveModifiers.AddModifier(mod);
                }
                ShowToast($"{outcome.SmackWord} ({outcome.DamageMultiplierInt}x)");
                World.KickTelemetry.Record(
                    outcome.WasSweetSpotHit ? KickTelemetryEventKind.SkillCheckSweetSpot : KickTelemetryEventKind.SkillCheckTierReleased,
                    0, outcome.TierId, outcome.PowerPct, outcome.HitstopTicks, outcome.ReleasePayload, outcome.TriggerReason);
                SpawnShatterBurst(ToUnity(World.Ball.Position), Palette.HudAccentGold, 0, 8 + outcome.TierId * 2);
                _shakeTrauma = ReduceMotion ? 0f : Mathf.Min(1f, _shakeTrauma + 0.25f + outcome.TierId * 0.14f);
            }
            else if (outcome.WasSteppedDown)
            {
                ShowToast("Plain Kick (stepped down)");
                World.KickTelemetry.Record(KickTelemetryEventKind.SkillCheckMissedStepDown, 0, 0, outcome.PowerPct, 0, ReleasePayloadKind.None, outcome.TriggerReason);
            }
        }

        private KickCommand BuildCurrentKeyboardKick(bool cancelled, bool consumeId = true)
        {
            long id = consumeId ? _kickCounter++ : 0;
            long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (cancelled) return KickCommand.Cancelled(id, ts);
            float ny = 0.14f + (0.24f * CurrentCharge01);
            var dir = new SimVec3(_currentAimDirXZ.x, ny, _currentAimDirXZ.z).Normalized;
            var spin = HoldAimKickBuilder.ComputeDefaultSpin(dir, CurrentSpin, CurrentCharge01);
            return new KickCommand(dir, Mathf.Max(0.1f, CurrentCharge01), spin, ts, id, false);
        }

        private void UpdateAimArc()
        {
            if (!IsCharging || World.RunState == RunState.Won || World.RunState == RunState.Lost)
            {
                for (int i = 0; i < _arcDots.Count; i++)
                {
                    if (_arcDots[i].activeSelf) _arcDots[i].SetActive(false);
                }
                if (_groundAimArrow != null && _groundAimArrow.activeSelf) _groundAimArrow.SetActive(false);
                return;
            }

            var camFwd = _cam != null ? new SimVec3(_cam.transform.forward.x, 0f, _cam.transform.forward.z) : SimVec3.Forward;
            var camRight = _cam != null ? new SimVec3(_cam.transform.right.x, 0f, _cam.transform.right.z) : new SimVec3(1f, 0f, 0f);
            KickCommand previewCmd = _pointerCharging
                ? (_dragAim != null ? _dragAim.Preview(camFwd, camRight, CurrentSpin, 0) : _kickBuilder.PreviewFromDrag(_currentPointerDrag.x, _currentPointerDrag.y, CurrentSpin, explicitCancel: false, 0))
                : BuildCurrentKeyboardKick(cancelled: false, consumeId: false);

            if (previewCmd.IsCancelled)
            {
                for (int i = 0; i < _arcDots.Count; i++)
                {
                    if (_arcDots[i].activeSelf) _arcDots[i].SetActive(false);
                }
                if (_groundAimArrow != null && _groundAimArrow.activeSelf) _groundAimArrow.SetActive(false);
                return;
            }

            Vector3 flatAim = new Vector3(previewCmd.AimDir.X, 0f, previewCmd.AimDir.Z);
            if (flatAim.sqrMagnitude > 1e-4f)
            {
                flatAim.Normalize();
                _currentAimDirXZ = flatAim;
                if (_groundAimArrow != null)
                {
                    float len = Mathf.Lerp(0.65f, 2.2f, previewCmd.Charge01);
                    _groundAimArrow.SetActive(true);
                    _groundAimArrow.transform.localPosition = new Vector3(World.TeePosition.X, 0.04f, World.TeePosition.Z) + flatAim * (len * 0.5f + 0.25f);
                    _groundAimArrow.transform.localRotation = Quaternion.LookRotation(flatAim, Vector3.up);
                    _groundAimArrow.transform.localScale = new Vector3(0.11f, 0.03f, len);
                }
            }

            var pts = World.PredictAimArc(previewCmd, maxPoints: ArcDotCount, maxBounces: 2);
            Material dotMat = IsInCancelZone ? _arcDotCancelMat : _arcDotActiveMat;

            for (int i = 0; i < _arcDots.Count; i++)
            {
                bool show = i < pts.Length;
                _arcDots[i].SetActive(show);
                if (show)
                {
                    _arcDots[i].transform.localPosition = ToUnity(pts[i]);
                    _arcDots[i].GetComponent<Renderer>().sharedMaterial = dotMat;
                }
            }
        }

        private PropDefinition FindPropDef(string propId)
        {
            for (int i = 0; i < CurrentRoom.Props.Count; i++)
            {
                if (CurrentRoom.Props[i].PropId == propId) return CurrentRoom.Props[i];
            }
            return null;
        }

        private void ProcessSimEvents(List<SimEvent> events)
        {
            for (int i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                switch (ev.Type)
                {
                    case SimEventType.RunStarted:
                        Trial.StartRun();
                        break;
                    case SimEventType.KickLaunched:
                        _currentChainDepth = 0;
                        SessionStats?.RecordKick();
                        ImpactAudio?.TriggerImpact(AudioCueId.KickLaunch, ev.ImpactSpeedMps, priority: 3);
                        if (CurrentPlayMode == GamePlayMode.TargetPractice && TargetPractice != null)
                        {
                            TargetPractice.RecordShotLaunched((int)(ev.KickId & 0x7FFFFFFF));
                        }
                        _avatarRig?.TriggerKickSwing();
                        _fovKick = ReduceMotion ? 0f : 3.2f;
                        _shakeTrauma = ReduceMotion ? 0f : Mathf.Max(_shakeTrauma, 0.18f);
                        break;
                    case SimEventType.WallBounce:
                    case SimEventType.PropBounced:
                        ImpactAudio?.TriggerImpact(ev.ImpactSpeedMps >= 10f ? AudioCueId.BounceHard : AudioCueId.BounceSoft, ev.ImpactSpeedMps, priority: 1);
                        _shakeTrauma = ReduceMotion ? 0f : Mathf.Max(_shakeTrauma, Mathf.Clamp01(ev.ImpactSpeedMps / 22f) * 0.35f);
                        if (MagicEightBallEquipped && EightBallWear != null && !EightBallWear.BurstFired)
                        {
                            bool isConcrete = CurrentRoom != null && (CurrentRoom.Theme == "garage");
                            EightBallWear.ApplyHit(isConcrete, isSkillKick: false, ChaosEnabled, out bool stageChanged, out bool burst);
                            if (stageChanged)
                            {
                                SkinTelemetry?.Record(SkinTelemetryEventKind.ShellStageChanged, EightBallConfig.SkinId, (int)EightBallWear.Stage);
                                ApplyBallShellVisual();
                            }
                            if (burst) HandleEightBallBurst();
                            else if (EightBallFortunes != null && EightBallFortunes.TryRoll(World.Rng, ChaosEnabled, out var fort))
                            {
                                _fortunePopupText = fort.TriangleText;
                                _fortunePopupTimer = 1.6f;
                                _isCriticalFailBanner = false;
                                RecordAchievementMetric("eightBallFortunes", 1, isCumulativeDelta: false);
                                SkinTelemetry?.Record(SkinTelemetryEventKind.FortuneRolled, EightBallConfig.SkinId, fort.MagnitudeInt);
                            }
                        }
                        else if (GhostMod != null && GhostMod.TryConsumeFirstBounceEcho(out string echoId))
                        {
                            _fortunePopupText = $"ECHO: {echoId.ToUpperInvariant()}";
                            _fortunePopupTimer = 1.4f;
                            _isCriticalFailBanner = false;
                            SkinTelemetry?.Record(SkinTelemetryEventKind.V2GhostEcho, EightBallConfig.SkinId, 1);
                        }
                        break;
                    case SimEventType.ExplosionDetonated:
                        ImpactAudio?.TriggerImpact(AudioCueId.Explosion, 24f, priority: 5);
                        Juice?.TriggerCustomTag(ev.Position, "BOOM!", isHighlight: true);
                        TriggerShockwaveVisual(ToUnity(ev.Position), ev.ImpactSpeedMps);
                        SpawnShatterBurst(ToUnity(ev.Position), Palette.ConeOrange, 0, 14);
                        if (CurrentRoom != null && CurrentRoom.Theme == "backyard")
                        {
                            BackyardBirds.NotifyNoiseOrImpact(ev.Position, directHit: false, out bool boomSilenced);
                            if (boomSilenced) ShowToast("BOOM! SILENCED THE BLOCK!");
                            else ShowToast("BOOM! SHOCKWAVE BLAST!");
                        }
                        else
                        {
                            ShowToast("BOOM! SHOCKWAVE BLAST!");
                        }
                        _hitstopRemaining = ReduceMotion ? 0f : 0.07f;
                        _shakeTrauma = ReduceMotion ? 0f : 1.0f;
                        _fovKick = ReduceMotion ? 0f : 7.0f;
                        Authority?.AddHeat(45, ChaosEnabled);
                        break;
                    case SimEventType.PropShattered:
                        if (!string.IsNullOrEmpty(ev.PropId))
                        {
                            var def = FindPropDef(ev.PropId);
                            string label = def != null ? def.Name : ev.PropId;
                            string matId = def != null ? def.MaterialId : "glass";
                            int baseCents = def != null ? def.ReplacementCostCents : ev.CostDeltaCents;
                            int desiredShards = baseCents >= 30000 ? 18 : 12;

                            if (Solver.TryBreak(_activeRunId, ev.PropId, ev.PropId, label, matId, baseCents, ev.KickId, _currentChainDepth, ev.Position, ev.ImpactSpeedMps, desiredShards, out var breakEv, out var evictedBurstIds))
                            {
                                DeactivateEvictedBursts(evictedBurstIds);
                                _currentChainDepth += 1;
                                Ledger.RecordBreak(breakEv);
                                if (_propObjects.TryGetValue(ev.PropId, out var go)) go.SetActive(false);
                                SpawnShatterBurst(ToUnity(ev.Position), ColorForProp(ev.PropId), breakEv.BurstId, breakEv.ShardsAllocated);
                                if (CurrentRoom.Theme == "backyard" && BackyardBirds.NotifyNoiseOrImpact(ev.Position, directHit: false, out bool silenced) && silenced)
                                {
                                    ShowToast("SILENCE THE BLOCK! +Bonus");
                                }
                                float mult = Mathf.Min(5f, 1f + breakEv.ChainDepth * 0.5f);
                                int dmgShown = Mathf.RoundToInt(baseCents / 100f * mult);
                                ImpactAudio?.TriggerMaterialShatter(matId, ev.ImpactSpeedMps);
                                Juice?.TriggerDamageFeedback(ev.Position, dmgShown, isHighlight: breakEv.ChainDepth >= 2, HapticStrength.Medium);
                                ShowToast($"{label} ({HudFormatter.FormatMultiplier(mult)}) +{HudFormatter.FormatCurrencyUsd(dmgShown)}");
                            }
                        }
                        float extraArmoredHitstop = ActiveModifierPreset == "armored" ? 0.025f : 0f;
                        _hitstopRemaining = ReduceMotion ? 0f : Mathf.Max(_hitstopRemaining, (ev.CostDeltaCents >= 35000 ? 0.055f : 0.035f) + extraArmoredHitstop);
                        _shakeTrauma = ReduceMotion ? 0f : Mathf.Min(1f, _shakeTrauma + (ActiveModifierPreset == "armored" ? 0.78f : 0.55f));
                        _fovKick = ReduceMotion ? 0f : Mathf.Max(_fovKick, ActiveModifierPreset == "armored" ? 5.8f : 4.5f);
                        Authority?.AddHeat(28, ChaosEnabled);
                        if (SharedStructure != null && !SharedStructure.IsCollapsed)
                        {
                            int dmgInt = Mathf.Max(50, ev.CostDeltaCents / 100);
                            var receipt = SharedStructure.ApplyDamage("local_player", dmgInt, isStarterBall: ActiveModifierPreset == "plain");
                            SharedSession?.PublishSharedDamage(
                                GetSessionNowMs(),
                                dmgInt,
                                Mathf.RoundToInt(Ledger != null ? Ledger.TotalDamageUsd : dmgInt),
                                World.Ball.Position,
                                MagicEightBallEquipped ? "eight_ball" : "classic_soccer",
                                Config != null && Config.IsTuningDirty);
                            if (receipt.IsFinalStraw)
                            {
                                RecordAchievementMetric("finalStrawCount", 1, isCumulativeDelta: true);
                                ShowToast($"FINAL STRAW! ({receipt.BonusMultiplierAppliedInt}x bonus!)");
                            }
                        }
                        RecordAchievementMetric("propsBroken", 1, isCumulativeDelta: true);
                        SessionStats?.RecordPropBroken(Mathf.Max(0, ev.CostDeltaCents / 100), World != null ? World.ComboMultiplier : 1);
                        RecordAchievementMetric("runDamageUsd", Mathf.RoundToInt(Ledger != null ? Ledger.TotalDamageUsd : 0f), isCumulativeDelta: false);
                        RecordAchievementMetric("comboMultiplier", Mathf.RoundToInt(World != null ? World.ComboMultiplier : 1f), isCumulativeDelta: false);
                        break;
                    case SimEventType.KickShanked:
                        SessionStats?.RecordShank();
                        ShowToast($"SHANK! ({ev.ImpactSpeedMps:+0.0;-0.0}° wobble — build leg skill!)");
                        break;
                    case SimEventType.WindowShattered:
                        SessionStats?.RecordWindowShattered(Mathf.Max(0, ev.CostDeltaCents > 0 ? ev.CostDeltaCents / 100 : 450));
                        ImpactAudio?.TriggerImpact(AudioCueId.WindowShatter, 22f, priority: 5);
                        Juice?.TriggerDamageFeedback(ev.Position, Mathf.Max(0, ev.CostDeltaCents > 0 ? ev.CostDeltaCents / 100 : 450), isHighlight: true, HapticStrength.Heavy);
                        if (_backWindowGlassGo != null) _backWindowGlassGo.SetActive(false);
                        if (_backWindowOpenGo != null) _backWindowOpenGo.SetActive(true);
                        Ledger.RecordBreak(new PropBreakEvent(
                            _activeRunId,
                            "lr_picture_window_break",
                            "lr_picture_window",
                            "Picture Window",
                            "glass",
                            ev.CostDeltaCents > 0 ? ev.CostDeltaCents : 45000,
                            ev.KickId,
                            chainDepth: 0,
                            position: ev.Position,
                            impactSpeedMps: ev.ImpactSpeedMps,
                            shardsAllocated: 0,
                            burstId: 0));
                        SpawnShatterBurst(ToUnity(ev.Position), Palette.GlassTint, 0, 18);
                        _shakeTrauma = ReduceMotion ? 0f : Mathf.Min(1f, _shakeTrauma + 0.65f);
                        ShowToast("WINDOW SHATTERED! +$450");
                        break;
                    case SimEventType.BallOutOfBounds:
                        SessionStats?.RecordOutOfBounds();
                        SpawnShatterBurst(ToUnity(ev.Position), Palette.HudAccentGold, 0, 8);
                        ShowToast(World.OutOfBoundsReason);
                        break;
                    case SimEventType.BallReturnedFromOob:
                        ShowToast(CurrentRoom != null && CurrentRoom.Theme == "backyard" ? "BACK FROM THE YARD! (+65 XP)" : "FOUND IT IN THE BUSHES! (+65 XP)");
                        break;
                    case SimEventType.RunWon:
                        if (CurrentPlayMode == GamePlayMode.DailyEvent)
                        {
                            DailyHighlights?.CheckRollover(DateTime.UtcNow);
                            bool runDirty = _sessionSkillTaintedByDev || _runWasEverTuningDirty || (Config != null && Config.IsTuningDirty);
                            if (!runDirty && _runDailyBucketKey == ActiveDailyBucketKey)
                            {
                                RecordAchievementMetric("dailyEventsCompleted", 1, isCumulativeDelta: true);
                            }
                            DailyHighlights?.RecordRun(new DailyHighlightEntry(
                                SharedSession != null ? SharedSession.LocalClientId : "local_player",
                                SharedSession != null ? SharedSession.DisplayName : "You",
                                WindowController != null ? WindowController.CurrentStage.StageId : "den",
                                Mathf.RoundToInt(Ledger != null ? Ledger.TotalDamageUsd : 0f),
                                Ledger != null ? Ledger.LineItems.Count : 0,
                                Mathf.RoundToInt(World != null ? World.ComboMultiplier : 1f),
                                SharedStructure != null && SharedStructure.IsCollapsed,
                                _runDailyBucketKey), runDirty);
                        }
                        Trial.CompleteCleared(World.RoundDurationSeconds - World.TimeRemainingSeconds, Ledger.TotalDamageUsd);
                        Progression.RecordRoomClear(Trial.Medal != ParMedal.None);
                        SubmitCompletedRunToHub();
                        Trial.OpenSummary();
                        ShowToast($"CLEARED! Medal: {Trial.Medal}");
                        break;
                    case SimEventType.RunLost:
                        if (CurrentPlayMode == GamePlayMode.DailyEvent)
                        {
                            DailyHighlights?.CheckRollover(DateTime.UtcNow);
                            bool runDirty = _sessionSkillTaintedByDev || _runWasEverTuningDirty || (Config != null && Config.IsTuningDirty);
                            DailyHighlights?.RecordRun(new DailyHighlightEntry(
                                SharedSession != null ? SharedSession.LocalClientId : "local_player",
                                SharedSession != null ? SharedSession.DisplayName : "You",
                                WindowController != null ? WindowController.CurrentStage.StageId : "den",
                                Mathf.RoundToInt(Ledger != null ? Ledger.TotalDamageUsd : 0f),
                                Ledger != null ? Ledger.LineItems.Count : 0,
                                Mathf.RoundToInt(World != null ? World.ComboMultiplier : 1f),
                                SharedStructure != null && SharedStructure.IsCollapsed,
                                _runDailyBucketKey), runDirty);
                        }
                        Trial.CompleteFailed(Ledger.TotalDamageUsd);
                        SubmitCompletedRunToHub();
                        Trial.OpenSummary();
                        ShowToast(_selectedMode == TrialMode.MaxDamageIn60s ? $"TIME! ${Ledger.TotalDamageUsd:N0}" : "TIME UP — Press R");
                        break;
                }
            }
        }

        private void SubmitCompletedRunToHub()
        {
            if (HubApi == null || World == null || CurrentRoom == null) return;
            string mode = CurrentPlayMode == GamePlayMode.DailyEvent ? HubRunModes.DailyEvent
                : (CurrentPlayMode == GamePlayMode.OpenPlay ? HubRunModes.OpenPlay
                : (CurrentPlayMode == GamePlayMode.TargetPractice ? HubRunModes.TargetPractice : HubRunModes.TimeTrial));
            string stageId = CurrentRoom.Theme == "backyard" ? "yard"
                : (CurrentRoom.Theme == "garage" ? "culdesac" : "den");
            bool runDirty = _sessionSkillTaintedByDev || _runWasEverTuningDirty || (Config != null && Config.IsTuningDirty);
            int catalogCeilingUsd = 0;
            for (int i = 0; i < CurrentRoom.Props.Count; i++)
            {
                if (CurrentRoom.Props[i].IsBreakable)
                {
                    catalogCeilingUsd += Math.Max(0, CurrentRoom.Props[i].ReplacementCostCents / 100);
                }
            }
            // Account for max combo multiplier & surface/window collateral without disabling sanity bounds.
            int ceiling = Math.Min(HubSubmissionValidator.MaxDamageUsd, Math.Max(2000, catalogCeilingUsd * 5 + 2500));
            var submission = new HubRunSubmission(
                runId: _activeRunId,
                userId: SharedSession != null ? SharedSession.LocalClientId : "local_player",
                mode: mode,
                stageId: stageId,
                damageUsd: Mathf.RoundToInt(Ledger != null ? Ledger.TotalDamageUsd : 0f),
                propsBroken: World.GetShatteredCount(),
                wallsBreached: 0,
                aerialCombos: SessionStats != null ? SessionStats.AerialCombos : 0,
                kneeShots: SessionStats != null ? SessionStats.AuthoritySubverted : 0,
                bestComboMultiplier: Mathf.Max(1, World.PeakComboMultiplier),
                smackTierMax: 0,
                eightBallFortunes: 0,
                durationMs: Mathf.RoundToInt((World.RoundDurationSeconds - World.TimeRemainingSeconds) * 1000f),
                seed: CurrentRoom.Seed,
                skinId: MagicEightBallEquipped ? "eight_ball" : "classic_soccer",
                isTuningDirty: runDirty,
                chaosEnabled: ChaosEnabled,
                dailyBucketKey: CurrentPlayMode == GamePlayMode.DailyEvent ? _runDailyBucketKey : (int?)null);
            HubApi.SubmitRun(submission, maxRoomDamageCeilingUsd: ceiling);
        }

        private Color ColorForProp(string propId)
        {
            switch (propId)
            {
                case "lr_coffee_table_glass":
                case "lr_snow_globe":
                case "by_greenhouse_pane":
                case "gr_windshield_spare":
                case "gr_window_bank":
                case "gr_mason_jar_bolts": return Palette.GlassTint;
                case "lr_lamp_ceramic": return Palette.LampAmber;
                case "lr_vase_heirloom":
                case "by_ceramic_planter": return Palette.VaseTerracotta;
                case "lr_tv_flatscreen":
                case "gr_boombox": return Palette.TvScreenGlow;
                case "by_flamingo_plastic": return Palette.FlamingoPink;
                case "by_lawn_gnome": return Palette.GnomeRed;
                case "by_birdbath": return Palette.BirdbathStone;
                case "by_mailbox": return Palette.MailboxNavy;
                case "gr_paint_can_stack": return Palette.PaintCanTeal;
                case "gr_traffic_cone": return Palette.ConeOrange;
                case "gr_toolbox_red": return Palette.ToolboxRed;
                default: return Palette.KickballCoral;
            }
        }

        private Material GetOrCreateShardMaterial(Color color)
        {
            string key = ColorUtility.ToHtmlStringRGBA(color);
            if (_shardMaterials.TryGetValue(key, out var cached) && cached != null) return cached;
            var mat = MakeLitMat($"Shard_{key}", color, smoothness: 0.45f, transparent: color.a < 0.99f);
            _shardMaterials[key] = mat;
            return mat;
        }

        private void DeactivateEvictedBursts(List<long> evictedBurstIds)
        {
            if (evictedBurstIds == null || evictedBurstIds.Count == 0) return;
            for (int i = 0; i < _shardPool.Count; i++)
            {
                var shard = _shardPool[i];
                if (!shard.Active) continue;
                if (evictedBurstIds.Contains(shard.BurstId))
                {
                    shard.Active = false;
                    shard.BurstId = 0;
                    shard.Go.SetActive(false);
                    _shardPool[i] = shard;
                }
            }
        }

        private void SpawnShatterBurst(Vector3 center, Color color, long burstId, int count)
        {
            int spawned = 0;
            var mat = GetOrCreateShardMaterial(color);
            for (int i = 0; i < _shardPool.Count && spawned < count; i++)
            {
                var shard = _shardPool[i];
                if (shard.Active) continue;

                Vector3 dir = new Vector3(World.Rng.Range(-1f, 1f), World.Rng.Range(0.25f, 1.3f), World.Rng.Range(-0.8f, 1.1f)).normalized;
                shard.Go.SetActive(true);
                shard.Go.transform.localPosition = center + dir * 0.14f;
                shard.BaseScale = new Vector3(World.Rng.Range(0.06f, 0.16f), World.Rng.Range(0.04f, 0.14f), World.Rng.Range(0.06f, 0.15f));
                shard.Go.transform.localScale = shard.BaseScale;
                shard.Rend.sharedMaterial = mat;
                shard.BurstId = burstId;
                shard.Velocity = dir * World.Rng.Range(2.8f, 7.2f);
                shard.AngularVel = new Vector3(World.Rng.Range(-420f, 420f), World.Rng.Range(-420f, 420f), World.Rng.Range(-420f, 420f));
                shard.MaxLife = World.Rng.Range(0.75f, 1.35f);
                shard.LifeRemaining = shard.MaxLife;
                shard.Active = true;
                _shardPool[i] = shard;
                spawned += 1;
            }
        }

        private void UpdateShards(float dt)
        {
            for (int i = 0; i < _shardPool.Count; i++)
            {
                var shard = _shardPool[i];
                if (!shard.Active) continue;

                shard.LifeRemaining -= dt;
                if (shard.LifeRemaining <= 0f)
                {
                    shard.Active = false;
                    shard.Go.SetActive(false);
                    if (shard.BurstId > 0)
                    {
                        Solver.ReleaseDebris(shard.BurstId, 1);
                        shard.BurstId = 0;
                    }
                    _shardPool[i] = shard;
                    continue;
                }

                shard.Velocity += Vector3.down * (14.5f * dt);
                Vector3 pos = shard.Go.transform.localPosition + shard.Velocity * dt;
                if (pos.y < 0.04f)
                {
                    pos.y = 0.04f;
                    shard.Velocity = new Vector3(shard.Velocity.x * 0.72f, -shard.Velocity.y * 0.38f, shard.Velocity.z * 0.72f);
                }
                shard.Go.transform.localPosition = pos;
                shard.Go.transform.Rotate(shard.AngularVel * dt);

                float life01 = Mathf.Clamp01(shard.LifeRemaining / shard.MaxLife);
                shard.Go.transform.localScale = shard.BaseScale * Mathf.Min(1f, life01 * 2.2f);
                _shardPool[i] = shard;
            }
        }

        private void SyncVisualsFromWorld()
        {
            var snap = World.CaptureSnapshot();
            _ballVisual.gameObject.SetActive(!World.IsBallOutOfBounds);
            _ballVisual.localPosition = ToUnity(snap.Ball.Position);
            if (_backWindowGlassGo != null) _backWindowGlassGo.SetActive(!World.WindowShattered);
            if (_backWindowOpenGo != null) _backWindowOpenGo.SetActive(World.WindowShattered);

            if (snap.Ball.IsInFlight)
            {
                Vector3 vel = ToUnity(snap.Ball.Velocity);
                Vector3 spinAxis = new Vector3(vel.z, snap.Ball.Spin.Y * 0.5f, -vel.x);
                if (spinAxis.sqrMagnitude > 0.001f)
                {
                    _ballVisual.Rotate(spinAxis.normalized, vel.magnitude * Time.fixedDeltaTime * ActionSlowMoScale * 95f, Space.World);
                }
            }

            SyncExtraBallVisuals();
            SyncTargetPracticeVisuals();

            for (int i = 0; i < snap.Props.Length; i++)
            {
                var p = snap.Props[i];
                if (_propObjects.TryGetValue(p.PropId, out var go)) go.SetActive(!p.IsShattered);
            }
        }

        private void SyncExtraBallVisuals()
        {
            if (_worldRoot == null || World == null) return;
            int count = World.ExtraLiveBallCount;
            while (_extraBallVisuals.Count < count)
            {
                if (_extraBallBodyMat == null)
                {
                    _extraBallBodyMat = MakeLitMat("ExtraKickballBody", new Color(0.95f, 0.52f, 0.24f), smoothness: 0.62f);
                }
                if (_extraBallStripeMat == null)
                {
                    _extraBallStripeMat = MakeLitMat("ExtraKickballStripe", Palette.TvScreenGlow, smoothness: 0.4f);
                }
                var ballRoot = new GameObject($"LiveBall_Extra_{_extraBallVisuals.Count + 1}");
                ballRoot.transform.SetParent(_worldRoot, false);
                float d = 0.36f;
                var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                sphere.name = "BallShell";
                sphere.transform.SetParent(ballRoot.transform, false);
                sphere.transform.localScale = new Vector3(d, d, d);
                Destroy(sphere.GetComponent<Collider>());
                sphere.GetComponent<Renderer>().sharedMaterial = _extraBallBodyMat;

                var stripe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                stripe.name = "SpinStripe";
                stripe.transform.SetParent(ballRoot.transform, false);
                stripe.transform.localScale = new Vector3(d * 1.015f, d * 0.14f, d * 1.015f);
                Destroy(stripe.GetComponent<Collider>());
                stripe.GetComponent<Renderer>().sharedMaterial = _extraBallStripeMat;

                _extraBallVisuals.Add(ballRoot);
            }

            for (int i = 0; i < _extraBallVisuals.Count; i++)
            {
                bool active = i < count;
                var go = _extraBallVisuals[i];
                if (go.activeSelf != active) go.SetActive(active);
                if (!active) continue;
                var exBall = World.GetExtraLiveBall(i);
                go.transform.localPosition = ToUnity(exBall.Position);
                Vector3 vel = ToUnity(exBall.Velocity);
                Vector3 spinAxis = new Vector3(vel.z, exBall.Spin.Y * 0.5f, -vel.x);
                if (spinAxis.sqrMagnitude > 0.001f)
                {
                    go.transform.Rotate(spinAxis.normalized, vel.magnitude * Time.fixedDeltaTime * ActionSlowMoScale * 95f, Space.World);
                }
            }
        }

        private void UpdateCamera(float dt)
        {
            _shakeTrauma = Mathf.Max(0f, _shakeTrauma - dt * 2.4f);
            _fovKick = Mathf.Max(0f, _fovKick - dt * 14f);
            if (_followCam != null && Config != null)
            {
                _followCam.UpdateCamera(
                    _cam,
                    Config.CameraFollow,
                    World.TeePosition,
                    World.Bounds,
                    _ballVisual.localPosition,
                    World.Ball.IsInFlight,
                    _shakeTrauma,
                    _fovKick,
                    ReduceMotion,
                    dt);
            }
        }

        private void ResetRunStateInternal()
        {
            _activeRunId = Guid.NewGuid().ToString("N");
            _currentChainDepth = 0;
            Solver.Reset();
            Ledger.Reset();
            Trial.Reset();
            for (int i = 0; i < _shardPool.Count; i++)
            {
                var s = _shardPool[i];
                s.Active = false;
                s.BurstId = 0;
                s.Go.SetActive(false);
                _shardPool[i] = s;
            }
            _hitstopRemaining = 0f;
            _shakeTrauma = 0f;
            _fovKick = 0f;
            _shockwaveTimer = 0f;
            if (_shockwaveRing != null) _shockwaveRing.SetActive(false);
            ClearEnvDecals();
            CurrentCharge01 = 0f;
            CurrentAimX = 0f;
            CurrentSpin = 0f;
            IsCharging = false;
            _pointerCharging = false;
            _keyboardCharging = false;
            _liveBallTargetArmedThisCharge = false;
            if (CurrentPlayMode == GamePlayMode.TargetPractice && TargetPractice != null && World != null)
            {
                TargetPractice.Reset(World.Bounds, World.Rng);
            }
            SyncVisualsFromWorld();
        }

        public void RestartDemo()
        {
            EndActionComboSlowMo();
            TierGags?.Reset();
            if (DailyHighlights != null && DailyHighlights.CheckRollover(DateTime.UtcNow))
            {
                ActiveDailyBucketKey = DailyHighlights.ActiveBucketKey;
            }
            _runWasEverTuningDirty = Config != null && Config.IsTuningDirty;
            _runDailyBucketKey = ActiveDailyBucketKey;
            World.Reset();
            Player?.Reset(CurrentRoom.TeePosition, SimVec3.Forward);
            _currentAimDirXZ = Vector3.forward;
            var authHome = new SimVec3(CurrentRoom.Bounds.Max.X - 1.15f, 0f, CurrentRoom.Bounds.Max.Z - 1.25f);
            Authority?.Configure(AuthorityProfile.ForRoomTheme(CurrentRoom.Theme), authHome, CurrentRoom.RoomId);
            World.SetTeePosition(CurrentRoom.TeePosition);
            _followCam?.SnapToRoom(_cam, Config != null ? Config.CameraFollow : CameraFollowConfig.Default, CurrentRoom.TeePosition, CurrentRoom.Bounds);
            ResetRunStateInternal();
            ShowToast($"{CurrentRoom.DisplayName} reset!");
        }

        private void ShowToast(string message)
        {
            _lastToast = message;
            _toastTimer = 2.0f;
        }

        private static Vector3 ToUnity(SimVec3 v) => new Vector3(v.X, v.Y, v.Z);

        private bool IsPointerOverOverlay(Vector2 screenPos)
        {
            float scale = Mathf.Max(0.5f, _lastUiScale);
            float vw = Screen.width / scale;
            Vector2 guiPos = new Vector2(screenPos.x / scale, (Screen.height - screenPos.y) / scale);
            for (int i = 0; i < _guiHitZones.Count; i++)
            {
                if (_guiHitZones[i].Rect.Contains(guiPos)) return true;
            }
            float leftH = _showTuningDrawer ? 544f : 220f;
            if (new Rect(12, 12, 306, leftH).Contains(guiPos)) return true;
            float rw = 476f;
            float rx = (vw - rw) * 0.5f;
            if (new Rect(rx - 4, 12, rw + 8, 72).Contains(guiPos)) return true;
            if (new Rect(vw - 252, 12, 240, 150).Contains(guiPos)) return true;
            if (TouchControlsVisible)
            {
                float vh = Screen.height / scale;
                if (new Rect(14, vh - 210, 210, 198).Contains(guiPos)) return true;
                if (new Rect(vw - 224, vh - 210, 210, 198).Contains(guiPos)) return true;
            }
            return false;
        }

        private void EnsureGuiStyles()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }
            if (_headerStyle != null) return;

            _headerStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, normal = { textColor = Palette.HudAccentGold } };
            _valueStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = Palette.HudTextLight } };
            _smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter, normal = { textColor = Palette.HudTextLight } };
            _receiptStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft, normal = { textColor = Palette.HudTextLight } };
            _bannerTitleStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Palette.HudTextLight } };
            _buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold };
        }

        private void DrawScreenTargetReticle(Vector3 worldPos, string label, Color color, float vw, float vh, float uiScale)
        {
            Vector3 sp = _cam.WorldToScreenPoint(worldPos);
            if (sp.z <= 0.1f) return;
            float sx = sp.x / uiScale;
            float sy = (Screen.height - sp.y) / uiScale;
            if (sx < 20f || sx > vw - 20f || sy < 20f || sy > vh - 20f) return;

            float half = 22f;
            float leg = 9f;
            float th = 2.5f;
            DrawRect(new Rect(sx - half, sy - half, leg, th), color);
            DrawRect(new Rect(sx - half, sy - half, th, leg), color);
            DrawRect(new Rect(sx + half - leg, sy - half, leg, th), color);
            DrawRect(new Rect(sx + half - th, sy - half, th, leg), color);
            DrawRect(new Rect(sx - half, sy + half - th, leg, th), color);
            DrawRect(new Rect(sx - half, sy + half - leg, th, leg), color);
            DrawRect(new Rect(sx + half - leg, sy + half - th, leg, th), color);
            DrawRect(new Rect(sx + half - th, sy + half - leg, th, leg), color);
            Color prev = _receiptStyle.normal.textColor;
            _receiptStyle.normal.textColor = color;
            GUI.Label(new Rect(sx - 56f, sy - half - 18f, 112f, 16f), label, _receiptStyle);
            _receiptStyle.normal.textColor = prev;
        }

        private void DrawRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _whiteTex);
            GUI.color = prev;
        }

        private void OnGUI()
        {
            CaptureGuiKeyboardEvent(Event.current);
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                _guiHitZones.Clear();
            }
            EnsureGuiStyles();
            float uiScale = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.65f);
            _lastUiScale = uiScale;
            Matrix4x4 prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));
            float vw = Screen.width / uiScale;
            float vh = Screen.height / uiScale;

            if (!_mockModeEnabled || World == null)
            {
                float pw = 480f;
                float ph = 136f;
                float px = (vw - pw) * 0.5f;
                float py = (vh - ph) * 0.5f;
                DrawRect(new Rect(px, py, pw, ph), new Color(0.08f, 0.07f, 0.06f, 0.94f));
                GUI.Label(new Rect(px, py + 22, pw, 36), "BALL-KICK SANDBOX INACTIVE", _bannerTitleStyle);
                GUI.Label(new Rect(px + 20, py + 72, pw - 40, 44), "Set BALLKICK_MOCK_MODE=true (or copy .env.example to .env) to load offline mock arenas.", _smallStyle);
                GUI.matrix = prevMatrix;
                return;
            }

            if (CurrentScreen == AppScreen.MainMenu)
            {
                DrawMainMenuOverlay(vw, vh);
                GUI.matrix = prevMatrix;
                return;
            }

            if (CurrentScreen == AppScreen.Settings)
            {
                DrawSettingsOverlay(vw, vh);
                GUI.matrix = prevMatrix;
                return;
            }

            var snap = World.CaptureSnapshot();
            bool isDirty = Config != null && Config.IsTuningDirty;
            bool eventEligible = Config != null && Config.IsDailyEventEligible(Mathf.RoundToInt(Ledger.TotalDamageUsd));

            // Top-left goal & damage ledger card.
            DrawRect(new Rect(16, 16, 298, 110), new Color(0.10f, 0.09f, 0.08f, 0.88f));
            string modeTag = DailyEventSelector.FormatModeTitle(CurrentPlayMode).ToUpperInvariant();
            string goalText = CurrentPlayMode == GamePlayMode.TargetPractice
                ? $"{CurrentRoom.DisplayName} — TARGET PRACTICE"
                : (CurrentPlayMode == GamePlayMode.OpenPlay
                    ? $"{CurrentRoom.DisplayName} — OPEN PLAY"
                    : (_selectedMode == TrialMode.MaxDamageIn60s
                        ? $"{CurrentRoom.DisplayName} — {modeTag} (60s)"
                        : $"{CurrentRoom.DisplayName} — {modeTag}"));
            GUI.Label(new Rect(28, 22, 274, 22), goalText, _headerStyle);
            GUI.Label(new Rect(28, 44, 130, 30), $"{snap.ShatteredCount} / {snap.BreakableTotalCount}", _valueStyle);
            GUI.Label(new Rect(156, 44, 148, 30), HudFormatter.FormatCurrencyUsd(Ledger.TotalDamageUsd), _valueStyle);
            GUI.Label(new Rect(28, 80, 274, 20), $"Kicks: {snap.KicksTaken}  •  Max Chain: {HudFormatter.FormatMultiplier(Mathf.Max(1, Ledger.MaxChain))}  •  Grade: {DestructionLedgerReducer.ComputeGrade(Ledger.TotalDamageUsd, CurrentRoom.Par.GoldDamageUsd)}", _smallStyle);

            // Compact Daily Event / Sandbox dev-tuning guard badge.
            Color badgeColor = eventEligible ? Palette.HudSuccessGreen : Palette.HudAccentGold;
            Color prevSmall = _smallStyle.normal.textColor;
            _smallStyle.normal.textColor = badgeColor;
            GUI.Label(new Rect(28, 102, 274, 20), HudFormatter.FormatEligibilityBadge(isDirty), _smallStyle);
            _smallStyle.normal.textColor = prevSmall;

            // Top-center room & mode switcher.
            float rw = 476f;
            float rx = (vw - rw) * 0.5f;
            DrawRect(new Rect(rx, 16, rw, 64), new Color(0.10f, 0.09f, 0.08f, 0.88f));
            for (int i = 0; i < _rooms.Count; i++)
            {
                int roomIdx = i;
                bool active = i == CurrentRoomIndex;
                string lbl = active ? $"[{_rooms[i].DisplayName}]" : _rooms[i].DisplayName;
                UiButton(new Rect(rx + 8 + i * 155, 22, 149, 24), lbl, _buttonStyle, () => LoadRoom(roomIdx, _selectedMode));
            }
            string modeLabel = _selectedMode == TrialMode.MaxDamageIn60s ? "Mode: 60s Max Damage (click to switch)" : "Mode: Clear All Targets (click to switch)";
            UiButton(new Rect(rx + 8, 50, rw - 16, 22), modeLabel, _buttonStyle, () =>
                LoadRoom(CurrentRoomIndex, _selectedMode == TrialMode.ClearAllTargets ? TrialMode.MaxDamageIn60s : TrialMode.ClearAllTargets));

            // Compact ball-modifier loadout bar (single-verb; zero extra gameplay buttons).
            string[] presets = { "plain", "ballistic", "armored", "explosive" };
            string[] presetLabels = { "Plain", "Ballistic", "Armored", "Explosive" };
            DrawRect(new Rect(16, 132, 298, 32), new Color(0.10f, 0.09f, 0.08f, 0.88f));
            for (int m = 0; m < presets.Length; m++)
            {
                string p = presets[m];
                bool active = ActiveModifierPreset == p;
                UiButton(new Rect(20 + m * 73, 136, 70, 24), active ? $"[{presetLabels[m]}]" : presetLabels[m], _buttonStyle, () => SetModifierPreset(p));
            }

            // Damage / blast scale slider.
            DrawRect(new Rect(16, 170, 298, 44), new Color(0.10f, 0.09f, 0.08f, 0.88f));
            float baseBlastM = Modifiers.ComputeEffectiveParams(true).ExplosiveRadiusCm / 100f;
            string sliderLabel = baseBlastM > 0f
                ? $"Damage: {Mathf.RoundToInt(DamageScale * 100f)}%  (Blast {(baseBlastM * DamageScale):0.0}m)"
                : $"Damage / Impact Scale: {Mathf.RoundToInt(DamageScale * 100f)}%";
            GUI.Label(new Rect(24, 173, 282, 18), sliderLabel, _receiptStyle);
            float newScale = GUI.HorizontalSlider(new Rect(24, 194, 282, 16), DamageScale, 0.25f, 2.0f);
            if (!Mathf.Approximately(newScale, DamageScale))
            {
                DamageScale = Mathf.Round(newScale * 20f) / 20f;
                if (World != null) World.DamageScale = DamageScale;
                if (Config != null && !Mathf.Approximately(DamageScale, 1.0f)) Config.MarkTuningDirty();
            }

            // Optional collapsible Ball & Physics live bank-shot tuning drawer.
            if (_showTuningDrawer && Config != null)
            {
                DrawRect(new Rect(16, 220, 298, 134), new Color(0.08f, 0.07f, 0.06f, 0.94f));
                GUI.Label(new Rect(24, 224, 282, 18), "Ball & Physics Tuning (sets Sandbox mode)", _headerStyle);
                var bp = Config.BankPhysics;
                int wallPct = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(150, 248, 148, 16), bp.WallRestitutionPct, 20, 95));
                GUI.Label(new Rect(24, 245, 124, 18), $"Wall Bounce: {wallPct}%", _receiptStyle);
                int fricPct = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(150, 272, 148, 16), bp.FloorFrictionPct, 5, 80));
                GUI.Label(new Rect(24, 269, 124, 18), $"Floor Friction: {fricPct}%", _receiptStyle);
                int dragPct = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(150, 296, 148, 16), bp.LinearDragPctPerSec, 5, 80));
                GUI.Label(new Rect(24, 293, 124, 18), $"Linear Drag: {dragPct}%", _receiptStyle);
                if (wallPct != bp.WallRestitutionPct || fricPct != bp.FloorFrictionPct || dragPct != bp.LinearDragPctPerSec)
                {
                    Config.SetBankPhysics(new BankPhysicsTuning(wallPct, fricPct, dragPct, bp.AngularDragPctPerSec, bp.RestSpeedThresholdCmPerSec), markDirty: true);
                }
                if (GUI.Button(new Rect(24, 320, 278, 24), "Reset Physics & Damage to Defaults", _buttonStyle))
                {
                    DamageScale = 1.0f;
                    if (World != null) World.DamageScale = 1.0f;
                    Config.ResetTuningToDefaults();
                    if (World != null) World.ApplyBankPhysicsTuning(Config.BankPhysics);
                }
                // One-click Kick & Skill Check triggers (sets Sandbox / Tuned).
                DrawRect(new Rect(16, 360, 298, 86), new Color(0.08f, 0.07f, 0.06f, 0.94f));
                GUI.Label(new Rect(24, 364, 282, 18), "Kick & Skill Check Triggers", _headerStyle);
                if (GUI.Button(new Rect(24, 386, 138, 24), "Spawn Live Ball", _buttonStyle))
                {
                    int idx = _spawnedBallCounter++;
                    float angle = (idx * 1.15f) - 0.6f;
                    var offset = new SimVec3(Mathf.Sin(angle) * 0.85f, (idx % 2) * 0.25f, Mathf.Cos(angle) * 0.35f);
                    var vel = new SimVec3(Mathf.Sin(angle) * 2.1f, 3.0f + (idx % 3) * 0.45f, 1.8f + Mathf.Cos(angle) * 0.9f);
                    World?.SpawnLiveBouncingBall(vel, offset);
                    SyncVisualsFromWorld();
                    Config.MarkTuningDirty();
                    ShowToast($"Live ball spawned! ({World?.ActiveLiveBallCount ?? 0} active)");
                }
                if (GUI.Button(new Rect(166, 386, 136, 24), LiveBallGate.Enabled ? "Gate: ON" : "Gate: OFF", _buttonStyle))
                {
                    LiveBallGate = new LiveBallGateConfig(!LiveBallGate.Enabled, LiveBallGate.TriggerOnAirborne, LiveBallGate.MinAirHeightCm, LiveBallGate.TriggerOnGroundSpeed, LiveBallGate.MinGroundSpeedCmPerSec, LiveBallGate.TriggerOnRecentBounce, LiveBallGate.RecentBounceWindowMs, LiveBallGate.RequirePriorSetupKick);
                    Config.MarkTuningDirty();
                }
                if (GUI.Button(new Rect(24, 414, 66, 24), "T1", _buttonStyle)) { SkillCheck?.ForceTier(1); _keyboardCharging = true; Config.MarkTuningDirty(); }
                if (GUI.Button(new Rect(94, 414, 66, 24), "T2", _buttonStyle)) { SkillCheck?.ForceTier(2); _keyboardCharging = true; Config.MarkTuningDirty(); }
                if (GUI.Button(new Rect(164, 414, 66, 24), "T3", _buttonStyle)) { SkillCheck?.ForceTier(3); _keyboardCharging = true; Config.MarkTuningDirty(); }
                if (GUI.Button(new Rect(234, 414, 68, 24), "T4", _buttonStyle)) { SkillCheck?.ForceTier(4); _keyboardCharging = true; Config.MarkTuningDirty(); }

                // One-click Skins & Quirks triggers (Magic 8-Ball).
                DrawRect(new Rect(16, 452, 298, 86), new Color(0.08f, 0.07f, 0.06f, 0.94f));
                string wearLbl = (MagicEightBallEquipped && EightBallWear != null) ? $"Skins & Quirks (8-Ball {EightBallWear.IntegrityPct}%)" : "Skins & Quirks";
                GUI.Label(new Rect(24, 456, 282, 18), wearLbl, _headerStyle);
                if (GUI.Button(new Rect(24, 478, 138, 24), MagicEightBallEquipped ? "Fresh 8-Ball" : "Equip 8-Ball", _buttonStyle))
                {
                    ToggleMagicEightBall(true);
                    Config.MarkTuningDirty();
                }
                if (GUI.Button(new Rect(166, 478, 136, 24), "Burst Shell", _buttonStyle))
                {
                    if (!MagicEightBallEquipped) ToggleMagicEightBall(true);
                    if (EightBallWear != null && EightBallWear.ForceBurst(out _)) HandleEightBallBurst();
                    Config.MarkTuningDirty();
                }
                if (GUI.Button(new Rect(24, 506, 138, 24), "TRY AGAIN LATER", _buttonStyle))
                {
                    var crit = CriticalFailQuirkResolver.Evaluate(EightBallConfig.SkillKickFakeout, true, ChaosEnabled, World.Rng, forceTrigger: true);
                    _fortunePopupText = crit.HeadlineText;
                    _fortunePopupTimer = 1.4f;
                    _isCriticalFailBanner = true;
                    Config.MarkTuningDirty();
                }
                if (GUI.Button(new Rect(166, 506, 136, 24), EightBallConfig != null && EightBallConfig.V2GhostModifierEnabled ? "V2 Ghost: ON" : "V2 Ghost: OFF", _buttonStyle))
                {
                    if (EightBallConfig != null) EightBallConfig.V2GhostModifierEnabled = !EightBallConfig.V2GhostModifierEnabled;
                    Config.MarkTuningDirty();
                }
            }

            // Top-right timer & controls.
            DrawRect(new Rect(vw - 248, 16, 232, 142), new Color(0.10f, 0.09f, 0.08f, 0.88f));
            Color prevColor = _valueStyle.normal.textColor;
            string timerText = CurrentPlayMode == GamePlayMode.TargetPractice
                ? "PRAC"
                : (CurrentPlayMode == GamePlayMode.OpenPlay ? "OPEN" : HudFormatter.FormatSeconds(snap.TimeRemainingSeconds));
            bool isEndlessTimer = CurrentPlayMode == GamePlayMode.OpenPlay || CurrentPlayMode == GamePlayMode.TargetPractice;
            _valueStyle.normal.textColor = (!isEndlessTimer && snap.TimeRemainingSeconds < 10f) ? Palette.HudDangerRed : Palette.HudTextLight;
            GUI.Label(new Rect(vw - 236, 22, 110, 32), timerText, _valueStyle);
            _valueStyle.normal.textColor = prevColor;

            UiButton(new Rect(vw - 120, 24, 92, 26), "Restart (R)", _buttonStyle, RestartDemo);
            UiButton(new Rect(vw - 236, 60, 100, 24), "Menu (Esc)", _buttonStyle, TogglePause);
            UiButton(new Rect(vw - 130, 60, 102, 24), "Settings", _buttonStyle, () => OpenSettings(AppScreen.Playing));
            UiButton(new Rect(vw - 236, 88, 208, 24), ReduceMotion ? "Reduce Motion: ON (M)" : "Reduce Motion: OFF (M)", _buttonStyle, () => ReduceMotion = !ReduceMotion);
            UiButton(new Rect(vw - 236, 116, 208, 24), _showTuningDrawer ? "Hide Ball & Physics" : "Ball & Physics Tuning", _buttonStyle, () => _showTuningDrawer = !_showTuningDrawer);

            // Charge bar or live-ball SMACK! skill-check timing ring while aiming / super-slo-mo.
            if (IsActionSlowMoActive)
            {
                Color sloEdge = new Color(Palette.TvScreenGlow.r, Palette.TvScreenGlow.g, Palette.TvScreenGlow.b, 0.45f);
                DrawRect(new Rect(0, 0, vw, 6), sloEdge);
                DrawRect(new Rect(0, vh - 6, vw, 6), sloEdge);
                DrawRect(new Rect(0, 0, 6, vh), sloEdge);
                DrawRect(new Rect(vw - 6, 0, 6, vh), sloEdge);
            }
            if (SkillCheck != null && SkillCheck.IsActive)
            {
                var tier = SkillCheck.CurrentTier;
                float bw = 340f;
                float bx = (vw - bw) * 0.5f;
                float by = vh - 110f;
                DrawRect(new Rect(bx - 12, by - 40, bw + 24, 78), new Color(0.08f, 0.07f, 0.06f, 0.94f));
                Color prevH = _headerStyle.normal.textColor;
                _headerStyle.normal.textColor = SkillCheck.IsInSweetSpot() ? Palette.HudSuccessGreen : Palette.HudAccentGold;
                string promptTail = _awaitingChainInput ? " • TAP K / CLICK!" : "";
                string sloTag = IsActionSlowMoActive ? $"[SLO-MO x{_actionComboChainCount + 1}] " : "";
                GUI.Label(new Rect(bx, by - 36, bw, 24), $"{sloTag}{tier.SmackWord} (T{tier.TierId} • {tier.DamageMultiplierInt}x){promptTail}", _headerStyle);
                _headerStyle.normal.textColor = prevH;
                DrawRect(new Rect(bx, by, bw, 22), Palette.ShadowDeep);
                // Sweet-spot target zone.
                float sStart = bx + (bw * tier.SweetSpotStartPct / 100f);
                float sWidth = bw * (tier.SweetSpotEndPct - tier.SweetSpotStartPct) / 100f;
                DrawRect(new Rect(sStart, by - 2, sWidth, 26), new Color(0.29f, 0.87f, 0.50f, 0.45f));
                // Live timing cursor.
                float cursorX = bx + (bw * SkillCheck.RingProgressPct / 100f);
                DrawRect(new Rect(cursorX - 3, by - 5, 6, 32), SkillCheck.IsInSweetSpot() ? Palette.HudSuccessGreen : Palette.ArcActive);
            }
            else if (IsCharging)
            {
                float bw = 300f;
                float bx = (vw - bw) * 0.5f;
                float by = vh - 96f;
                DrawRect(new Rect(bx - 10, by - 28, bw + 20, 62), new Color(0.08f, 0.07f, 0.06f, 0.90f));
                GUI.Label(new Rect(bx, by - 24, bw, 20), IsInCancelZone ? "RELEASE TO CANCEL" : $"CHARGE {Mathf.RoundToInt(CurrentCharge01 * 100)}%  •  Spin {Mathf.RoundToInt(CurrentSpin * 100f)}%", _smallStyle);
                DrawRect(new Rect(bx, by, bw, 18), Palette.ShadowDeep);
                DrawRect(new Rect(bx, by, bw * CurrentCharge01, 18), IsInCancelZone ? Palette.ArcCancel : Palette.ArcActive);
                DrawRect(new Rect(bx + bw * _kickBuilder.CancelThreshold, by - 2, 2, 22), Palette.HudDangerRed);
            }

            // Magic 8-Ball blue-triangle fortune / deadpan TRY AGAIN LATER critical-fail popup.
            if (_fortunePopupTimer > 0f && !string.IsNullOrEmpty(_fortunePopupText))
            {
                float pw = 360f;
                float ph = 48f;
                float px = (vw - pw) * 0.5f;
                float py = vh * 0.22f;
                Color border = _isCriticalFailBanner ? Palette.HudDangerRed : new Color(0.28f, 0.56f, 0.98f, 1f);
                Color bg = _isCriticalFailBanner ? new Color(0.14f, 0.05f, 0.05f, 0.96f) : new Color(0.06f, 0.14f, 0.34f, 0.96f);
                DrawRect(new Rect(px - 3, py - 3, pw + 6, ph + 6), border);
                DrawRect(new Rect(px, py, pw, ph), bg);
                Color prevH = _headerStyle.normal.textColor;
                _headerStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(px, py + 12, pw, 24), _fortunePopupText, _headerStyle);
                _headerStyle.normal.textColor = prevH;
            }

            // Cartoon SMACK! release burst banner.
            if (_smackBannerTimer > 0f && !string.IsNullOrEmpty(_activeSmackBanner))
            {
                float scale = ReduceMotion ? 1f : (_smackBannerScalePct / 100f);
                float fw = 260f * scale;
                float fh = 52f * scale;
                float fx = (vw - fw) * 0.5f;
                float fy = vh * 0.30f;
                DrawRect(new Rect(fx - 3, fy - 3, fw + 6, fh + 6), Palette.ShadowDeep);
                DrawRect(new Rect(fx, fy, fw, fh), Palette.HudAccentGold);
                Color prevB = _bannerTitleStyle.normal.textColor;
                _bannerTitleStyle.normal.textColor = Palette.ShadowDeep;
                GUI.Label(new Rect(fx, fy, fw, fh), _activeSmackBanner, _bannerTitleStyle);
                _bannerTitleStyle.normal.textColor = prevB;
            }

            // Compact Shared Daily Event Window strip during Daily Event mode + Highlights toggle.
            if (CurrentPlayMode == GamePlayMode.DailyEvent && WindowController != null && SharedStructure != null && Presence != null)
            {
                float sw = 476f;
                float sx = (vw - sw) * 0.5f;
                DrawRect(new Rect(sx, 84, sw, 26), new Color(0.08f, 0.10f, 0.12f, 0.88f));
                string wobTag = SharedStructure.IsWobbling ? " • WOBBLING!" : (SharedStructure.IsCollapsed ? " • COLLAPSED!" : string.Empty);
                GUI.Label(new Rect(sx + 8, 88, sw - 96, 18), $"Shared Room: {WindowController.CurrentStage.DisplayName} • {WindowController.RemainingSecondsInt}s • HP {SharedStructure.CurrentHpInt}/{SharedStructure.MaxHpInt}{wobTag}", _smallStyle);
                UiButton(new Rect(sx + sw - 84, 86, 78, 22), _showHighlightsPanel ? "Hide Board" : "Highlights", _buttonStyle, () => _showHighlightsPanel = !_showHighlightsPanel);

                if (_showHighlightsPanel && DailyHighlights != null)
                {
                    float hw = 360f;
                    float hx = (vw - hw) * 0.5f;
                    float hy = 114f;
                    var list = DailyHighlights.GetHighlights();
                    float hh = list.Count == 0 ? 58f : (36f + Mathf.Min(5, list.Count) * 20f);
                    DrawRect(new Rect(hx - 2, hy - 2, hw + 4, hh + 4), Palette.HudAccentGold);
                    DrawRect(new Rect(hx, hy, hw, hh), new Color(0.07f, 0.08f, 0.10f, 0.96f));
                    GUI.Label(new Rect(hx + 10, hy + 6, hw - 20, 18), $"DAILY EVENT HIGHLIGHTS ({DailyEventSelector.FormatBucketDate(DailyHighlights.ActiveBucketKey)})", _headerStyle);
                    if (list.Count == 0)
                    {
                        GUI.Label(new Rect(hx + 10, hy + 28, hw - 20, 22), DailyHighlights.BuildEmptyStateMessage(), _smallStyle);
                    }
                    else
                    {
                        for (int hi = 0; hi < Mathf.Min(5, list.Count); hi++)
                        {
                            var h = list[hi];
                            string straw = h.IsFinalStraw ? " ★" : "";
                            GUI.Label(new Rect(hx + 12, hy + 28 + hi * 20, hw - 24, 18), $"{hi + 1}. {h.DisplayName}{straw}  —  ${h.DamageUsd:N0} ({h.PropsBroken} props)", _receiptStyle);
                        }
                    }
                }
            }

            // Out-of-bounds 10-second "I GOT IT!" return countdown banner.
            if (CurrentScreen == AppScreen.Playing && World != null && World.IsBallOutOfBounds)
            {
                float ow = 440f;
                float ox = (vw - ow) * 0.5f;
                float oy = vh * 0.24f;
                DrawRect(new Rect(ox - 3, oy - 3, ow + 6, 62), Palette.HudAccentGold);
                DrawRect(new Rect(ox, oy, ow, 56), new Color(0.09f, 0.08f, 0.06f, 0.96f));
                _bannerTitleStyle.normal.textColor = Palette.HudAccentGold;
                GUI.Label(new Rect(ox, oy + 4, ow, 28), World.OutOfBoundsReason, _headerStyle);
                GUI.Label(new Rect(ox, oy + 30, ow, 20), $"Returning to tee in {Mathf.CeilToInt(World.OutOfBoundsReturnRemainingSec)}s...", _smallStyle);
            }

            // Target Practice accuracy telemetry strip.
            if (CurrentScreen == AppScreen.Playing && CurrentPlayMode == GamePlayMode.TargetPractice && TargetPractice != null)
            {
                float tw = 440f;
                float tx = (vw - tw) * 0.5f;
                DrawRect(new Rect(tx - 2, 14, tw + 4, 34), Palette.HudAccentGold);
                DrawRect(new Rect(tx, 16, tw, 30), new Color(0.08f, 0.08f, 0.07f, 0.94f));
                GUI.Label(new Rect(tx + 8, 21, tw - 16, 20), $"TARGETS {TargetPractice.Hits}  •  BULLSEYES {TargetPractice.Bullseyes}  •  ACC {TargetPractice.HitAccuracyPct}%  •  STREAK {TargetPractice.CurrentStreak} (BEST {TargetPractice.BestStreak})", _smallStyle);
            }

            // Compact skill progression strip (bottom-left above hints) with clickable Stats toggle.
            if (CurrentScreen == AppScreen.Playing && World != null && World.EnforceSkillProgression)
            {
                var sk = World.Skill;
                float py = TouchControlsVisible ? 216f : (vh - 64f);
                DrawRect(new Rect(16, py, 404, 26), new Color(0.08f, 0.08f, 0.10f, 0.90f));
                GUI.Label(new Rect(24, py + 4, 326, 18), $"[{sk.RankCode}] Lv {sk.Level} {sk.Title} • Pwr {sk.MaxPowerPct}% • Acc {sk.AccuracyPct}% • Box {sk.HitboxScalePct}%", _receiptStyle);
                UiButton(new Rect(354, py + 2, 62, 22), _showStatsPanel ? "Hide" : "Stats", _buttonStyle, () => _showStatsPanel = !_showStatsPanel);

                if (_showStatsPanel && SessionStats != null)
                {
                    float sy = py - 156f;
                    DrawRect(new Rect(14, sy - 2, 344, 152), Palette.HudAccentGold);
                    DrawRect(new Rect(16, sy, 340, 148), new Color(0.07f, 0.07f, 0.08f, 0.95f));
                    GUI.Label(new Rect(24, sy + 6, 324, 18), $"SKILL & SESSION STATS  (Lv {sk.Level}/{KickerSkillProgression.ProficientLevel} Pro • {sk.TotalXp:N0} XP)", _headerStyle);
                    GUI.Label(new Rect(24, sy + 28, 324, 18), $"Kicks: {SessionStats.TotalKicks}  •  Air Combos: {SessionStats.AerialCombos}  •  Shanks: {SessionStats.ShanksCount}", _receiptStyle);
                    GUI.Label(new Rect(24, sy + 48, 324, 18), $"Distance: {SessionStats.TotalDistanceMeters:F1}m (You {SessionStats.PlayerDistanceMeters:F1}m • Ball {SessionStats.BallDistanceMeters:F1}m)", _receiptStyle);
                    GUI.Label(new Rect(24, sy + 68, 324, 18), $"Authority Subverted: {SessionStats.AuthoritySubverted}  •  Escapes: {SessionStats.AuthorityEscaped}", _receiptStyle);
                    GUI.Label(new Rect(24, sy + 88, 324, 18), $"Props: {SessionStats.PropsBroken}  •  Windows: {SessionStats.WindowsShattered}  •  OOB: {SessionStats.OutOfBoundsCount}", _receiptStyle);
                    GUI.Label(new Rect(24, sy + 108, 324, 18), $"Targets: {SessionStats.TargetHits} ({SessionStats.TargetBullseyes} ★)  •  Peak Combo: {SessionStats.PeakCombo}x", _receiptStyle);
                    UiButton(new Rect(24, sy + 126, 156, 18), "Reset Stats", _buttonStyle, () => { SessionStats.Reset(); ShowToast("Session stats cleared"); });
                    UiButton(new Rect(184, sy + 126, 156, 18), "Reset XP (Lv 1)", _buttonStyle, ResetSkillExperience);
                }
            }

            // Cover cool-off & active authority tier gag indicators.
            if (CurrentScreen == AppScreen.Playing && Authority != null && Authority.IsHiddenBehindCover && Authority.HeatPct > 0)
            {
                float cw = 260f;
                float cx = (vw - cw) * 0.5f;
                DrawRect(new Rect(cx - 2, 168, cw + 4, 28), Palette.TvScreenGlow);
                DrawRect(new Rect(cx, 170, cw, 24), new Color(0.06f, 0.10f, 0.12f, 0.94f));
                GUI.Label(new Rect(cx + 8, 172, cw - 16, 20), $"HIDDEN • COOLING OFF ({Authority.HeatPct}%)", _smallStyle);
            }
            if (CurrentScreen == AppScreen.Playing && TierGags != null && TierGags.ActiveGag != AuthorityTierGagKind.None)
            {
                float gw = 290f;
                float gx = (vw - gw) * 0.5f;
                DrawRect(new Rect(gx - 2, 200, gw + 4, 28), Palette.HudDangerRed);
                DrawRect(new Rect(gx, 202, gw, 24), new Color(0.14f, 0.06f, 0.06f, 0.94f));
                GUI.Label(new Rect(gx + 8, 204, gw - 16, 20), $"{TierGags.ActiveHeadline} ({Mathf.CeilToInt(TierGags.RemainingMs / 1000f)}s)", _smallStyle);
            }

            // Backtick / F1 Keyboard DevOverlay backed by IRoomTriggerBus.
            if (IsDevOverlayOpen && TriggerBus != null && WindowController != null && SharedStructure != null)
            {
                float dw = 320f;
                float dh = 592f;
                float dx = vw - dw - 16f;
                float dy = 110f;
                DrawRect(new Rect(dx - 2, dy - 2, dw + 4, dh + 4), Palette.HudAccentGold);
                DrawRect(new Rect(dx, dy, dw, dh), new Color(0.07f, 0.07f, 0.08f, 0.96f));
                GUI.Label(new Rect(dx + 10, dy + 6, dw - 20, 20), "DEV OVERLAY (` / F1) — SANDBOX TRIGGERS", _headerStyle);
                GUI.Label(new Rect(dx + 10, dy + 26, dw - 20, 18), $"Stage: {WindowController.CurrentStage.StageId} • Seed {WindowController.CurrentSeedInt} • HP {SharedStructure.CurrentHpInt}", _receiptStyle);
                UiButton(new Rect(dx + 10, dy + 50, 146, 24), "Rotate Seed", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.RotateSeed));
                UiButton(new Rect(dx + 162, dy + 50, 148, 24), WindowController.IsPaused ? "Resume Clock" : "Pause Clock", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.ToggleWindowPause));
                UiButton(new Rect(dx + 10, dy + 78, 146, 24), "+30s Window", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.AddWindowSeconds));
                UiButton(new Rect(dx + 162, dy + 78, 148, 24), "Close Room Now", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.CloseRoomNow));
                UiButton(new Rect(dx + 10, dy + 106, 146, 24), "Set HP = 1", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.SetHpToOne));
                UiButton(new Rect(dx + 162, dy + 106, 148, 24), "Reset Yard", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.ResetYard));
                UiButton(new Rect(dx + 10, dy + 134, 146, 24), "Spawn Dummy Ghost", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.SpawnDummyGhost));
                UiButton(new Rect(dx + 162, dy + 134, 148, 24), "Sim Disconnect", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.SimulateDisconnect));
                UiButton(new Rect(dx + 10, dy + 162, 146, 24), "Force Warn", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.ForceWarn));
                UiButton(new Rect(dx + 162, dy + 162, 148, 24), "Force Chase", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.ForceChase));
                UiButton(new Rect(dx + 10, dy + 190, 146, 24), "Force Knee Hit", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.ForceKneeStagger));
                UiButton(new Rect(dx + 162, dy + 190, 148, 24), ChaosEnabled ? "Chaos: ON" : "Chaos: OFF", _buttonStyle, () => TriggerBus.Fire(RoomTriggerCommand.ToggleChaosMode));
                UiButton(new Rect(dx + 10, dy + 218, 146, 24), "+ Spawn Peer Bot", _buttonStyle, SpawnPeerBot);
                UiButton(new Rect(dx + 162, dy + 218, 148, 24), "Clear Peers", _buttonStyle, ClearPeerBots);
                UiButton(new Rect(dx + 10, dy + 246, 62, 22), "Reset XP", _buttonStyle, ResetSkillExperience);
                UiButton(new Rect(dx + 75, dy + 246, 56, 22), "+1k XP", _buttonStyle, () => { World.Skill.AddXp(1000); _sessionSkillTaintedByDev = true; Config?.MarkTuningDirty(); });
                UiButton(new Rect(dx + 134, dy + 246, 52, 22), "Lv 50", _buttonStyle, () => { World.Skill.SetLevelDirect(50); _sessionSkillTaintedByDev = true; Config?.MarkTuningDirty(); });
                UiButton(new Rect(dx + 189, dy + 246, 58, 22), "Pro 100", _buttonStyle, () => { World.Skill.SetLevelDirect(KickerSkillProgression.ProficientLevel); _sessionSkillTaintedByDev = true; Config?.MarkTuningDirty(); });
                UiButton(new Rect(dx + 250, dy + 246, 60, 22), "S-Rank", _buttonStyle, () => { World.Skill.SetLevelDirect(KickerSkillProgression.SRankLevel); _sessionSkillTaintedByDev = true; Config?.MarkTuningDirty(); });
                if (SharedSession != null && Presence != null)
                {
                    string modeLbl = UsingRealtimeTransport ? "REALTIME" : "LOOPBACK";
                    GUI.Label(new Rect(dx + 10, dy + 276, dw - 20, 18), $"Peers: {SharedSession.RemotePeers.Count} ({Presence.LiveCount} live) [{modeLbl}]", _receiptStyle);
                }
                if (Achievements != null)
                {
                    GUI.Label(new Rect(dx + 10, dy + 296, dw - 20, 18), $"Achievements: {Achievements.UnlockedIds.Count}/{Achievements.Definitions.Count} ({Achievements.TotalPoints} pts • Q:{Achievements.PendingSyncCount})", _receiptStyle);
                }
                GUI.Label(new Rect(dx + 10, dy + 320, dw - 20, 18), $"Skill: [{World.Skill.RankCode}] Lv {World.Skill.Level} ({World.Skill.TotalXp:N0}/{World.Skill.NextLevelXp:N0} XP) • Pwr {World.Skill.MaxPowerPct}%", _receiptStyle);
                if (SessionStats != null)
                {
                    GUI.Label(new Rect(dx + 10, dy + 340, dw - 20, 18), $"Kicks: {SessionStats.TotalKicks} • Air Combos: {SessionStats.AerialCombos} • Shanks: {SessionStats.ShanksCount}", _receiptStyle);
                    GUI.Label(new Rect(dx + 10, dy + 360, dw - 20, 18), $"Dist: {SessionStats.TotalDistanceMeters:F1}m (Run {SessionStats.PlayerDistanceMeters:F1}m • Ball {SessionStats.BallDistanceMeters:F1}m)", _receiptStyle);
                    GUI.Label(new Rect(dx + 10, dy + 380, dw - 20, 18), $"Authority Subverted: {SessionStats.AuthoritySubverted} • Escapes: {SessionStats.AuthorityEscaped}", _receiptStyle);
                    GUI.Label(new Rect(dx + 10, dy + 400, dw - 20, 18), $"Props: {SessionStats.PropsBroken} • Win: {SessionStats.WindowsShattered} • OOB: {SessionStats.OutOfBoundsCount}", _receiptStyle);
                    GUI.Label(new Rect(dx + 10, dy + 420, dw - 20, 18), $"Targets: {SessionStats.TargetHits} ({SessionStats.TargetBullseyes} ★) • Dmg: ${SessionStats.TotalDamageUsd:N0}", _receiptStyle);
                }
                GUI.Label(new Rect(dx + 10, dy + 444, dw - 20, 18), $"Triggers fired: {TriggerBus.Log.Count} • Dirty: {(Config != null && Config.IsTuningDirty)}", _receiptStyle);
                if (HubApi != null)
                {
                    string hubMode = HubApi.IsLiveTransport ? "LIVE" : "MOCK";
                    GUI.Label(new Rect(dx + 10, dy + 464, dw - 20, 18), $"Hub Sync: {HubApi.SubmittedCount} sent • Q:{HubApi.TotalQueuedCount} • Rej:{HubApi.RejectedCount} [{hubMode}]", _receiptStyle);
                }
                if (StepLedger != null && StepProvider != null)
                {
                    string capTag = (CadenceGovernor != null && CadenceGovernor.IsChapterBoundaryReached) ? " • REST" : "";
                    GUI.Label(new Rect(dx + 10, dy + 484, dw - 20, 18), $"Steps [{StepProvider.SourceName}]: {StepLedger.AvailableSteps} avail • Life {StepLedger.LifetimeSteps}{capTag}", _receiptStyle);
                    UiButton(new Rect(dx + 10, dy + 506, 72, 22), "+500 Step", _buttonStyle, () =>
                    {
                        if (StepProvider is MockStepProvider mp) mp.AddSteps(500);
                        else { var m = new MockStepProvider(); m.SetSteps(StepLedger.ReportedSteps + 500, StepLedger.Revision + 1); StepProvider = m; }
                        StepLedger.SyncFromReading(StepProvider.ReadDailySteps(StepLedger.DailyBucketKey));
                        RecordAchievementMetric("lifetimeSteps", StepLedger.LifetimeSteps, isCumulativeDelta: false);
                        CadenceGovernor?.Evaluate(StepLedger, Mathf.RoundToInt(Ledger != null ? Ledger.TotalDamageUsd : 0f), World.GetShatteredCount(), Ledger != null ? Ledger.LineItems.Count : 0, out _);
                        Config?.MarkTuningDirty();
                    });
                    UiButton(new Rect(dx + 86, dy + 506, 72, 22), "Spend 500", _buttonStyle, () =>
                    {
                        StepLedger.TrySpendSteps(500, out _);
                        var ev = CadenceGovernor != null ? CadenceGovernor.Evaluate(StepLedger, Mathf.RoundToInt(Ledger != null ? Ledger.TotalDamageUsd : 0f), World.GetShatteredCount(), Ledger != null ? Ledger.LineItems.Count : 0, out _) : CadenceChapterEventKind.None;
                        if (ev == CadenceChapterEventKind.ChapterBoundaryReached)
                        {
                            ShowToast("Chapter complete — Room Trials remain free!");
                        }
                        Config?.MarkTuningDirty();
                    });
                    UiButton(new Rect(dx + 162, dy + 506, 72, 22), "Exhaust", _buttonStyle, () =>
                    {
                        StepLedger.TrySpendSteps(StepLedger.AvailableSteps, out _);
                        var ev = CadenceGovernor != null ? CadenceGovernor.Evaluate(StepLedger, Mathf.RoundToInt(Ledger != null ? Ledger.TotalDamageUsd : 0f), World.GetShatteredCount(), Ledger != null ? Ledger.LineItems.Count : 0, out _) : CadenceChapterEventKind.None;
                        if (ev == CadenceChapterEventKind.ChapterBoundaryReached)
                        {
                            ShowToast("Chapter complete — Room Trials remain free!");
                        }
                        Config?.MarkTuningDirty();
                    });
                    UiButton(new Rect(dx + 238, dy + 506, 72, 22), "Swap Src", _buttonStyle, () =>
                    {
                        StepProvider = StepProvider.Kind == StepProviderKind.DevicePedometer
                            ? (IStepBudgetProvider)new HealthOsSyncProvider()
                            : (StepProvider.Kind == StepProviderKind.HealthOsOptIn ? new MockStepProvider() : new DevicePedometerProvider());
                        ShowToast($"Step source: {StepProvider.SourceName}");
                        Config?.MarkTuningDirty();
                    });
                }
                UiButton(new Rect(dx + 10, dy + 538, 146, 22), "Reset Stats", _buttonStyle, () => { SessionStats?.Reset(); ShowToast("Session stats cleared"); });
                UiButton(new Rect(dx + 162, dy + 538, 148, 22), "Close Overlay (` / F1)", _buttonStyle, () => IsDevOverlayOpen = false);
            }

            // Achievement unlocked banner (server-verified @digitalcanopy/achievements catalog).
            if (_achievementToastTimer > 0f && !string.IsNullOrEmpty(_achievementToastText))
            {
                float tw = 420f;
                float tx = (vw - tw) * 0.5f;
                float ty = 174f;
                DrawRect(new Rect(tx - 2, ty - 2, tw + 4, 34), Palette.HudSuccessGreen);
                DrawRect(new Rect(tx, ty, tw, 30), new Color(0.06f, 0.11f, 0.08f, 0.96f));
                Color prevT = _headerStyle.normal.textColor;
                _headerStyle.normal.textColor = Palette.HudSuccessGreen;
                GUI.Label(new Rect(tx + 8, ty + 5, tw - 16, 20), _achievementToastText, _headerStyle);
                _headerStyle.normal.textColor = prevT;
            }

            // Floating +$ damage & highlight tags (non-blocking, honors ReduceMotion).
            if (Juice != null && _cam != null)
            {
                for (int ti = 0; ti < JuiceFeedbackController.MaxFloatingTags; ti++)
                {
                    var tag = Juice.GetTag(ti);
                    if (!tag.Active) continue;
                    Vector3 sp = _cam.WorldToScreenPoint(ToUnity(tag.WorldPosition));
                    if (sp.z <= 0.1f) continue;
                    float gx = (sp.x / uiScale) - 60f;
                    float gy = ((Screen.height - sp.y) / uiScale) - 14f;
                    float alpha = Mathf.Clamp01(1f - tag.NormalizedLife);
                    Color prev = _headerStyle.normal.textColor;
                    Color c = tag.IsHighlight ? Palette.HudAccentGold : Palette.HudSuccessGreen;
                    c.a = alpha;
                    _headerStyle.normal.textColor = c;
                    GUI.Label(new Rect(gx, gy, 120f, 24f), tag.Label, _headerStyle);
                    _headerStyle.normal.textColor = prev;
                }
                if (!ReduceMotion && Juice.FlashAlpha > 0.005f)
                {
                    DrawRect(new Rect(0, 0, vw, vh), new Color(1f, 0.94f, 0.72f, Juice.FlashAlpha));
                }
            }

            // Screen-space target reticles on Authority Figure knees (Warn/Chase) and live remote players.
            if (CurrentScreen == AppScreen.Playing && _cam != null)
            {
                if (Authority != null && (Authority.State == AuthorityState.Warn || Authority.State == AuthorityState.Chase) && _authorityView != null)
                {
                    DrawScreenTargetReticle(_authorityView.KneeWorldPosition, "AIM KNEES", Palette.HudAccentGold, vw, vh, uiScale);
                }
                if (SharedSession != null)
                {
                    var visPeers = SharedSession.GetVisibleRemotePeers();
                    for (int i = 0; i < visPeers.Count; i++)
                    {
                        var peer = visPeers[i];
                        if (!peer.IsLive) continue;
                        DrawScreenTargetReticle(ToUnity(peer.PlayerPosition) + Vector3.up * 0.85f, $"TARGET: {peer.DisplayName}", Palette.TvScreenGlow, vw, vh, uiScale);
                    }
                }
            }

            // High-contrast Authority Chase / Knee-Shot alert pill.
            if (Authority != null && Authority.State != AuthorityState.Patrol)
            {
                float aw = 340f;
                float ax = (vw - aw) * 0.5f;
                float ay = 132f;
                Color aCol = Authority.State == AuthorityState.KneeGrabStagger ? Palette.HudSuccessGreen : (Authority.SkillCheckWindowOpen ? Palette.HudAccentGold : Palette.HudDangerRed);
                DrawRect(new Rect(ax - 2, ay - 2, aw + 4, 32), aCol);
                DrawRect(new Rect(ax, ay, aw, 28), new Color(0.08f, 0.07f, 0.06f, 0.94f));
                Color prevA = _headerStyle.normal.textColor;
                _headerStyle.normal.textColor = aCol;
                string aLabel = Authority.SkillCheckWindowOpen
                    ? $"{Authority.Profile.DisplayName.ToUpperInvariant()}: {Authority.LastPopup}"
                    : $"{Authority.Profile.DisplayName.ToUpperInvariant()}: {Authority.LastPopup} ({Authority.HeatPct}%)";
                GUI.Label(new Rect(ax, ay + 4, aw, 20), aLabel, _headerStyle);
                _headerStyle.normal.textColor = prevA;
            }

            // Glowing Air Combo & Closest-Ball Target indicator when near live ball(s).
            if (CurrentScreen == AppScreen.Playing && Player != null && World != null)
            {
                bool hasTarget = World.TryGetClosestLiveBallPosition(Player.Position, Player.Config.ComboKickRadiusM, out var closestPos, out _, out _);
                if (hasTarget && _cam != null && (World.ExtraLiveBallCount > 0 || Player.IsAirborne))
                {
                    string ballTag = Player.IsAirborne ? "AIR COMBO TARGET" : "NEAREST BALL";
                    Color ballCol = Player.IsAirborne ? Palette.HudSuccessGreen : Palette.TvScreenGlow;
                    DrawScreenTargetReticle(ToUnity(closestPos), ballTag, ballCol, vw, vh, uiScale);
                }
                if (Player.IsAirborne && hasTarget)
                {
                    float cw = 290f;
                    float cx = (vw - cw) * 0.5f;
                    float cy = vh * 0.62f;
                    DrawRect(new Rect(cx - 2, cy - 2, cw + 4, 34), Palette.HudSuccessGreen);
                    DrawRect(new Rect(cx, cy, cw, 30), new Color(0.08f, 0.09f, 0.07f, 0.92f));
                    Color prevC = _headerStyle.normal.textColor;
                    _headerStyle.normal.textColor = Palette.HudSuccessGreen;
                    GUI.Label(new Rect(cx, cy + 4, cw, 22), "AIR COMBO READY! (LMB / K)", _headerStyle);
                    _headerStyle.normal.textColor = prevC;
                }
            }

            // Mobile / tablet virtual touch controls (auto-enabled on mobile, WebGL, and touchscreens).
            if (CurrentScreen == AppScreen.Playing && TouchControlsVisible)
            {
                float padX = 22f;
                float padY = vh - 196f;
                UiHoldButton(new Rect(padX + 60, padY, 56, 56), "▲", _buttonStyle, () => _touchMoveForward = 1f);
                UiHoldButton(new Rect(padX, padY + 60, 56, 56), "◄", _buttonStyle, () => _touchMoveRight = -1f);
                UiHoldButton(new Rect(padX + 120, padY + 60, 56, 56), "►", _buttonStyle, () => _touchMoveRight = 1f);
                UiHoldButton(new Rect(padX + 60, padY + 120, 56, 56), "▼", _buttonStyle, () => _touchMoveForward = -1f);

                float actX = vw - 208f;
                float actY = vh - 190f;
                string kickLbl = IsActionSlowMoActive ? "TAP!" : "KICK";
                UiHoldButton(new Rect(actX + 94, actY, 92, 74), kickLbl, _buttonStyle, () => _touchKickHold = true);
                UiButton(new Rect(actX, actY + 86, 92, 66), "JUMP", _buttonStyle, () => _touchJumpQueued = true);
                UiButton(new Rect(actX + 102, actY + 86, 84, 66), "RESET", _buttonStyle, RestartDemo);
            }

            // Bottom control hint.
            DrawRect(new Rect((vw - 880) * 0.5f, vh - 34, 880, 24), new Color(0.08f, 0.07f, 0.06f, 0.90f));
            GUI.Label(new Rect((vw - 880) * 0.5f, vh - 33, 880, 22), "WASD Move (Shift Sprint)  •  Space Jump  •  LMB+Drag / K Kick (Mid-Air near ball = COMBO!)  •  Q/E Spin  •  C Recall  •  R Reset", _smallStyle);

            if (_toastTimer > 0f && !string.IsNullOrEmpty(_lastToast))
            {
                DrawRect(new Rect((vw - 380) * 0.5f, 92, 380, 30), new Color(0.08f, 0.07f, 0.06f, 0.92f));
                GUI.Label(new Rect((vw - 380) * 0.5f, 96, 380, 22), _lastToast, _headerStyle);
            }

            if (CurrentScreen == AppScreen.Paused)
            {
                DrawPauseOverlay(vw, vh);
                GUI.matrix = prevMatrix;
                return;
            }

            // High-contrast summary banner with crisp border, itemized collateral damage receipt & eligibility badge.
            if (!World.IsEndlessMode && (snap.RunState == RunState.Won || snap.RunState == RunState.Lost))
            {
                long elapsedMs = (long)Mathf.Round((World.RoundDurationSeconds - snap.TimeRemainingSeconds) * 1000f);
                var receipt = Ledger.BuildReceipt(elapsedMs, snap.KicksTaken, CurrentRoom.Par.GoldDamageUsd);
                float mw = 480f;
                float mh = 316f;
                float mx = (vw - mw) * 0.5f;
                float my = (vh - mh) * 0.5f;
                bool cleared = snap.RunState == RunState.Won || _selectedMode == TrialMode.MaxDamageIn60s;
                Color borderCol = cleared ? Palette.HudAccentGold : Palette.HudDangerRed;

                // Crisp border + high-opacity dark backing so receipt stays crisp over dark furniture.
                DrawRect(new Rect(mx - 3, my - 3, mw + 6, mh + 6), borderCol);
                DrawRect(new Rect(mx, my, mw, mh), new Color(0.08f, 0.07f, 0.06f, 0.96f));

                _bannerTitleStyle.normal.textColor = cleared ? Palette.HudAccentGold : Palette.HudDangerRed;
                GUI.Label(new Rect(mx, my + 14, mw, 38), cleared ? $"{CurrentRoom.DisplayName} — {Trial.Medal} MEDAL" : "TIME UP!", _bannerTitleStyle);
                string splitStr = Trial.PersonalBestSplitDeltaSeconds.HasValue
                    ? $"PB Δ {HudFormatter.FormatSignedDeltaSeconds(Trial.PersonalBestSplitDeltaSeconds.Value)}"
                    : "No PB yet";
                GUI.Label(new Rect(mx + 16, my + 56, mw - 32, 22), $"Damage: {HudFormatter.FormatCurrencyUsd(receipt.TotalDamageUsd)} (Base {HudFormatter.FormatCurrencyUsd(receipt.BaseDamageUsd)})  •  Grade {receipt.Grade}  •  {splitStr}", _smallStyle);

                prevSmall = _smallStyle.normal.textColor;
                _smallStyle.normal.textColor = eventEligible ? Palette.HudSuccessGreen : Palette.HudAccentGold;
                GUI.Label(new Rect(mx + 16, my + 78, mw - 32, 20), HudFormatter.FormatEligibilityBadge(isDirty), _smallStyle);
                _smallStyle.normal.textColor = prevSmall;

                int maxLines = Mathf.Min(6, receipt.ItemizedReceipt.Count);
                for (int i = 0; i < maxLines; i++)
                {
                    var item = receipt.ItemizedReceipt[i];
                    GUI.Label(new Rect(mx + 28, my + 106 + i * 22, mw - 56, 20), $"• {item.Label}  ({HudFormatter.FormatMultiplier(item.Multiplier)})  +{HudFormatter.FormatCurrencyUsd(item.DamageUsd)}", _receiptStyle);
                }

                UiButton(new Rect(mx + 34, my + mh - 48, 184, 34), "Play Again (R)", _buttonStyle, RestartDemo);
                int nextIdx = (CurrentRoomIndex + 1) % _rooms.Count;
                UiButton(new Rect(mx + mw - 218, my + mh - 48, 184, 34), $"Next: {_rooms[nextIdx].DisplayName}", _buttonStyle, () => LoadRoom(nextIdx, _selectedMode));
            }

            GUI.matrix = prevMatrix;
        }

        private void DrawMainMenuOverlay(float vw, float vh)
        {
            DrawRect(new Rect(0, 0, vw, vh), new Color(0.06f, 0.05f, 0.04f, 0.56f));
            float mw = 540f;
            float mh = 508f;
            float mx = (vw - mw) * 0.5f;
            float my = (vh - mh) * 0.5f;
            DrawRect(new Rect(mx - 3, my - 3, mw + 6, mh + 6), Palette.HudAccentGold);
            DrawRect(new Rect(mx, my, mw, mh), new Color(0.09f, 0.08f, 0.07f, 0.95f));

            _bannerTitleStyle.normal.textColor = Palette.HudAccentGold;
            GUI.Label(new Rect(mx, my + 20, mw, 40), "BALL-KICK", _bannerTitleStyle);
            GUI.Label(new Rect(mx + 24, my + 60, mw - 48, 22), "One kick. Wild physics. Shared casual destruction.", _smallStyle);

            int dailyRoomIdx = DailyEventSelector.SelectStageIndex(ActiveDailyBucketKey, _rooms.Count);
            string dailyDate = DailyEventSelector.FormatBucketDate(ActiveDailyBucketKey);

            // Four core play modes.
            UiButton(new Rect(mx + 38, my + 100, mw - 76, 48), $"DAILY EVENT  —  {dailyDate}  •  {_rooms[dailyRoomIdx].DisplayName}", _buttonStyle, () => StartPlayMode(GamePlayMode.DailyEvent, dailyRoomIdx));
            GUI.Label(new Rect(mx + 38, my + 150, mw - 76, 18), "One shared room • Unlimited drop-ins • Wild ball mods active", _smallStyle);

            UiButton(new Rect(mx + 38, my + 180, mw - 76, 46), $"TIME TRIAL  —  {_rooms[CurrentRoomIndex].DisplayName} (Par Medals)", _buttonStyle, () => StartPlayMode(GamePlayMode.TimeTrial, CurrentRoomIndex));
            GUI.Label(new Rect(mx + 38, my + 228, mw - 76, 18), "Race the clock: Clear All Targets or 60s Max Damage", _smallStyle);

            UiButton(new Rect(mx + 38, my + 258, mw - 76, 46), $"OPEN PLAY  —  {_rooms[CurrentRoomIndex].DisplayName} (No Timer)", _buttonStyle, () => StartPlayMode(GamePlayMode.OpenPlay, CurrentRoomIndex));
            GUI.Label(new Rect(mx + 38, my + 306, mw - 76, 18), "Free roam sandbox • Blast walls, test mods, zero timer pressure", _smallStyle);

            UiButton(new Rect(mx + 38, my + 336, mw - 76, 46), $"TARGET PRACTICE  —  {_rooms[CurrentRoomIndex].DisplayName} (Accuracy XP)", _buttonStyle, () => StartPlayMode(GamePlayMode.TargetPractice, CurrentRoomIndex));
            GUI.Label(new Rect(mx + 38, my + 384, mw - 76, 18), "Hit bullseyes & build streaks • Level up across 100 levels to Pro", _smallStyle);

            // Stage quick-pick.
            float bw = (mw - 92) / 3f;
            for (int i = 0; i < _rooms.Count; i++)
            {
                int roomIdx = i;
                bool active = i == CurrentRoomIndex;
                UiButton(new Rect(mx + 38 + i * (bw + 8), my + 412, bw, 28), active ? $"[{_rooms[i].DisplayName}]" : _rooms[i].DisplayName, _buttonStyle, () => LoadRoom(roomIdx, _selectedMode));
            }

            UiButton(new Rect(mx + 38, my + 454, mw - 76, 36), "Settings", _buttonStyle, () => OpenSettings(AppScreen.MainMenu));
        }

        private void DrawPauseOverlay(float vw, float vh)
        {
            DrawRect(new Rect(0, 0, vw, vh), new Color(0.06f, 0.05f, 0.04f, 0.58f));
            float mw = 380f;
            float mh = 290f;
            float mx = (vw - mw) * 0.5f;
            float my = (vh - mh) * 0.5f;
            DrawRect(new Rect(mx - 3, my - 3, mw + 6, mh + 6), Palette.HudAccentGold);
            DrawRect(new Rect(mx, my, mw, mh), new Color(0.09f, 0.08f, 0.07f, 0.96f));

            _bannerTitleStyle.normal.textColor = Palette.HudTextLight;
            GUI.Label(new Rect(mx, my + 18, mw, 36), "PAUSED", _bannerTitleStyle);
            GUI.Label(new Rect(mx + 20, my + 56, mw - 40, 20), $"{DailyEventSelector.FormatModeTitle(CurrentPlayMode)}  •  {CurrentRoom.DisplayName}", _smallStyle);

            UiButton(new Rect(mx + 44, my + 90, mw - 88, 36), "Resume (Esc)", _buttonStyle, TogglePause);
            UiButton(new Rect(mx + 44, my + 134, mw - 88, 36), "Restart Room (R)", _buttonStyle, () =>
            {
                RestartDemo();
                CurrentScreen = AppScreen.Playing;
            });
            UiButton(new Rect(mx + 44, my + 178, mw - 88, 36), "Settings", _buttonStyle, () => OpenSettings(AppScreen.Paused));
            UiButton(new Rect(mx + 44, my + 222, mw - 88, 36), "Main Menu", _buttonStyle, OpenMainMenu);
        }

        private void DrawSettingsOverlay(float vw, float vh)
        {
            DrawRect(new Rect(0, 0, vw, vh), new Color(0.06f, 0.05f, 0.04f, 0.62f));
            float mw = 520f;
            float mh = 568f;
            float mx = (vw - mw) * 0.5f;
            float my = (vh - mh) * 0.5f;
            DrawRect(new Rect(mx - 3, my - 3, mw + 6, mh + 6), Palette.HudAccentGold);
            DrawRect(new Rect(mx, my, mw, mh), new Color(0.09f, 0.08f, 0.07f, 0.96f));

            _bannerTitleStyle.normal.textColor = Palette.HudAccentGold;
            GUI.Label(new Rect(mx, my + 18, mw, 36), "SETTINGS", _bannerTitleStyle);

            UiButton(new Rect(mx + 42, my + 70, mw - 84, 30), ReduceMotion ? "Reduce Motion: ON (Calm camera & wobble)" : "Reduce Motion: OFF (Full punch & shake)", _buttonStyle, () => ReduceMotion = !ReduceMotion);
            UiButton(new Rect(mx + 42, my + 106, mw - 84, 28), ChaosEnabled ? "Chaos / Chases: ON (Authority reacts to damage)" : "Chaos / Chases: OFF (Calm Friendly Toy Mode)", _buttonStyle, () => ChaosEnabled = !ChaosEnabled);

            if (Config != null)
            {
                var cam = Config.CameraFollow;
                GUI.Label(new Rect(mx + 42, my + 146, 180, 22), $"Camera FOV: {cam.FovDeg}°", _receiptStyle);
                int newFov = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(mx + 224, my + 151, mw - 266, 18), cam.FovDeg, 45, 80));
                if (newFov != cam.FovDeg)
                {
                    Config.SetCameraFollow(new CameraFollowConfig(cam.OffsetRightCm, cam.OffsetUpCm, cam.OffsetBackCm, cam.CenterBiasPct, cam.SmoothSpeedPct, newFov, cam.LookHeightCm), markDirty: false);
                }

                var drag = Config.DragAim;
                string polarityLabel = drag.DragPolarityInverted ? "Drag Polarity: Slingshot Pull-Back" : "Drag Polarity: Drag Forward";
                UiButton(new Rect(mx + 42, my + 182, mw - 84, 30), polarityLabel, _buttonStyle, () =>
                    Config.SetDragAim(new DragAimConfig(drag.FullPowerDragViewportHeightPct, drag.DragDeadzoneViewportHeightPct, drag.DragPolarityInverted ? 0 : 1, drag.MinLoftPct, drag.MaxChargeLoftBonusPct, drag.MaxLateralAimPct), markDirty: false));

                GUI.Label(new Rect(mx + 42, my + 226, 180, 22), $"Drag Full Power: {drag.FullPowerDragViewportHeightPct}%", _receiptStyle);
                int newPct = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(mx + 224, my + 231, mw - 266, 18), drag.FullPowerDragViewportHeightPct, 15, 45));
                if (newPct != drag.FullPowerDragViewportHeightPct)
                {
                    Config.SetDragAim(new DragAimConfig(newPct, drag.DragDeadzoneViewportHeightPct, drag.DragPolarityInverted ? 1 : 0, drag.MinLoftPct, drag.MaxChargeLoftBonusPct, drag.MaxLateralAimPct), markDirty: false);
                }

                GUI.Label(new Rect(mx + 42, my + 264, 180, 22), $"Damage Scale: {Mathf.RoundToInt(DamageScale * 100f)}%", _receiptStyle);
                float newScale = GUI.HorizontalSlider(new Rect(mx + 224, my + 269, mw - 266, 18), DamageScale, 0.25f, 2.0f);
                if (!Mathf.Approximately(newScale, DamageScale))
                {
                    DamageScale = Mathf.Round(newScale * 20f) / 20f;
                    if (World != null) World.DamageScale = DamageScale;
                    if (!Mathf.Approximately(DamageScale, 1.0f)) Config.MarkTuningDirty();
                }
                GUI.Label(new Rect(mx + 42, my + 292, mw - 84, 18), Config.IsTuningDirty ? "Active status: Sandbox / Tuned (dev tuning enabled)" : "Active status: Daily Event defaults", _smallStyle);

                UiButton(new Rect(mx + 42, my + 322, mw - 84, 30), "Reset Settings & Physics to Defaults", _buttonStyle, () =>
                {
                    ReduceMotion = false;
                    DamageScale = 1.0f;
                    if (World != null) World.DamageScale = 1.0f;
                    Config.ResetTuningToDefaults();
                    if (World != null) World.ApplyBankPhysicsTuning(Config.BankPhysics);
                });
                int curLv = PlayerSkill != null ? PlayerSkill.Level : 1;
                int curXp = PlayerSkill != null ? PlayerSkill.TotalXp : 0;
                UiButton(new Rect(mx + 42, my + 358, mw - 84, 30), $"Reset Experience Level (Lv {curLv} • {curXp:N0} XP → Lv 1)", _buttonStyle, ResetSkillExperience);

                if (ImpactAudio != null)
                {
                    GUI.Label(new Rect(mx + 42, my + 398, 175, 22), $"Master Audio: {ImpactAudio.MasterVolumePct}%", _receiptStyle);
                    int nextMaster = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(mx + 224, my + 403, mw - 266, 18), ImpactAudio.MasterVolumePct, 0, 100));
                    if (nextMaster != ImpactAudio.MasterVolumePct) ImpactAudio.SetVolumePct(AudioBus.Master, nextMaster);

                    GUI.Label(new Rect(mx + 42, my + 424, 175, 22), $"SFX Volume: {ImpactAudio.SfxVolumePct}%", _receiptStyle);
                    int nextSfx = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(mx + 224, my + 429, mw - 266, 18), ImpactAudio.SfxVolumePct, 0, 100));
                    if (nextSfx != ImpactAudio.SfxVolumePct) ImpactAudio.SetVolumePct(AudioBus.Sfx, nextSfx);

                    GUI.Label(new Rect(mx + 42, my + 450, 175, 22), $"Ambience: {ImpactAudio.AmbienceVolumePct}%", _receiptStyle);
                    int nextAmb = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(mx + 224, my + 455, mw - 266, 18), ImpactAudio.AmbienceVolumePct, 0, 100));
                    if (nextAmb != ImpactAudio.AmbienceVolumePct) ImpactAudio.SetVolumePct(AudioBus.Ambience, nextAmb);

                    UiButton(new Rect(mx + 42, my + 478, (mw - 92) * 0.5f, 28), ImpactAudio.IsMuted ? "Audio: MUTED" : "Audio: ON", _buttonStyle, () => ImpactAudio.SetMuted(!ImpactAudio.IsMuted));
                    if (Juice != null)
                    {
                        UiButton(new Rect(mx + 50 + (mw - 92) * 0.5f, my + 478, (mw - 92) * 0.5f, 28), Juice.HapticsEnabled ? "Haptics: ON" : "Haptics: OFF", _buttonStyle, () => Juice.HapticsEnabled = !Juice.HapticsEnabled);
                    }
                }
            }

            UiButton(new Rect(mx + 42, my + 516, mw - 84, 36), "Back", _buttonStyle, () => CurrentScreen = _settingsReturnScreen);
        }
    }
}
