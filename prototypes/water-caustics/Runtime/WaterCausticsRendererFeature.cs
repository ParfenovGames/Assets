using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ParfenovGames.WaterCaustics
{
    /// <summary>
    /// Draws every active Water Caustics Volume on top of the opaque scene (Render Graph, URP 17+).
    /// Needs the camera depth and normals textures; requests them automatically.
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
            m_Pass = new WaterCausticsPass(m_Material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (m_Pass == null || WaterCausticsVolume.Active.Count == 0)
                return;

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
            m_Pass = null;
        }
    }

    sealed class WaterCausticsPass : ScriptableRenderPass
    {
        public const string ShaderName = "Hidden/ParfenovGames/WaterCausticsEffect";

        static readonly int s_WorldToBox = Shader.PropertyToID("_WC_WorldToBox");
        static readonly int s_Params0 = Shader.PropertyToID("_WC_Params0");
        static readonly int s_Params1 = Shader.PropertyToID("_WC_Params1");
        static readonly int s_Params2 = Shader.PropertyToID("_WC_Params2");
        static readonly int s_Params3 = Shader.PropertyToID("_WC_Params3");
        static readonly int s_LightVector = Shader.PropertyToID("_WC_LightVector");
        static readonly int s_SpotDirection = Shader.PropertyToID("_WC_SpotDirection");
        static readonly int s_SpotParams = Shader.PropertyToID("_WC_SpotParams");
        static readonly int s_LightColor = Shader.PropertyToID("_WC_LightColor");
        static readonly int s_WaterArea = Shader.PropertyToID("_WC_WaterArea");
        static readonly int s_GradientParams = Shader.PropertyToID("_WC_GradientParams");
        static readonly int s_GradientTexture = Shader.PropertyToID("_WC_GradientTexture");
        static readonly int s_CausticsTexture = Shader.PropertyToID("_WC_CausticsTexture");

        sealed class PassData
        {
            public Material material;
            public Mesh mesh;
            public readonly List<Matrix4x4> matrices = new List<Matrix4x4>();
            public readonly List<MaterialPropertyBlock> blocks = new List<MaterialPropertyBlock>();
            public readonly List<int> passes = new List<int>();
        }

        const int k_ModulatePass = 0;
        const int k_AdditivePass = 1;

        readonly Material m_Material;
        readonly List<MaterialPropertyBlock> m_BlockPool = new List<MaterialPropertyBlock>();
        readonly Plane[] m_FrustumPlanes = new Plane[6];
        readonly List<Matrix4x4> m_VisibleMatrices = new List<Matrix4x4>();
        readonly List<MaterialPropertyBlock> m_VisibleBlocks = new List<MaterialPropertyBlock>();
        readonly List<int> m_VisiblePasses = new List<int>();
        readonly List<(WaterCausticsVolume volume, MaterialPropertyBlock block)> m_VisibleVolumes = new List<(WaterCausticsVolume, MaterialPropertyBlock)>();
        int m_BlocksUsed;
        Mesh m_Cube;
        public bool applyInSceneView = true;

        public WaterCausticsPass(Material material)
        {
            m_Material = material;
            profilingSampler = new ProfilingSampler("Water Caustics");
            requiresIntermediateTexture = true;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var cameraData = frameData.Get<UniversalCameraData>();
            var cameraType = cameraData.cameraType;
            if (cameraType == CameraType.Preview)
                return; // reflection probes / planar reflections keep the caustics
            if (cameraType == CameraType.SceneView && !applyInSceneView)
                return;

            var resourceData = frameData.Get<UniversalResourceData>();
            if (resourceData.isActiveTargetBackBuffer || !resourceData.cameraDepthTexture.IsValid())
                return;

            if (m_Cube == null)
                m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

            Texture fallback = WaterCausticsGenerator.Active != null ? WaterCausticsGenerator.Active.Texture : null;
            GeometryUtility.CalculateFrustumPlanes(cameraData.camera, m_FrustumPlanes);

            m_VisibleMatrices.Clear();
            m_VisibleBlocks.Clear();
            m_VisiblePasses.Clear();
            m_VisibleVolumes.Clear();
            m_BlocksUsed = 0;
            var volumes = WaterCausticsVolume.Active;
            for (int i = 0; i < volumes.Count; i++)
            {
                var volume = volumes[i];
                if (!GeometryUtility.TestPlanesAABB(m_FrustumPlanes, volume.WorldBounds))
                    continue;

                var block = GetBlock(m_BlocksUsed);
                if (!Fill(volume, block, fallback))
                    continue;
                m_BlocksUsed++;

                if (volume.modulate > 0f || volume.additive > 0f)
                    m_VisibleVolumes.Add((volume, block));
            }

            // Every Modulate draw first (scales the lit scene), then every Additive draw (light on top),
            // so overlapping volumes do not scale each other's added light.
            for (int pass = k_ModulatePass; pass <= k_AdditivePass; pass++)
            {
                foreach (var (volume, block) in m_VisibleVolumes)
                {
                    float amount = pass == k_ModulatePass ? volume.modulate : volume.additive;
                    if (amount <= 0f)
                        continue;
                    m_VisibleMatrices.Add(volume.transform.localToWorldMatrix);
                    m_VisibleBlocks.Add(block);
                    m_VisiblePasses.Add(pass);
                }
            }

            if (m_VisibleMatrices.Count == 0)
                return;

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Water Caustics", out var passData, profilingSampler))
            {
                passData.material = m_Material;
                passData.mesh = m_Cube;
                passData.matrices.Clear();
                passData.matrices.AddRange(m_VisibleMatrices);
                passData.blocks.Clear();
                passData.blocks.AddRange(m_VisibleBlocks);
                passData.passes.Clear();
                passData.passes.AddRange(m_VisiblePasses);

                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.ReadWrite);
                builder.UseTexture(resourceData.cameraDepthTexture);
                if (resourceData.cameraNormalsTexture.IsValid())
                    builder.UseTexture(resourceData.cameraNormalsTexture);
                builder.UseAllGlobalTextures(true); // main light shadow map
                builder.AllowPassCulling(false);

                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                {
                    for (int i = 0; i < data.matrices.Count; i++)
                        context.cmd.DrawMesh(data.mesh, data.matrices[i], data.material, 0, data.passes[i], data.blocks[i]);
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

        static bool Fill(WaterCausticsVolume v, MaterialPropertyBlock block, Texture fallback)
        {
            Texture pattern = v.texture != null ? v.texture : fallback;
            if (pattern == null || v.intensity <= 0f)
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

            bool shadows = v.useShadows && light.type == LightType.Directional && light.shadows != LightShadows.None;
            Vector3 center = v.PatternOriginPosition;

            block.SetMatrix(s_WorldToBox, v.transform.worldToLocalMatrix);
            block.SetVector(s_Params0, new Vector4(v.WaterHeight, (float)v.mode, v.tileSize, v.contrast));
            block.SetVector(s_Params1, new Vector4(v.focusDistance, v.blurPerMeter, v.maxBlur, v.spreadPerMeter));
            block.SetVector(s_Params2, new Vector4(v.fadeDistance, v.edgeFade, v.normalInfluence, v.fresnel));
            block.SetVector(s_Params3, new Vector4(v.additive, v.modulate, shadows ? 1f : 0f, lightType));
            block.SetVector(s_LightVector, new Vector4(lightVector.x, lightVector.y, lightVector.z, center.x));
            block.SetVector(s_SpotDirection, new Vector4(spotDirection.x, spotDirection.y, spotDirection.z, center.z));
            block.SetVector(s_LightColor, new Vector4(color.r, color.g, color.b, (float)v.gradientMode));

            Vector3 gradientCenter = v.GradientCenterPosition;
            block.SetVector(s_GradientParams, new Vector4(gradientCenter.x, gradientCenter.y, gradientCenter.z, Mathf.Max(v.gradientRange, 0.01f)));
            block.SetTexture(s_GradientTexture, v.gradientMode != WaterCausticsVolume.GradientMode.Off ? v.GradientTexture : Texture2D.whiteTexture);

            Vector4 area = Vector4.zero;
            if (v.waterArea != null)
            {
                Bounds b = v.waterArea.bounds;
                area = new Vector4(b.min.x, b.min.z, b.max.x, b.max.z);
                spotParams.w = 1f;
            }
            block.SetVector(s_WaterArea, area);
            block.SetVector(s_SpotParams, spotParams);
            block.SetTexture(s_CausticsTexture, pattern);
            return true;
        }
    }
}
