using UnityEngine;

namespace ParfenovGames.WaterCaustics.Demo
{
    /// <summary>Slow camera move for demo scenes and store videos: orbit around a target or glide between two points.</summary>
    [ExecuteAlways]
    public sealed class DemoCamera : MonoBehaviour
    {
        public enum Motion { Orbit, Glide }

        public Motion motion = Motion.Orbit;
        public Vector3 target;

        [Header("Orbit")]
        public float radius = 10f;
        public float height = 3f;
        [Tooltip("Degrees per second.")]
        public float orbitSpeed = 4f;
        [Tooltip("Swing back and forth within this arc (degrees) instead of a full circle. 0 = full circle.")]
        public float orbitArc = 70f;
        public float startAngle = 180f;

        [Header("Glide")]
        public Vector3 from;
        public Vector3 to;
        [Tooltip("Seconds from one end to the other.")]
        public float glideTime = 20f;

        [Header("Feel")]
        [Tooltip("Small hand-held sway, metres.")]
        public float sway = 0.05f;

        void LateUpdate()
        {
            float t = Application.isPlaying ? Time.time : 0f; // Edit Mode: the start pose
            Vector3 position;
            if (motion == Motion.Orbit)
            {
                float angle = orbitArc > 0f
                    ? startAngle + Mathf.Sin(t * orbitSpeed / Mathf.Max(orbitArc, 1f)) * orbitArc * 0.5f
                    : startAngle + t * orbitSpeed;
                float a = angle * Mathf.Deg2Rad;
                position = target + new Vector3(Mathf.Sin(a) * radius, height, Mathf.Cos(a) * radius);
            }
            else
            {
                float k = 0.5f - 0.5f * Mathf.Cos(t / Mathf.Max(glideTime, 0.01f) * Mathf.PI);
                position = Vector3.Lerp(from, to, k);
            }

            position += new Vector3(Mathf.PerlinNoise(t * 0.2f, 0f) - 0.5f, Mathf.PerlinNoise(0f, t * 0.2f) - 0.5f, 0f) * (sway * 2f);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        }
    }
}
