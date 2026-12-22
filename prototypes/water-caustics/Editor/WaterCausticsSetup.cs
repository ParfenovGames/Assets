using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace ParfenovGames.WaterCaustics.Editor
{
    /// <summary>
    /// "Drop the prefab and it works": adds the renderer feature, fits a freshly placed volume to the water,
    /// presets, and the project checks used by the Setup Check window and the volume inspector.
    /// </summary>
    [InitializeOnLoad]
    public static class WaterCausticsSetup
    {
        const string k_Log = "Water Caustics: ";
        const int k_WaterLayer = 4; // built-in "Water" layer
        const double k_SettleTime = 0.4; // seconds without movement before a dropped prefab is fitted

        static readonly List<WaterCausticsVolume> s_Pending = new List<WaterCausticsVolume>();
        static readonly Dictionary<WaterCausticsVolume, (Vector3 position, double time)> s_LastSeen = new Dictionary<WaterCausticsVolume, (Vector3, double)>();
        static bool s_FeatureCheckQueued;

        static WaterCausticsSetup()
        {
            WaterCausticsVolume.EditorEnabled += OnVolumeEnabled;
            EditorApplication.update += Update;
        }

        // ---------------------------------------------------------------- automatic setup

        static void OnVolumeEnabled(WaterCausticsVolume volume)
        {
            if (Application.isPlaying || EditorUtility.IsPersistent(volume))
                return;
            if (PrefabStageUtility.GetPrefabStage(volume.gameObject) != null)
                return; // editing the prefab itself

            if (!s_FeatureCheckQueued)
            {
                s_FeatureCheckQueued = true;
                EditorApplication.delayCall += () =>
                {
                    s_FeatureCheckQueued = false;
                    int added = AddFeatureToAllRenderers(quiet: true);
                    if (added > 0)
                        Debug.Log(k_Log + $"added the Water Caustics renderer feature to {added} URP renderer(s).");
                };
            }

            if (!volume.AutoSetupDone && !s_Pending.Contains(volume))
                s_Pending.Add(volume);
        }

        // A prefab dragged into the Scene view moves with the mouse until it is dropped:
        // fit it once it has stayed still for a moment.
        static void Update()
        {
            if (s_Pending.Count == 0)
                return;

            double now = EditorApplication.timeSinceStartup;
            for (int i = s_Pending.Count - 1; i >= 0; i--)
            {
                var volume = s_Pending[i];
                if (volume == null || volume.AutoSetupDone)
                {
                    s_Pending.RemoveAt(i);
                    if (volume != null)
                        s_LastSeen.Remove(volume);
                    continue;
                }

                Vector3 position = volume.transform.position;
                if (!s_LastSeen.TryGetValue(volume, out var seen) || seen.position != position)
                {
                    s_LastSeen[volume] = (position, now);
                    continue;
                }
                if (now - seen.time < k_SettleTime || GUIUtility.hotControl != 0)
                    continue;

                s_Pending.RemoveAt(i);
                s_LastSeen.Remove(volume);
                AutoSetup(volume);
            }
        }

        /// <summary>Fits a new volume to the nearest water and makes sure the scene has a generator.</summary>
        public static void AutoSetup(WaterCausticsVolume volume)
        {
            Undo.RecordObject(volume, "Water Caustics Auto Setup");
            volume.AutoSetupDone = true;
            EditorUtility.SetDirty(volume);

            if (WaterCausticsGenerator.Active == null && volume.texture == null)
                Undo.AddComponent<WaterCausticsGenerator>(volume.gameObject);

            var water = FindWater(volume.gameObject.scene, volume.transform.position);
            if (water == null)
            {
                Debug.Log(k_Log + $"'{volume.name}': no water found (an object on the Water layer, named \"Water\", or with a Water Caustics Surface). " +
                          "Set Water Area or the box by hand, or press Fit to Water once the water exists.", volume);
                return;
            }

            FitToWater(volume, water);
            Debug.Log(k_Log + $"'{volume.name}' fitted to '{water.name}'.", volume);
        }

        // ---------------------------------------------------------------- water

        static readonly string[] s_WaterNames = { "water", "ocean", "sea", "lake", "river" };

        /// <summary>Best water candidate in the scene: Water Caustics Surface > Water layer > name; flat; nearest.</summary>
        public static Renderer FindWater(UnityEngine.SceneManagement.Scene scene, Vector3 near)
        {
            Renderer best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer.gameObject.scene != scene)
                    continue;
                if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
                    continue;

                Bounds b = renderer.bounds;
                float horizontal = Mathf.Max(b.size.x, b.size.z);
                if (horizontal < 0.5f || b.size.y > 0.25f * horizontal)
                    continue; // not a flat surface

                int rank = 0;
                if (renderer.GetComponent<WaterCausticsSurface>() != null)
                    rank = 3;
                else if (renderer.gameObject.layer == k_WaterLayer)
                    rank = 2;
                else
                {
                    string name = renderer.name.ToLowerInvariant();
                    foreach (var word in s_WaterNames)
                    {
                        if (name.Contains(word))
                        {
                            rank = 1;
                            break;
                        }
                    }
                }
                if (rank == 0)
                    continue;

                Vector2 offset = new Vector2(near.x - b.ClosestPoint(near).x, near.z - b.ClosestPoint(near).z);
                float score = rank * 100000f - offset.magnitude;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = renderer;
                }
            }
            return best;
        }

        /// <summary>
        /// Underwater: the box covers the water and goes down to the lowest geometry under it.
        /// Reflection: the box starts at the water, reaches 4 m past its edges and up to the highest geometry around.
        /// </summary>
        public static void FitToWater(WaterCausticsVolume volume, Renderer water)
        {
            Bounds w = water.bounds;
            float waterHeight = w.max.y;

            Undo.RecordObject(volume, "Fit Water Caustics Volume");
            Undo.RecordObject(volume.transform, "Fit Water Caustics Volume");

            volume.waterArea = water;
            volume.waterSurface = null;
            if (volume.patternOrigin == null)
                volume.patternOrigin = water.transform;

            Vector3 center, size;
            if (volume.mode == WaterCausticsVolume.Mode.Underwater)
            {
                Rect area = Rect.MinMaxRect(w.min.x, w.min.z, w.max.x, w.max.z);
                float bottom = LowestBelow(area, waterHeight, water, out bool found);
                float depth = found ? Mathf.Clamp(waterHeight - bottom + 0.1f, 0.5f, 60f) : 5f;
                size = new Vector3(w.size.x + 0.1f, depth, w.size.z + 0.1f);
                center = new Vector3(w.center.x, waterHeight - depth * 0.5f, w.center.z);
            }
            else
            {
                const float margin = 4f;
                Rect area = Rect.MinMaxRect(w.min.x - margin, w.min.z - margin, w.max.x + margin, w.max.z + margin);
                float top = HighestAbove(area, waterHeight, water, out bool found);
                float height = found ? Mathf.Clamp(top - waterHeight + 0.1f, 1f, 30f) : 6f;
                size = new Vector3(area.width, height, area.height);
                center = new Vector3(area.center.x, waterHeight + height * 0.5f, area.center.y);
            }

            var t = volume.transform;
            Vector3 parentScale = t.parent != null ? t.parent.lossyScale : Vector3.one;
            t.rotation = Quaternion.identity;
            t.position = center;
            t.localScale = new Vector3(size.x / SafeScale(parentScale.x), size.y / SafeScale(parentScale.y), size.z / SafeScale(parentScale.z));

            var surface = water.GetComponent<WaterCausticsSurface>();
            if (surface != null && surface.volume == null)
            {
                Undo.RecordObject(surface, "Fit Water Caustics Volume");
                surface.volume = volume;
            }

            EditorUtility.SetDirty(volume);
            EditorUtility.SetDirty(t);
        }

        static float SafeScale(float s) => Mathf.Abs(s) < 1e-4f ? 1f : s;

        static float LowestBelow(Rect area, float waterHeight, Renderer water, out bool found)
        {
            float lowest = waterHeight;
            found = false;
            foreach (var bounds in SceneBounds(water))
            {
                if (!Overlaps(bounds, area) || bounds.min.y >= waterHeight)
                    continue;
                if (waterHeight - bounds.min.y > 200f)
                    continue; // huge objects (terrains far below) are not the floor
                lowest = Mathf.Min(lowest, bounds.min.y);
                found = true;
            }
            return lowest;
        }

        static float HighestAbove(Rect area, float waterHeight, Renderer water, out bool found)
        {
            float highest = waterHeight;
            found = false;
            foreach (var bounds in SceneBounds(water))
            {
                if (!Overlaps(bounds, area) || bounds.max.y <= waterHeight + 0.05f)
                    continue;
                highest = Mathf.Max(highest, bounds.max.y);
                found = true;
            }
            return highest;
        }

        static IEnumerable<Bounds> SceneBounds(Renderer exclude)
        {
            var scene = exclude.gameObject.scene;
            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (renderer != exclude && renderer.enabled && renderer.gameObject.activeInHierarchy && renderer.gameObject.scene == scene)
                    yield return renderer.bounds;
            }
            foreach (var terrain in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                if (terrain.terrainData == null || terrain.gameObject.scene != scene)
                    continue;
                var b = terrain.terrainData.bounds;
                b.center += terrain.transform.position;
                yield return b;
            }
        }

        static bool Overlaps(Bounds b, Rect area) =>
            b.max.x > area.xMin && b.min.x < area.xMax && b.max.z > area.yMin && b.min.z < area.yMax;

        // ---------------------------------------------------------------- presets

        public enum Preset
        {
            PoolDay,
            OceanUnderwater,
            InteriorReflection,
            OutdoorReflection,
            Stylized,
        }

        public static string PresetName(Preset preset) => preset switch
        {
            Preset.PoolDay => "Pool (Day)",
            Preset.OceanUnderwater => "Ocean Underwater",
            Preset.InteriorReflection => "Interior Reflection (Dark Room)",
            Preset.OutdoorReflection => "Outdoor Reflection (Hulls, Piers)",
            Preset.Stylized => "Stylized",
            _ => preset.ToString(),
        };

        /// <summary>Look and distance settings for a typical scene. Projection, light and water fields are kept (except Mode).</summary>
        public static void ApplyPreset(WaterCausticsVolume v, Preset preset)
        {
            Undo.RecordObject(v, "Water Caustics Preset " + PresetName(preset));
            v.tint = Color.white;
            v.gradientMode = WaterCausticsVolume.GradientMode.Off;
            v.edgeFade = 0.1f;
            switch (preset)
            {
                case Preset.PoolDay:
                    v.mode = WaterCausticsVolume.Mode.Underwater;
                    Set(v, intensity: 1.5f, additive: 0.25f, modulate: 1.2f, contrast: 1.6f, tile: 2.5f, spread: 0.05f,
                        focus: 1.5f, blur: 0.6f, maxBlur: 3f, fade: 8f);
                    break;
                case Preset.OceanUnderwater:
                    v.mode = WaterCausticsVolume.Mode.Underwater;
                    Set(v, intensity: 1.2f, additive: 0.15f, modulate: 1f, contrast: 1.4f, tile: 6f, spread: 0.1f,
                        focus: 4f, blur: 0.4f, maxBlur: 4f, fade: 30f);
                    break;
                case Preset.InteriorReflection:
                    v.mode = WaterCausticsVolume.Mode.Reflection;
                    Set(v, intensity: 8f, additive: 1f, modulate: 0.2f, contrast: 1.8f, tile: 2f, spread: 0.08f,
                        focus: 4f, blur: 0.35f, maxBlur: 3f, fade: 16f);
                    v.edgeFade = 0.03f;
                    break;
                case Preset.OutdoorReflection:
                    v.mode = WaterCausticsVolume.Mode.Reflection;
                    Set(v, intensity: 1.5f, additive: 0.4f, modulate: 0.8f, contrast: 1.6f, tile: 3f, spread: 0.1f,
                        focus: 2f, blur: 0.5f, maxBlur: 3f, fade: 8f);
                    break;
                case Preset.Stylized:
                    Set(v, intensity: 2f, additive: 0.6f, modulate: 0.6f, contrast: 3f, tile: 2f, spread: 0f,
                        focus: 0f, blur: 0f, maxBlur: 0f, fade: 12f);
                    v.gradientMode = WaterCausticsVolume.GradientMode.Brightness;
                    v.gradientRange = 4f;
                    var gradient = new Gradient();
                    gradient.SetKeys(
                        new[] { new GradientColorKey(new Color(0.2f, 0.75f, 1f), 0f), new GradientColorKey(Color.white, 1f) },
                        new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
                    v.colorGradient = gradient;
                    v.RefreshGradient();
                    break;
            }
            EditorUtility.SetDirty(v);
        }

        static void Set(WaterCausticsVolume v, float intensity, float additive, float modulate, float contrast, float tile,
                        float spread, float focus, float blur, float maxBlur, float fade)
        {
            v.intensity = intensity;
            v.additive = additive;
            v.modulate = modulate;
            v.contrast = contrast;
            v.tileSize = tile;
            v.spreadPerMeter = spread;
            v.focusDistance = focus;
            v.blurPerMeter = blur;
            v.maxBlur = maxBlur;
            v.fadeDistance = fade;
        }

        // ---------------------------------------------------------------- renderer feature

        public static HashSet<UniversalRenderPipelineAsset> UsedPipelines()
        {
            var pipelines = new HashSet<UniversalRenderPipelineAsset>();
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset defaultAsset)
                pipelines.Add(defaultAsset);
            for (int i = 0; i < QualitySettings.count; i++)
            {
                if (QualitySettings.GetRenderPipelineAssetAt(i) is UniversalRenderPipelineAsset qualityAsset)
                    pipelines.Add(qualityAsset);
            }
            return pipelines;
        }

        public static HashSet<ScriptableRendererData> UsedRenderers()
        {
            var renderers = new HashSet<ScriptableRendererData>();
            foreach (var pipeline in UsedPipelines())
            {
                var list = new SerializedObject(pipeline).FindProperty("m_RendererDataList");
                for (int i = 0; i < list.arraySize; i++)
                {
                    if (list.GetArrayElementAtIndex(i).objectReferenceValue is ScriptableRendererData data)
                        renderers.Add(data);
                }
            }
            return renderers;
        }

        public static bool HasFeature(ScriptableRendererData data)
        {
            foreach (var existing in data.rendererFeatures)
            {
                if (existing is WaterCausticsRendererFeature)
                    return true;
            }
            return false;
        }

        /// <summary>Adds the feature to every URP renderer in Graphics and Quality settings. Returns how many were changed.</summary>
        public static int AddFeatureToAllRenderers(bool quiet = false)
        {
            var renderers = UsedRenderers();
            if (renderers.Count == 0)
            {
                if (!quiet)
                    Debug.LogWarning(k_Log + "no URP asset found in Graphics or Quality settings.");
                return 0;
            }

            int added = 0;
            foreach (var data in renderers)
            {
                if (AddFeature(data))
                    added++;
            }
            if (added > 0)
                AssetDatabase.SaveAssets();
            return added;
        }

        // Mirrors what the URP renderer inspector does on "Add Renderer Feature".
        static bool AddFeature(ScriptableRendererData data)
        {
            if (HasFeature(data))
                return false;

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

        // ---------------------------------------------------------------- checks

        public sealed class Issue
        {
            public MessageType type;
            public string message;
            public string fixLabel;
            public Action fix;
            public Object context;
        }

        /// <summary>Project-wide and scene checks. With a volume: only the checks that concern it.</summary>
        public static List<Issue> Collect(WaterCausticsVolume only = null)
        {
            var issues = new List<Issue>();

            var pipelines = UsedPipelines();
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset))
            {
                issues.Add(new Issue
                {
                    type = MessageType.Error,
                    message = "The project does not use URP (Project Settings > Graphics). Water Caustics needs URP 17 (Unity 6).",
                });
                return issues;
            }

            int missing = 0;
            foreach (var data in UsedRenderers())
            {
                if (!HasFeature(data))
                    missing++;
            }
            if (missing > 0)
            {
                issues.Add(new Issue
                {
                    type = MessageType.Error,
                    message = $"{missing} URP renderer(s) have no Water Caustics renderer feature: caustics are not drawn.",
                    fixLabel = "Add Feature",
                    fix = () => AddFeatureToAllRenderers(),
                });
            }

            var volumes = only != null ? new List<WaterCausticsVolume> { only } : new List<WaterCausticsVolume>(WaterCausticsVolume.Active);

            bool needsGenerator = false;
            bool needsAdditionalShadows = false;
            foreach (var v in volumes)
            {
                if (v.texture == null)
                    needsGenerator = true;

                Light light = v.ResolveLight();
                if (light == null)
                {
                    issues.Add(new Issue
                    {
                        type = MessageType.Error,
                        message = $"'{v.name}': no light. Add a directional light or set Light Source.",
                        context = v,
                    });
                    continue;
                }
                if (light.type == LightType.Rectangle || light.type == LightType.Disc)
                {
                    issues.Add(new Issue
                    {
                        type = MessageType.Error,
                        message = $"'{v.name}': area lights are not supported. Use a directional, point or spot light.",
                        context = v,
                    });
                }

                if (v.useShadows && light.type != LightType.Directional)
                {
                    if (light.shadows == LightShadows.None)
                    {
                        var l = light;
                        issues.Add(new Issue
                        {
                            type = MessageType.Info,
                            message = $"'{v.name}': Use Shadows is on, but '{light.name}' casts no shadows.",
                            fixLabel = "Enable Shadows",
                            fix = () =>
                            {
                                Undo.RecordObject(l, "Enable Light Shadows");
                                l.shadows = LightShadows.Soft;
                            },
                            context = light,
                        });
                    }
                    else
                    {
                        needsAdditionalShadows = true;
                    }
                }

                if (v.waterArea == null && v.waterSurface == null)
                {
                    var volume = v;
                    var water = FindWater(v.gameObject.scene, v.transform.position);
                    issues.Add(new Issue
                    {
                        type = MessageType.Info,
                        message = water != null
                            ? $"'{v.name}': no Water Area. The water level is the {(v.mode == WaterCausticsVolume.Mode.Underwater ? "top" : "bottom")} face of the box. Found '{water.name}'."
                            : $"'{v.name}': no Water Area. The water level is the {(v.mode == WaterCausticsVolume.Mode.Underwater ? "top" : "bottom")} face of the box.",
                        fixLabel = water != null ? "Fit to Water" : null,
                        fix = water != null ? () => FitToWater(volume, water) : null,
                        context = v,
                    });
                }
            }

            if (needsGenerator && WaterCausticsGenerator.Active == null)
            {
                issues.Add(new Issue
                {
                    type = MessageType.Error,
                    message = "No active Water Caustics Generator in the scene: volumes without their own Texture draw nothing.",
                    fixLabel = "Add Generator",
                    fix = () =>
                    {
                        var go = new GameObject("Water Caustics Generator");
                        Undo.RegisterCreatedObjectUndo(go, "Add Water Caustics Generator");
                        go.AddComponent<WaterCausticsGenerator>();
                    },
                });
            }

            if (needsAdditionalShadows)
            {
                foreach (var pipeline in pipelines)
                {
                    var so = new SerializedObject(pipeline);
                    var mode = so.FindProperty("m_AdditionalLightsRenderingMode");
                    var shadows = so.FindProperty("m_AdditionalLightShadowsSupported");
                    bool perPixel = mode == null || mode.intValue == (int)LightRenderingMode.PerPixel;
                    bool supported = shadows == null || shadows.boolValue;
                    if (perPixel && supported)
                        continue;
                    var asset = pipeline;
                    issues.Add(new Issue
                    {
                        type = MessageType.Warning,
                        message = $"'{pipeline.name}': additional light shadows are off, point / spot caustics ignore shadows.",
                        fixLabel = "Enable",
                        fix = () =>
                        {
                            var s = new SerializedObject(asset);
                            var m = s.FindProperty("m_AdditionalLightsRenderingMode");
                            if (m != null)
                                m.intValue = (int)LightRenderingMode.PerPixel;
                            var sh = s.FindProperty("m_AdditionalLightShadowsSupported");
                            if (sh != null)
                                sh.boolValue = true;
                            s.ApplyModifiedProperties();
                            EditorUtility.SetDirty(asset);
                            AssetDatabase.SaveAssets();
                        },
                        context = pipeline,
                    });
                }
            }

            if (only == null)
            {
                // The Water Caustics Surface shader refracts the Opaque Texture.
                bool usesSurface = Object.FindAnyObjectByType<WaterCausticsSurface>() != null;
                if (usesSurface)
                {
                    foreach (var pipeline in pipelines)
                    {
                        if (pipeline.supportsCameraOpaqueTexture)
                            continue;
                        var asset = pipeline;
                        issues.Add(new Issue
                        {
                            type = MessageType.Warning,
                            message = $"'{pipeline.name}': Opaque Texture is off, the Water Caustics Surface shows no refraction (unless the camera turns it on).",
                            fixLabel = "Enable",
                            fix = () =>
                            {
                                Undo.RecordObject(asset, "Enable Opaque Texture");
                                asset.supportsCameraOpaqueTexture = true;
                                EditorUtility.SetDirty(asset);
                                AssetDatabase.SaveAssets();
                            },
                            context = pipeline,
                        });
                    }
                }

                if (WaterCausticsVolume.Active.Count > 16)
                {
                    issues.Add(new Issue
                    {
                        type = MessageType.Warning,
                        message = $"{WaterCausticsVolume.Active.Count} active volumes: only the first 16 are drawn.",
                    });
                }

                if (WaterCausticsVolume.Active.Count == 0)
                {
                    issues.Add(new Issue
                    {
                        type = MessageType.Info,
                        message = "No Water Caustics Volume in the open scenes. Drag the Water Caustics prefab into the scene.",
                    });
                }
            }

            return issues;
        }
    }
}
