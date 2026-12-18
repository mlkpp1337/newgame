using UnityEngine;
namespace Route
{
    public sealed class RoadStream : MonoBehaviour
    {
        public Transform observer;
        public Transform van;
        public GameObject[] strips;
        [Min(0),Tooltip("0 — новая карта при каждом запуске. Положительное число повторяет маршрут.")]
        public int fixedSeed;
        public RouteLayout Layout {get;private set;}
        HighwayParts art;
        HighwayBuilder builder;
        RouteDriver driver;
        void Awake()
        {
            int seed=fixedSeed>0?fixedSeed:1+(int)((uint)System.Guid.NewGuid().GetHashCode()%2147483647u);
            driver=observer.GetComponent<RouteDriver>();
            driver.Seed=seed;
            art=new HighwayParts(transform);
            // The original strips are editor previews and the source of shared materials and vegetation.
            foreach(var preview in strips){preview.SetActive(false);Destroy(preview);}
            strips=new GameObject[11];
            driver.pumps=System.Array.Empty<Transform>();
            Layout=new RouteLayout(seed);
            builder=new HighwayBuilder(Layout,art);
            Debug.Log($"Highway seed {seed} | bypass {Layout.Bypass:F2} m");
            Refresh();
        }
        void Load(int index)
        {
            strips[index]=builder.Strip(transform,index-1);
            if(index==2)driver.pumps=art.Pumps.ToArray();
        }
        void Release(int index)
        {
            var strip=strips[index];
            if(index==2){driver.pumps=System.Array.Empty<Transform>();art.Pumps.Clear();}
            strip.SetActive(false);
            Destroy(strip.GetComponentInChildren<MeshCollider>(true).sharedMesh);
            Destroy(strip);
            strips[index]=null;
        }
        public void Refresh()
        {
            int pending=-1;
            float nearest=float.PositiveInfinity;
            for(int i=0;i<strips.Length;i++){
                float center=i*40-20;
                float gap=Mathf.Min(Mathf.Abs(observer.position.z-center),Mathf.Abs(van.position.z-center))-20;
                if(builder==null){
                    strips[i].SetActive(gap<=(strips[i].activeSelf?70:55));
                    continue;
                }
                if(strips[i]){
                    if(gap>70)Release(i);
                }else if(gap<=3)Load(i);
                else if(gap<=55&&gap<nearest){nearest=gap;pending=i;}
            }
            if(pending>=0)Load(pending);
        }
        void LateUpdate()=>Refresh();
        void OnDestroy()
        {
            if(art==null)return;
            foreach(var strip in strips)if(strip && strip.GetComponentInChildren<MeshCollider>(true) is MeshCollider ground)Destroy(ground.sharedMesh);
            art.Dispose();
        }
    }
}

