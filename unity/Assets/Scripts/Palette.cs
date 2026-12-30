using UnityEngine;

namespace BallKick.Game
{
    /// <summary>
    /// Single source of truth for Ball-Kick's sunlit Suburban Living Room art bible.
    /// Every material, light, particle, and HUD color reads from here.
    /// </summary>
    public static class Palette
    {
        public static readonly Color FloorOak         = Hex("#8A6F4D");
        public static readonly Color RugWarmOat       = Hex("#CBB89D");
        public static readonly Color WallPlaster      = Hex("#E8D9BE");
        public static readonly Color CeilingCream     = Hex("#F2E8D5");
        public static readonly Color TrimWalnut       = Hex("#4A3728");
        public static readonly Color SofaSage         = Hex("#5E7B5A");
        public static readonly Color SofaSageLight    = Hex("#73936E");
        public static readonly Color KickballCoral    = Hex("#E84A3C");
        public static readonly Color KickballStripe   = Hex("#F7E6CE");
        public static readonly Color LampAmber        = Hex("#F2B134");
        public static readonly Color LampBrass        = Hex("#B89146");
        public static readonly Color GlassTint        = Hex("#7AD3E6", 0.52f);
        public static readonly Color VaseTerracotta   = Hex("#D97A5C");
        public static readonly Color TvBodySlate      = Hex("#262B35");
        public static readonly Color TvScreenGlow     = Hex("#38BDF8");
        public static readonly Color WindowSun        = Hex("#FFF4DA");
        public static readonly Color SunKeyLight      = Hex("#FFF0D4");
        public static readonly Color SkyBounce        = Hex("#8FA8C2");
        public static readonly Color ShadowDeep       = Hex("#231E1B");
        public static readonly Color ArcActive        = Hex("#F7E04B");
        public static readonly Color ArcCancel        = Hex("#8E8377");
        public static readonly Color HudPanelBg       = Hex("#1F1B18", 0.78f);
        public static readonly Color HudTextLight     = Hex("#F9F3E7");
        public static readonly Color HudAccentGold    = Hex("#F2B134");
        public static readonly Color HudSuccessGreen  = Hex("#4ADE80");
        public static readonly Color HudDangerRed     = Hex("#F87171");

        private static Color Hex(string hex, float alpha = 1f)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c))
            {
                c.a = alpha;
                return c;
            }
            return new Color(1f, 0f, 1f, alpha);
        }
    }
}
