using UnityEngine;

namespace ParfenovGames.WaterCaustics
{
    /// <summary>
    /// Put on a water mesh with the "ParfenovGames/Water Caustics Surface" material.
    /// Aligns the ripples with a Water Caustics Volume (same pattern origin and tile size),
    /// so the waves on the water and the caustics they cast move together.
    /// </summary>
    [ExecuteAlways, RequireComponent(typeof(Renderer))]
    [AddComponentMenu("Water Caustics/Water Caustics Surface")]
    public sealed class WaterCausticsSurface : MonoBehaviour
    {
        static readonly int s_SurfaceParams = Shader.PropertyToID("_SurfaceParams");

        [Tooltip("Volume to follow (pattern origin and tile size). Empty: the first active volume.")]
        public WaterCausticsVolume volume;

        Renderer m_Renderer;
        MaterialPropertyBlock m_Block;

        void OnEnable() => Apply();
        void OnValidate() => Apply();
        void LateUpdate() => Apply();

        void OnDisable()
        {
            if (m_Renderer != null)
                m_Renderer.SetPropertyBlock(null);
        }

        void Apply()
        {
            if (m_Renderer == null)
                m_Renderer = GetComponent<Renderer>();
            if (m_Renderer == null)
                return;

            var target = volume;
            if (target == null && WaterCausticsVolume.Active.Count > 0)
                target = WaterCausticsVolume.Active[0];
            if (target == null)
                return; // keep the material's own values

            Vector3 origin = target.PatternOriginPosition;
            m_Block ??= new MaterialPropertyBlock();
            m_Renderer.GetPropertyBlock(m_Block);
            m_Block.SetVector(s_SurfaceParams, new Vector4(origin.x, origin.z, Mathf.Max(target.tileSize, 0.01f), 0f));
            m_Renderer.SetPropertyBlock(m_Block);
        }
    }
}
