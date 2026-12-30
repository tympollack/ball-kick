using System;
using System.Collections.Generic;
using BallKick.SimCore.Commands;
using BallKick.SimCore.Math;
using BallKick.SimCore.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace BallKick.Game
{
    /// <summary>
    /// Thin Unity presentation driver for the pure-C# Ball-Kick SimCore.
    /// Builds a clean sunlit greybox Living Room on boot, routes single-verb
    /// hold-aim-release input into KickCommand, renders the 2-bounce aim arc,
    /// drives pooled shatter bursts, hitstop, dynamic camera, and HUD.
    /// </summary>
    public sealed class BallKickDemoController : MonoBehaviour
    {
        private const int ShardPoolSize = 72;
        private const int ArcDotCount = 26;

        public SimulationWorld World { get; private set; }
        public bool ReduceMotion { get; set; }
        public bool IsCharging { get; private set; }
        public bool IsInCancelZone { get; private set; }
        public float CurrentCharge01 { get; private set; }
        public float CurrentAimX { get; private set; }
        public float CurrentSpin { get; private set; }

        private Transform _worldRoot;
        private Transform _ballVisual;
        private Camera _cam;
        private Vector3 _baseCamPos;
        private Quaternion _baseCamRot;
        private float _baseFov = 58f;

        private readonly Dictionary<string, GameObject> _propObjects = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, Material> _shardMaterials = new Dictionary<string, Material>();
        private readonly List<GameObject> _arcDots = new List<GameObject>();
        private readonly List<ShardInstance> _shardPool = new List<ShardInstance>();
        private readonly List<Material> _runtimeMaterials = new List<Material>();
        private readonly HoldAimKickBuilder _kickBuilder = new HoldAimKickBuilder(cancelThreshold: 0.08f, maxDragUnits: 165f);

        private Material _arcDotActiveMat;
        private Material _arcDotCancelMat;

        private bool _mockModeEnabled;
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

        private GUIStyle _headerStyle;
        private GUIStyle _valueStyle;
        private GUIStyle _smallStyle;
        private GUIStyle _bannerTitleStyle;
        private GUIStyle _buttonStyle;
        private Texture2D _whiteTex;

        private struct ShardInstance
        {
            public GameObject Go;
            public Renderer Rend;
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

        private static bool IsMockModeOptedIn()
        {
            string envVal = Environment.GetEnvironmentVariable("BALLKICK_MOCK_MODE");
            if (!string.IsNullOrWhiteSpace(envVal))
            {
                string norm = envVal.Trim().ToLowerInvariant();
                return norm == "true" || norm == "1";
            }

            try
            {
                // Support local repo-root .env created from .env.example during offline Editor play.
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
        }

        private void Awake()
        {
            _litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _unlitShader = Shader.Find("Universal Render Pipeline/Unlit") ?? _litShader;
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

            World = SimulationWorld.CreateLivingRoomDemo(seed: 104729);
            SetupLightingAndCamera();
            BuildRoomEnvironment();
            BuildBallVisual();
            BuildPropVisuals();
            BuildAimArcDots();
            BuildShardPool();
            SyncVisualsFromWorld();
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _runtimeMaterials.Count; i++)
            {
                if (_runtimeMaterials[i] != null)
                {
                    Destroy(_runtimeMaterials[i]);
                }
            }
            _runtimeMaterials.Clear();

            if (_whiteTex != null)
            {
                Destroy(_whiteTex);
            }
        }

        private Material MakeLitMat(string name, Color color, float smoothness = 0.25f, float metallic = 0f, bool transparent = false, Color? emission = null)
        {
            var mat = new Material(_litShader) { name = name };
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

            _runtimeMaterials.Add(mat);
            return mat;
        }

        private Material MakeUnlitMat(string name, Color color)
        {
            var mat = new Material(_unlitShader) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            _runtimeMaterials.Add(mat);
            return mat;
        }

        private void SetupLightingAndCamera()
        {
            _worldRoot = new GameObject("LivingRoomWorld").transform;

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

            // Replace default skybox/fog so no template sky leaks through.
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.SkyBounce;
            RenderSettings.ambientEquatorColor = Palette.WallPlaster * 0.68f;
            RenderSettings.ambientGroundColor = Palette.FloorOak * 0.55f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Palette.WallPlaster * 0.92f;
            RenderSettings.fogStartDistance = 12f;
            RenderSettings.fogEndDistance = 26f;

            Light keyLight = FindAnyObjectByType<Light>();
            if (keyLight == null)
            {
                var lightGo = new GameObject("SunKeyLight");
                keyLight = lightGo.AddComponent<Light>();
                keyLight.type = LightType.Directional;
            }
            keyLight.color = Palette.SunKeyLight;
            keyLight.intensity = 1.65f;
            keyLight.shadows = LightShadows.Soft;
            keyLight.transform.rotation = Quaternion.Euler(46f, -38f, 0f);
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

        private void BuildRoomEnvironment()
        {
            var min = World.Bounds.Min;
            var max = World.Bounds.Max;
            float w = max.X - min.X;
            float h = max.Y - min.Y;
            float d = max.Z - min.Z;
            float cx = (min.X + max.X) * 0.5f;
            float cz = (min.Z + max.Z) * 0.5f;

            var floorMat = MakeLitMat("FloorOak", Palette.FloorOak, smoothness: 0.28f);
            var rugMat = MakeLitMat("RugWarmOat", Palette.RugWarmOat, smoothness: 0.08f);
            var wallMat = MakeLitMat("WallPlaster", Palette.WallPlaster, smoothness: 0.1f);
            var trimMat = MakeLitMat("TrimWalnut", Palette.TrimWalnut, smoothness: 0.25f);
            var ceilingMat = MakeLitMat("CeilingCream", Palette.CeilingCream, smoothness: 0.05f);
            var windowMat = MakeUnlitMat("WindowSun", Palette.WindowSun);

            // Floor, rug, ceiling, walls.
            CreateBox("Floor", _worldRoot, new Vector3(cx, -0.05f, cz), new Vector3(w + 0.4f, 0.1f, d + 0.4f), floorMat, shadow: false);
            CreateBox("Rug", _worldRoot, new Vector3(0f, 0.008f, 3.25f), new Vector3(4.1f, 0.016f, 2.9f), rugMat, shadow: false);
            CreateBox("Ceiling", _worldRoot, new Vector3(cx, max.Y + 0.05f, cz), new Vector3(w + 0.4f, 0.1f, d + 0.4f), ceilingMat, shadow: false);
            CreateBox("BackWall", _worldRoot, new Vector3(cx, h * 0.5f, max.Z + 0.08f), new Vector3(w + 0.4f, h, 0.16f), wallMat);
            CreateBox("LeftWall", _worldRoot, new Vector3(min.X - 0.08f, h * 0.5f, cz), new Vector3(0.16f, h, d + 0.4f), wallMat);
            CreateBox("RightWall", _worldRoot, new Vector3(max.X + 0.08f, h * 0.5f, cz), new Vector3(0.16f, h, d + 0.4f), wallMat);

            // Baseboard trim at wall joins.
            CreateBox("TrimBack", _worldRoot, new Vector3(cx, 0.1f, max.Z - 0.02f), new Vector3(w, 0.2f, 0.06f), trimMat);
            CreateBox("TrimLeft", _worldRoot, new Vector3(min.X + 0.02f, 0.1f, cz), new Vector3(0.06f, 0.2f, d), trimMat);
            CreateBox("TrimRight", _worldRoot, new Vector3(max.X - 0.02f, 0.1f, cz), new Vector3(0.06f, 0.2f, d), trimMat);

            // Sunlit window panel on right wall for clear light-story cue.
            CreateBox("WindowFrame", _worldRoot, new Vector3(max.X - 0.02f, 1.85f, 3.6f), new Vector3(0.08f, 1.5f, 2.2f), trimMat);
            CreateBox("WindowGlass", _worldRoot, new Vector3(max.X - 0.045f, 1.85f, 3.6f), new Vector3(0.04f, 1.32f, 2.0f), windowMat, shadow: false);
            CreateBox("WindowMullionV", _worldRoot, new Vector3(max.X - 0.06f, 1.85f, 3.6f), new Vector3(0.05f, 1.34f, 0.07f), trimMat);
            CreateBox("WindowMullionH", _worldRoot, new Vector3(max.X - 0.06f, 1.85f, 3.6f), new Vector3(0.05f, 0.07f, 2.02f), trimMat);

            // Console shelf under the TV and small pedestal under the heirloom vase.
            CreateBox("TvCredenza", _worldRoot, new Vector3(0.1f, 0.3f, 6.2f), new Vector3(2.45f, 0.6f, 0.55f), trimMat);
            CreateBox("VasePedestal", _worldRoot, new Vector3(-1.35f, 0.3f, 5.45f), new Vector3(0.72f, 0.6f, 0.72f), trimMat);

            // Kick tee ring indicator on the oak floor.
            var teeRing = CreateCylinder("KickTeeMark", _worldRoot, new Vector3(World.TeePosition.X, 0.012f, World.TeePosition.Z), new Vector3(0.54f, 0.008f, 0.54f), MakeUnlitMat("TeeMark", Palette.ArcActive));
            teeRing.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }

        private void BuildBallVisual()
        {
            var ballRoot = new GameObject("Kickball");
            ballRoot.transform.SetParent(_worldRoot, false);

            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "BallShell";
            sphere.transform.SetParent(ballRoot.transform, false);
            float d = World.BallConfig.RadiusMeters * 2f;
            sphere.transform.localScale = new Vector3(d, d, d);
            Destroy(sphere.GetComponent<Collider>());
            sphere.GetComponent<Renderer>().sharedMaterial = MakeLitMat("KickballCoral", Palette.KickballCoral, smoothness: 0.62f);

            // Equatorial stripe ring makes spin legible during flight.
            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stripe.name = "SpinStripe";
            stripe.transform.SetParent(ballRoot.transform, false);
            stripe.transform.localScale = new Vector3(d * 1.015f, d * 0.14f, d * 1.015f);
            Destroy(stripe.GetComponent<Collider>());
            stripe.GetComponent<Renderer>().sharedMaterial = MakeLitMat("KickballStripe", Palette.KickballStripe, smoothness: 0.4f);

            _ballVisual = ballRoot.transform;
        }

        private void BuildPropVisuals()
        {
            var snap = World.CaptureSnapshot();
            var sofaMat = MakeLitMat("SofaSage", Palette.SofaSage, smoothness: 0.12f);
            var sofaLightMat = MakeLitMat("SofaSageLight", Palette.SofaSageLight, smoothness: 0.14f);
            var glassMat = MakeLitMat("TableGlass", Palette.GlassTint, smoothness: 0.9f, transparent: true);
            var walnutMat = MakeLitMat("PropWalnut", Palette.TrimWalnut, smoothness: 0.3f);
            var brassMat = MakeLitMat("LampBrass", Palette.LampBrass, smoothness: 0.72f, metallic: 0.8f);
            var shadeMat = MakeLitMat("LampAmber", Palette.LampAmber, smoothness: 0.25f, emission: Palette.LampAmber * 0.55f);
            var vaseMat = MakeLitMat("VaseTerracotta", Palette.VaseTerracotta, smoothness: 0.48f);
            var tvMat = MakeLitMat("TvSlate", Palette.TvBodySlate, smoothness: 0.55f, metallic: 0.2f);
            var tvGlowMat = MakeUnlitMat("TvGlow", Palette.TvScreenGlow);

            for (int i = 0; i < snap.Props.Length; i++)
            {
                var p = snap.Props[i];
                var root = new GameObject($"Prop_{p.PropId}");
                root.transform.SetParent(_worldRoot, false);
                root.transform.localPosition = ToUnity(p.Center);
                Vector3 size = ToUnity(p.HalfExtents) * 2f;

                if (p.PropId == "lr_sofa_cushion_wall")
                {
                    CreateBox("Base", root.transform, new Vector3(0f, -size.y * 0.26f, 0f), new Vector3(size.x, size.y * 0.48f, size.z), sofaMat);
                    CreateBox("Backrest", root.transform, new Vector3(-size.x * 0.32f, size.y * 0.18f, 0f), new Vector3(size.x * 0.36f, size.y * 0.64f, size.z), sofaLightMat);
                    CreateBox("ArmFront", root.transform, new Vector3(0f, -size.y * 0.04f, -size.z * 0.44f), new Vector3(size.x, size.y * 0.42f, size.z * 0.14f), sofaLightMat);
                    CreateBox("ArmBack", root.transform, new Vector3(0f, -size.y * 0.04f, size.z * 0.44f), new Vector3(size.x, size.y * 0.42f, size.z * 0.14f), sofaLightMat);
                }
                else if (p.PropId == "lr_coffee_table_glass")
                {
                    // Tabletop root sits at y=0.61m (exact glass collider height); legs descend to y=0.
                    CreateBox("GlassTop", root.transform, Vector3.zero, new Vector3(size.x, size.y, size.z), glassMat, shadow: false);
                    float lx = size.x * 0.42f;
                    float lz = size.z * 0.4f;
                    float legH = p.Center.Y - (size.y * 0.5f);
                    float legY = -(size.y * 0.5f) - (legH * 0.5f);
                    CreateBox("LegFL", root.transform, new Vector3(-lx, legY, -lz), new Vector3(0.08f, legH, 0.08f), walnutMat);
                    CreateBox("LegFR", root.transform, new Vector3(lx, legY, -lz), new Vector3(0.08f, legH, 0.08f), walnutMat);
                    CreateBox("LegBL", root.transform, new Vector3(-lx, legY, lz), new Vector3(0.08f, legH, 0.08f), walnutMat);
                    CreateBox("LegBR", root.transform, new Vector3(lx, legY, lz), new Vector3(0.08f, legH, 0.08f), walnutMat);
                }
                else if (p.PropId == "lr_lamp_ceramic")
                {
                    CreateCylinder("Foot", root.transform, new Vector3(0f, -size.y * 0.46f, 0f), new Vector3(0.46f, 0.06f, 0.46f), brassMat);
                    CreateCylinder("Stem", root.transform, new Vector3(0f, -size.y * 0.02f, 0f), new Vector3(0.09f, size.y * 0.45f, 0.09f), brassMat);
                    CreateCylinder("Shade", root.transform, new Vector3(0f, size.y * 0.32f, 0f), new Vector3(0.56f, 0.24f, 0.56f), shadeMat);
                }
                else if (p.PropId == "lr_vase_heirloom")
                {
                    CreateCylinder("Belly", root.transform, new Vector3(0f, -size.y * 0.14f, 0f), new Vector3(size.x * 0.92f, size.y * 0.36f, size.z * 0.92f), vaseMat);
                    CreateCylinder("Neck", root.transform, new Vector3(0f, size.y * 0.26f, 0f), new Vector3(size.x * 0.46f, size.y * 0.18f, size.z * 0.46f), vaseMat);
                    CreateCylinder("Rim", root.transform, new Vector3(0f, size.y * 0.44f, 0f), new Vector3(size.x * 0.6f, 0.03f, size.z * 0.6f), brassMat);
                }
                else if (p.PropId == "lr_tv_flatscreen")
                {
                    CreateBox("ScreenBody", root.transform, Vector3.zero, new Vector3(size.x, size.y, size.z * 0.48f), tvMat);
                    CreateBox("GlowStrip", root.transform, new Vector3(0f, -size.y * 0.43f, -size.z * 0.26f), new Vector3(size.x * 0.88f, 0.045f, 0.03f), tvGlowMat, shadow: false);
                    CreateBox("Stand", root.transform, new Vector3(0f, -size.y * 0.54f, 0f), new Vector3(size.x * 0.42f, 0.06f, 0.22f), brassMat);
                }
                else
                {
                    CreateBox("Body", root.transform, Vector3.zero, size, vaseMat);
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

                _shardPool.Add(new ShardInstance
                {
                    Go = go,
                    Rend = rend,
                    Active = false,
                });
            }
        }

        private void Update()
        {
            if (!_mockModeEnabled || World == null)
            {
                return;
            }

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
            }

            HandleGlobalHotkeys();
            HandleInput();
            UpdateShards(Time.deltaTime);
            UpdateAimArc();
            UpdateCamera(Time.unscaledDeltaTime);
        }

        private void FixedUpdate()
        {
            if (!_mockModeEnabled || World == null)
            {
                return;
            }

            if (_hitstopRemaining > 0f)
            {
                _hitstopRemaining -= Time.fixedDeltaTime;
                return;
            }

            World.AdvanceFrame(Time.fixedDeltaTime);
            ProcessSimEvents(World.DrainEvents());
            SyncVisualsFromWorld();
        }

        private void HandleGlobalHotkeys()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.rKey.wasPressedThisFrame)
            {
                RestartDemo();
            }
            if (kb.mKey.wasPressedThisFrame)
            {
                ReduceMotion = !ReduceMotion;
                ShowToast(ReduceMotion ? "Reduce Motion: ON" : "Reduce Motion: OFF");
            }
            if (kb.cKey.wasPressedThisFrame)
            {
                World.RecallBall();
                SyncVisualsFromWorld();
            }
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

            var kb = Keyboard.current;
            if (kb != null)
            {
                float aimDelta = 0f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) aimDelta -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) aimDelta += 1f;
                CurrentAimX = Mathf.Clamp(CurrentAimX + aimDelta * Time.deltaTime * 1.15f, -0.75f, 0.75f);

                float spinDelta = 0f;
                if (kb.qKey.isPressed) spinDelta -= 1f;
                if (kb.eKey.isPressed) spinDelta += 1f;
                CurrentSpin = Mathf.Clamp(CurrentSpin + spinDelta * Time.deltaTime * 1.6f, -1f, 1f);

                if (kb.spaceKey.wasPressedThisFrame)
                {
                    _keyboardCharging = true;
                    _keyboardCharge01 = 0.08f;
                }
                if (_keyboardCharging && kb.spaceKey.isPressed)
                {
                    _keyboardCharge01 = Mathf.Clamp01(_keyboardCharge01 + Time.deltaTime * 0.92f);
                    CurrentCharge01 = _keyboardCharge01;
                    IsInCancelZone = kb.escapeKey.isPressed;
                    if (kb.escapeKey.wasPressedThisFrame)
                    {
                        _keyboardCharging = false;
                        IsInCancelZone = false;
                        ShowToast("Kick cancelled");
                    }
                }
                if (_keyboardCharging && kb.spaceKey.wasReleasedThisFrame)
                {
                    _keyboardCharging = false;
                    var cmd = BuildCurrentKeyboardKick(cancelled: false);
                    World.ApplyKick(cmd);
                    ProcessSimEvents(World.DrainEvents());
                    CurrentCharge01 = 0f;
                    IsInCancelZone = false;
                }
            }

            // Mouse / Touch hold-aim-release adapter.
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

            if (pointerDown && !_pointerCharging)
            {
                _pointerCharging = true;
                _dragStartScreen = pointerPos;
                _currentPointerDrag = Vector2.zero;
                IsInCancelZone = true;
                CurrentCharge01 = 0f;
            }

            if (_pointerCharging && rightCancel)
            {
                _pointerCharging = false;
                _currentPointerDrag = Vector2.zero;
                CurrentCharge01 = 0f;
                IsInCancelZone = false;
                ShowToast("Kick cancelled");
            }
            else if (_pointerCharging && pointerHeld)
            {
                _currentPointerDrag = pointerPos - _dragStartScreen;
                var preview = _kickBuilder.PreviewFromDrag(_currentPointerDrag.x, _currentPointerDrag.y, CurrentSpin, explicitCancel: false, 0);
                CurrentCharge01 = Mathf.Clamp01(_currentPointerDrag.magnitude / _kickBuilder.MaxDragUnits);
                IsInCancelZone = preview.IsCancelled;
                if (!preview.IsCancelled)
                {
                    CurrentAimX = preview.AimDir.X;
                }
            }
            else if (_pointerCharging && pointerUp)
            {
                _pointerCharging = false;
                Vector2 drag = pointerPos - _dragStartScreen;
                _currentPointerDrag = Vector2.zero;
                var cmd = _kickBuilder.BuildFromDrag(drag.x, drag.y, CurrentSpin, explicitCancel: false, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                if (!cmd.IsCancelled)
                {
                    World.ApplyKick(cmd);
                    ProcessSimEvents(World.DrainEvents());
                }
                else
                {
                    ShowToast("Cancelled (short drag)");
                }
                CurrentCharge01 = 0f;
                IsInCancelZone = false;
            }

            IsCharging = _pointerCharging || _keyboardCharging;
        }

        private KickCommand BuildCurrentKeyboardKick(bool cancelled)
        {
            long id = _kickCounter++;
            long ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (cancelled)
            {
                return KickCommand.Cancelled(id, ts);
            }
            float ny = 0.14f + (0.24f * CurrentCharge01);
            var dir = new SimVec3(CurrentAimX, ny, 1f).Normalized;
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
                return;
            }

            KickCommand previewCmd = _pointerCharging
                ? _kickBuilder.PreviewFromDrag(_currentPointerDrag.x, _currentPointerDrag.y, CurrentSpin, explicitCancel: false, 0)
                : BuildCurrentKeyboardKick(cancelled: false);
            if (previewCmd.IsCancelled)
            {
                for (int i = 0; i < _arcDots.Count; i++)
                {
                    if (_arcDots[i].activeSelf) _arcDots[i].SetActive(false);
                }
                return;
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

        private void ProcessSimEvents(List<SimEvent> events)
        {
            for (int i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                switch (ev.Type)
                {
                    case SimEventType.KickLaunched:
                        _fovKick = ReduceMotion ? 0f : 3.2f;
                        _shakeTrauma = ReduceMotion ? 0f : Mathf.Max(_shakeTrauma, 0.18f);
                        break;
                    case SimEventType.WallBounce:
                    case SimEventType.PropBounced:
                        _shakeTrauma = ReduceMotion ? 0f : Mathf.Max(_shakeTrauma, Mathf.Clamp01(ev.ImpactSpeedMps / 22f) * 0.35f);
                        break;
                    case SimEventType.PropShattered:
                        if (!string.IsNullOrEmpty(ev.PropId) && _propObjects.TryGetValue(ev.PropId, out var go))
                        {
                            go.SetActive(false);
                        }
                        SpawnShatterBurst(ToUnity(ev.Position), ColorForProp(ev.PropId), ev.CostDeltaCents >= 40000 ? 18 : 12);
                        _hitstopRemaining = ReduceMotion ? 0f : (ev.CostDeltaCents >= 40000 ? 0.055f : 0.035f);
                        _shakeTrauma = ReduceMotion ? 0f : Mathf.Min(1f, _shakeTrauma + 0.55f);
                        _fovKick = ReduceMotion ? 0f : Mathf.Max(_fovKick, 4.5f);
                        ShowToast($"SHATTER x{ev.ComboMultiplier}! +${ev.CostDeltaCents / 100f:N0}");
                        break;
                    case SimEventType.RunWon:
                        ShowToast($"ROOM CLEARED! ${World.TotalCostCents / 100f:N0}");
                        break;
                    case SimEventType.RunLost:
                        ShowToast("TIME UP — Press R to retry");
                        break;
                }
            }
        }

        private Color ColorForProp(string propId)
        {
            switch (propId)
            {
                case "lr_coffee_table_glass": return Palette.GlassTint;
                case "lr_lamp_ceramic": return Palette.LampAmber;
                case "lr_vase_heirloom": return Palette.VaseTerracotta;
                case "lr_tv_flatscreen": return Palette.TvScreenGlow;
                default: return Palette.KickballCoral;
            }
        }

        private Material GetOrCreateShardMaterial(Color color)
        {
            string key = ColorUtility.ToHtmlStringRGBA(color);
            if (_shardMaterials.TryGetValue(key, out var cached) && cached != null)
            {
                return cached;
            }
            var mat = MakeLitMat($"Shard_{key}", color, smoothness: 0.45f, transparent: color.a < 0.99f);
            _shardMaterials[key] = mat;
            return mat;
        }

        private void SpawnShatterBurst(Vector3 center, Color color, int count)
        {
            int spawned = 0;
            var mat = GetOrCreateShardMaterial(color);
            for (int i = 0; i < _shardPool.Count && spawned < count; i++)
            {
                var shard = _shardPool[i];
                if (shard.Active) continue;

                float rx = World.Rng.Range(-1f, 1f);
                float ry = World.Rng.Range(0.25f, 1.3f);
                float rz = World.Rng.Range(-0.8f, 1.1f);
                Vector3 dir = new Vector3(rx, ry, rz).normalized;

                shard.Go.SetActive(true);
                shard.Go.transform.localPosition = center + dir * 0.14f;
                float sx = World.Rng.Range(0.06f, 0.16f);
                float sy = World.Rng.Range(0.04f, 0.14f);
                float sz = World.Rng.Range(0.06f, 0.15f);
                shard.BaseScale = new Vector3(sx, sy, sz);
                shard.Go.transform.localScale = shard.BaseScale;
                shard.Rend.sharedMaterial = mat;
                shard.Velocity = dir * World.Rng.Range(2.8f, 7.2f);
                shard.AngularVel = new Vector3(
                    World.Rng.Range(-420f, 420f),
                    World.Rng.Range(-420f, 420f),
                    World.Rng.Range(-420f, 420f));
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
            _ballVisual.localPosition = ToUnity(snap.Ball.Position);

            if (snap.Ball.IsInFlight)
            {
                Vector3 vel = ToUnity(snap.Ball.Velocity);
                Vector3 spinAxis = new Vector3(vel.z, snap.Ball.Spin.Y * 0.5f, -vel.x);
                if (spinAxis.sqrMagnitude > 0.001f)
                {
                    _ballVisual.Rotate(spinAxis.normalized, vel.magnitude * Time.fixedDeltaTime * 95f, Space.World);
                }
            }

            for (int i = 0; i < snap.Props.Length; i++)
            {
                var p = snap.Props[i];
                if (_propObjects.TryGetValue(p.PropId, out var go))
                {
                    go.SetActive(!p.IsShattered);
                }
            }
        }

        private void UpdateCamera(float dt)
        {
            Vector3 ballPos = _ballVisual.localPosition;
            Vector3 followBias = Vector3.zero;
            if (World.Ball.IsInFlight && !ReduceMotion)
            {
                followBias = new Vector3(ballPos.x * 0.14f, 0f, Mathf.Clamp((ballPos.z - 0.5f) * 0.08f, 0f, 0.38f));
            }

            Vector3 targetPos = _baseCamPos + followBias;
            // Keep camera clamped strictly inside room bounds.
            targetPos.x = Mathf.Clamp(targetPos.x, World.Bounds.Min.X + 0.45f, World.Bounds.Max.X - 0.45f);
            targetPos.y = Mathf.Clamp(targetPos.y, 0.6f, World.Bounds.Max.Y - 0.35f);
            targetPos.z = Mathf.Clamp(targetPos.z, World.Bounds.Min.Z + 0.25f, World.Bounds.Max.Z - 1.5f);

            _shakeTrauma = Mathf.Max(0f, _shakeTrauma - dt * 2.4f);
            float shakeAmt = ReduceMotion ? 0f : _shakeTrauma * _shakeTrauma * 0.14f;
            Vector3 shakeOffset = shakeAmt > 0f
                ? new Vector3(Mathf.Sin(Time.unscaledTime * 61f) * shakeAmt, Mathf.Cos(Time.unscaledTime * 73f) * shakeAmt, 0f)
                : Vector3.zero;

            _cam.transform.position = Vector3.Lerp(_cam.transform.position, targetPos, dt * 8f) + shakeOffset;

            Vector3 lookTarget = new Vector3(ballPos.x * 0.22f, 0.9f, 4.1f);
            Quaternion targetRot = Quaternion.LookRotation((lookTarget - _cam.transform.position).normalized, Vector3.up);
            _cam.transform.rotation = Quaternion.Slerp(_cam.transform.rotation, targetRot, dt * 6f);

            _fovKick = Mathf.Max(0f, _fovKick - dt * 14f);
            _cam.fieldOfView = _baseFov + (ReduceMotion ? 0f : _fovKick);
        }

        public void RestartDemo()
        {
            World.Reset();
            for (int i = 0; i < _shardPool.Count; i++)
            {
                var s = _shardPool[i];
                s.Active = false;
                s.Go.SetActive(false);
                _shardPool[i] = s;
            }
            _hitstopRemaining = 0f;
            _shakeTrauma = 0f;
            _fovKick = 0f;
            CurrentCharge01 = 0f;
            CurrentAimX = 0f;
            CurrentSpin = 0f;
            IsCharging = false;
            _pointerCharging = false;
            _keyboardCharging = false;
            SyncVisualsFromWorld();
            ShowToast("Fresh Living Room ready!");
        }

        private void ShowToast(string message)
        {
            _lastToast = message;
            _toastTimer = 2.0f;
        }

        private static Vector3 ToUnity(SimVec3 v) => new Vector3(v.X, v.Y, v.Z);

        private void EnsureGuiStyles()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }

            if (_headerStyle != null) return;

            _headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Palette.HudAccentGold },
            };
            _valueStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 22,
                fontStyle = FontStyle.Bold,
                normal = { textColor = Palette.HudTextLight },
            };
            _smallStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Palette.HudTextLight },
            };
            _bannerTitleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 30,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Palette.HudTextLight },
            };
            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
            };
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
            EnsureGuiStyles();
            if (!_mockModeEnabled || World == null)
            {
                float pw = 480f;
                float ph = 136f;
                float px = (Screen.width - pw) * 0.5f;
                float py = (Screen.height - ph) * 0.5f;
                DrawRect(new Rect(px, py, pw, ph), Palette.HudPanelBg);
                GUI.Label(new Rect(px, py + 22, pw, 36), "BALL-KICK SANDBOX INACTIVE", _bannerTitleStyle);
                GUI.Label(new Rect(px + 20, py + 72, pw - 40, 44), "Set BALLKICK_MOCK_MODE=true (or copy .env.example to .env) to load offline Living Room mock props.", _smallStyle);
                return;
            }
            var snap = World.CaptureSnapshot();

            // Top-left goal & score card.
            DrawRect(new Rect(16, 16, 280, 108), Palette.HudPanelBg);
            GUI.Label(new Rect(28, 22, 256, 22), "GOAL: SHATTER ALL 4 PROPS", _headerStyle);
            GUI.Label(new Rect(28, 44, 140, 30), $"{snap.ShatteredCount} / {snap.BreakableTotalCount}", _valueStyle);
            GUI.Label(new Rect(150, 44, 140, 30), $"${snap.TotalCostCents / 100f:N0}", _valueStyle);
            GUI.Label(new Rect(28, 82, 256, 22), $"Kicks: {snap.KicksTaken}   Peak Combo: x{Mathf.Max(1, snap.PeakComboMultiplier)}", _smallStyle);

            // Top-right timer & toggles.
            DrawRect(new Rect(Screen.width - 246, 16, 230, 86), Palette.HudPanelBg);
            Color prevColor = _valueStyle.normal.textColor;
            _valueStyle.normal.textColor = snap.TimeRemainingSeconds < 10f ? Palette.HudDangerRed : Palette.HudTextLight;
            GUI.Label(new Rect(Screen.width - 234, 22, 120, 32), $"{snap.TimeRemainingSeconds:0.0}s", _valueStyle);
            _valueStyle.normal.textColor = prevColor;

            if (GUI.Button(new Rect(Screen.width - 110, 24, 82, 28), "Restart (R)", _buttonStyle))
            {
                RestartDemo();
            }
            if (GUI.Button(new Rect(Screen.width - 234, 62, 206, 28), ReduceMotion ? "Reduce Motion: ON (M)" : "Reduce Motion: OFF (M)", _buttonStyle))
            {
                ReduceMotion = !ReduceMotion;
            }

            // Charge bar while aiming.
            if (IsCharging)
            {
                float bw = 300f;
                float bx = (Screen.width - bw) * 0.5f;
                float by = Screen.height - 96f;
                DrawRect(new Rect(bx - 10, by - 28, bw + 20, 62), Palette.HudPanelBg);
                GUI.Label(new Rect(bx, by - 24, bw, 20), IsInCancelZone ? "RELEASE TO CANCEL" : $"CHARGE {Mathf.RoundToInt(CurrentCharge01 * 100)}%  •  Spin {CurrentSpin:+0.0;-0.0;0.0}", _smallStyle);
                DrawRect(new Rect(bx, by, bw, 18), Palette.ShadowDeep);
                Color barColor = IsInCancelZone ? Palette.ArcCancel : Palette.ArcActive;
                DrawRect(new Rect(bx, by, bw * CurrentCharge01, 18), barColor);
                // Cancel zone tick.
                DrawRect(new Rect(bx + bw * _kickBuilder.CancelThreshold, by - 2, 2, 22), Palette.HudDangerRed);
            }

            // Bottom control hint.
            DrawRect(new Rect((Screen.width - 620) * 0.5f, Screen.height - 34, 620, 24), Palette.HudPanelBg);
            GUI.Label(new Rect((Screen.width - 620) * 0.5f, Screen.height - 33, 620, 22), "Hold LMB + Drag (or A/D + Space) to Kick  •  Q/E Spin  •  RMB/Esc Cancel  •  C Recall  •  R Restart", _smallStyle);

            // Toast notification.
            if (_toastTimer > 0f && !string.IsNullOrEmpty(_lastToast))
            {
                DrawRect(new Rect((Screen.width - 320) * 0.5f, 134, 320, 34), Palette.HudPanelBg);
                GUI.Label(new Rect((Screen.width - 320) * 0.5f, 139, 320, 24), _lastToast, _headerStyle);
            }

            // Win / Lose end banner.
            if (snap.RunState == RunState.Won || snap.RunState == RunState.Lost)
            {
                float mw = 420f;
                float mh = 180f;
                float mx = (Screen.width - mw) * 0.5f;
                float my = (Screen.height - mh) * 0.5f;
                DrawRect(new Rect(mx, my, mw, mh), Palette.HudPanelBg);

                _bannerTitleStyle.normal.textColor = snap.RunState == RunState.Won ? Palette.HudSuccessGreen : Palette.HudDangerRed;
                GUI.Label(new Rect(mx, my + 20, mw, 42), snap.RunState == RunState.Won ? "LIVING ROOM CLEARED!" : "TIME UP!", _bannerTitleStyle);
                GUI.Label(new Rect(mx, my + 70, mw, 30), $"Damage: ${snap.TotalCostCents / 100f:N0}   •   Shattered: {snap.ShatteredCount}/{snap.BreakableTotalCount}", _smallStyle);
                GUI.Label(new Rect(mx, my + 94, mw, 24), $"Kicks: {snap.KicksTaken}   •   Peak Combo: x{Mathf.Max(1, snap.PeakComboMultiplier)}", _smallStyle);

                if (GUI.Button(new Rect(mx + 120, my + 128, 180, 36), "Play Again (R)", _buttonStyle))
                {
                    RestartDemo();
                }
            }
        }
    }
}
