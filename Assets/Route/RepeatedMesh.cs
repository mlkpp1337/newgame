using UnityEngine;
namespace Route
{
    public sealed class RepeatedMesh : MonoBehaviour
    {
        public Mesh mesh;
        public Material paint;
        public Matrix4x4[] instances;
        public void LateUpdate()
        {
            if(instances.Length>0)
                Graphics.RenderMeshInstanced(new RenderParams(paint) { shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off },mesh,0,instances);
        }
    }
}

