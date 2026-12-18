using System;
using System.IO;
using UnityEngine;
namespace Route
{
    public static class LayoutTest
    {
        public static void Run(){
            int count=0;
            foreach(string line in File.ReadLines(Application.dataPath+"/Route/Editor/GodotLayouts.txt")){
                var cells=line.Split(' ');
                var g=new RouteLayout(int.Parse(cells[0]));
                int k=1;
                void Check(double v){
                    double expected=double.Parse(cells[k],System.Globalization.CultureInfo.InvariantCulture);
                    if(Math.Abs(v-expected)>.0001)throw new Exception($"Seed {g.Seed} field {k}: {v} expected {expected}");
                    k++;
                }
                Check(g.Bypass);Check(g.Edges.Count);Check(RouteRandom.Hash(g.Seed,0));Check(RouteRandom.Hash(g.Seed,1,true));
                foreach(var p in g.Points){Check(p.x);Check(p.y);}
                foreach(var l in g.Lots){Check(l.X);Check(l.Z);Check(l.Depth);Check(l.Units);Check(l.Style);}
                count++;
            }
            Debug.Log("MATCHED "+count);
        }
    }
}

