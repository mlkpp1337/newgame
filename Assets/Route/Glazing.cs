using UnityEngine;
namespace Route
{
    internal static class Glazing
    {
        public static Material Create()=>new Material(Resources.Load<Shader>("ClearPane"));
        public static void Fit(MeshRenderer renderer,Material glass)
        {
            renderer.sharedMaterial=glass;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;
        }
        public static void Pane(Transform parent,Material glass,Vector3 at,Vector3 size,float tilt=0)
        {
            var panel=GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name="Glass";
            var collider=panel.GetComponent<Collider>();
            collider.enabled=false;Object.Destroy(collider);
            panel.transform.SetParent(parent,false);
            panel.transform.localPosition=at;
            panel.transform.localScale=size;
            panel.transform.localRotation=Quaternion.Euler(tilt,0,0);
            Fit(panel.GetComponent<MeshRenderer>(),glass);
        }
    }
}
