using UnityEngine;

namespace Prologue
{
    // Box area the director asks "who is here" about. No collider, so it never catches interaction rays.
    public sealed class PrologueZone : MonoBehaviour
    {
        public Vector3 size = new(4, 4, 4);

        public bool Contains(Vector3 world)
        {
            Vector3 local = transform.InverseTransformPoint(world);
            Vector3 half = size * .5f;
            return Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1, .6f, .1f, .35f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, size);
        }
    }
}
