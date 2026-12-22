using System.Collections.Generic;
using System.IO;
using ParfenovGames.WaterCaustics.Demo;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ParfenovGames.WaterCaustics.Editor
{
    /// <summary>
    /// Builds the demo scenes from code: geometry is procedural, textures are the package's own (Demo/Textures).
    /// Each scene is saved to Demo/Scenes, materials and post-processing profiles to Demo/Materials and Demo/Settings.
    /// </summary>
    static class WaterCausticsDemoScenes
    {
        const string k_Menu = "Tools/Water Caustics/Demo Scenes/";
        const string k_Log = "Water Caustics: ";
        const int k_WaterLayer = 4;

        static string s_Root;
        static Shader s_Lit;

        // ================================================================ Villa Pool

        [MenuItem(k_Menu + "Build Villa Pool (Day)", false, 40)]
        static void BuildVillaPool()
        {
            if (!Begin("Villa Pool"))
                return;

            // Sun from the south-west: its reflection off the pool climbs the villa wall and the terrace roof.
            var sun = Sun(new Vector3(48f, -30f, 0f), new Color(1f, 0.95f, 0.86f), 2.2f);
            Sky(new Color(0.42f, 0.62f, 0.9f), 1.1f);

            var deck = Mat("Travertine", "travertine", Color.white, 0.25f, 2.4f);
            var tiles = Mat("Pool Mosaic", "pool_mosaic", Color.white, 0.75f, 0.8f);
            var plaster = Mat("Plaster", "plaster", Color.white, 0.1f, 3f);
            var wood = Mat("Teak", "wood", new Color(0.9f, 0.8f, 0.7f), 0.35f, 1.2f);
            var glass = Mat("Dark Glass", null, new Color(0.02f, 0.03f, 0.035f), 0.95f, 1f);
            var white = Mat("White Fabric", null, new Color(0.85f, 0.84f, 0.8f), 0.15f, 1f);
            var canvas = Mat("Umbrella Canvas", null, new Color(0.85f, 0.42f, 0.18f), 0.15f, 1f);
            var leaves = Mat("Leaves", null, new Color(0.12f, 0.28f, 0.08f), 0.2f, 1f);
            var metal = Mat("Dark Metal", null, new Color(0.08f, 0.08f, 0.08f), 0.6f, 1f);

            var root = new GameObject("Villa Pool").transform;

            // Pool: inside x [-5, 5], z [-2.5, 2.5], 1.6 m deep; water at -0.12. Deck top at y = 0.
            const float waterY = -0.12f;
            Box(root, "Pool Bottom", new Vector3(0f, -1.7f, 0f), new Vector3(10.4f, 0.2f, 5.4f), tiles);
            Box(root, "Pool Wall N", new Vector3(0f, -0.8f, 2.6f), new Vector3(10.4f, 1.6f, 0.2f), tiles);
            Box(root, "Pool Wall S", new Vector3(0f, -0.8f, -2.6f), new Vector3(10.4f, 1.6f, 0.2f), tiles);
            Box(root, "Pool Wall W", new Vector3(-5.1f, -0.8f, 0f), new Vector3(0.2f, 1.6f, 5.0f), tiles);
            Box(root, "Pool Wall E", new Vector3(5.1f, -0.8f, 0f), new Vector3(0.2f, 1.6f, 5.0f), tiles);
            for (int k = 0; k < 3; k++)
            {
                float width = 0.5f * (k + 1);
                float height = 1.2f - 0.4f * k;
                Box(root, $"Pool Step {k + 1}", new Vector3(5f - width * 0.5f, -1.6f + height * 0.5f, -1.6f), new Vector3(width, height, 1.6f), tiles);
            }

            // Deck around the pool and a stone coping on the rim.
            Box(root, "Deck S", new Vector3(0f, -0.1f, -7.35f), new Vector3(30f, 0.2f, 9.3f), deck);
            Box(root, "Deck N", new Vector3(0f, -0.1f, 3.85f), new Vector3(30f, 0.2f, 2.3f), deck);
            Box(root, "Deck W", new Vector3(-10.1f, -0.1f, 0f), new Vector3(9.8f, 0.2f, 5.4f), deck);
            Box(root, "Deck E", new Vector3(10.1f, -0.1f, 0f), new Vector3(9.8f, 0.2f, 5.4f), deck);
            Box(root, "Coping N", new Vector3(0f, 0.03f, 2.85f), new Vector3(11.2f, 0.06f, 0.5f), deck);
            Box(root, "Coping S", new Vector3(0f, 0.03f, -2.85f), new Vector3(11.2f, 0.06f, 0.5f), deck);
            Box(root, "Coping W", new Vector3(-5.35f, 0.03f, 0f), new Vector3(0.5f, 0.06f, 5.2f), deck);
            Box(root, "Coping E", new Vector3(5.35f, 0.03f, 0f), new Vector3(0.5f, 0.06f, 5.2f), deck);

            // Villa: wall with a glass door, terrace roof (its underside catches the reflected caustics), columns.
            Box(root, "Villa Wall L", new Vector3(-8.5f, 3f, 5.2f), new Vector3(11f, 6f, 0.4f), plaster);
            Box(root, "Villa Wall R", new Vector3(8.5f, 3f, 5.2f), new Vector3(11f, 6f, 0.4f), plaster);
            Box(root, "Villa Wall Top", new Vector3(0f, 4.3f, 5.2f), new Vector3(6f, 3.4f, 0.4f), plaster);
            Box(root, "Glass Door", new Vector3(0f, 1.3f, 5.3f), new Vector3(6f, 2.6f, 0.1f), glass);
            Box(root, "Door Frame", new Vector3(0f, 1.3f, 5.25f), new Vector3(0.08f, 2.6f, 0.12f), metal);
            Box(root, "Villa Back", new Vector3(0f, 3f, 9f), new Vector3(28f, 6f, 7f), plaster);
            Box(root, "Terrace Roof", new Vector3(0f, 3.5f, 4.05f), new Vector3(16f, 0.25f, 2.7f), plaster);
            foreach (float x in new[] { -7.6f, -3.4f, 3.4f, 7.6f })
                Cylinder(root, "Column", new Vector3(x, 1.7f, 3.0f), 0.32f, 3.4f, plaster);

            // Pergola over the east end: its beams throw stripes of shadow on the water, which cut the caustics.
            for (int i = 0; i < 7; i++)
                Box(root, "Pergola Beam", new Vector3(1.6f + i * 0.6f, 3.1f, -0.5f), new Vector3(0.12f, 0.22f, 6.2f), wood);
            Box(root, "Pergola Rail S", new Vector3(3.4f, 3.3f, -3.5f), new Vector3(4.4f, 0.2f, 0.2f), wood);
            foreach (var p in new[] { new Vector3(1.3f, 1.6f, -3.5f), new Vector3(5.6f, 1.6f, -3.5f) })
                Box(root, "Pergola Post", p, new Vector3(0.2f, 3.2f, 0.2f), wood);

            // Diving board over the west end: reflected light plays on its underside.
            Box(root, "Diving Board", new Vector3(-4.6f, 0.55f, 0f), new Vector3(2.6f, 0.08f, 0.6f), white);
            Box(root, "Diving Board Stand", new Vector3(-6.1f, 0.27f, 0f), new Vector3(0.6f, 0.55f, 0.7f), deck);

            // Loungers, umbrella and planters on the south deck.
            for (int i = 0; i < 3; i++)
                Lounger(root, new Vector3(-3.5f + i * 2.4f, 0f, -5.2f), white, wood);
            Cylinder(root, "Umbrella Pole", new Vector3(4.6f, 1.25f, -5.4f), 0.05f, 2.5f, wood);
            Cylinder(root, "Umbrella", new Vector3(4.6f, 2.5f, -5.4f), 1.6f, 0.08f, canvas);
            foreach (float x in new[] { -11f, 11f })
            {
                Box(root, "Planter", new Vector3(x, 0.4f, 3.6f), new Vector3(1.2f, 0.8f, 1.2f), deck);
                Sphere(root, "Shrub", new Vector3(x, 1.25f, 3.6f), new Vector3(1.5f, 1.2f, 1.5f), leaves);
            }

            var water = Water(root, "Pool Water", new Vector3(0f, waterY, 0f), new Vector2(10f, 5f),
                new Color(0.28f, 0.68f, 0.72f), new Color(0.03f, 0.24f, 0.34f), 0.35f);
            Probe(root, new Vector3(0f, 1.5f, -2f), new Vector3(30f, 8f, 24f), new Vector3(0f, 2.5f, 0f));

            Generator(root, 0.55f, 0.035f);
            var under = CausticsVolume(root, "Caustics Underwater", WaterCausticsSetup.Preset.PoolDay, sun, water,
                new Vector3(0f, waterY - 0.85f, 0f), new Vector3(10.2f, 1.7f, 5.2f));
            under.intensity = 1.8f;
            var refl = CausticsVolume(root, "Caustics Reflection", WaterCausticsSetup.Preset.OutdoorReflection, sun, water,
                new Vector3(0f, waterY + 3.2f, 0.5f), new Vector3(20f, 6.4f, 12f));
            refl.intensity = 2.2f;
            refl.edgeFade = 0.04f;
            water.GetComponent<WaterCausticsSurface>().volume = under;

            var camera = MakeCamera(new Vector3(0f, 0.3f, 0f), 60f, new Color(0.5f, 0.7f, 0.9f));
            var orbit = camera.gameObject.AddComponent<DemoCamera>();
            orbit.target = new Vector3(0f, 0.6f, 1f);
            orbit.radius = 13f;
            orbit.height = 4f;
            orbit.startAngle = 205f;
            orbit.orbitArc = 60f;
            orbit.orbitSpeed = 3f;

            Post("Villa Pool Post", exposure: 0f, saturation: 8f, bloomThreshold: 1.1f, bloomIntensity: 0.35f, vignette: 0.2f);
            End("Villa Pool", camera);
        }

        static void Lounger(Transform parent, Vector3 position, Material cushion, Material frame)
        {
            var t = new GameObject("Lounger").transform;
            t.SetParent(parent, false);
            t.localPosition = position;
            Box(t, "Frame", new Vector3(0f, 0.2f, 0f), new Vector3(0.75f, 0.12f, 2f), frame);
            Box(t, "Cushion", new Vector3(0f, 0.3f, 0.2f), new Vector3(0.7f, 0.08f, 1.5f), cushion);
            var back = Box(t, "Back", new Vector3(0f, 0.55f, -0.75f), new Vector3(0.7f, 0.08f, 0.7f), cushion);
            back.transform.localRotation = Quaternion.Euler(-40f, 0f, 0f);
            foreach (var p in new[] { new Vector3(-0.3f, 0.08f, 0.85f), new Vector3(0.3f, 0.08f, 0.85f), new Vector3(-0.3f, 0.08f, -0.85f), new Vector3(0.3f, 0.08f, -0.85f) })
                Box(t, "Leg", p, new Vector3(0.06f, 0.16f, 0.06f), frame);
        }

        // ================================================================ Sunken Ruins (underwater)

        [MenuItem(k_Menu + "Build Sunken Ruins (Underwater)", false, 41)]
        static void BuildSunkenRuins()
        {
            if (!Begin("Sunken Ruins"))
                return;

            var fogColor = new Color(0.04f, 0.22f, 0.28f);
            var sun = Sun(new Vector3(72f, 25f, 0f), new Color(0.85f, 0.97f, 1f), 1.8f);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.12f, 0.35f, 0.42f);
            RenderSettings.ambientEquatorColor = new Color(0.06f, 0.2f, 0.25f);
            RenderSettings.ambientGroundColor = new Color(0.03f, 0.08f, 0.09f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = fogColor;
            RenderSettings.fogDensity = 0.045f;

            var sand = Mat("Sand", "sand", Color.white, 0.15f, 3f);
            var rock = Mat("Rock", "rock", Color.white, 0.2f, 2.5f);
            var stone = Mat("Ruin Stone", "travertine", new Color(0.85f, 0.85f, 0.8f), 0.15f, 2f);
            var wood = Mat("Old Wood", "wood", new Color(0.55f, 0.55f, 0.5f), 0.2f, 1.5f);
            var hull = Mat("Boat Hull", null, new Color(0.75f, 0.73f, 0.68f), 0.4f, 1f);
            var jelly = TransparentMat("Jellyfish", new Color(0.65f, 0.75f, 1f, 0.3f));

            var root = new GameObject("Sunken Ruins").transform;
            var waterLevel = new GameObject("Water Level").transform;
            waterLevel.SetParent(root, false);

            // Seabed: dunes around y = -12.
            MeshObject(root, "Seabed", GridMesh(110f, 120, SeabedY), sand);

            // Ruins: a colonnade, an arch, a fallen column and a platform.
            Box(root, "Platform", new Vector3(0f, -12.6f, 2f), new Vector3(9f, 3f, 6f), stone);
            Box(root, "Platform Step", new Vector3(0f, -12.5f, -1.6f), new Vector3(9f, 1.6f, 1.6f), stone);
            float[] heights = { 5.5f, 5.5f, 3.1f, 5.5f, 1.6f };
            for (int i = 0; i < heights.Length; i++)
            {
                float x = -3.6f + i * 1.8f;
                Cylinder(root, "Column", new Vector3(x, -11.1f + heights[i] * 0.5f, 4f), 0.38f, heights[i], stone);
            }
            Box(root, "Architrave", new Vector3(-2.7f, -5.35f, 4f), new Vector3(2.8f, 0.6f, 1f), stone);
            Cylinder(root, "Arch Post L", new Vector3(-9f, -9.5f, -4f), 0.45f, 7f, stone);
            Cylinder(root, "Arch Post R", new Vector3(-5.6f, -9.5f, -4f), 0.45f, 7f, stone);
            Box(root, "Arch Lintel", new Vector3(-7.3f, -5.7f, -4f), new Vector3(4.4f, 0.8f, 1.1f), stone);
            var fallen = Cylinder(root, "Fallen Column", new Vector3(5.5f, SeabedY(5.5f, -3f) + 0.2f, -3f), 0.4f, 5f, stone);
            fallen.transform.localRotation = Quaternion.Euler(0f, 35f, 88f);

            // Rocks.
            var random = new System.Random(3);
            for (int i = 0; i < 16; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float distance = 7f + (float)random.NextDouble() * 18f;
                float size = 0.6f + (float)random.NextDouble() * 2.2f;
                var p = new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
                p.y = SeabedY(p.x, p.z) + size * 0.15f;
                var r = MeshObject(root, "Rock", RockMesh(size, i), rock);
                r.transform.localPosition = p;
                r.transform.localRotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
            }

            // A small wreck resting on the sand.
            var wreck = new GameObject("Wreck").transform;
            wreck.SetParent(root, false);
            wreck.SetLocalPositionAndRotation(new Vector3(8f, SeabedY(8f, 6f) + 0.35f, 6f), Quaternion.Euler(-6f, -40f, 18f));
            Box(wreck, "Keel", new Vector3(0f, -0.3f, 0f), new Vector3(0.4f, 0.3f, 5f), wood);
            Box(wreck, "Side L", new Vector3(-0.9f, 0.25f, 0f), new Vector3(0.12f, 1f, 4.6f), wood);
            Box(wreck, "Side R", new Vector3(0.9f, 0.25f, 0f), new Vector3(0.12f, 1f, 4.6f), wood);
            Box(wreck, "Floor", new Vector3(0f, -0.15f, 0f), new Vector3(1.8f, 0.1f, 4.6f), wood);
            for (int i = 0; i < 3; i++)
                Box(wreck, "Thwart", new Vector3(0f, 0.45f, -1.4f + i * 1.4f), new Vector3(1.8f, 0.08f, 0.3f), wood);

            // Boat on the surface: its shadow on the water switches the caustics off as it passes.
            var boat = new GameObject("Boat (Surface)").transform;
            boat.SetParent(root, false);
            boat.SetLocalPositionAndRotation(new Vector3(-22f, 0.1f, 2f), Quaternion.Euler(0f, 90f, 0f));
            Box(boat, "Hull", new Vector3(0f, 0f, 0f), new Vector3(2f, 0.6f, 6f), hull);
            Box(boat, "Cabin", new Vector3(0f, 0.7f, -0.5f), new Vector3(1.4f, 0.8f, 2f), hull);
            var mover = boat.gameObject.AddComponent<DemoMover>();
            mover.travel = new Vector3(44f, 0f, 0f);
            mover.travelTime = 35f;
            mover.faceTravel = false;
            mover.bobHeight = 0.08f;

            // Jellyfish: transparent material lit by the caustics through WaterCaustics.hlsl.
            for (int i = 0; i < 6; i++)
            {
                var p = new Vector3(-4f + (float)random.NextDouble() * 9f, -8.5f + (float)random.NextDouble() * 4f, -6f + (float)random.NextDouble() * 6f);
                var j = Sphere(root, "Jellyfish", p, new Vector3(0.7f, 0.5f, 0.7f) * (0.7f + (float)random.NextDouble() * 0.6f), jelly);
                j.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                var m = j.AddComponent<DemoMover>();
                m.travel = new Vector3(0f, 1.5f + (float)random.NextDouble(), 0f);
                m.travelTime = 12f + (float)random.NextDouble() * 8f;
                m.faceTravel = false;
                m.bobHeight = 0.1f;
                m.rollDegrees = 6f;
                m.pulse = 0.08f;
                m.pulseSpeed = 1.5f;
            }

            Generator(root, 0.4f, 0.03f);
            var volume = CausticsVolume(root, "Caustics Underwater", WaterCausticsSetup.Preset.OceanUnderwater, sun, null,
                new Vector3(0f, -9f, 0f), new Vector3(110f, 18f, 110f));
            volume.waterSurface = waterLevel;
            volume.patternOrigin = waterLevel;
            volume.intensity = 2.2f;
            volume.tileSize = 5f;
            volume.focusDistance = 10f;
            volume.blurPerMeter = 0.25f;
            volume.fadeDistance = 40f;
            volume.edgeFade = 0.02f;

            var camera = MakeCamera(Vector3.zero, 60f, fogColor);
            var glide = camera.gameObject.AddComponent<DemoCamera>();
            glide.motion = DemoCamera.Motion.Glide;
            glide.target = new Vector3(-1f, -9.5f, 2f);
            glide.from = new Vector3(-13f, -8f, -15f);
            glide.to = new Vector3(9f, -7f, -14f);
            glide.glideTime = 25f;
            glide.sway = 0.1f;

            Post("Sunken Ruins Post", exposure: 0.3f, saturation: 5f, bloomThreshold: 0.9f, bloomIntensity: 0.6f, vignette: 0.35f);
            End("Sunken Ruins", camera);
        }

        static float SeabedY(float x, float z) =>
            -12.5f + 1.6f * Fbm(x * 0.03f, z * 0.03f) + 0.6f * Fbm(x * 0.11f + 7f, z * 0.11f) + 0.02f * z;

        // ================================================================ Sea Cave (spot + point lights with shadows)

        [MenuItem(k_Menu + "Build Sea Cave (Spot and Point Lights)", false, 42)]
        static void BuildSeaCave()
        {
            if (!Begin("Sea Cave"))
                return;
            OfferAdditionalShadows();

            RenderSettings.skybox = null;
            RenderSettings.sun = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.012f, 0.016f, 0.02f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.01f, 0.015f, 0.02f);
            RenderSettings.fogDensity = 0.02f;

            var rock = Mat("Cave Rock", "rock", new Color(0.8f, 0.78f, 0.75f), 0.25f, 3f);
            var wetRock = Mat("Wet Rock", "rock", new Color(0.55f, 0.55f, 0.55f), 0.6f, 2f);
            var wood = Mat("Boat Wood", "wood", Color.white, 0.35f, 1.2f);
            var lamp = Mat("Lantern Glow", null, Color.black, 0.5f, 1f);
            lamp.EnableKeyword("_EMISSION");
            lamp.SetColor("_EmissionColor", new Color(1f, 0.55f, 0.2f) * 6f);
            lamp.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

            var root = new GameObject("Sea Cave").transform;

            // Dome with an opening in the roof; the floor dips into a pool in the middle.
            var holeDirection = new Vector3(0.15f, 1f, 0.25f).normalized;
            var dome = MeshObject(root, "Cave Dome", DomeMesh(13f, 0.75f, holeDirection, 16f), rock);
            dome.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.TwoSided;
            MeshObject(root, "Cave Floor", GridMesh(28f, 110, (x, z) =>
            {
                float r = Mathf.Sqrt(x * x + z * z);
                float pool = Mathf.SmoothStep(-3f, 0.5f, Mathf.InverseLerp(6.5f, 9f, r));
                float rim = Mathf.SmoothStep(0f, 2.5f, Mathf.InverseLerp(11f, 13.5f, r));
                return pool + rim + 0.35f * Fbm(x * 0.25f, z * 0.25f) - 0.15f;
            }), wetRock);

            var random = new System.Random(11);
            for (int i = 0; i < 10; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float distance = 8.5f + (float)random.NextDouble() * 3f;
                float size = 0.7f + (float)random.NextDouble() * 1.6f;
                var r = MeshObject(root, "Boulder", RockMesh(size, 40 + i), rock);
                r.transform.localPosition = new Vector3(Mathf.Cos(angle) * distance, 0.2f, Mathf.Sin(angle) * distance);
                r.transform.localRotation = Quaternion.Euler(0f, (float)random.NextDouble() * 360f, 0f);
            }

            var water = Water(root, "Cave Water", Vector3.zero, new Vector2(18f, 18f),
                new Color(0.05f, 0.28f, 0.3f), new Color(0.005f, 0.03f, 0.04f), 0.5f);

            // Daylight through the roof opening: a spot light with shadows, so the rim of the opening shapes the beam.
            var beamGo = new GameObject("Daylight (Spot)");
            beamGo.transform.SetParent(root, false);
            Vector3 beamPosition = holeDirection * 16f;
            beamGo.transform.SetLocalPositionAndRotation(beamPosition, Quaternion.LookRotation(new Vector3(0.5f, 0f, 1f) - beamPosition));
            var beam = beamGo.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.color = new Color(1f, 0.95f, 0.85f);
            beam.intensity = 400f;
            beam.range = 40f;
            beam.spotAngle = 60f;
            beam.innerSpotAngle = 40f;
            beam.shadows = LightShadows.Soft;

            // A rowboat with a lantern: point light caustics on the nearby walls, the hull shadows the water.
            var boat = new GameObject("Rowboat").transform;
            boat.SetParent(root, false);
            boat.SetLocalPositionAndRotation(new Vector3(-3.2f, 0.05f, -2.5f), Quaternion.Euler(0f, 30f, 0f));
            Box(boat, "Bottom", new Vector3(0f, -0.1f, 0f), new Vector3(1.2f, 0.1f, 3.2f), wood);
            Box(boat, "Side L", new Vector3(-0.62f, 0.15f, 0f), new Vector3(0.06f, 0.5f, 3.2f), wood);
            Box(boat, "Side R", new Vector3(0.62f, 0.15f, 0f), new Vector3(0.06f, 0.5f, 3.2f), wood);
            Box(boat, "Bow", new Vector3(0f, 0.15f, 1.6f), new Vector3(1.3f, 0.5f, 0.06f), wood);
            Box(boat, "Stern", new Vector3(0f, 0.15f, -1.6f), new Vector3(1.3f, 0.5f, 0.06f), wood);
            Box(boat, "Seat", new Vector3(0f, 0.2f, 0.3f), new Vector3(1.2f, 0.05f, 0.3f), wood);
            Box(boat, "Lantern Post", new Vector3(0f, 0.55f, -1.2f), new Vector3(0.05f, 0.8f, 0.05f), wood);
            Sphere(boat, "Lantern", new Vector3(0f, 1.0f, -1.2f), Vector3.one * 0.18f, lamp).GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var lanternGo = new GameObject("Lantern (Point)");
            lanternGo.transform.SetParent(boat, false);
            lanternGo.transform.localPosition = new Vector3(0f, 1.0f, -1.2f);
            var lantern = lanternGo.AddComponent<Light>();
            lantern.type = LightType.Point;
            lantern.color = new Color(1f, 0.55f, 0.22f);
            lantern.intensity = 6f;
            lantern.range = 14f;
            lantern.shadows = LightShadows.Soft;
            lantern.shadowNearPlane = 0.25f;
            var drift = boat.gameObject.AddComponent<DemoMover>();
            drift.travel = new Vector3(2.5f, 0f, 1.5f);
            drift.travelTime = 40f;
            drift.faceTravel = false;
            drift.bobHeight = 0.04f;
            drift.rollDegrees = 3f;

            Generator(root, 0.35f, 0.04f);

            var beamUnder = CausticsVolume(root, "Caustics Underwater (Daylight)", WaterCausticsSetup.Preset.PoolDay, beam, water,
                new Vector3(0f, -1.8f, 0f), new Vector3(18.2f, 3.6f, 18.2f));
            beamUnder.intensity = 1.6f;
            beamUnder.additive = 0.4f;
            var beamWalls = CausticsVolume(root, "Caustics Walls (Daylight)", WaterCausticsSetup.Preset.InteriorReflection, beam, water,
                new Vector3(0f, 5f, 0f), new Vector3(27f, 10f, 27f));
            beamWalls.intensity = 2.5f;
            var lanternWalls = CausticsVolume(root, "Caustics Walls (Lantern)", WaterCausticsSetup.Preset.InteriorReflection, lantern, water,
                new Vector3(0f, 5f, 0f), new Vector3(27f, 10f, 27f));
            lanternWalls.intensity = 6f;
            lanternWalls.gradientMode = WaterCausticsVolume.GradientMode.Brightness;
            lanternWalls.gradientRange = 4f;
            water.GetComponent<WaterCausticsSurface>().volume = beamUnder;

            var camera = MakeCamera(Vector3.zero, 62f, RenderSettings.fogColor);
            var orbit = camera.gameObject.AddComponent<DemoCamera>();
            orbit.target = new Vector3(0f, 2.2f, 1f);
            orbit.radius = 9.5f;
            orbit.height = 0.6f;
            orbit.startAngle = 200f;
            orbit.orbitArc = 70f;
            orbit.orbitSpeed = 2.5f;

            Post("Sea Cave Post", exposure: 0.4f, saturation: 0f, bloomThreshold: 0.8f, bloomIntensity: 0.9f, vignette: 0.35f);
            End("Sea Cave", camera);
        }

        static void OfferAdditionalShadows()
        {
            foreach (var pipeline in WaterCausticsSetup.UsedPipelines())
            {
                var so = new SerializedObject(pipeline);
                var mode = so.FindProperty("m_AdditionalLightsRenderingMode");
                var shadows = so.FindProperty("m_AdditionalLightShadowsSupported");
                if ((mode == null || mode.intValue == (int)LightRenderingMode.PerPixel) && (shadows == null || shadows.boolValue))
                    continue;
                if (!EditorUtility.DisplayDialog("Water Caustics",
                        $"The Sea Cave shows shadows of spot and point lights. Turn on Additional Lights > Cast Shadows in '{pipeline.name}'?",
                        "Turn On", "Skip"))
                    return;
                if (mode != null)
                    mode.intValue = (int)LightRenderingMode.PerPixel;
                if (shadows != null)
                    shadows.boolValue = true;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(pipeline);
            }
            AssetDatabase.SaveAssets();
        }

        // ================================================================ scene plumbing

        static bool Begin(string name)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return false;

            s_Root = FindDemoRoot();
            if (s_Root == null)
            {
                Debug.LogError(k_Log + "Demo/Textures not found. Reimport the package.");
                return false;
            }
            s_Lit = Shader.Find("Universal Render Pipeline/Lit");
            s_BoxCache.Clear();
            EnsureFolder(s_Root, "Materials");
            EnsureFolder(s_Root, "Settings");
            EnsureFolder(s_Root, "Scenes");

            WaterCausticsSetup.AddFeatureToAllRenderers(quiet: true);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            return true;
        }

        static void End(string name, Camera camera)
        {
            DynamicGI.UpdateEnvironment();
            if (SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.AlignViewToObject(camera.transform);

            var scene = EditorSceneManager.GetActiveScene();
            string path = $"{s_Root}/Scenes/{name}.unity";
            EditorSceneManager.SaveScene(scene, path);
            Debug.Log(k_Log + $"demo scene saved to {path}. Press Play for the camera move.");
        }

        static string FindDemoRoot()
        {
            foreach (var guid in AssetDatabase.FindAssets("pool_mosaic_albedo"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("/Demo/Textures/"))
                    return path.Substring(0, path.IndexOf("/Demo/Textures/")) + "/Demo";
            }
            return null;
        }

        static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
                AssetDatabase.CreateFolder(parent, name);
        }

        static Light Sun(Vector3 euler, Color color, float intensity)
        {
            var go = new GameObject("Sun");
            go.transform.rotation = Quaternion.Euler(euler);
            var light = go.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = LightShadows.Soft;
            RenderSettings.sun = light;
            return light;
        }

        static void Sky(Color tint, float exposure)
        {
            string path = $"{s_Root}/Materials/Demo Sky.mat";
            var sky = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural"));
                AssetDatabase.CreateAsset(sky, path);
            }
            sky.SetColor("_SkyTint", tint);
            sky.SetFloat("_Exposure", exposure);
            sky.SetFloat("_AtmosphereThickness", 0.9f);
            sky.SetFloat("_SunSize", 0.03f);
            EditorUtility.SetDirty(sky);
            RenderSettings.skybox = sky;
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 1f;
        }

        static Camera MakeCamera(Vector3 position, float fov, Color background)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.position = position;
            var camera = go.AddComponent<Camera>();
            camera.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = background;
            camera.fieldOfView = fov;
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 300f;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.requiresDepthOption = CameraOverrideOption.On;
            data.requiresColorOption = CameraOverrideOption.On; // Opaque Texture for the water refraction
            return camera;
        }

        static void Post(string name, float exposure, float saturation, float bloomThreshold, float bloomIntensity, float vignette)
        {
            string path = $"{s_Root}/Settings/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(bloomThreshold);
            bloom.intensity.Override(bloomIntensity);
            bloom.scatter.Override(0.65f);
            var tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);
            var color = profile.Add<ColorAdjustments>(true);
            color.postExposure.Override(exposure);
            color.saturation.Override(saturation);
            var v = profile.Add<Vignette>(true);
            v.intensity.Override(vignette);
            foreach (var component in profile.components)
                AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("Post Processing");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        static void Probe(Transform parent, Vector3 position, Vector3 size, Vector3 center)
        {
            var go = new GameObject("Reflection Probe");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            var probe = go.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.EveryFrame;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution = 128;
            probe.hdr = true;
            probe.boxProjection = true;
            probe.size = size;
            probe.center = center - position;
            probe.cullingMask = ~(1 << k_WaterLayer);
        }

        static void Generator(Transform parent, float speed, float focus)
        {
            var go = new GameObject("Water Caustics Generator");
            go.transform.SetParent(parent, false);
            var generator = go.AddComponent<WaterCausticsGenerator>();
            generator.speed = speed;
            generator.focus = focus;
        }

        static WaterCausticsVolume CausticsVolume(Transform parent, string name, WaterCausticsSetup.Preset preset, Light light, Renderer water,
                                          Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            var volume = go.AddComponent<WaterCausticsVolume>();
            WaterCausticsSetup.ApplyPreset(volume, preset);
            volume.lightSource = light;
            volume.useShadows = true;
            if (water != null)
            {
                volume.waterArea = water;
                volume.patternOrigin = water.transform;
            }
            return volume;
        }

        static Renderer Water(Transform parent, string name, Vector3 position, Vector2 size, Color shallow, Color deep, float density)
        {
            string path = $"{s_Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("ParfenovGames/Water Caustics Surface"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_ShallowColor", shallow);
            material.SetColor("_DeepColor", deep);
            material.SetFloat("_Density", density);
            material.SetFloat("_Refraction", 0.05f);
            material.SetFloat("_NormalStrength", 0.06f);
            EditorUtility.SetDirty(material);

            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(90f, 0f, 0f));
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            go.layer = k_WaterLayer;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            go.AddComponent<WaterCausticsSurface>();
            return renderer;
        }

        // ================================================================ materials

        static Material Mat(string name, string texture, Color color, float smoothness, float metresPerTile)
        {
            string path = $"{s_Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(s_Lit);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = s_Lit;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            if (texture != null)
            {
                material.SetTexture("_BaseMap", LoadTexture(texture + "_albedo", false));
                var normal = LoadTexture(texture + "_normal", true);
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", 1f);
                if (normal != null)
                    material.EnableKeyword("_NORMALMAP");
                material.SetTextureScale("_BaseMap", Vector2.one / Mathf.Max(metresPerTile, 0.01f));
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material TransparentMat(string name, Color color)
        {
            string path = $"{s_Root}/Materials/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("ParfenovGames/Water Caustics/Transparent Example"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Texture2D LoadTexture(string name, bool normalMap)
        {
            foreach (var guid in AssetDatabase.FindAssets(name + " t:Texture2D", new[] { s_Root + "/Textures" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != name)
                    continue;
                if (normalMap && AssetImporter.GetAtPath(path) is TextureImporter importer && importer.textureType != TextureImporterType.NormalMap)
                {
                    importer.textureType = TextureImporterType.NormalMap;
                    importer.SaveAndReimport();
                }
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
            Debug.LogWarning(k_Log + $"texture '{name}' not found in {s_Root}/Textures.");
            return null;
        }

        // ================================================================ geometry

        static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = MeshObject(parent, name, BoxMesh(size), material);
            go.transform.localPosition = position;
            return go;
        }

        static GameObject Cylinder(Transform parent, string name, Vector3 position, float radius, float height, Material material)
        {
            var go = MeshObject(parent, name, CylinderMesh(radius, height, 24), material);
            go.transform.localPosition = position;
            return go;
        }

        static GameObject Sphere(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        static GameObject MeshObject(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        static readonly Dictionary<Vector3, Mesh> s_BoxCache = new Dictionary<Vector3, Mesh>();

        // Centred box with UVs in metres, so textures keep their scale on any size.
        static Mesh BoxMesh(Vector3 size)
        {
            if (s_BoxCache.TryGetValue(size, out var cached) && cached != null)
                return cached;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            Vector3 h = size * 0.5f;

            void Face(Vector3 n, Vector3 u, Vector3 v, float su, float sv)
            {
                int start = vertices.Count;
                Vector3 c = Vector3.Scale(n, h);
                for (int j = 0; j < 4; j++)
                {
                    float a = j == 1 || j == 2 ? 1f : -1f;
                    float b = j >= 2 ? 1f : -1f;
                    vertices.Add(c + u * (a * su * 0.5f) + v * (b * sv * 0.5f));
                    normals.Add(n);
                    uvs.Add(new Vector2(a * su * 0.5f, b * sv * 0.5f));
                }
                triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }

            Face(Vector3.right, Vector3.back, Vector3.up, size.z, size.y);
            Face(Vector3.left, Vector3.forward, Vector3.up, size.z, size.y);
            Face(Vector3.up, Vector3.forward, Vector3.right, size.z, size.x);
            Face(Vector3.down, Vector3.right, Vector3.forward, size.x, size.z);
            Face(Vector3.forward, Vector3.right, Vector3.up, size.x, size.y);
            Face(Vector3.back, Vector3.left, Vector3.up, size.x, size.y);

            var mesh = Finish("Box", vertices, normals, uvs, triangles, recalculateNormals: false, outward: null);
            s_BoxCache[size] = mesh;
            return mesh;
        }

        static Mesh CylinderMesh(float radius, float height, int segments)
        {
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            float circumference = 2f * Mathf.PI * radius;

            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                vertices.Add(n * radius + Vector3.down * height * 0.5f);
                vertices.Add(n * radius + Vector3.up * height * 0.5f);
                normals.Add(n);
                normals.Add(n);
                uvs.Add(new Vector2(i / (float)segments * circumference, 0f));
                uvs.Add(new Vector2(i / (float)segments * circumference, height));
                if (i < segments)
                {
                    int s = i * 2;
                    triangles.AddRange(new[] { s, s + 1, s + 3, s, s + 3, s + 2 });
                }
            }

            foreach (float y in new[] { -1f, 1f })
            {
                int centre = vertices.Count;
                vertices.Add(Vector3.up * (y * height * 0.5f));
                normals.Add(Vector3.up * y);
                uvs.Add(Vector2.zero);
                for (int i = 0; i <= segments; i++)
                {
                    float a = i / (float)segments * Mathf.PI * 2f;
                    var p = new Vector3(Mathf.Cos(a) * radius, y * height * 0.5f, Mathf.Sin(a) * radius);
                    vertices.Add(p);
                    normals.Add(Vector3.up * y);
                    uvs.Add(new Vector2(p.x, p.z));
                    if (i < segments)
                        triangles.AddRange(new[] { centre, centre + 1 + i, centre + 2 + i });
                }
            }
            return Finish("Cylinder", vertices, normals, uvs, triangles, recalculateNormals: false, outward: p => p.y > height * 0.49f ? Vector3.up : p.y < -height * 0.49f ? Vector3.down : new Vector3(p.x, 0f, p.z));
        }

        // Height field over a square, UVs in metres.
        static Mesh GridMesh(float size, int resolution, System.Func<float, float, float> height)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            int row = resolution + 1;
            for (int j = 0; j <= resolution; j++)
            {
                for (int i = 0; i <= resolution; i++)
                {
                    float x = (i / (float)resolution - 0.5f) * size;
                    float z = (j / (float)resolution - 0.5f) * size;
                    vertices.Add(new Vector3(x, height(x, z), z));
                    uvs.Add(new Vector2(x, z));
                    if (i < resolution && j < resolution)
                    {
                        int a = j * row + i, b = a + 1, c = a + row, d = c + 1;
                        triangles.AddRange(new[] { a, c, b, b, c, d });
                    }
                }
            }
            return Finish("Grid", vertices, null, uvs, triangles, recalculateNormals: true, outward: _ => Vector3.up);
        }

        // Noisy, slightly flattened sphere.
        static Mesh RockMesh(float size, int seed)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            const int lat = 14, lon = 20;
            float offset = seed * 17.3f;
            for (int j = 0; j <= lat; j++)
            {
                float v = j / (float)lat;
                float theta = v * Mathf.PI;
                for (int i = 0; i <= lon; i++)
                {
                    float u = i / (float)lon;
                    float phi = u * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                    float noise = Noise3(dir * 1.7f + Vector3.one * offset) * 0.45f + Noise3(dir * 4f + Vector3.one * offset) * 0.15f;
                    var p = dir * (size * (0.75f + noise));
                    p.y *= 0.65f;
                    if (i == lon)
                        p = vertices[vertices.Count - lon]; // close the seam
                    vertices.Add(p);
                    uvs.Add(new Vector2(u * size * 4f, v * size * 2f));
                    if (i < lon && j < lat)
                    {
                        int a = j * (lon + 1) + i, b = a + 1, c = a + lon + 1, d = c + 1;
                        triangles.AddRange(new[] { a, b, c, b, d, c });
                    }
                }
            }
            return Finish("Rock", vertices, null, uvs, triangles, recalculateNormals: true, outward: p => p);
        }

        // Inside of a noisy dome (normals inward) with an opening around holeDirection.
        static Mesh DomeMesh(float radius, float heightScale, Vector3 holeDirection, float holeAngle)
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();
            const int lat = 40, lon = 72;
            float cosHole = Mathf.Cos(holeAngle * Mathf.Deg2Rad);
            for (int j = 0; j <= lat; j++)
            {
                float v = j / (float)lat;
                float theta = Mathf.Lerp(0f, Mathf.PI * 0.56f, v); // a little below the horizon to meet the floor
                for (int i = 0; i <= lon; i++)
                {
                    float u = i / (float)lon;
                    float phi = u * Mathf.PI * 2f;
                    var dir = new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi));
                    float noise = Noise3(dir * 2.2f) * 0.18f + Noise3(dir * 6f + Vector3.one * 3f) * 0.06f;
                    var p = dir * (radius * (0.9f + noise));
                    p.y *= heightScale;
                    if (i == lon)
                        p = vertices[vertices.Count - lon];
                    vertices.Add(p);
                    uvs.Add(new Vector2(u * radius * 2f * Mathf.PI / 3f, v * radius * 1.5f));
                    if (i < lon && j < lat)
                    {
                        int a = j * (lon + 1) + i, b = a + 1, c = a + lon + 1, d = c + 1;
                        Vector3 centroid = (dir + new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi + 0.05f), dir.y, Mathf.Sin(theta) * Mathf.Sin(phi + 0.05f))).normalized;
                        if (Vector3.Dot(centroid, holeDirection) > cosHole)
                            continue; // the opening
                        triangles.AddRange(new[] { a, b, c, b, d, c });
                    }
                }
            }
            return Finish("Dome", vertices, null, uvs, triangles, recalculateNormals: true, outward: p => -p);
        }

        // Orients every triangle so it faces "outward(centroid)", builds normals and tangents.
        static Mesh Finish(string name, List<Vector3> vertices, List<Vector3> normals, List<Vector2> uvs, List<int> triangles,
                           bool recalculateNormals, System.Func<Vector3, Vector3> outward)
        {
            if (outward != null)
            {
                for (int t = 0; t < triangles.Count; t += 3)
                {
                    Vector3 p0 = vertices[triangles[t]], p1 = vertices[triangles[t + 1]], p2 = vertices[triangles[t + 2]];
                    Vector3 facing = Vector3.Cross(p1 - p0, p2 - p0);
                    Vector3 centroid = (p0 + p1 + p2) / 3f;
                    if (Vector3.Dot(facing, outward(centroid)) < 0f)
                        (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
                }
            }

            var mesh = new Mesh { name = name };
            if (vertices.Count > 65000)
                mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            if (recalculateNormals || normals == null)
                mesh.RecalculateNormals();
            else
                mesh.SetNormals(normals);
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static float Noise3(Vector3 p) =>
            (Mathf.PerlinNoise(p.x + 11.3f, p.y + 5.1f) + Mathf.PerlinNoise(p.y + 3.7f, p.z + 9.2f) + Mathf.PerlinNoise(p.z + 7.9f, p.x + 1.4f)) / 3f - 0.5f;

        static float Fbm(float x, float z)
        {
            float sum = 0f, amplitude = 0.5f;
            for (int i = 0; i < 4; i++)
            {
                sum += amplitude * (Mathf.PerlinNoise(x + 31.7f * i, z + 17.1f * i) - 0.5f);
                x *= 2.03f;
                z *= 2.03f;
                amplitude *= 0.5f;
            }
            return sum * 2f;
        }
    }
}
