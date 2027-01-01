using System.Collections.Generic;
using BallKick.SimCore.Math;
using BallKick.SimCore.Simulation;
using BallKick.SimCore.Trials;

namespace BallKick.SimCore.Levels
{
    public sealed class RoomDefinition
    {
        public string RoomId { get; }
        public string DisplayName { get; }
        public string Theme { get; }
        public int Seed { get; }
        public RoomBounds Bounds { get; }
        public SimVec3 TeePosition { get; }
        public float RoundDurationSeconds { get; }
        public TrialParConfig Par { get; }
        public IReadOnlyList<PropDefinition> Props { get; }

        public RoomDefinition(
            string roomId,
            string displayName,
            string theme,
            int seed,
            RoomBounds bounds,
            SimVec3 teePosition,
            float roundDurationSeconds,
            TrialParConfig par,
            IReadOnlyList<PropDefinition> props)
        {
            RoomId = roomId;
            DisplayName = displayName;
            Theme = theme;
            Seed = seed;
            Bounds = bounds;
            TeePosition = teePosition;
            RoundDurationSeconds = roundDurationSeconds;
            Par = par;
            Props = props;
        }
    }

    /// <summary>
    /// First 3 greybox vertical-slice arenas seeded from data/prop_catalog.json IDs.
    /// Each room provides at least 2 intentional bank-shot chain lines.
    /// </summary>
    public static class RoomCatalog
    {
        public static IReadOnlyList<RoomDefinition> GetVerticalSliceRooms() => new[]
        {
            CreateLivingRoom(),
            CreateBackyardFence(),
            CreateSuburbanGarage(),
        };

        public static RoomDefinition CreateLivingRoom() => new RoomDefinition(
            roomId: "living_room_01",
            displayName: "1: Living Room",
            theme: "living_room",
            seed: 104729,
            bounds: new RoomBounds(new SimVec3(-3.8f, 0f, -1.2f), new SimVec3(3.8f, 3.6f, 7.2f), "wood", "drywall"),
            teePosition: new SimVec3(0f, 0.18f, 0.2f),
            roundDurationSeconds: 45f,
            par: new TrialParConfig(goldTimeSeconds: 15f, silverTimeSeconds: 26f, bronzeTimeSeconds: 40f, goldDamageUsd: 1900, silverDamageUsd: 1200, bronzeDamageUsd: 650),
            props: new[]
            {
                // Bank wall sofa directs angled kicks across into lamp/table/vase line.
                new PropDefinition("lr_sofa_cushion_wall", "Sectional Sofa Bounce Back", "fabric", new SimVec3(-2.65f, 0.55f, 2.75f), new SimVec3(0.45f, 0.55f, 1.35f), 120000, isBreakable: false),
                new PropDefinition("lr_coffee_table_glass", "Tempered Glass Coffee Table", "glass", new SimVec3(0.0f, 0.61f, 3.1f), new SimVec3(0.85f, 0.05f, 0.52f), 24000, isBreakable: true),
                new PropDefinition("lr_lamp_ceramic", "Ceramic Floor Lamp", "ceramic", new SimVec3(1.85f, 0.85f, 3.65f), new SimVec3(0.32f, 0.85f, 0.32f), 8500, isBreakable: true),
                new PropDefinition("lr_vase_heirloom", "Grandma's Heirloom Vase", "porcelain", new SimVec3(-1.35f, 1.05f, 5.45f), new SimVec3(0.28f, 0.45f, 0.28f), 35000, isBreakable: true),
                new PropDefinition("lr_tv_flatscreen", "Living Room Flat-Screen TV", "electronics", new SimVec3(0.1f, 1.2f, 6.2f), new SimVec3(1.05f, 0.58f, 0.18f), 69900, isBreakable: true),
                new PropDefinition("lr_snow_globe", "Souvenir Snow Globe", "glass", new SimVec3(1.65f, 0.9f, 5.6f), new SimVec3(0.24f, 0.24f, 0.24f), 2900, isBreakable: true),
            });

        public static RoomDefinition CreateBackyardFence() => new RoomDefinition(
            roomId: "backyard_01",
            displayName: "2: Backyard Fence",
            theme: "backyard",
            seed: 221953,
            bounds: new RoomBounds(new SimVec3(-4.2f, 0f, -1.2f), new SimVec3(4.2f, 4.2f, 7.8f), "turf", "wood"),
            teePosition: new SimVec3(0f, 0.18f, 0.2f),
            roundDurationSeconds: 45f,
            par: new TrialParConfig(goldTimeSeconds: 16f, silverTimeSeconds: 28f, bronzeTimeSeconds: 42f, goldDamageUsd: 1100, silverDamageUsd: 650, bronzeDamageUsd: 300),
            props: new[]
            {
                // Kettle grill acts as a lively metallic rebound bank into greenhouse glass.
                new PropDefinition("by_patio_grill", "Charcoal Kettle Grill", "metal", new SimVec3(2.2f, 0.6f, 3.8f), new SimVec3(0.55f, 0.6f, 0.55f), 29900, isBreakable: false),
                new PropDefinition("by_flamingo_plastic", "Pink Lawn Flamingo", "plastic", new SimVec3(-1.1f, 0.48f, 3.1f), new SimVec3(0.26f, 0.48f, 0.26f), 1800, isBreakable: true),
                new PropDefinition("by_lawn_gnome", "Judgmental Lawn Gnome", "ceramic", new SimVec3(0.75f, 0.42f, 3.35f), new SimVec3(0.26f, 0.42f, 0.26f), 2400, isBreakable: true),
                new PropDefinition("by_ceramic_planter", "Terracotta Planter", "ceramic", new SimVec3(-2.1f, 0.45f, 4.9f), new SimVec3(0.42f, 0.45f, 0.42f), 6400, isBreakable: true),
                new PropDefinition("by_greenhouse_pane", "Greenhouse Window Pane", "glass", new SimVec3(-0.1f, 1.35f, 6.45f), new SimVec3(1.25f, 0.85f, 0.12f), 18000, isBreakable: true),
                new PropDefinition("by_birdbath", "Stone Birdbath", "ceramic", new SimVec3(2.15f, 0.62f, 5.95f), new SimVec3(0.48f, 0.62f, 0.48f), 14000, isBreakable: true),
                new PropDefinition("by_mailbox", "Curbside Tin Mailbox", "metal", new SimVec3(-2.8f, 0.92f, 3.2f), new SimVec3(0.3f, 0.48f, 0.45f), 9500, isBreakable: true, breakSpeedMps: 5.2f),
            });

        public static RoomDefinition CreateSuburbanGarage() => new RoomDefinition(
            roomId: "garage_01",
            displayName: "3: Suburban Garage",
            theme: "garage",
            seed: 339101,
            bounds: new RoomBounds(new SimVec3(-3.9f, 0f, -1.2f), new SimVec3(3.9f, 3.5f, 7.0f), "asphalt", "brick"),
            teePosition: new SimVec3(0f, 0.18f, 0.2f),
            roundDurationSeconds: 45f,
            par: new TrialParConfig(goldTimeSeconds: 17f, silverTimeSeconds: 29f, bronzeTimeSeconds: 42f, goldDamageUsd: 2100, silverDamageUsd: 1300, bronzeDamageUsd: 700),
            props: new[]
            {
                new PropDefinition("gr_paint_can_stack", "Stacked Paint Cans", "metal", new SimVec3(-1.3f, 0.48f, 3.4f), new SimVec3(0.38f, 0.48f, 0.38f), 9600, isBreakable: true, breakSpeedMps: 3.8f),
                new PropDefinition("gr_traffic_cone", "Borrowed Traffic Cone", "plastic", new SimVec3(0.35f, 0.42f, 2.85f), new SimVec3(0.28f, 0.42f, 0.28f), 3200, isBreakable: true),
                new PropDefinition("gr_toolbox_red", "Cantilever Red Toolbox", "metal", new SimVec3(2.05f, 0.45f, 3.95f), new SimVec3(0.45f, 0.45f, 0.32f), 15500, isBreakable: true, breakSpeedMps: 5.9f),
                new PropDefinition("gr_mason_jar_bolts", "Mason Jar of Loose Bolts", "glass", new SimVec3(-2.15f, 0.95f, 5.15f), new SimVec3(0.28f, 0.32f, 0.28f), 2800, isBreakable: true),
                new PropDefinition("gr_windshield_spare", "Leaning Spare Windshield", "glass", new SimVec3(0.0f, 0.95f, 5.85f), new SimVec3(1.1f, 0.65f, 0.16f), 48000, isBreakable: true),
                new PropDefinition("gr_window_bank", "Garage Clerestory Window", "glass", new SimVec3(0.0f, 2.25f, 6.4f), new SimVec3(1.65f, 0.42f, 0.12f), 26000, isBreakable: true),
                new PropDefinition("gr_boombox", "Dusty Garage Boombox", "electronics", new SimVec3(2.0f, 0.95f, 5.65f), new SimVec3(0.46f, 0.28f, 0.26f), 13500, isBreakable: true),
            });
    }
}
