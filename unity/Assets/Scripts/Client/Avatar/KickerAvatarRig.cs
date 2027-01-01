using System.Collections.Generic;
using BallKick.SimCore.Math;
using UnityEngine;

namespace BallKick.Game.Client.Avatar
{
    /// <summary>
    /// Thin, read-only 3rd-person kicker avatar driven strictly by finalized SimCore
    /// snapshots and client aim preview. Zero gameplay math or simulation mutations.
    /// Exposes named sockets for future closet skins, wheelie shoes, and PUFF! mounts.
    /// </summary>
    public sealed class KickerAvatarRig : MonoBehaviour
    {
        public Transform Root => transform;
        public Transform TorsoPivot { get; private set; }
        public Transform FootLeft { get; private set; }
        public Transform FootRight { get; private set; }
        public Transform MountAnchor { get; private set; }
        public Transform HeadAccessory { get; private set; }
        public Transform BackSlot { get; private set; }

        private readonly List<Material> _ownedMaterials = new List<Material>();
        private float _swingTimer;
        private float _swingDuration = 0.28f;
        private bool _aerialSwing;
        private float _currentYawDeg;
        private float _currentLeanDeg;
        private float _walkPhase;

        public void Initialize(Shader litShader)
        {
            if (TorsoPivot != null) return;

            var bodyMat = CreateMat("AvatarBody", Palette.MailboxNavy, litShader);
            var skinMat = CreateMat("AvatarSkin", new Color(0.95f, 0.80f, 0.68f), litShader);
            var shoeMat = CreateMat("AvatarShoe", Palette.KickballCoral, litShader);
            var trimMat = CreateMat("AvatarTrim", Palette.HudAccentGold, litShader);

            // Named mount & closet sockets.
            MountAnchor = CreateSocket("MountAnchor", transform, new Vector3(0f, 0.08f, 0f));

            TorsoPivot = CreateSocket("TorsoPivot", transform, new Vector3(0f, 0.55f, 0f));

            var torso = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            torso.name = "Torso";
            torso.transform.SetParent(TorsoPivot, false);
            torso.transform.localPosition = new Vector3(0f, 0.36f, 0f);
            torso.transform.localScale = new Vector3(0.42f, 0.36f, 0.28f);
            StripColliderAndColor(torso, bodyMat);

            var stripe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stripe.name = "JerseyStripe";
            stripe.transform.SetParent(TorsoPivot, false);
            stripe.transform.localPosition = new Vector3(0f, 0.42f, 0.12f);
            stripe.transform.localScale = new Vector3(0.32f, 0.09f, 0.08f);
            StripColliderAndColor(stripe, trimMat);

            BackSlot = CreateSocket("BackSlot", TorsoPivot, new Vector3(0f, 0.45f, -0.18f));

            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "Head";
            head.transform.SetParent(TorsoPivot, false);
            head.transform.localPosition = new Vector3(0f, 0.86f, 0f);
            head.transform.localScale = Vector3.one * 0.34f;
            StripColliderAndColor(head, skinMat);

            HeadAccessory = CreateSocket("HeadAccessory", head.transform, new Vector3(0f, 0.55f, 0f));

            // Legs + foot sockets.
            FootLeft = CreateSocket("FootLeft", transform, new Vector3(-0.14f, 0.52f, 0f));
            var leftLeg = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            leftLeg.name = "LeftLeg";
            leftLeg.transform.SetParent(FootLeft, false);
            leftLeg.transform.localPosition = new Vector3(0f, -0.22f, 0f);
            leftLeg.transform.localScale = new Vector3(0.14f, 0.22f, 0.14f);
            StripColliderAndColor(leftLeg, bodyMat);
            var leftShoe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leftShoe.name = "LeftShoe";
            leftShoe.transform.SetParent(FootLeft, false);
            leftShoe.transform.localPosition = new Vector3(0f, -0.46f, 0.07f);
            leftShoe.transform.localScale = new Vector3(0.15f, 0.09f, 0.24f);
            StripColliderAndColor(leftShoe, shoeMat);

            FootRight = CreateSocket("FootRight", transform, new Vector3(0.14f, 0.52f, 0f));
            var rightLeg = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            rightLeg.name = "RightLeg";
            rightLeg.transform.SetParent(FootRight, false);
            rightLeg.transform.localPosition = new Vector3(0f, -0.22f, 0f);
            rightLeg.transform.localScale = new Vector3(0.14f, 0.22f, 0.14f);
            StripColliderAndColor(rightLeg, bodyMat);
            var rightShoe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rightShoe.name = "RightShoe";
            rightShoe.transform.SetParent(FootRight, false);
            rightShoe.transform.localPosition = new Vector3(0f, -0.46f, 0.07f);
            rightShoe.transform.localScale = new Vector3(0.15f, 0.09f, 0.24f);
            StripColliderAndColor(rightShoe, shoeMat);
        }

        public void TriggerKickSwing(bool aerial = false)
        {
            _swingTimer = aerial ? 0.34f : _swingDuration;
            _aerialSwing = aerial;
        }

        /// <summary>
        /// Updates purely visual avatar pose from live player position, facing/aim direction,
        /// walk state, charge, and reduceMotion flag. Never mutates simulation state.
        /// </summary>
        public void ApplyVisualPose(
            Vector3 playerWorldPos,
            Vector3 aimDirXZ,
            bool isMoving,
            bool isSprinting,
            bool isCharging,
            float charge01,
            bool reduceMotion,
            float dt)
        {
            if (TorsoPivot == null) return;

            Vector3 flatAim = new Vector3(aimDirXZ.x, 0f, aimDirXZ.z);
            if (flatAim.sqrMagnitude < 1e-4f) flatAim = Vector3.forward;
            else flatAim.Normalize();

            transform.localPosition = new Vector3(playerWorldPos.x, playerWorldPos.y, playerWorldPos.z);

            float targetYaw = Mathf.Atan2(flatAim.x, flatAim.z) * Mathf.Rad2Deg;
            _currentYawDeg = Mathf.LerpAngle(_currentYawDeg, targetYaw, Mathf.Clamp01(dt * 12f));
            transform.localRotation = Quaternion.Euler(0f, _currentYawDeg, 0f);

            float targetLean = 0f;
            float leftLegPitch = 0f;
            float rightLegPitch = 0f;
            float wobble = 0f;
            float bobY = 0f;

            bool isAirborne = playerWorldPos.y > 0.05f;
            if (_swingTimer > 0f)
            {
                _swingTimer -= dt;
                float t = 1f - Mathf.Clamp01(_swingTimer / (_aerialSwing ? 0.34f : _swingDuration));
                float arc = Mathf.Sin(t * Mathf.PI);
                if (_aerialSwing)
                {
                    // Dynamic bicycle / flying volley kick pose.
                    rightLegPitch = Mathf.Lerp(55f, -88f, t < 0.45f ? t / 0.45f : 1f);
                    leftLegPitch = 38f * arc;
                    targetLean = -34f * arc;
                }
                else
                {
                    rightLegPitch = Mathf.Lerp(32f, -68f, t < 0.45f ? t / 0.45f : 1f) * (1f - t * 0.35f);
                    targetLean = 10f * arc;
                }
            }
            else if (isCharging)
            {
                float c = Mathf.Clamp01(charge01);
                targetLean = -14f * c;
                rightLegPitch = 42f * c;
                leftLegPitch = -8f * c;
                if (c >= 0.96f && !reduceMotion)
                {
                    wobble = Mathf.Sin(Time.unscaledTime * 22f) * 3.5f;
                }
            }
            else if (isAirborne)
            {
                // Mid-air tuck ready for combo kick!
                leftLegPitch = 28f;
                rightLegPitch = -22f;
                targetLean = -10f;
            }
            else if (isMoving)
            {
                float strideRate = isSprinting ? 13.5f : 9.2f;
                float strideDeg = isSprinting ? 38f : 26f;
                _walkPhase += dt * strideRate;
                float swing = Mathf.Sin(_walkPhase);
                leftLegPitch = swing * strideDeg;
                rightLegPitch = -swing * strideDeg;
                targetLean = isSprinting ? 10f : 5f;
                if (!reduceMotion)
                {
                    bobY = Mathf.Abs(Mathf.Cos(_walkPhase)) * (isSprinting ? 0.055f : 0.032f);
                }
            }

            _currentLeanDeg = Mathf.Lerp(_currentLeanDeg, targetLean + wobble, Mathf.Clamp01(dt * 14f));
            TorsoPivot.localPosition = new Vector3(0f, 0.55f + bobY, 0f);
            TorsoPivot.localRotation = Quaternion.Euler(_currentLeanDeg, 0f, 0f);

            float squash = (!reduceMotion && isCharging) ? (1f - charge01 * 0.06f) : 1f;
            TorsoPivot.localScale = new Vector3(1f / Mathf.Sqrt(squash), squash, 1f / Mathf.Sqrt(squash));

            FootRight.localRotation = Quaternion.Euler(rightLegPitch, 0f, 0f);
            FootLeft.localRotation = Quaternion.Euler(leftLegPitch, 0f, 0f);
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _ownedMaterials.Count; i++)
            {
                if (_ownedMaterials[i] != null) Destroy(_ownedMaterials[i]);
            }
            _ownedMaterials.Clear();
        }

        private Material CreateMat(string name, Color color, Shader shader)
        {
            Material template = Resources.Load<Material>("BallKickLit");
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
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.32f);
            _ownedMaterials.Add(mat);
            return mat;
        }

        private static Transform CreateSocket(string name, Transform parent, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static void StripColliderAndColor(GameObject go, Material mat)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.GetComponent<Renderer>().sharedMaterial = mat;
        }
    }
}
