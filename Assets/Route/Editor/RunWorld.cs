using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System;
using System.IO;
namespace Route
{
    [InitializeOnLoad]
    public static class RunWorld
    {
        const string Key="Road.Verify";
        static int frame;
        static RunWorld(){EditorApplication.update+=Tick;}
        public static void Run(){
            if(!Application.isBatchMode)throw new InvalidOperationException("Batch mode only");
            LayoutTest.Run();
            EditorSceneManager.OpenScene("Assets/Route/Highway.unity");
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-seed8")>=0)
                UnityEngine.Object.FindFirstObjectByType<RoadStream>().fixedSeed=8;
            SessionState.SetBool(Key,true);
            EditorApplication.delayCall+=()=>EditorApplication.delayCall+=EditorApplication.EnterPlaymode;
        }
        static void Tick()
        {
            if(!SessionState.GetBool(Key,false)||!EditorApplication.isPlaying||Time.frameCount<3)return;
            try{
                if(++frame==5)Test();
                if(frame==10){SessionState.EraseBool(Key);EditorApplication.Exit(0);}
            }catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }
        static void Test()
        {
            var s=UnityEngine.Object.FindFirstObjectByType<RoadStream>();
            var motor=s.van.GetComponent<VanMotor>();
            Physics.simulationMode=SimulationMode.Script;
            var rb=motor.Suspension.Body;
            rb.interpolation=RigidbodyInterpolation.None;
            var layout=s.Layout;
            if(layout==null)throw new Exception("No map");
            void Drive(int ticks,float throttle,bool brake=false){
                for(int j=0;j<ticks;j++){
                    motor.Step(Vector2.up*throttle,brake,.02f);
                    Physics.Simulate(.02f);
                }
            }
            motor.Engine=true;Drive(158,1);
            float before=motor.Speed;
            motor.Engine=false;Drive(50,1);
            float coast=motor.Speed;
            motor.Engine=true;Drive(68,1);
            float rolling=motor.Speed;
            Drive(90,0,true);
            motor.Engine=false;Drive(60,0);
            motor.Engine=true;Drive(158,1);
            Debug.Log($"RESTART before {before:F2} coast {coast:F2} rolling {rolling:F2} from stop {motor.Speed:F2} flat {motor.Flat}");
            if(before<12.7f||coast<before-1||rolling<12.7f||motor.Speed<12.7f)throw new Exception("Ignition speed regression");
            motor.Engine=false;
            rb.position=new Vector3(-2.45f,0,-5);rb.rotation=Quaternion.identity;
            rb.linearVelocity=rb.angularVelocity=Vector3.zero;
            Physics.SyncTransforms();
            var sliders=motor.GetComponentsInChildren<SlidingDoor>();
            if(sliders.Length!=2)throw new Exception("Sliding door count");
            motor.OpenSide=sliders[0].Side;
            var obstacle=GameObject.CreatePrimitive(PrimitiveType.Cube);
            var slide=sliders[0].transform.localPosition;
            slide.z-=1.35f;
            obstacle.transform.position=motor.transform.TransformPoint(slide);
            obstacle.transform.localScale=new Vector3(.4f,.45f,.21f);
            Physics.SyncTransforms();
            for(int j=0;j<65;j++)sliders[0].Step(.02f);
            if(!sliders[0].Blocked)throw new Exception("Door obstruction");
            obstacle.SetActive(false);UnityEngine.Object.Destroy(obstacle);
            foreach(var door in sliders){
                motor.OpenSide=door.Side;
                for(int j=0;j<75;j++)foreach(var d in sliders)d.Step(.02f);
                foreach(var d in sliders)
                    if(d==door?!d.Clear:Mathf.Abs(d.transform.localPosition.z-SlidingDoor.Front)>.01f)
                        throw new Exception("Door side or travel");
            }
            motor.Open=false;
            for(int j=0;j<70;j++)foreach(var door in sliders)door.Step(.02f);
            foreach(var door in sliders)if(door.transform.localPosition.z<.59f)throw new Exception("Close slide");
            Debug.Log("SLIDERS PASS");
            int doorCount=0;
            foreach(var lot in layout.Lots){
                motor.transform.position=new Vector3(0,0,lot.Z);
                s.Refresh();
                var building=s.strips[lot.Strip+1].transform.Find(lot.Kind);
                if(!building)throw new Exception(lot.Kind);
                var doors=building.GetComponentsInChildren<SwingDoor>();
                if(doors.Length!=lot.Units*(lot.Kind=="Motel"?2:1))throw new Exception("Missing door "+lot.Kind);
                int panes=0;
                foreach(var r in building.GetComponentsInChildren<MeshRenderer>())if(r.sharedMaterial.shader.name=="Route/ClearPane")panes++;
                if(panes!=doors.Length*2)throw new Exception("Glass count "+lot.Kind+" "+panes);
                Physics.SyncTransforms();
                foreach(var door in doors)door.Set(true);
                for(int step=0;step<105;step++)Physics.Simulate(.02f);
                foreach(var door in doors){
                    if(door.Angle<76)throw new Exception("Blocked door "+lot.Kind+" "+door.Angle);
                    door.Set(false);
                }
                for(int step=0;step<105;step++)Physics.Simulate(.02f);
                foreach(var door in doors)if(Mathf.Abs(door.Angle)>6)throw new Exception("Closing "+lot.Kind);
                doorCount+=doors.Length;
                Debug.Log("LOT "+building.name+" "+building.position+" units "+lot.Units);
            }
            Debug.Log("HINGES PASS "+doorCount);
            for(int path=0;path<2;path++){
                motor.transform.SetPositionAndRotation(new Vector3(-2.45f,0,-5),Quaternion.identity);
                rb.linearVelocity=rb.angularVelocity=Vector3.zero;
                motor.Engine=true;motor.Refuel();
                int i=path==0?3:5;
                foreach(int node in new[]{0,i,i+1,1,2,7,8,9,10,11}){
                    var p=layout.Points[node];
                    Vector3 target=new Vector3(node==0?-2:path==0&&(node==8||node==9)?0:p.x,0,p.y);
                    for(int tick=0;tick<900&&motor.transform.position.z<target.z-3;tick++){
                        s.Refresh();Physics.SyncTransforms();
                        var d=motor.transform.InverseTransformPoint(target);
                        motor.Step(new Vector2(Mathf.Clamp(Mathf.Atan2(d.x,d.z)*2.2f,-1,1),.55f),false,.02f);
                        Physics.Simulate(.02f);
                    }
                    if(motor.transform.position.z<target.z-3||motor.Integrity<100)throw new Exception("Blocked "+node+" at "+motor.transform.position);
                }
                for(int j=0;j<65;j++){motor.Step(Vector2.zero,true,.02f);Physics.Simulate(.02f);}
                if(Mathf.Abs(motor.Speed)>.35f)throw new Exception("Brake");
                Debug.Log("DRIVE PASS "+path+" at "+motor.transform.position);
            }
            var fuel=layout.Lots[0];
            motor.transform.position=new Vector3(0,0,fuel.Z);s.Refresh();
            var cam=Camera.main;
            var pumps=cam.GetComponent<RouteDriver>().pumps;
            if(pumps.Length!=2 || Mathf.Abs(pumps[0].position.x-fuel.X+5*fuel.Side)>.01f)throw new Exception("Pumps");
            Debug.Log("PUMPS PASS");
            motor.transform.SetPositionAndRotation(new Vector3(-2.45f,.01f,-5),Quaternion.identity);
            Physics.SyncTransforms();
            var driver=cam.GetComponent<RouteDriver>();
            driver.SendMessage("LateUpdate");
            if((cam.transform.position-motor.transform.TransformPoint(new Vector3(-.53f,1.76f,.775f))).magnitude>.05f)throw new Exception("Cockpit");
            var hands=motor.GetComponent<DriverHands>();
            foreach(float steering in new[]{0f,-1f,1f,0f}){
                for(int tick=0;tick<40;tick++){motor.Step(new Vector2(steering,0),true,.02f);Physics.Simulate(.02f);}
                driver.SendMessage("LateUpdate");
                for(int i=0;i<2;i++){
                    Vector3 g=hands.Wheel.InverseTransformPoint(hands.Grip(i).position);
                    if(Mathf.Abs(g.magnitude-.189f)>.001f || Mathf.Abs(g.z)>.001f || g.x*(i*2-1)<.17f)
                        throw new Exception("Lost wheel grip");
                }
                if(steering*hands.Wheel.right.y>-.6f && steering!=0)throw new Exception("Steering axis");
            }
            Debug.Log("GRIP PASS");
            driver.Leave();
            driver.SendMessage("LateUpdate");
            if(Vector3.Distance(cam.transform.position,driver.walker.transform.position+Vector3.up*1.54f)>.02f ||
                UnityEngine.Object.FindFirstObjectByType<Traveller>().GetComponent<SkinnedMeshRenderer>().shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly)
                throw new Exception("First person");
            if(driver.Seated || UnityEngine.Object.FindFirstObjectByType<Traveller>().GetComponent<SkinnedMeshRenderer>().bones.Length!=15)throw new Exception("Traveller");
            driver.Enter();
            Debug.Log("TRAVELLER PASS");
            Physics.simulationMode=SimulationMode.FixedUpdate;
        }
    }
}












