using UnityEngine;
using UnityEngine.InputSystem;

namespace Game
{
    [RequireComponent(typeof(MovementMotor))]
    public sealed class LocalMovement : MonoBehaviour
    {
        public InputActionAsset controls;
        private MovementMotor motor;
        private InputAction move;

        private void Awake()
        {
            motor = GetComponent<MovementMotor>();
            move = controls.FindAction("Player/Move", true).Clone();
        }

        private void OnEnable() => move.Enable();
        private void FixedUpdate() => motor.Step(move.ReadValue<Vector2>(), Time.fixedDeltaTime);
        private void OnDisable() => move.Disable();
        private void OnDestroy() => move.Dispose();
    }
}
