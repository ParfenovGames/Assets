using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ParfenovGames.WaterCaustics.Editor
{
    /// <summary>
    /// Tools > Water Caustics > Add Renderer Feature        - adds the feature to every URP renderer in use.
    /// Tools > Water Caustics > Create Demo Scene (Amber Room) - new scene: dark room, pool, reflected caustics.
    /// GameObject > Water Caustics > Underwater / Reflection Volume - volume (+ generator if the scene has none).
    /// </summary>
    static class WaterCausticsMenu
    {
        const string k_Menu = "Tools/Water Caustics/";
        const string k_Log = "Water Caustics: ";
        const int k_WaterLayer = 4; // built-in "Water" layer

        // ---------------------------------------------------------------- renderer feature

        [MenuItem(k_Menu + "Add Renderer Feature", false, 10)]
        static void AddRendererFeatureMenu()
        {
            int added = AddFeatureToAllRenderers();
            Debug.Log(k_Log + (added > 0 ? $"feature added to {added} renderer(s)." : "every URP renderer already has the feature."));
        }

        static int AddFeatureToAllRenderers()
        {
            var pipelines = new HashSet<UniversalRenderPipelineAsset>();
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset defaultAsset)
                pipelines.Add(defaultAsset);
            for (int i = 0; i < QualitySettings.count; i++)
            {
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset qualityAsset)
                    pipelines.Add(qualityAsset);
            }

            if (pipelines.Count == 0)
            {
                Debug.LogWarning(k_Log + "no URP asset found in Graphics or Quality settings.");
                return 0;
            }

            var renderers = new HashSet<ScriptableRendererData>();
            foreach (var pipeline in pipelines)
            {
                var list = new SerializedObject(pipeline).FindProperty("m_RendererDataList");
                for (int i = 0; i < list.arraySize; i++)
                {
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue is ScriptableRendererData data)
                        renderers.Add(data);
                }
            }

            int added = 0;
            foreach (var data in renderers)
            {
                if (AddFeature(data))
                    added++;
            }
            AssetDatabase.SaveAssets();
            return added;
        }

        // Mirrors what the URP renderer inspector does on "Add Renderer Feature".
        static bool AddFeature(ScriptableRendererData data)
        {
            foreach (var existing in data.rendererFeatures)
            {
                if (existing is WaterCausticsRendererFeature)
                    return false;
            }

            var feature = ScriptableObject.CreateInstance<WaterCausticsRendererFeature>();
            feature.name = "WaterCaustics";
            AssetDatabase.AddObjectToAsset(feature, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);

            var so = new SerializedObject(data);
            var features = so.FindProperty("m_RendererFeatures");
            var map = so.FindProperty("m_RendererFeatureMap");

            features.arraySize++;
            features.GetArrayElementAtIndex(features.arraySize - 1).objectReferenceValue = feature;
            map.arraySize++;
            map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
            so.ApplyModifiedProperties();

            data.SetDirty();
            EditorUtility.SetDirty(data);
            Debug.Log(k_Log + $"added the feature to {AssetDatabase.GetAssetPath(data)}", data);
            return true;
        }

        // ---------------------------------------------------------------- volumes

        [MenuItem("GameObject/Water Caustics/Underwater Volume", false, 10)]
        static void CreateUnderwaterVolume(MenuCommand command) =>
            CreateVolume(command, WaterCausticsVolume.Mode.Underwater, new Vector3(10f, 4f, 10f));

        [MenuItem("GameObject/Water Caustics/Reflection Volume", false, 11)]
        static void CreateReflectionVolume(MenuCommand command) =>
            CreateVolume(command, WaterCausticsVolume.Mode.Reflection, new Vector3(10f, 5f, 10f));

        static void CreateVolume(MenuCommand command, WaterCausticsVolume.Mode mode, Vector3 size)
        {
            AddFeatureToAllRenderers();
            EnsureGenerator();

            var go = new GameObject(mode == WaterCausticsVolume.Mode.Underwater ? "Caustics Volume (Underwater)" : "Caustics Volume (Reflection)");
            GameObjectUtility.SetParentAndAlign(go, command.context as GameObject);
            go.transform.localScale = size;
            var volume = go.AddComponent<WaterCausticsVolume>();
            volume.mode = mode;
            if (mode == WaterCausticsVolume.Mode.Reflection)
            {
                volume.additive = 1f;
                volume.modulate = 0.3f;
                volume.focusDistance = 3f;
                volume.spreadPerMeter = 0.12f;
            }

            Undo.RegisterCreatedObjectUndo(go, "Create Water Caustics Volume");
            Selection.activeGameObject = go;
        }

        static WaterCausticsGenerator EnsureGenerator()
        {
            var generator = Object.FindFirstObjectByType<WaterCausticsGenerator>();
            if (generator != null)
                return generator;

            var go = new GameObject("Water Caustics Generator");
            generator = go.AddComponent<WaterCausticsGenerator>();
            Undo.RegisterCreatedObjectUndo(go, "Create Water Caustics Generator");
            return generator;
        }

        // ---------------------------------------------------------------- demo

        [MenuItem(k_Menu + "Create Demo Scene (Amber Room)", false, 30)]
        static void CreateAmberRoom()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;

            AddFeatureToAllRenderers();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Almost no light except the caustics.
            RenderSettings.skybox = null;
            RenderSettings.sun = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.010f, 0.008f, 0.006f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = null;

            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var wallMat = MakeMaterial(lit, "Wall", new Color(0.55f, 0.52f, 0.47f), 0.2f);
            var floorMat = MakeMaterial(lit, "Floor", new Color(0.22f, 0.2f, 0.18f), 0.45f);
            var poolMat = MakeMaterial(lit, "Pool Tiles", new Color(0.42f, 0.45f, 0.44f), 0.5f);
            var waterMat = new Material(Shader.Find("ParfenovGames/Water Caustics Surface")) { name = "Water" };
            waterMat.SetColor("_ShallowColor", new Color(0.05f, 0.11f, 0.11f));
            waterMat.SetColor("_DeepColor", new Color(0.004f, 0.008f, 0.01f));
            waterMat.SetFloat("_Density", 0.6f);
            waterMat.SetFloat("_Refraction", 0.06f);
            waterMat.SetFloat("_NormalStrength", 0.06f);
            var furnitureMat = MakeMaterial(lit, "Furniture", new Color(0.03f, 0.028f, 0.026f), 0.35f);

            var root = new GameObject("Amber Room").transform;

            // Room interior: x [-7, 7], y [0, 5], z [-6, 6]. Pool: x [-6, 6], z [0.5, 5.5], water at y = -0.15.
            Box(root, "Ceiling", new Vector3(0f, 5.1f, 0f), new Vector3(14.4f, 0.2f, 12.4f), wallMat);
            Box(root, "Wall Back", new Vector3(0f, 2.5f, 6.1f), new Vector3(14.4f, 5.4f, 0.2f), wallMat);
            Box(root, "Wall Front", new Vector3(0f, 2.5f, -6.1f), new Vector3(14.4f, 5.4f, 0.2f), wallMat);
            Box(root, "Wall Left", new Vector3(-7.1f, 2.5f, 0f), new Vector3(0.2f, 5.4f, 12.4f), wallMat);
            Box(root, "Wall Right", new Vector3(7.1f, 2.5f, 0f), new Vector3(0.2f, 5.4f, 12.4f), wallMat);

            Box(root, "Floor Walkway", new Vector3(0f, -0.1f, -2.75f), new Vector3(14f, 0.2f, 6.5f), floorMat);
            Box(root, "Floor Back", new Vector3(0f, -0.1f, 5.75f), new Vector3(14f, 0.2f, 0.5f), floorMat);
            Box(root, "Floor Left", new Vector3(-6.5f, -0.1f, 3f), new Vector3(1f, 0.2f, 5f), floorMat);
            Box(root, "Floor Right", new Vector3(6.5f, -0.1f, 3f), new Vector3(1f, 0.2f, 5f), floorMat);

            // Pool basin, 1.2 m deep, and the water surface (transparent: the lit bottom shows through).
            Box(root, "Pool Bottom", new Vector3(0f, -1.3f, 3f), new Vector3(12.4f, 0.2f, 5.4f), poolMat);
            Box(root, "Pool Wall Front", new Vector3(0f, -0.6f, 0.4f), new Vector3(12.4f, 1.2f, 0.2f), poolMat);
            Box(root, "Pool Wall Back", new Vector3(0f, -0.6f, 5.6f), new Vector3(12.4f, 1.2f, 0.2f), poolMat);
            Box(root, "Pool Wall Left", new Vector3(-6.1f, -0.6f, 3f), new Vector3(0.2f, 1.2f, 5f), poolMat);
            Box(root, "Pool Wall Right", new Vector3(6.1f, -0.6f, 3f), new Vector3(0.2f, 1.2f, 5f), poolMat);

            var water = GameObject.CreatePrimitive(PrimitiveType.Quad);
            water.name = "Pool Water";
            Object.DestroyImmediate(water.GetComponent<Collider>());
            water.transform.SetParent(root, false);
            water.transform.SetLocalPositionAndRotation(new Vector3(0f, -0.15f, 3f), Quaternion.Euler(90f, 0f, 0f));
            water.transform.localScale = new Vector3(12f, 5f, 1f);
            var waterRenderer = water.GetComponent<Renderer>();
            waterRenderer.sharedMaterial = waterMat;
            waterRenderer.shadowCastingMode = ShadowCastingMode.Off;
            water.layer = k_WaterLayer;

            // Live reflections of the glowing walls and ceiling in the water. The probe skips the water itself.
            var probeGo = new GameObject("Reflection Probe");
            probeGo.transform.SetParent(root, false);
            probeGo.transform.localPosition = new Vector3(0f, 1f, 0f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.EveryFrame;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
            probe.resolution = 128;
            probe.hdr = true;
            probe.boxProjection = true;
            probe.size = new Vector3(14f, 6.3f, 12f);
            probe.center = new Vector3(0f, 0.85f, 0f);
            probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
            probe.backgroundColor = Color.black;
            probe.cullingMask = ~(1 << k_WaterLayer);

            Armchair(root, new Vector3(-2.3f, 0f, -1.4f), 25f, furnitureMat);
            Armchair(root, new Vector3(2.6f, 0f, -0.9f), -35f, furnitureMat);

            // Light above the pool. Dim on its own: the volume multiplies it for the caustics.
            var lightGo = new GameObject("Amber Light");
            lightGo.transform.SetParent(root, false);
            lightGo.transform.SetPositionAndRotation(new Vector3(0f, 4.6f, 3f), Quaternion.Euler(90f, 0f, 0f));
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Spot;
            light.color = new Color(1f, 0.58f, 0.18f);
            light.intensity = 6f;
            light.range = 20f;
            light.spotAngle = 90f;
            light.innerSpotAngle = 55f;
            light.shadows = LightShadows.None;

            var generatorGo = new GameObject("Water Caustics Generator");
            var generator = generatorGo.AddComponent<WaterCausticsGenerator>();
            generator.speed = 0.45f;

            var volumeGo = new GameObject("Caustics Volume (Reflection)");
            volumeGo.transform.SetParent(root, false);
            // Bottom face at the water, slightly larger than the room so the walls are clear of the edge fade.
            volumeGo.transform.localPosition = new Vector3(0f, 2.575f, 0f);
            volumeGo.transform.localScale = new Vector3(14.6f, 5.45f, 12.6f);
            var volume = volumeGo.AddComponent<WaterCausticsVolume>();
            volume.mode = WaterCausticsVolume.Mode.Reflection;
            volume.lightSource = light;
            volume.waterArea = waterRenderer;
            volume.patternOrigin = water.transform;
            volume.intensity = 8f;
            volume.additive = 1f;
            volume.modulate = 0.2f;
            volume.contrast = 1.8f;
            volume.tileSize = 2f;
            volume.spreadPerMeter = 0.08f;
            volume.focusDistance = 4f;
            volume.blurPerMeter = 0.35f;
            volume.maxBlur = 3f;
            volume.fadeDistance = 16f;
            volume.edgeFade = 0.03f;

            // Pool bottom: the same light refracted down through the water. Same pattern origin = patterns line up.
            var underwaterGo = new GameObject("Caustics Volume (Underwater)");
            underwaterGo.transform.SetParent(root, false);
            underwaterGo.transform.localPosition = new Vector3(0f, -0.7f, 3f);
            underwaterGo.transform.localScale = new Vector3(12.4f, 1.2f, 5.4f);
            var underwater = underwaterGo.AddComponent<WaterCausticsVolume>();
            underwater.mode = WaterCausticsVolume.Mode.Underwater;
            underwater.lightSource = light;
            underwater.waterArea = waterRenderer;
            underwater.patternOrigin = water.transform;
            underwater.intensity = 4f;
            underwater.additive = 0.4f;
            underwater.modulate = 1.5f;
            underwater.contrast = 1.6f;
            underwater.tileSize = 2f;
            underwater.spreadPerMeter = 0f;
            underwater.focusDistance = 1f;
            underwater.blurPerMeter = 0.8f;
            underwater.maxBlur = 3f;
            underwater.fadeDistance = 6f;
            underwater.edgeFade = 0.02f;

            // Ripples follow the same waves as the caustics.
            water.AddComponent<WaterCausticsSurface>().volume = volume;

            // Camera and post-processing.
            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            cameraGo.transform.SetPositionAndRotation(new Vector3(0f, 1.55f, -5.3f), Quaternion.Euler(-3f, 0f, 0f));
            var camera = cameraGo.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.fieldOfView = 60f;
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.requiresDepthOption = CameraOverrideOption.On;
            cameraData.requiresColorOption = CameraOverrideOption.On; // Opaque Texture for the water refraction

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "Amber Room Post";
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.9f);
            bloom.intensity.Override(0.8f);
            bloom.scatter.Override(0.6f);
            var tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.3f);

            var postGo = new GameObject("Post Processing");
            var post = postGo.AddComponent<Volume>();
            post.isGlobal = true;
            post.sharedProfile = profile;

            if (SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.AlignViewToObject(cameraGo.transform);

            Selection.activeGameObject = volumeGo;
            EditorSceneManager.MarkSceneDirty(scene);
            Debug.Log(k_Log + "demo scene created. Save it to keep it.");
        }

        static Material MakeMaterial(Shader shader, string name, Color color, float smoothness)
        {
            var material = new Material(shader) { name = name };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", 0f);
            return material;
        }

        static GameObject Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        static void Armchair(Transform parent, Vector3 position, float yaw, Material material)
        {
            var chair = new GameObject("Armchair").transform;
            chair.SetParent(parent, false);
            chair.SetLocalPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            Box(chair, "Seat", new Vector3(0f, 0.25f, 0f), new Vector3(0.9f, 0.5f, 0.85f), material);
            Box(chair, "Back", new Vector3(0f, 0.6f, -0.35f), new Vector3(0.9f, 0.7f, 0.18f), material);
            Box(chair, "Arm L", new Vector3(-0.42f, 0.45f, 0f), new Vector3(0.12f, 0.3f, 0.85f), material);
            Box(chair, "Arm R", new Vector3(0.42f, 0.45f, 0f), new Vector3(0.12f, 0.3f, 0.85f), material);
        }
    }
}
