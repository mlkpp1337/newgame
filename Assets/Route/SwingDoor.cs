using UnityEngine;

namespace Route
{
    public sealed class SwingDoor:MonoBehaviour
    {
        HingeJoint hinge;
        public bool Open {get;private set;}
        public float Angle=>hinge.angle;
        public void Setup()
        {
            var body=gameObject.AddComponent<Rigidbody>();
            body.mass=32;body.angularDamping=2.2f;body.useGravity=false;
            body.interpolation=RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            hinge=gameObject.AddComponent<HingeJoint>();
            hinge.anchor=new Vector3(.88f,1.19f,0);
            hinge.axis=Vector3.up;
            hinge.limits=new JointLimits{min=-2,max=99,bounciness=.06f};
            hinge.useLimits=true;
            Set(false);
        }
        public void Set(bool value)
        {
            Open=value;
            hinge.spring=new JointSpring{spring=235,damper=94,targetPosition=value?91:0};
            hinge.useSpring=true;
            GetComponent<Rigidbody>().WakeUp();
        }
    }
}
