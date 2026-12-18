using UnityEngine;

namespace Game
{
    [CreateAssetMenu(menuName = "Game/Movement Settings")]
    public sealed class MovementSettings : ScriptableObject
    {
        [Min(0)] public float speed = 5f;
        [Min(1)] public float arenaLimit = 5.4f;
    }
}
