using System;
using UnityEngine;

namespace Game
{
    public sealed class MovementMotor : MonoBehaviour
    {
        public MovementSettings settings;
        public event Action<bool> MotionChanged;
        private bool moving;

        // Only the active simulation driver supplies ticks and elapsed time.
        public void Step(Vector2 input, float delta)
        {
            if (!float.IsFinite(input.x) || !float.IsFinite(input.y)) return;
            Vector2 offset = Vector2.ClampMagnitude(input, 1) * (settings.speed * delta);
            Vector3 previous = transform.position;
            float limit = settings.arenaLimit;
            Vector3 next = new Vector3(Mathf.Clamp(previous.x + offset.x, -limit, limit),
                previous.y, Mathf.Clamp(previous.z + offset.y, -limit, limit));
            transform.position = next;
            bool active = next != previous;
            if (active == moving) return;
            moving = active;
            MotionChanged?.Invoke(active);
        }
    }
}
