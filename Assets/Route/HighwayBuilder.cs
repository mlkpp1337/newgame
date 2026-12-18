using UnityEngine;

namespace Route
{
    internal sealed class HighwayBuilder
    {
        readonly RouteLayout map;
        readonly HighwayParts art;
        public HighwayBuilder(RouteLayout map,HighwayParts art){this.map=map;this.art=art;}

        public GameObject Strip(Transform parent,int id)
        {
            var root=HighwayParts.Child(parent,"Strip_"+id,Vector3.zero);
            int start=id*40,end=start+40;
            new RouteTerrain(map,art,root,start);
            foreach(var (i,j) in map.Edges){
                var a=map.Points[i];var b=map.Points[j];
                if(b.y<=start||a.y>=end)continue;
                Vector2 Clip(int z)=>Vector2.Lerp(a,b,(z-a.y)/(b.y-a.y));
                var from=Clip(start);var to=Clip(end);
                var center=(from+to)*.5f;
                var yaw=Quaternion.LookRotation(new Vector3(b.x-a.x,0,b.y-a.y));
                var road=art.Box(root,new(center.x,-.1f,center.y),new(10,.2f,(to-from).magnitude+5),"27343d",true,yaw);
                road.name="Pavement";
                for(int k=5;k<(int)(b-a).magnitude-3;k+=4){
                    var p=Vector2.MoveTowards(a,b,k);
                    if(p.y>=start&&p.y<end)art.Box(root,new(p.x,.006f,p.y),new(.13f,.01f,2),"c8a357",false,yaw);
                }
            }
            if(id==6)River(root);
            if(id==4){
                art.Box(root,new(5.7f,2,187),new(.14f,4,.14f),"313538");
                art.Box(root,new(2.2f,4.27f,187),new(7.39f,1.54f,.15f),"1c453c");
                art.Sign(root,new(2.2f,4.27f,186.9f),(map.Bypass<0?"↖":"↗")+"  ОБЪЕЗД     /     ↑  ПЛАТНЫЙ МОСТ\nСТАНЦИЯ   •   190 м",.0039f,new Color(1.98f,1.67f,1.26f));
            }
            foreach(var lot in map.Lots)if(lot.Strip==id)Building(root,lot);
            return root.gameObject;
        }
        void River(Transform root)
        {
            art.Box(root,new(0,-1.57f,260),new(110,.04f,23),"132c34");
            art.Assemble(root,"Toll",new(0,0,260));
            art.Assemble(root,"Bypass",new(map.Bypass,0,260));
            float west=Mathf.Min(0,map.Bypass),east=Mathf.Max(0,map.Bypass);
            foreach(float z in new[]{243.6f,276.4f}){
                void Rail(float left,float right){
                    art.Box(root,new((left+right)*.5f,.63f,z),new(right-left,.19f,.14f),"606d70",true);
                    for(float x=left;x<=right;x+=2)art.Box(root,new(x,.33f,z),new(.12f,.88f,.12f),"36424a");
                }
                Rail(-55,west-5);Rail(west+5,east-5);Rail(east+5,55);
            }
        }
        void Building(Transform root,RouteLayout.Lot lot)
        {
            var building=HighwayParts.Child(root,lot.Kind,new(lot.X,0,lot.Z));
            building.localRotation=Quaternion.Euler(0,90*lot.Side,0);
            art.Box(building,new(0,-.12f,(7-lot.Depth)/2),new(26,.2f,lot.Depth+7),"39434a",true);
            bool village=lot.Kind=="Village";
            for(int i=0;i<lot.Units;i++){
                float x=(i-(lot.Units-1)*.5f)*(village?9:6);
                string key=village?"Cabin"+((lot.Style+i)%3):"Room"+lot.Style;
                art.Assemble(building,key,new(x,0,0));
                art.Rooms.Furnish(building,new(x,0,0),lot.Kind,lot.Style+i);
                if(lot.Kind=="Motel"){
                    var upstairs=new Vector3(x,3.21f,0);
                    art.Assemble(building,key,upstairs);
                    art.Rooms.Furnish(building,upstairs,lot.Kind,lot.Style+i+1);
                }
                if(lot.Kind=="Motel")art.Sign(building,new(x+1.5f,2.45f,-.13f),(101+i).ToString(),.004f,new Color(2,1.77f,1.27f));
            }
            if(lot.Kind!="Station")
                art.Assemble(building,lot.Kind=="Motel"?"Motel"+lot.Units+lot.Style:lot.Kind,Vector3.zero);
        }
    }
}

