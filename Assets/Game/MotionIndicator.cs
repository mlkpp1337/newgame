using UnityEngine;

namespace Game
{
    [RequireComponent(typeof(MovementMotor))]
    public sealed class MotionIndicator : MonoBehaviour
    {
        public GameObject indicator;
        private void OnEnable() => GetComponent<MovementMotor>().MotionChanged += Show;
        private void OnDisable() => GetComponent<MovementMotor>().MotionChanged -= Show;
        private void Show(bool moving) => indicator.SetActive(moving);
    }
}
