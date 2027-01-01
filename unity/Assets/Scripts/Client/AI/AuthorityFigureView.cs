using System.Collections.Generic;
using BallKick.SimCore.AI;
using UnityEngine;
using UnityEngine.Rendering;

namespace BallKick.Game.Client.AI
{
    /// <summary>
    /// Stylized read-only Authority Figure view driven strictly by AuthorityChaseFSM snapshots.
    /// Shows ground chase ring, overhead warn badge, duct-taped cardboard shin guards,
    /// double-speed wiggle chase run, and side-lying knee-grab stagger pose with stars.
    /// </summary>
    public sealed class AuthorityFigureView : MonoBehaviour
    {
        private Transform _bodyPivot;
        private Transform _shinGuardLeft;
        private Transform _shinGuardRight;
        private Transform _starsPivot;
        private GameObject _warnBadge;
        private GameObject _chaseRing;
        private GameObject _targetHitboxRoot;
        private GameObject _kneeTargetL;
        private GameObject _kneeTargetR;
        private Material _chaseRingMat;
        private Material _targetFrameMat;
        private Material _kneeTargetMat;
        private readonly List<Material> _ownedMats = new List<Material>();
        private float _runPhase;

        public bool IsTargetBoxVisible => _targetHitboxRoot != null && _targetHitboxRoot.activeSelf;
        public Vector3 KneeWorldPosition => transform.position + new Vector3(0f, 0.42f, 0f);

        public void Initialize(Shader litShader)
        {
            if (_bodyPivot != null) return;

            var coatMat = CreateMat("AuthCoat", Palette.MailboxNavy, litShader);
            var skinMat = CreateMat("AuthSkin", new Color(0.93f, 0.78f, 0.66f), litShader);
            var cardboardMat = CreateMat("CardboardGuard", new Color(0.72f, 0.56f, 0.36f), litShader);
            var tapeMat = CreateMat("DuctTape", new Color(0.68f, 0.70f, 0.72f), litShader);
            var warnMat = CreateMat("AuthWarn", Palette.HudDangerRed, litShader);
            var starMat = CreateMat("AuthStar", Palette.HudAccentGold, litShader);
            _chaseRingMat = CreateMat("ChaseRing", new Color(Palette.HudDangerRed.r, Palette.HudDangerRed.g, Palette.HudDangerRed.b, 0.22f), litShader, transparent: true);

            _chaseRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _chaseRing.name = "ChaseRing";
            _chaseRing.transform.SetParent(transform, false);
            StripCollider(_chaseRing);
            var cr = _chaseRing.GetComponent<Renderer>();
            cr.sharedMaterial = _chaseRingMat;
            cr.shadowCastingMode = ShadowCastingMode.Off;
            _chaseRing.SetActive(false);

            _bodyPivot = new GameObject("BodyPivot").transform;
            _bodyPivot.SetParent(transform, false);

            var torso = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            torso.name = "Torso";
            torso.transform.SetParent(_bodyPivot, false);
            torso.transform.localPosition = new Vector3(0f, 0.92f, 0f);
            torso.transform.localScale = new Vector3(0.56f, 0.52f, 0.38f);
            StripCollider(torso);
            torso.GetComponent<Renderer>().sharedMaterial = coatMat;

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(_bodyPivot, false);
            head.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            head.transform.localScale = Vector3.one * 0.40f;
            StripCollider(head);
            head.GetComponent<Renderer>().sharedMaterial = skinMat;

            // Oversized duct-taped cardboard shin guards (toggled by ShinGuardTracker!).
            _shinGuardLeft = BuildShinGuard("CardboardGuardL", new Vector3(-0.16f, 0.34f, 0.16f), cardboardMat, tapeMat);
            _shinGuardRight = BuildShinGuard("CardboardGuardR", new Vector3(0.16f, 0.34f, 0.16f), cardboardMat, tapeMat);

            _warnBadge = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _warnBadge.name = "WarnBadge";
            _warnBadge.transform.SetParent(transform, false);
            _warnBadge.transform.localPosition = new Vector3(0f, 2.22f, 0f);
            _warnBadge.transform.localScale = new Vector3(0.16f, 0.38f, 0.16f);
            StripCollider(_warnBadge);
            _warnBadge.GetComponent<Renderer>().sharedMaterial = warnMat;
            _warnBadge.SetActive(false);

            _starsPivot = new GameObject("StaggerStars").transform;
            _starsPivot.SetParent(_bodyPivot, false);
            _starsPivot.localPosition = new Vector3(0f, 1.98f, 0f);
            for (int i = 0; i < 3; i++)
            {
                float a = i * Mathf.PI * 2f / 3f;
                var star = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                star.transform.SetParent(_starsPivot, false);
                star.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.38f, 0f, Mathf.Sin(a) * 0.38f);
                star.transform.localScale = Vector3.one * 0.14f;
                StripCollider(star);
                star.GetComponent<Renderer>().sharedMaterial = starMat;
            }
            _starsPivot.gameObject.SetActive(false);

            BuildTargetHitbox(litShader);
        }

        private void BuildTargetHitbox(Shader litShader)
        {
            _targetFrameMat = CreateMat("AuthTargetFrame", new Color(Palette.HudDangerRed.r, Palette.HudDangerRed.g, Palette.HudDangerRed.b, 0.24f), litShader, transparent: true);
            _kneeTargetMat = CreateMat("AuthKneeTarget", new Color(Palette.HudAccentGold.r, Palette.HudAccentGold.g, Palette.HudAccentGold.b, 0.85f), litShader, transparent: true);

            _targetHitboxRoot = new GameObject("VulnerableTargetHitbox");
            _targetHitboxRoot.transform.SetParent(transform, false);

            // Outer translucent frame matching exact knee-shot hit zone (0.85 m radius, y <= 1.35 m).
            float hw = 0.56f;
            float topY = 1.35f;
            float botY = 0.06f;
            float midY = (topY + botY) * 0.5f;
            float h = topY - botY;
            float t = 0.045f;
            BuildTargetBar("TopL", new Vector3(0f, topY, 0.28f), new Vector3(hw * 2f, t, t), _targetFrameMat);
            BuildTargetBar("BotL", new Vector3(0f, botY, 0.28f), new Vector3(hw * 2f, t, t), _targetFrameMat);
            BuildTargetBar("LeftRail", new Vector3(-hw, midY, 0.28f), new Vector3(t, h, t), _targetFrameMat);
            BuildTargetBar("RightRail", new Vector3(hw, midY, 0.28f), new Vector3(t, h, t), _targetFrameMat);
            BuildTargetBar("ZoneFill", new Vector3(0f, midY, 0.28f), new Vector3(hw * 2f, h, 0.02f), _targetFrameMat);

            // Bright pulsing bullseye blocks directly over Left & Right Knees!
            _kneeTargetL = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _kneeTargetL.name = "KneeTargetL";
            _kneeTargetL.transform.SetParent(_targetHitboxRoot.transform, false);
            _kneeTargetL.transform.localPosition = new Vector3(-0.18f, 0.38f, 0.30f);
            _kneeTargetL.transform.localScale = new Vector3(0.24f, 0.24f, 0.12f);
            _kneeTargetL.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            StripCollider(_kneeTargetL);
            var klr = _kneeTargetL.GetComponent<Renderer>();
            klr.sharedMaterial = _kneeTargetMat;
            klr.shadowCastingMode = ShadowCastingMode.Off;

            _kneeTargetR = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _kneeTargetR.name = "KneeTargetR";
            _kneeTargetR.transform.SetParent(_targetHitboxRoot.transform, false);
            _kneeTargetR.transform.localPosition = new Vector3(0.18f, 0.38f, 0.30f);
            _kneeTargetR.transform.localScale = new Vector3(0.24f, 0.24f, 0.12f);
            _kneeTargetR.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
            StripCollider(_kneeTargetR);
            var krr = _kneeTargetR.GetComponent<Renderer>();
            krr.sharedMaterial = _kneeTargetMat;
            krr.shadowCastingMode = ShadowCastingMode.Off;

            _targetHitboxRoot.SetActive(false);
        }

        private void BuildTargetBar(string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = name;
            bar.transform.SetParent(_targetHitboxRoot.transform, false);
            bar.transform.localPosition = pos;
            bar.transform.localScale = scale;
            StripCollider(bar);
            var r = bar.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
        }

        private Transform BuildShinGuard(string name, Vector3 pos, Material cardboard, Material tape)
        {
            var g = new GameObject(name).transform;
            g.SetParent(_bodyPivot, false);
            g.localPosition = pos;
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.transform.SetParent(g, false);
            plate.transform.localScale = new Vector3(0.24f, 0.36f, 0.10f);
            StripCollider(plate);
            plate.GetComponent<Renderer>().sharedMaterial = cardboard;
            var strap = GameObject.CreatePrimitive(PrimitiveType.Cube);
            strap.transform.SetParent(g, false);
            strap.transform.localScale = new Vector3(0.27f, 0.08f, 0.13f);
            StripCollider(strap);
            strap.GetComponent<Renderer>().sharedMaterial = tape;
            g.gameObject.SetActive(false);
            return g;
        }

        public void ApplySnapshot(AuthorityChaseFSM fsm, Vector3 playerPos, bool reduceMotion, float dt)
        {
            if (fsm == null || _bodyPivot == null) return;

            Vector3 pos = new Vector3(fsm.Position.X, 0f, fsm.Position.Z);
            transform.localPosition = pos;

            Vector3 toPlayer = playerPos - pos;
            toPlayer.y = 0f;
            if (toPlayer.sqrMagnitude > 0.01f && fsm.State != AuthorityState.KneeGrabStagger)
            {
                float yaw = Mathf.Atan2(toPlayer.x, toPlayer.z) * Mathf.Rad2Deg;
                transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }

            var guard = fsm.ShinGuards.GetLevel(fsm.ActiveWindowId, fsm.Profile.AuthorityId);
            _shinGuardLeft.gameObject.SetActive(guard >= ShinGuardLevel.CardboardOne);
            _shinGuardRight.gameObject.SetActive(guard >= ShinGuardLevel.DoubleCardboard);

            bool showWarn = fsm.State == AuthorityState.Warn;
            bool showChase = fsm.State == AuthorityState.Chase;
            bool showStagger = fsm.State == AuthorityState.KneeGrabStagger;

            _warnBadge.SetActive(showWarn || showChase);
            if (showWarn || showChase)
            {
                float bounce = reduceMotion ? 0f : Mathf.Abs(Mathf.Sin(Time.unscaledTime * (showChase ? 14f : 7f))) * 0.22f;
                _warnBadge.transform.localPosition = new Vector3(0f, 2.18f + bounce, 0f);
            }

            _chaseRing.SetActive(showWarn || showChase);
            if (_targetHitboxRoot != null)
            {
                _targetHitboxRoot.SetActive(showWarn || showChase);
                if (_targetHitboxRoot.activeSelf)
                {
                    float pulse = reduceMotion ? 1.0f : (0.90f + Mathf.Abs(Mathf.Sin(Time.unscaledTime * 7.5f)) * 0.26f);
                    float boxScale = 0.24f * pulse;
                    if (_kneeTargetL != null) _kneeTargetL.transform.localScale = new Vector3(boxScale, boxScale, 0.12f);
                    if (_kneeTargetR != null) _kneeTargetR.transform.localScale = new Vector3(boxScale, boxScale, 0.12f);
                    Color fc = showChase
                        ? new Color(Palette.HudDangerRed.r, Palette.HudDangerRed.g, Palette.HudDangerRed.b, 0.22f + (reduceMotion ? 0f : Mathf.Abs(Mathf.Sin(Time.unscaledTime * 6f)) * 0.14f))
                        : new Color(Palette.HudAccentGold.r, Palette.HudAccentGold.g, Palette.HudAccentGold.b, 0.20f);
                    if (_targetFrameMat != null)
                    {
                        if (_targetFrameMat.HasProperty("_BaseColor")) _targetFrameMat.SetColor("_BaseColor", fc);
                        if (_targetFrameMat.HasProperty("_Color")) _targetFrameMat.SetColor("_Color", fc);
                    }
                    Color kc = new Color(Palette.HudAccentGold.r, Palette.HudAccentGold.g, Palette.HudAccentGold.b, 0.72f + (reduceMotion ? 0f : Mathf.Abs(Mathf.Sin(Time.unscaledTime * 10f)) * 0.28f));
                    if (_kneeTargetMat != null)
                    {
                        if (_kneeTargetMat.HasProperty("_BaseColor")) _kneeTargetMat.SetColor("_BaseColor", kc);
                        if (_kneeTargetMat.HasProperty("_Color")) _kneeTargetMat.SetColor("_Color", kc);
                    }
                }
            }
            if (_chaseRing.activeSelf)
            {
                float d = fsm.Profile.SkillCheckRangeM * 2f;
                _chaseRing.transform.localPosition = new Vector3(0f, 0.03f, 0f);
                _chaseRing.transform.localScale = new Vector3(d, 0.01f, d);
                Color rc = showChase
                    ? new Color(Palette.HudDangerRed.r, Palette.HudDangerRed.g, Palette.HudDangerRed.b, 0.25f)
                    : new Color(Palette.HudAccentGold.r, Palette.HudAccentGold.g, Palette.HudAccentGold.b, 0.18f);
                if (_chaseRingMat.HasProperty("_BaseColor")) _chaseRingMat.SetColor("_BaseColor", rc);
                if (_chaseRingMat.HasProperty("_Color")) _chaseRingMat.SetColor("_Color", rc);
            }

            _starsPivot.gameObject.SetActive(showStagger);
            if (showStagger)
            {
                float rock = reduceMotion ? 0f : Mathf.Sin(Time.unscaledTime * 8f) * 14f;
                _bodyPivot.localPosition = new Vector3(0f, 0.42f, 0f);
                _bodyPivot.localRotation = Quaternion.Euler(0f, 0f, 76f + rock);
                if (!reduceMotion) _starsPivot.Rotate(0f, dt * 180f, 0f, Space.Self);
            }
            else if (showChase)
            {
                _runPhase += dt * 15f;
                float wiggle = reduceMotion ? 0f : Mathf.Sin(_runPhase) * 9f;
                _bodyPivot.localPosition = new Vector3(0f, reduceMotion ? 0f : Mathf.Abs(Mathf.Cos(_runPhase)) * 0.06f, 0f);
                _bodyPivot.localRotation = Quaternion.Euler(12f, wiggle, 0f);
            }
            else
            {
                _bodyPivot.localPosition = Vector3.zero;
                _bodyPivot.localRotation = Quaternion.identity;
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _ownedMats.Count; i++)
            {
                if (_ownedMats[i] != null) Destroy(_ownedMats[i]);
            }
            _ownedMats.Clear();
        }

        private Material CreateMat(string name, Color color, Shader shader, bool transparent = false)
        {
            Material template = transparent ? Resources.Load<Material>("BallKickLitTransparent") : Resources.Load<Material>("BallKickLit");
            Shader resolved = shader ?? template?.shader
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Legacy Shaders/Diffuse")
                ?? Shader.Find("Sprites/Default");
            var mat = template != null
                ? new Material(template) { name = name }
                : new Material(resolved) { name = name };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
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
            _ownedMats.Add(mat);
            return mat;
        }

        private static void StripCollider(GameObject go)
        {
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
        }
    }
}
