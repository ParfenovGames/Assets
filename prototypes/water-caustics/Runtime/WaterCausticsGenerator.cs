using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace ParfenovGames.WaterCaustics
{
    /// <summary>
    /// Renders an animated, tileable caustics texture every frame from procedural waves.
    /// Water Caustics Volumes without their own texture use the active generator.
    /// </summary>
    [ExecuteAlways, DisallowMultipleComponent]
    [AddComponentMenu("Water Caustics/Water Caustics Generator")]
    public sealed class WaterCausticsGenerator : MonoBehaviour
    {
        public const string ShaderName = "Hidden/ParfenovGames/WaterCausticsGenerator";
        public static readonly int GlobalTextureId = Shader.PropertyToID("_WaterCausticsTexture");
        public static readonly int GlobalWavesId = Shader.PropertyToID("_WaterCausticsWaves");
        public static readonly int GlobalWaveCountId = Shader.PropertyToID("_WaterCausticsWaveCount");

        const int k_MaxWaves = 64;

        public enum TextureSize
        {
            [InspectorName("256")] Size256 = 256,
            [InspectorName("512")] Size512 = 512,
            [InspectorName("1024")] Size1024 = 1024,
        }

        [Header("Output")]
        public TextureSize textureSize = TextureSize.Size512;

        [Tooltip("Refraction grid cells per side. Higher = cleaner thin lines, more vertex work.")]
        [Range(64, 512)] public int gridResolution = 256;

        [Tooltip("Animate in the Scene view outside Play Mode.")]
        public bool animateInEditMode = true;

        [Header("Waves")]
        [Range(1, k_MaxWaves)] public int waveCount = 32;
        public int seed = 1;

        [Tooltip("Shortest and longest waves, in waves per texture tile.")]
        [Range(1f, 32f)] public float minFrequency = 2f;
        [Range(1f, 32f)] public float maxFrequency = 9f;

        [Range(0f, 360f)] public float windDirection = 35f;

        [Tooltip("0 = all waves along the wind, 1 = waves in every direction.")]
        [Range(0f, 1f)] public float directionSpread = 0.9f;

        [Tooltip("How quickly small waves lose strength. Lower = busier, more detailed pattern.")]
        [Range(0f, 2f)] public float detailFalloff = 1f;

        [Range(0f, 4f)] public float speed = 0.6f;

        [Header("Caustics")]
        [Tooltip("Refraction strength. Low = soft ripples, high = sharp folded lines.")]
        [Range(0f, 0.1f)] public float focus = 0.035f;

        [Tooltip("Red and blue are refracted slightly differently (rainbow edges). 0 = one pass instead of three.")]
        [Range(0f, 0.25f)] public float dispersion = 0.05f;

        [Tooltip("Brightness clamp for the sharpest folds.")]
        [Range(4f, 64f)] public float maxIntensity = 32f;

        public static WaterCausticsGenerator Active { get; private set; }
        static readonly List<WaterCausticsGenerator> s_Enabled = new List<WaterCausticsGenerator>();

        public RenderTexture Texture => m_Texture;

        static readonly int s_WavesId = Shader.PropertyToID("_WC_Waves");
        static readonly int s_GridParamsId = Shader.PropertyToID("_WC_GridParams");
        static readonly int s_DrawParamsId = Shader.PropertyToID("_WC_DrawParams");

        RenderTexture m_Texture;
        Material m_Material;
        MaterialPropertyBlock m_Props;
        CommandBuffer m_Cmd;

        readonly Vector4[] m_WaveShape = new Vector4[k_MaxWaves]; // m, n, amplitude, base phase
        readonly float[] m_WaveOmega = new float[k_MaxWaves];
        readonly Vector4[] m_WavesNow = new Vector4[k_MaxWaves];
        int m_ActiveWaves;
        float m_MaxGradient;
        int m_WaveHash;
        double m_LastRenderTime = double.NaN;
        bool m_Dirty = true;

        void OnEnable()
        {
            s_Enabled.Add(this);
            if (Active == null)
                Active = this; // the first generator stays in charge; extra ones (from prefabs) stay idle
            m_WaveHash = 0;
            m_Dirty = true;
            RenderPipelineManager.beginContextRendering += OnBeginContextRendering;
#if UNITY_EDITOR
            EditorApplication.update += EditorTick;
#endif
        }

        void OnDisable()
        {
            RenderPipelineManager.beginContextRendering -= OnBeginContextRendering;
#if UNITY_EDITOR
            EditorApplication.update -= EditorTick;
#endif
            s_Enabled.Remove(this);
            if (Active == this)
                Active = s_Enabled.Count > 0 ? s_Enabled[0] : null;

            if (m_Texture != null)
            {
                m_Texture.Release();
                CoreUtils.Destroy(m_Texture);
                m_Texture = null;
            }
            CoreUtils.Destroy(m_Material);
            m_Material = null;
            m_Cmd?.Release();
            m_Cmd = null;
        }

        void OnValidate()
        {
            maxFrequency = Mathf.Max(maxFrequency, minFrequency);
            m_WaveHash = 0;
            m_Dirty = true;
        }

#if UNITY_EDITOR
        void EditorTick()
        {
            if (!Application.isPlaying && animateInEditMode)
                SceneView.RepaintAll();
        }
#endif

        void OnBeginContextRendering(ScriptableRenderContext context, List<Camera> cameras)
        {
            // Several generators in a scene (e.g. two prefabs): only the active one renders.
            if (Active != this)
                return;

            double time;
            if (Application.isPlaying)
                time = Time.timeAsDouble;
            else if (animateInEditMode)
                time = Time.realtimeSinceStartupAsDouble;
            else
                time = m_LastRenderTime; // frozen in Edit Mode

            if (double.IsNaN(time))
                time = 0.0;

            // Several views (Scene + Game) can render in one frame: generate once per time step.
            bool valid = m_Texture != null && m_Texture.IsCreated();
            if (valid && !m_Dirty && time == m_LastRenderTime)
                return;

            m_LastRenderTime = time;
            m_Dirty = false;
            Render(time);
        }

        void Render(double time)
        {
            if (!EnsureResources())
                return;

            int hash = ComputeWaveHash();
            if (hash != m_WaveHash)
            {
                BuildWaves();
                m_WaveHash = hash;
            }

            for (int i = 0; i < k_MaxWaves; i++)
            {
                Vector4 w = m_WaveShape[i];
                if (i < m_ActiveWaves)
                {
                    double phase = w.w + m_WaveOmega[i] * speed * time;
                    w.w = (float)(phase % (2.0 * Math.PI));
                }
                m_WavesNow[i] = w;
            }

            int size = (int)textureSize;
            float maxFocus = focus * (1f + dispersion);
            float margin = Mathf.Min(maxFocus * m_MaxGradient, 0.5f) + 1f / gridResolution;
            int cells = Mathf.CeilToInt(gridResolution * (1f + 2f * margin));
            float cellSize = (1f + 2f * margin) / cells;
            int vertexCount = cells * cells * 6;

            m_Props.SetVectorArray(s_WavesId, m_WavesNow);
            m_Props.SetVector(s_GridParamsId, new Vector4(cells, margin, cellSize, m_ActiveWaves));

            m_Cmd.Clear();
            m_Cmd.SetRenderTarget(m_Texture, 0);
            m_Cmd.ClearRenderTarget(false, true, Color.clear);

            if (dispersion > 0f)
            {
                Draw(1, focus * (1f - dispersion), size, vertexCount);
                Draw(2, focus, size, vertexCount);
                Draw(3, focus * (1f + dispersion), size, vertexCount);
            }
            else
            {
                Draw(0, focus, size, vertexCount);
            }

            m_Cmd.GenerateMips(m_Texture);
            Graphics.ExecuteCommandBuffer(m_Cmd);

            Shader.SetGlobalTexture(GlobalTextureId, m_Texture);
            // Same waves for Water Caustics Surface: ripples move in sync with the caustics.
            Shader.SetGlobalVectorArray(GlobalWavesId, m_WavesNow);
            Shader.SetGlobalFloat(GlobalWaveCountId, m_ActiveWaves);
        }

        void Draw(int pass, float passFocus, int size, int vertexCount)
        {
            m_Props.SetVector(s_DrawParamsId, new Vector4(passFocus, maxIntensity, size, 0f));
            m_Cmd.DrawProcedural(Matrix4x4.identity, m_Material, pass, MeshTopology.Triangles, vertexCount, 1, m_Props);
        }

        bool EnsureResources()
        {
            if (m_Material == null)
            {
                var shader = Shader.Find(ShaderName);
                if (shader == null)
                {
                    Debug.LogWarning($"Water Caustics: shader '{ShaderName}' not found.", this);
                    return false;
                }
                m_Material = CoreUtils.CreateEngineMaterial(shader);
            }

            m_Props ??= new MaterialPropertyBlock();
            m_Cmd ??= new CommandBuffer { name = "Water Caustics Generator" };

            int size = (int)textureSize;
            if (m_Texture != null && (m_Texture.width != size || !m_Texture.IsCreated()))
            {
                m_Texture.Release();
                CoreUtils.Destroy(m_Texture);
                m_Texture = null;
            }

            if (m_Texture == null)
            {
                m_Texture = new RenderTexture(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
                {
                    name = "Water Caustics",
                    useMipMap = true,
                    autoGenerateMips = false,
                    wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Trilinear,
                    anisoLevel = 4,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                m_Texture.Create();
            }
            return true;
        }

        int ComputeWaveHash()
        {
            var hash = new HashCode();
            hash.Add(waveCount);
            hash.Add(seed);
            hash.Add(minFrequency);
            hash.Add(maxFrequency);
            hash.Add(windDirection);
            hash.Add(directionSpread);
            hash.Add(detailFalloff);
            int h = hash.ToHashCode();
            return h == 0 ? 1 : h;
        }

        // Waves have integer wave vectors (cycles per tile), so the pattern tiles seamlessly.
        // Amplitudes are normalised so the RMS surface slope is 1; "focus" then scales the refraction.
        void BuildWaves()
        {
            var rng = new System.Random(seed);
            var used = new HashSet<(int, int)>();
            var slopes = new float[k_MaxWaves];
            double sumSquares = 0;
            int count = 0;
            double logMin = Math.Log(minFrequency);
            double logMax = Math.Log(Mathf.Max(maxFrequency, minFrequency));
            double wind = windDirection * Mathf.Deg2Rad;

            for (int attempt = 0; attempt < 4096 && count < waveCount; attempt++)
            {
                double frequency = Math.Exp(logMin + (logMax - logMin) * rng.NextDouble());
                double angle = wind + (rng.NextDouble() * 2.0 - 1.0) * directionSpread * Math.PI;
                int m = (int)Math.Round(frequency * Math.Cos(angle));
                int n = (int)Math.Round(frequency * Math.Sin(angle));
                if ((m == 0 && n == 0) || used.Contains((m, n)) || used.Contains((-m, -n)))
                    continue;
                used.Add((m, n));

                float length = Mathf.Sqrt(m * m + n * n);
                float slope = Mathf.Pow(length, -detailFalloff);
                slopes[count] = slope;
                sumSquares += slope * slope;
                m_WaveShape[count] = new Vector4(m, n, 0f, (float)(rng.NextDouble() * 2.0 * Math.PI));
                m_WaveOmega[count] = Mathf.Sqrt(2f * Mathf.PI * length); // deep-water dispersion, tile = 1
                count++;
            }

            float normalise = sumSquares > 0 ? (float)(1.0 / Math.Sqrt(sumSquares * 0.5)) : 0f;
            m_MaxGradient = 0f;
            for (int i = 0; i < count; i++)
            {
                Vector4 w = m_WaveShape[i];
                float length = Mathf.Sqrt(w.x * w.x + w.y * w.y);
                w.z = slopes[i] * normalise / length;
                m_WaveShape[i] = w;
                m_MaxGradient += slopes[i] * normalise;
            }
            for (int i = count; i < k_MaxWaves; i++)
            {
                m_WaveShape[i] = Vector4.zero;
                m_WaveOmega[i] = 0f;
            }
            m_ActiveWaves = count;
        }
    }
}
