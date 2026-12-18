using UnityEngine;
namespace Route
{
    // Spring and damper along the side rail, with a swept leading edge.
    public sealed class SlidingDoor:MonoBehaviour
    {
        VanMotor van;
        public const float Back=-1.17f,Front=.61f;
        public int Side=>transform.localPosition.x<0?-1:1;
        public bool Clear=>transform.localPosition.z<Back+.08f && !Blocked;
        float speed;
        public bool Blocked {get;private set;}
        public void Setup(VanMotor owner){van=owner;}
        void FixedUpdate()=>Step(Time.fixedDeltaTime);
        public void Step(float dt)
        {
            var p=transform.localPosition;
            float goal=van.OpenSide==Side?Back:Front;
            float accel=100*(goal-p.z)-17*speed-Vector3.Dot(Physics.gravity,-van.transform.forward);
            speed=Mathf.Clamp(speed+accel*dt,-4,4);
            float dz=Mathf.Clamp(p.z+speed*dt,Back,Front)-p.z;
            if(Mathf.Abs(goal-p.z)<.002f){speed=0;dz=goal-p.z;}
            float side=Mathf.Sign(p.x);
            Vector3 edge=p+new Vector3(side*.035f,.43f,Mathf.Sign(dz)*1.21f+.5f*dz);
            Blocked=Mathf.Abs(dz)>.00001f&&Physics.CheckBox(van.transform.TransformPoint(edge),
                new Vector3(.092f,.69f,.012f+Mathf.Abs(dz)*.5f),van.transform.rotation,1,QueryTriggerInteraction.Ignore);
            if(Blocked){speed=0;return;}
            p.z+=dz;p.x=side*(1.035f+.15f*Mathf.Clamp01((Front-p.z)*9));transform.localPosition=p;
        }
    }
}

