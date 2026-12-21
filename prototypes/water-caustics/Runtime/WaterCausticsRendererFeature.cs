using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ParfenovGames.WaterCaustics
{
    /// <summary>
    /// Draws every active Water Caustics Volume on top of the opaque scene (Render Graph, URP 17+)
    /// and publishes the volumes as global shader data for transparent materials (WaterCaustics.hlsl).
    /// Needs the camera depth and normals textures; requests them automatically. Supports XR single-pass instanced.
    /// </summary>
    [DisallowMultipleRendererFeature("Water Caustics")]
    public sealed class WaterCausticsRendererFeature : ScriptableRendererFeature
    {
        [SerializeField, Tooltip("Hidden/ParfenovGames/WaterCausticsEffect. Filled in automatically.")]
        Shader shader;

        [SerializeField, Tooltip("Between After Rendering Opaques and Before Rendering Transparents. " +
                                 "The default (before the skybox) puts the caustics into the Opaque Texture, so refractive water sees them.")]
        RenderPassEvent injectionPoint = RenderPassEvent.BeforeRenderingSkybox;

        [SerializeField]
        bool applyInSceneView = true;

        [SerializeField, Range(0, 7), Tooltip("Stencil bit used to mask out objects outside a volume's Receiver Layers. " +
                                              "Change it if another effect in your project uses bit 7.")]
        int stencilBit = 7;

        [SerializeField, HideInInspector]
        int version;

        Material m_Material;
        WaterCausticsPass m_Pass;

        public override void Create()
        {
            // v0 defaulted to Before Rendering Transparents; v1 draws before the opaque copy (water refraction sees caustics).
            if (version < 1)
            {
                if (injectionPoint == RenderPassEvent.BeforeRenderingTransparents)
                    injectionPoint = RenderPassEvent.BeforeRenderingSkybox;
                version = 1;
            }

            if (shader == null)
                shader = Shader.Find(WaterCausticsPass.ShaderName);

            if (shader == null)
            {
                Debug.LogWarning($"Water Caustics: shader '{WaterCausticsPass.ShaderName}' not found.");
                return;
            }

            m_Material = CoreUtils.CreateEngineMaterial(shader);
            m_Material.SetFloat(WaterCausticsPass.StencilBitId, 1 << Mathf.Clamp(stencilBit, 0, 7));
            m_Pass = new WaterCausticsPass(m_Material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Pass == null)
                return;

            if (WaterCausticsVolume.Active.Count == 0)
            {
                WaterCausticsPass.PublishNothing();
                return;
            }

            // Needs the depth and normals of the opaques; must finish before transparents.
            if (injectionPoint < RenderPassEvent.AfterRenderingOpaques)
                m_Pass.renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
            else if (injectionPoint > RenderPassEvent.BeforeRenderingTransparents)
                m_Pass.renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            else
                m_Pass.renderPassEvent = injectionPoint;
            m_Pass.applyInSceneView = applyInSceneView;
            m_Pass.ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            renderer.EnqueuePass(m_Pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(m_Material);
            m_Material = null;
            m_Pass?.Dispose();
            m_Pass = null;
            WaterCausticsPass.PublishNothing();
        }
    }

    sealed class WaterCausticsPass : ScriptableRenderPass
    {
        public const string ShaderName = "Hidden/ParfenovGames/WaterCausticsEffect";

        // Must match WC_MAX_VOLUMES and WC_GRADIENT_WIDTH in WaterCaustics.hlsl.
        public const int MaxVolumes = 16;
        const int k_GradientWidth = WaterCausticsVolume.GradientWidth;

        public static readonly int StencilBitId = Shader.PropertyToID("_WC_StencilBit");

        static readonly int s_WorldToBox = Shader.PropertyToID("_WC_WorldToBox");
        static readonly int s_Params0 = Shader.PropertyToID("_WC_Params0");
        static readonly int s_Params1 = Shader.PropertyToID("_WC_Params1");
        static readonly int s_Params2 = Shader.PropertyToID("_WC_Params2");
        static readonly int s_Params3 = Shader.PropertyToID("_WC_Params3");
        static readonly int s_Params4 = Shader.PropertyToID("_WC_Params4");
        static readonly int s_LightVector = Shader.PropertyToID("_WC_LightVector");
        static readonly int s_SpotDirection = Shader.PropertyToID("_WC_SpotDirection");
        static readonly int s_SpotParams = Shader.PropertyToID("_WC_SpotParams");
        static readonly int s_WaterArea = Shader.PropertyToID("_WC_WaterArea");
        static readonly int s_LightColor = Shader.PropertyToID("_WC_LightColor");
        static readonly int s_GradientParams = Shader.PropertyToID("_WC_GradientParams");
        static readonly int s_VolumeCount = Shader.PropertyToID("_WC_VolumeCount");
        static readonly int s_GradientAtlas = Shader.PropertyToID("_WC_GradientAtlas");
        static readonly int s_VolumeIndex = Shader.PropertyToID("_WC_VolumeIndex");
        static readonly int s_CausticsTexture = Shader.PropertyToID("_WC_CausticsTexture");

        // Global arrays (fixed size: the first SetGlobal*Array call fixes the array length for the session).
        static readonly Matrix4x4[] s_WorldToBoxData = new Matrix4x4[MaxVolumes];
        static readonly Vector4[] s_Params0Data = new Vector4[MaxVolumes];
        static readonly Vector4[] s_Params1Data = new Vector4[MaxVolumes];
        static readonly Vector4[] s_Params2Data = new Vector4[MaxVolumes];
        static readonly Vector4[] s_Params3Data = new Vector4[MaxVolumes];
        static readonly Vector4[] s_Params4Data = new Vector4[MaxVolumes];
        static readonly Vector4[] s_LightVectorData = new Vector4[MaxVolumes];
        static readonly Vector4[] s_SpotDirectionData = new Vector4[MaxVolumes];
        static readonly Vector4[] s_SpotParamsData = new Vector4[MaxVolumes];
        static readonly Vector4[] s_WaterAreaData = new Vector4[MaxVolumes];
        static readonly Vector4[] s_LightColorData = new Vector4[MaxVolumes];
        static readonly Vector4[] s_GradientParamsData = new Vector4[MaxVolumes];
        static readonly Color[] s_GradientPixels = new Color[k_GradientWidth * MaxVolumes];
        static Texture2D s_GradientAtlasTexture;
        static bool s_WarnedTooMany;

        static readonly List<ShaderTagId> s_ShaderTags = new List<ShaderTagId>
        {
            new ShaderTagId("UniversalForward"),
            new ShaderTagId("UniversalForwardOnly"),
            new ShaderTagId("SRPDefaultUnlit"),
        };

        sealed class PassData
        {
            public Material material;
            public Mesh mesh;
            public readonly List<Matrix4x4> matrices = new List<Matrix4x4>();
            public readonly List<MaterialPropertyBlock> blocks = new List<MaterialPropertyBlock>();
            public readonly List<int> passes = new List<int>();
            public readonly List<int> masks = new List<int>(); // index into mark/clear lists, -1 = no mask
            public readonly List<RendererListHandle> markLists = new List<RendererListHandle>();
            public readonly List<RendererListHandle> clearLists = new List<RendererListHandle>();
        }

        const int k_ModulatePass = 0;
        const int k_AdditivePass = 1;
        const int k_MaskedPassOffset = 2;
        const int k_StencilMarkPass = 4;
        const int k_StencilClearPass = 5;

        struct Published
        {
            public WaterCausticsVolume volume;
            public int index;
            public Texture pattern;
        }

        readonly Material m_Material;
        readonly List<MaterialPropertyBlock> m_BlockPool = new List<MaterialPropertyBlock>();
        readonly Plane[] m_FrustumPlanes = new Plane[6];
        readonly List<Published> m_Published = new List<Published>();
        readonly List<(Published entry, MaterialPropertyBlock block, int mask)> m_Visible = new List<(Published, MaterialPropertyBlock, int)>();
        readonly List<int> m_MaskLayers = new List<int>();
        Mesh m_Cube;
        public bool applyInSceneView = true;

        public WaterCausticsPass(Material material)
        {
            m_Material = material;
            profilingSampler = new ProfilingSampler("Water Caustics");
            requiresIntermediateTexture = true;
        }

        public void Dispose()
        {
            if (s_GradientAtlasTexture != null)
            {
                CoreUtils.Destroy(s_GradientAtlasTexture);
                s_GradientAtlasTexture = null;
            }
        }

        /// <summary>No volumes for this camera: transparent shaders get no caustics.</summary>
        public static void PublishNothing() => Shader.SetGlobalFloat(s_VolumeCount, 0f);

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var cameraData = frameData.Get<UniversalCameraData>();
            var cameraType = cameraData.cameraType;
            if (cameraType == CameraType.Preview || (cameraType == CameraType.SceneView && !applyInSceneView))
            {
                PublishNothing();
                return;
            }

            // Global data first: transparent materials need it even where the opaque effect is skipped.
            // Set immediately (URP records and executes one camera at a time).
            var lightData = frameData.Get<UniversalLightData>();
            Publish(lightData);

            var resourceData = frameData.Get<UniversalResourceData>();
            if (m_Published.Count == 0 || resourceData.isActiveTargetBackBuffer || !resourceData.cameraDepthTexture.IsValid())
                return;

            if (m_Cube == null)
                m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

            // XR: the culling camera covers both eyes; the boxes are cheap, so just draw them all.
            bool cull = !cameraData.xr.enabled;
            if (cull)
                GeometryUtility.CalculateFrustumPlanes(cameraData.camera, m_FrustumPlanes);

            m_Visible.Clear();
            m_MaskLayers.Clear();
            for (int i = 0; i < m_Published.Count; i++)
            {
                var entry = m_Published[i];
                var volume = entry.volume;
                if (volume.modulate <= 0f && volume.additive <= 0f)
                    continue;
                if (cull && !GeometryUtility.TestPlanesAABB(m_FrustumPlanes, volume.WorldBounds))
                    continue;

                var block = GetBlock(m_Visible.Count);
                block.SetFloat(s_VolumeIndex, entry.index);
                block.SetTexture(s_CausticsTexture, entry.pattern);

                int mask = -1;
                int excluded = ~volume.receiverLayers.value;
                if (excluded != 0)
                {
                    mask = m_MaskLayers.IndexOf(excluded);
                    if (mask < 0)
                    {
                        mask = m_MaskLayers.Count;
                        m_MaskLayers.Add(excluded);
                    }
                }
                m_Visible.Add((entry, block, mask));
            }

            if (m_Visible.Count == 0)
                return;

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Water Caustics", out var passData, profilingSampler))
            {
                passData.material = m_Material;
                passData.mesh = m_Cube;
                passData.matrices.Clear();
                passData.blocks.Clear();
                passData.passes.Clear();
                passData.masks.Clear();
                passData.markLists.Clear();
                passData.clearLists.Clear();

                // Receiver Layers: renderers on excluded layers mark their visible pixels in the stencil,
                // the volume skips marked pixels, then the mark is cleared.
                if (m_MaskLayers.Count > 0)
                {
                    var renderingData = frameData.Get<UniversalRenderingData>();
                    var drawing = RenderingUtils.CreateDrawingSettings(s_ShaderTags, renderingData, cameraData, lightData, SortingCriteria.CommonOpaque);
                    drawing.overrideMaterial = m_Material;
                    foreach (int layers in m_MaskLayers)
                    {
                        var filtering = new FilteringSettings(RenderQueueRange.opaque, layers);

                        drawing.overrideMaterialPassIndex = k_StencilMarkPass;
                        var mark = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, filtering));
                        drawing.overrideMaterialPassIndex = k_StencilClearPass;
                        var clear = renderGraph.CreateRendererList(new RendererListParams(renderingData.cullResults, drawing, filtering));

                        builder.UseRendererList(mark);
                        builder.UseRendererList(clear);
                        passData.markLists.Add(mark);
                        passData.clearLists.Add(clear);
                    }
                    builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);
                }

                // Every Modulate draw first (scales the lit scene), then every Additive draw (light on top),
                // so overlapping volumes do not scale each other's added light.
                for (int pass = k_ModulatePass; pass <= k_AdditivePass; pass++)
                {
                    foreach (var (entry, block, mask) in m_Visible)
                    {
                        float amount = pass == k_ModulatePass ? entry.volume.modulate : entry.volume.additive;
                        if (amount <= 0f)
                            continue;
                        passData.matrices.Add(entry.volume.transform.localToWorldMatrix);
                        passData.blocks.Add(block);
                        passData.passes.Add(mask >= 0 ? pass + k_MaskedPassOffset : pass);
                        passData.masks.Add(mask);
                    }
                }

                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.UseTexture(resourceData.cameraDepthTexture);
                if (resourceData.cameraNormalsTexture.IsValid())
                    builder.UseTexture(resourceData.cameraNormalsTexture);
                builder.UseAllGlobalTextures(true); // shadow maps
                builder.AllowPassCulling(false);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    var cmd = context.cmd;
                    for (int i = 0; i < data.matrices.Count; i++)
                    {
                        int mask = data.masks[i];
                        if (mask >= 0)
                            cmd.DrawRendererList(data.markLists[mask]);
                        cmd.DrawMesh(data.mesh, data.matrices[i], data.material, 0, data.passes[i], data.blocks[i]);
                        if (mask >= 0)
                            cmd.DrawRendererList(data.clearLists[mask]);
                    }
                });
            }
        }

        MaterialPropertyBlock GetBlock(int index)
        {
            while (m_BlockPool.Count <= index)
                m_BlockPool.Add(new MaterialPropertyBlock());
            var block = m_BlockPool[index];
            block.Clear();
            return block;
        }

        // Fills the global arrays with every usable active volume (up to MaxVolumes) and sets them.
        void Publish(UniversalLightData lightData)
        {
            m_Published.Clear();

            Texture generatorTexture = WaterCausticsGenerator.Active != null ? WaterCausticsGenerator.Active.Texture : null;
            if (generatorTexture == null)
                Shader.SetGlobalTexture(WaterCausticsGenerator.GlobalTextureId, Texture2D.blackTexture);

            var volumes = WaterCausticsVolume.Active;
            for (int i = 0; i < volumes.Count; i++)
            {
                if (m_Published.Count == MaxVolumes)
                {
                    if (!s_WarnedTooMany)
                    {
                        Debug.LogWarning($"Water Caustics: more than {MaxVolumes} active volumes, the rest are ignored.");
                        s_WarnedTooMany = true;
                    }
                    break;
                }

                var volume = volumes[i];
                Texture pattern = volume.texture != null ? volume.texture : generatorTexture;
                int index = m_Published.Count;
                if (pattern == null || !Fill(volume, index, lightData))
                    continue;
                m_Published.Add(new Published { volume = volume, index = index, pattern = pattern });
            }

            if (m_Published.Count == 0)
            {
                PublishNothing();
                return;
            }

            if (s_GradientAtlasTexture == null)
            {
                s_GradientAtlasTexture = new Texture2D(k_GradientWidth, MaxVolumes, TextureFormat.RGBAHalf, false, true)
                {
                    name = "Water Caustics Gradients",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }
            s_GradientAtlasTexture.SetPixels(s_GradientPixels);
            s_GradientAtlasTexture.Apply(false);

            Shader.SetGlobalMatrixArray(s_WorldToBox, s_WorldToBoxData);
            Shader.SetGlobalVectorArray(s_Params0, s_Params0Data);
            Shader.SetGlobalVectorArray(s_Params1, s_Params1Data);
            Shader.SetGlobalVectorArray(s_Params2, s_Params2Data);
            Shader.SetGlobalVectorArray(s_Params3, s_Params3Data);
            Shader.SetGlobalVectorArray(s_Params4, s_Params4Data);
            Shader.SetGlobalVectorArray(s_LightVector, s_LightVectorData);
            Shader.SetGlobalVectorArray(s_SpotDirection, s_SpotDirectionData);
            Shader.SetGlobalVectorArray(s_SpotParams, s_SpotParamsData);
            Shader.SetGlobalVectorArray(s_WaterArea, s_WaterAreaData);
            Shader.SetGlobalVectorArray(s_LightColor, s_LightColorData);
            Shader.SetGlobalVectorArray(s_GradientParams, s_GradientParamsData);
            Shader.SetGlobalTexture(s_GradientAtlas, s_GradientAtlasTexture);
            Shader.SetGlobalFloat(s_VolumeCount, m_Published.Count);
        }

        static int FindVisibleLight(UniversalLightData lightData, Light light)
        {
            var visibleLights = lightData.visibleLights;
            for (int i = 0; i < visibleLights.Length; i++)
            {
                if (visibleLights[i].light == light)
                    return i;
            }
            return -1;
        }

        // Shadow mode (0 off, 1 main light, 2 additional light) and URP additional light index.
        static Vector2 ResolveShadows(WaterCausticsVolume v, Light light, UniversalLightData lightData)
        {
            if (!v.useShadows || light.shadows == LightShadows.None)
                return Vector2.zero;

            int visibleIndex = FindVisibleLight(lightData, light);
            if (visibleIndex < 0)
                return Vector2.zero;

            int mainIndex = lightData.mainLightIndex;
            if (light.type == LightType.Directional)
                return visibleIndex == mainIndex ? new Vector2(1f, 0f) : Vector2.zero; // URP: only the main directional light has shadows

            if (visibleIndex == mainIndex)
                return Vector2.zero;

            // URP packs additional lights in visible light order without the main light.
            int additionalIndex = mainIndex >= 0 && visibleIndex > mainIndex ? visibleIndex - 1 : visibleIndex;
            if (additionalIndex >= lightData.additionalLightsCount)
                return Vector2.zero; // over the per-camera additional light limit: URP has no shadow data for it
            return new Vector2(2f, additionalIndex);
        }

        static bool Fill(WaterCausticsVolume v, int index, UniversalLightData lightData)
        {
            if (v.intensity <= 0f)
                return false;

            Light light = v.ResolveLight();
            if (light == null)
                return false;

            Color color = light.color.linear * light.intensity;
            if (GraphicsSettings.lightsUseColorTemperature && light.useColorTemperature)
                color *= Mathf.CorrelatedColorTemperatureToRGB(light.colorTemperature);
            color *= v.tint.linear * v.intensity;

            float lightType;
            Vector4 lightVector;
            Vector4 spotDirection = Vector4.zero;
            Vector4 spotParams = new Vector4(-2f, 1f, Mathf.Max(light.range, 0.01f), 0f);
            switch (light.type)
            {
                case LightType.Directional:
                    lightType = 0f;
                    lightVector = light.transform.forward; // direction light travels
                    break;
                case LightType.Spot:
                    lightType = 2f;
                    lightVector = light.transform.position;
                    spotDirection = light.transform.forward;
                    float cosOuter = Mathf.Cos(0.5f * light.spotAngle * Mathf.Deg2Rad);
                    float cosInner = Mathf.Cos(0.5f * light.innerSpotAngle * Mathf.Deg2Rad);
                    spotParams.x = cosOuter;
                    spotParams.y = 1f / Mathf.Max(cosInner - cosOuter, 0.001f);
                    break;
                case LightType.Point:
                    lightType = 1f;
                    lightVector = light.transform.position;
                    break;
                default:
                    return false; // area lights are not supported
            }

            Vector2 shadows = ResolveShadows(v, light, lightData);
            Vector3 origin = v.PatternOriginPosition;

            s_WorldToBoxData[index] = v.transform.worldToLocalMatrix;
            s_Params0Data[index] = new Vector4(v.WaterHeight, (float)v.mode, v.tileSize, v.contrast);
            s_Params1Data[index] = new Vector4(v.focusDistance, v.blurPerMeter, v.maxBlur, v.spreadPerMeter);
            s_Params2Data[index] = new Vector4(v.fadeDistance, v.edgeFade, v.normalInfluence, v.fresnel);
            s_Params3Data[index] = new Vector4(v.additive, v.modulate, shadows.x, lightType);
            s_Params4Data[index] = new Vector4(shadows.y, v.transparentIntensity, 0f, 0f);
            s_LightVectorData[index] = new Vector4(lightVector.x, lightVector.y, lightVector.z, origin.x);
            s_SpotDirectionData[index] = new Vector4(spotDirection.x, spotDirection.y, spotDirection.z, origin.z);
            s_LightColorData[index] = new Vector4(color.r, color.g, color.b, (float)v.gradientMode);

            Vector3 gradientCenter = v.GradientCenterPosition;
            s_GradientParamsData[index] = new Vector4(gradientCenter.x, gradientCenter.y, gradientCenter.z, Mathf.Max(v.gradientRange, 0.01f));
            System.Array.Copy(v.GradientPixels, 0, s_GradientPixels, index * k_GradientWidth, k_GradientWidth);

            Vector4 area = Vector4.zero;
            if (v.waterArea != null)
            {
                Bounds b = v.waterArea.bounds;
                area = new Vector4(b.min.x, b.min.z, b.max.x, b.max.z);
                spotParams.w = 1f;
            }
            s_WaterAreaData[index] = area;
            s_SpotParamsData[index] = spotParams;
            return true;
        }
    }
}
