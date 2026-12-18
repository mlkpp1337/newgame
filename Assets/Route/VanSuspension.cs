using UnityEngine;
namespace Route
{
    // Each tyre applies its forces at the contact patch. Local +Z is forward.
    public sealed class VanSuspension:MonoBehaviour
    {
        public Rigidbody Body {get;private set;}
        readonly float[] ride={.4f,.4f,.4f,.4f};
        public float Height(int i)=>ride[i];
        public float Turn {get;private set;}
        public void Setup()
        {
            Body=gameObject.AddComponent<Rigidbody>();
            Body.mass=2150;Body.centerOfMass=new Vector3(0,.83f,0);
            Body.interpolation=RigidbodyInterpolation.Interpolate;
            Body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            Body.angularDamping=.85f;
            Body.inertiaTensor=new Vector3(5800,5900,2000);
        }
        public void Tick(float target,float steering,bool braking,bool flat,bool coasting)
        {
            var up=transform.up;
            float speed=Vector3.Dot(Body.linearVelocity,transform.forward);
            Turn=steering*Mathf.Lerp(37,19,Mathf.Abs(speed)/13);
            for(int i=0;i<4;i++){
                bool front=i%2==0;
                float radius=flat&&i==0?.285f:.4f;
                var origin=transform.TransformPoint(new Vector3(i<2?-1:1,1,front?1.65f:-1.65f));
                if(!Physics.Raycast(origin,-up,out var hit,.77f+radius,1,QueryTriggerInteraction.Ignore)){
                    ride[i]=.23f;continue;
                }
                ride[i]=Mathf.Clamp(1-hit.distance+radius,.23f,.63f);
                var velocity=Body.GetPointVelocity(hit.point);
                float compression=.73f+radius-hit.distance;
                float load=Mathf.Clamp(compression*41000-Vector3.Dot(velocity,up)*5200,0,24000);
                var forward=Vector3.ProjectOnPlane(Quaternion.AngleAxis(front?Turn:0,up)*transform.forward,hit.normal).normalized;
                var right=Vector3.Cross(hit.normal,forward);
                float longitudinal=Vector3.Dot(velocity,forward);
                float side=Vector3.Dot(velocity,right);
                float maxAccel=braking||longitudinal*target<0?12:5;
                // With the ignition off the drivetrain is disengaged. Only rolling resistance remains.
                float drive=coasting ? -Mathf.Clamp(longitudinal*2,-.25f,.25f)
                    : Mathf.Clamp((target-longitudinal)*5,-maxAccel,maxAccel);
                var traction=(forward*drive-right*side*11)*(.25f*Body.mass);
                float grip=flat&&i==0?.46f:1.05f;
                Body.AddForceAtPosition(up*load+Vector3.ClampMagnitude(traction,load*grip),hit.point);
            }
            var v=Body.linearVelocity;
            Body.AddForce(-v*v.magnitude*1.6f);
        }
    }
}

