using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
namespace Route
{
    public sealed class NightLighting:MonoBehaviour
    {
        Material sky;
        Transform van;
        void Start()
        {
            van=GetComponent<RouteDriver>().van.transform;
            sky=new Material(Resources.Load<Shader>("CloudDeck"));
            RenderSettings.skybox=sky;
            var cam=GetComponent<Camera>();
            cam.clearFlags=CameraClearFlags.Skybox;
            RenderSettings.fogColor=new Color32(47,68,83,255);
            RenderSettings.fogDensity=.019f;
            var data=cam.GetUniversalAdditionalCameraData();
            data.antialiasing=AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality=AntialiasingQuality.High;
            var volume=gameObject.AddComponent<Volume>();volume.priority=5;volume.isGlobal=true;
            var vignette=volume.profile.Add<Vignette>();vignette.intensity.Override(.23f);vignette.smoothness.Override(.56f);
            var grade=volume.profile.Add<ColorAdjustments>();
            grade.contrast.Override(11);grade.saturation.Override(-9);grade.postExposure.Override(.45f);
            foreach(var light in van.GetComponentsInChildren<Light>(true)){
                light.shadows=LightShadows.Soft;light.shadowStrength=.8f;
                light.shadowNearPlane=.18f;light.intensity=170;light.range=36;
                light.cullingMask=~(1<<2);
            }
        }
        void LateUpdate(){
            Shader.SetGlobalVector("_VanCenter",van.position);
            Shader.SetGlobalVector("_VanHeading",van.forward);
        }
        void OnDestroy(){if(sky)Destroy(sky);}
    }
}
