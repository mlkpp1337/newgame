using UnityEngine;
using System;

namespace Route
{
    public sealed class VanMotor : MonoBehaviour
    {
        public float Speed {get; private set;}
        public float Steer {get; private set;}
        public float Fuel {get; private set;}=64;
        public float Integrity {get; private set;}=100;
        public bool Flat {get; private set;}
        public bool Engine, Lights;
        public int OpenSide {get;set;}
        public bool Open {get=>OpenSide!=0;set=>OpenSide=value?-1:0;}
        public bool IsClear(int side){
            foreach(var door in GetComponentsInChildren<SlidingDoor>())
                if(door.Side==side)return door.Clear;
            return false;
        }
        public bool Spare {get;private set;}=true;
        public bool Reserve {get;private set;}=true;
        public event Action<float> Crashed;
        public event Action Honked;
        public void Horn()=>Honked?.Invoke();
        public void Refuel(){ Fuel=100; Spare=Reserve=true; }
        public string Service(VanCargo cargo)
        {
            if(Fuel<1 && Reserve){Reserve=false; Fuel+=15;return "Резервная канистра  +15 л";}
            if(Flat && Spare){Flat=Spare=false;return "Запаска установлена";}
            if(Integrity<100 && cargo.UseKit()){ Integrity=Mathf.Min(100,Integrity+60);return "Ремонт завершён"; }
            return "Ремкомплект в багажнике • топливо и запаска на АЗС";
        }
        public VanSuspension Suspension {get;private set;}
        Vector3 safe;
        Quaternion facing;
        float lastImpact=-1;
        void Awake()
        {
            Suspension=gameObject.AddComponent<VanSuspension>();
            Suspension.Setup();
            safe=transform.position;facing=transform.rotation;
        }
        public void Step(Vector2 axis,bool brake,float dt)
        {
            var body=Suspension.Body;
            Speed=Vector3.Dot(transform.forward,body.linearVelocity);
            if(Fuel<=0 || Integrity<=0)Engine=false;
            if(Engine)Fuel=Mathf.Max(0,Fuel-dt*(.018f+Mathf.Abs(Speed)*.12f));
            axis=Vector2.ClampMagnitude(axis,1);
            float target=Engine&&!brake?axis.y*(axis.y>0?(Flat?4:13):5):0;
            Steer=Mathf.MoveTowards(Steer,axis.x,dt*3);
            if(Mathf.Abs(Speed)>.15f)Open=false;
            var p=body.position;
            if(p.z>395||p.z< -35||Mathf.Abs(p.x)>51||p.y< -5||transform.up.y<.15f){
                Impact(Mathf.Abs(Speed));
                body.position=safe;body.rotation=facing;
                body.linearVelocity=body.angularVelocity=Vector3.zero;Speed=0;
                return;
            }
            if((p-safe).sqrMagnitude>9&&transform.up.y>.96f&&p.y>-.4f&&Mathf.Abs(p.x)<48&&p.z<392&&p.z> -32){
                safe=p;facing=Quaternion.Euler(0,transform.eulerAngles.y,0);
            }
            if(Engine && Mathf.Abs(axis.y)>.01f && body.IsSleeping())body.WakeUp();
            Suspension.Tick(target,Steer,brake,Flat,!Engine && !brake);
        }
        void OnCollisionEnter(Collision c)
        {
            if(c.contactCount>0)Impact(Mathf.Abs(Vector3.Dot(c.relativeVelocity,c.GetContact(0).normal)));
        }
        void Impact(float impact)
        {
            if(impact<=3||Time.time-lastImpact<.35f)return;
            lastImpact=Time.time;
            Integrity=Mathf.Max(0,Integrity-impact*2.5f);
            Flat|=impact>10;
            Crashed?.Invoke(impact);
        }
    }
}

