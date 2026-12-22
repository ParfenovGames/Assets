using UnityEngine;

namespace ParfenovGames.WaterCaustics.Demo
{
    /// <summary>Moves an object back and forth along a line and bobs it (boats, jellyfish, swimming objects).</summary>
    public sealed class DemoMover : MonoBehaviour
    {
        [Tooltip("Offset of the far end from the start position.")]
        public Vector3 travel = new Vector3(20f, 0f, 0f);
        [Tooltip("Seconds for one way.")]
        public float travelTime = 30f;
        [Tooltip("Turn to face the direction of travel.")]
        public bool faceTravel = true;

        [Header("Bob")]
        public float bobHeight = 0.05f;
        public float bobSpeed = 0.8f;
        public float rollDegrees = 2f;

        [Header("Pulse (scale)")]
        public float pulse = 0f;
        public float pulseSpeed = 1.2f;

        Vector3 m_Start;
        Vector3 m_Scale;
        Quaternion m_Rotation;
        float m_Seed;

        void OnEnable()
        {
            m_Start = transform.position;
            m_Scale = transform.localScale;
            m_Rotation = transform.rotation;
            m_Seed = Random.value * 100f;
        }

        void Update()
        {
            float t = Time.time + m_Seed;
            float phase = travelTime > 0f ? Mathf.PingPong(Time.time / travelTime, 1f) : 0f;
            float k = Mathf.SmoothStep(0f, 1f, phase);
            Vector3 position = m_Start + travel * k + Vector3.up * (Mathf.Sin(t * bobSpeed) * bobHeight);

            Quaternion rotation = m_Rotation;
            if (faceTravel && travel.sqrMagnitude > 1e-4f)
            {
                bool back = Mathf.Repeat(Time.time / Mathf.Max(travelTime, 0.01f), 2f) > 1f;
                Vector3 dir = new Vector3(travel.x, 0f, travel.z).normalized * (back ? -1f : 1f);
                if (dir.sqrMagnitude > 1e-4f)
                    rotation = Quaternion.LookRotation(dir, Vector3.up);
            }
            rotation *= Quaternion.Euler(0f, 0f, Mathf.Sin(t * bobSpeed * 0.7f) * rollDegrees);
            transform.SetPositionAndRotation(position, rotation);

            if (pulse > 0f)
            {
                float s = Mathf.Sin(t * pulseSpeed);
                transform.localScale = Vector3.Scale(m_Scale, new Vector3(1f + s * pulse, 1f - s * pulse, 1f + s * pulse));
            }
        }
    }
}
