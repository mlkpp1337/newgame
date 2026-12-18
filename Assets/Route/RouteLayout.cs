using System.Collections.Generic;
using UnityEngine;
namespace Route
{
    // Coordinates are x and forward metres. Godot's negative Z becomes positive Z.
    public sealed class RouteLayout
    {
        public sealed class Lot
        {
            public string Kind;
            public int Strip,Side,Units,Style;
            public float X,Z,Depth;
            public bool Reserved(float x,float z)
            {
                float depth=Side*(X-x);
                bool station=Kind=="Station";
                return Mathf.Abs(z-Z)<(station?21:17) && depth> (station?-17:-11) && depth<Depth+4;
            }
        }
        public readonly List<Vector2> Points=new(){new(0,40),new(0,160),new(0,180)};
        public readonly List<(int,int)> Edges=new(){(1,2)};
        public readonly List<Lot> Lots=new();
        public readonly int Seed;
        public float Bypass=>Points[8].x;
        public RouteLayout(int seed)
        {
            Seed=seed;
            var r=new RouteRandom((uint)seed);
            for(int side=-1;side<=1;side+=2){
                int i=Points.Count;
                float x=side*r.Range(17,23);
                Points.Add(new(x,-r.Range(-84,-78)));
                Points.Add(new(x,-r.Range(-122,-116)));
                Edges.Add((0,i));Edges.Add((i,i+1));Edges.Add((i+1,1));
            }
            if(r.Int(0,1)==1)Edges.Add((0,1));
            float bypass=r.Range(22,26)*(r.Int(0,1)==1?-1:1);
            Points.AddRange(new Vector2[]{new(0,200),new(bypass,240),new(bypass,294),new(0,338),new(0,394)});
            Edges.AddRange(new (int,int)[]{(2,7),(7,8),(8,9),(9,10),(7,10),(10,11)});
            Place(1,"Fuel");Place(2,"Village");Place(3,"Grid");Place(4,"Motel");Place(9,"Station");
        }
        void Place(int id,string kind)
        {
            var r=new RouteRandom(RouteRandom.Hash(Seed,id,true));
            int side=r.Int(0,1)==1?1:-1;
            int z=id==4?r.Int(172,177):id*40+r.Int(17,23);
            float outer=0,access=0;
            foreach(var (i,j) in Edges){
                var a=Points[i];var b=Points[j];
                if(a.y>z+13||b.y<z-13)continue;
                for(int dz=-13;dz<=13;dz+=13){
                    float x=side*Mathf.Lerp(a.x,b.x,(z+dz-a.y)/(b.y-a.y));
                    outer=Mathf.Max(outer,x);
                    if(dz==0&&a.y<=z&&z<=b.y)access=Mathf.Max(access,x);
                }
            }
            float setback=Mathf.Ceil(outer)+14;
            Lots.Add(new Lot{Strip=id,Kind=kind,Side=side,X=side*setback,Z=z,Depth=setback-access,
                Units=id==2?r.Int(2,3):id==4?r.Int(3,4):1,Style=r.Int(0,2)});
        }
        public float Distance(Vector2 p)
        {
            float best=float.MaxValue;
            foreach(var (i,j) in Edges){
                var a=Points[i];var v=Points[j]-a;
                float t=Mathf.Clamp01(Vector2.Dot(p-a,v)/v.sqrMagnitude);
                best=Mathf.Min(best,(p-a-v*t).sqrMagnitude);
            }
            return Mathf.Sqrt(best);
        }
    }
}
