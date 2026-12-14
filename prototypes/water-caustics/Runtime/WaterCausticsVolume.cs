using System.Collections.Generic;
using UnityEngine;

namespace ParfenovGames.WaterCaustics
{
    /// <summary>
    /// Box (this object's transform, unit cube) where caustics are drawn on scene geometry.
    /// Underwater: light refracted through the water surface onto surfaces below it (pool floor, seabed).
    /// Reflection: light reflected by the water surface onto surfaces above it (walls, ceiling, hulls).
    /// </summary>
    [ExecuteAlways]
    [AddComponentMenu("Water Caustics/Water Caustics Volume")]
    public sealed class WaterCausticsVolume : MonoBehaviour
    {
        public enum Mode
        {
            [Tooltip("Surfaces below the water receive refracted light.")]
            Underwater = 0,
            [Tooltip("Surfaces above the water receive reflected light (walls, ceiling).")]
            Reflection = 1,
        }

        [Header("Projection")]
        public Mode mode = Mode.Underwater;

        [Tooltip("Water surface height. Empty: top of Water Area if set, otherwise the top face of the box (Underwater) or the bottom face (Reflection).")]
        public Transform waterSurface;

        [Tooltip("Optional. Light only comes through / bounces off water inside this renderer's bounds (a pool). Empty: endless water plane.")]
        public Renderer waterArea;

        [Header("Light")]
        [Tooltip("Directional, point or spot light. Empty: scene Sun (Lighting window) or the brightest directional light.")]
        public Light lightSource;

        [Tooltip("Caustics only where the water surface is lit (main directional light shadows).")]
        public bool useShadows = true;

        [Tooltip("Receivers facing away from the incoming light get less caustics. 0 = ignore surface orientation.")]
        [Range(0f, 1f)] public float normalInfluence = 1f;

        [Tooltip("Reflection: weight by Fresnel reflectance of water (grazing light reflects more). Raise Intensity to compensate.")]
        [Range(0f, 1f)] public float fresnel = 0f;

        [Header("Look")]
        [ColorUsage(false, true)] public Color tint = Color.white;
        [Min(0f)] public float intensity = 1f;

        [Tooltip("Caustics as light added on top. Use in dark scenes where caustics are the main light.")]
        [Min(0f)] public float additive = 0.4f;

        [Tooltip("Caustics brighten the existing lit colour (keeps surface albedo).")]
        [Min(0f)] public float modulate = 1f;

        [Tooltip("Lines vs. soft glow. Higher = darker cells, thinner lines.")]
        [Range(0.5f, 4f)] public float contrast = 1.6f;

        [Header("Colour Gradient")]
        [Tooltip("Off: one colour (light x tint).\n" +
                 "Distance From Center: gradient start at Gradient Center, end at Gradient Range metres from it.\n" +
                 "Brightness: dim cells take the start colour, bright lines the end colour (Gradient Range = line brightness).\n" +
                 "Distance From Water: start at the water, end at Gradient Range metres from it.")]
        public GradientMode gradientMode = GradientMode.Off;

        [Tooltip("Multiplies the light colour and tint. With a coloured light, the colours mix: use a white light for exact gradient colours.")]
        [GradientUsage(true)]
        public Gradient colorGradient = DefaultGradient();

        [Tooltip("Distance From Center: centre point. Empty: the centre of this volume.")]
        public Transform gradientCenter;

        [Tooltip("Where the gradient reaches its end colour: metres (distance modes) or caustics brightness (Brightness mode).")]
        [Min(0.01f)] public float gradientRange = 5f;

        public enum GradientMode
        {
            Off = 0,
            DistanceFromCenter = 1,
            Brightness = 2,
            DistanceFromWater = 3,
        }

        [Header("Pattern")]
        [Tooltip("Custom caustics texture (Repeat wrap, mip maps). Empty: the active Water Caustics Generator.")]
        public Texture texture;

        [Tooltip("Point the pattern is anchored to. Give several volumes (and the Water Caustics Surface) the same origin so their patterns line up. Empty: centre of this volume.")]
        public Transform patternOrigin;

        [Tooltip("World size of one texture tile at the water surface, metres.")]
        [Min(0.01f)] public float tileSize = 3f;

        [Tooltip("Pattern grows with distance from the water (light spreads out).")]
        [Range(0f, 1f)] public float spreadPerMeter = 0.08f;

        [Header("Distance")]
        [Tooltip("Distance from the water at which the pattern is sharpest, metres.")]
        [Min(0f)] public float focusDistance = 2f;

        [Tooltip("Blur (mip levels) per metre away from the focus distance.")]
        [Range(0f, 4f)] public float blurPerMeter = 0.5f;

        [Range(0f, 8f)] public float maxBlur = 4f;

        [Tooltip("Caustics fade out at this distance from the water, metres.")]
        [Min(0.01f)] public float fadeDistance = 12f;

        [Tooltip("Soft fade near the box faces (fraction of the box).")]
        [Range(0f, 1f)] public float edgeFade = 0.1f;

        static readonly List<WaterCausticsVolume> s_Active = new List<WaterCausticsVolume>();
        public static IReadOnlyList<WaterCausticsVolume> Active => s_Active;

        const int k_GradientWidth = 64;
        Texture2D m_GradientTexture;
        bool m_GradientDirty = true;

        void OnEnable()
        {
            s_Active.Add(this);
            m_GradientDirty = true;
        }

        void OnDisable()
        {
            s_Active.Remove(this);
            if (m_GradientTexture != null)
            {
                if (Application.isPlaying)
                    Destroy(m_GradientTexture);
                else
                    DestroyImmediate(m_GradientTexture);
                m_GradientTexture = null;
            }
        }

        void OnValidate() => m_GradientDirty = true;

        /// <summary>Call after changing <see cref="colorGradient"/> from a script.</summary>
        public void RefreshGradient() => m_GradientDirty = true;

        public Texture GradientTexture
        {
            get
            {
                if (m_GradientTexture == null)
                {
                    m_GradientTexture = new Texture2D(k_GradientWidth, 1, TextureFormat.RGBAHalf, false, true)
                    {
                        name = "Water Caustics Gradient",
                        wrapMode = TextureWrapMode.Clamp,
                        filterMode = FilterMode.Bilinear,
                        hideFlags = HideFlags.HideAndDontSave,
                    };
                    m_GradientDirty = true;
                }

                if (m_GradientDirty)
                {
                    var pixels = new Color[k_GradientWidth];
                    for (int i = 0; i < k_GradientWidth; i++)
                    {
                        Color c = colorGradient != null ? colorGradient.Evaluate(i / (k_GradientWidth - 1f)) : Color.white;
                        pixels[i] = c.linear;
                    }
                    m_GradientTexture.SetPixels(pixels);
                    m_GradientTexture.Apply(false);
                    m_GradientDirty = false;
                }
                return m_GradientTexture;
            }
        }

        public Vector3 PatternOriginPosition => patternOrigin != null ? patternOrigin.position : transform.position;

        public Vector3 GradientCenterPosition => gradientCenter != null ? gradientCenter.position : transform.position;

        static Gradient DefaultGradient()
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.45f, 0.08f), 0f), // orange
                    new GradientColorKey(new Color(1f, 0.85f, 0.35f), 1f), // yellow
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return gradient;
        }

        public float WaterHeight
        {
            get
            {
                if (waterSurface != null)
                    return waterSurface.position.y;
                if (waterArea != null)
                    return waterArea.bounds.max.y;
                float face = mode == Mode.Underwater ? 0.5f : -0.5f;
                return transform.TransformPoint(new Vector3(0f, face, 0f)).y;
            }
        }

        public Bounds WorldBounds
        {
            get
            {
                Matrix4x4 m = transform.localToWorldMatrix;
                Vector3 center = m.GetColumn(3);
                Vector3 extents = new Vector3(
                    0.5f * (Mathf.Abs(m.m00) + Mathf.Abs(m.m01) + Mathf.Abs(m.m02)),
                    0.5f * (Mathf.Abs(m.m10) + Mathf.Abs(m.m11) + Mathf.Abs(m.m12)),
                    0.5f * (Mathf.Abs(m.m20) + Mathf.Abs(m.m21) + Mathf.Abs(m.m22)));
                return new Bounds(center, extents * 2f);
            }
        }

        public Light ResolveLight()
        {
            if (lightSource != null)
                return lightSource.isActiveAndEnabled ? lightSource : null;
            if (RenderSettings.sun != null && RenderSettings.sun.isActiveAndEnabled)
                return RenderSettings.sun;
            return FindBrightestDirectional();
        }

        static Light s_CachedSun;
        static float s_CachedSunTime = -100f;

        static Light FindBrightestDirectional()
        {
            if (s_CachedSun != null && s_CachedSun.isActiveAndEnabled && Time.realtimeSinceStartup - s_CachedSunTime < 2f)
                return s_CachedSun;
            if (s_CachedSun == null && Time.realtimeSinceStartup - s_CachedSunTime < 1f)
                return null;

            s_CachedSun = null;
            float best = -1f;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type != LightType.Directional || !light.isActiveAndEnabled)
                    continue;
                if (light.intensity > best)
                {
                    best = light.intensity;
                    s_CachedSun = light;
                }
            }
            s_CachedSunTime = Time.realtimeSinceStartup;
            return s_CachedSun;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.75f, 0.3f, 0.35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
        }

        void OnDrawGizmosSelected()
        {
            // Water plane inside the box footprint.
            Bounds b = WorldBounds;
            float h = WaterHeight;
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.8f);
            Gizmos.DrawWireCube(new Vector3(b.center.x, h, b.center.z), new Vector3(b.size.x, 0f, b.size.z));
        }
    }
}
