using UnityEngine;

namespace Homestead
{
    // Lobby view: a slow drift between two framings of the house while nobody is in game.
    public sealed class LobbyOrbit : MonoBehaviour
    {
        public Vector3 target, from, to;
        public float period = 70;

        void LateUpdate()
        {
            float k = .5f - .5f * Mathf.Cos(Time.unscaledTime * Mathf.PI * 2 / period);
            transform.position = Vector3.Lerp(from, to, k);
            transform.rotation = Quaternion.LookRotation(target - transform.position);
        }
    }
}
