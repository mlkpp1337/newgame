using UnityEngine;
using System.Collections.Generic;
namespace Route
{
    public sealed class VanView:MonoBehaviour
    {
        readonly Dictionary<string,Transform> parts=new();
        VanMotor motor;
        VanCargo cargo;
        AudioSource engine, horn;
        float sweep,honk;

        readonly Quaternion[] initial=new Quaternion[4];
        float roll;
        public DriverHands Hands {get;private set;}
        AudioSource Tone(int hz,float volume)
        {
            var source=gameObject.AddComponent<AudioSource>();
            source.loop=true;source.volume=volume;source.playOnAwake=false;
            var samples=new float[22050];
            for(int i=0;i<samples.Length;i++){
                float t=2*Mathf.PI*i/samples.Length;
                samples[i]=.302f*(Mathf.Sin(t*hz)+.55f*Mathf.Sin(t*hz*2)+.25f*Mathf.Sin(t*(hz+5)));
            }
            source.clip=AudioClip.Create("Van "+hz,22050,1,22050,false);
            source.clip.SetData(samples,0);
            return source;
        }
        void Awake()
        {
            gameObject.AddComponent<VanExterior>();
            gameObject.AddComponent<RearMirror>();
            foreach(var t in GetComponentsInChildren<Transform>(true))parts[t.name]=t;
            motor=GetComponent<VanMotor>();cargo=GetComponent<VanCargo>();
            for(int i=0;i<4;i++)initial[i]=parts["wheels"+i].localRotation;
            for(int i=0;i<2;i++)parts["doors"+i].gameObject.AddComponent<SlidingDoor>().Setup(motor);
            Hands=gameObject.AddComponent<DriverHands>();
            Hands.Setup(parts["Steering"]);
            engine=Tone(45,.1f);horn=Tone(330,.25f);
            motor.Honked+=()=>honk=.55f;
        }
        void Update()
        {
            float dt=Time.deltaTime;
            if(engine.isPlaying!=motor.Engine){if(motor.Engine)engine.Play();else engine.Stop();}
            engine.pitch=.85f+Mathf.Abs(motor.Speed)*.12f;
            honk-=dt;
            if(honk>0&&!horn.isPlaying)horn.Play();
            if(honk<=0&&horn.isPlaying)horn.Stop();
            if(motor.Engine || sweep>0)sweep+=dt*3.9f;
            if(sweep>=Mathf.PI*2)sweep=motor.Engine?sweep%(2*Mathf.PI):0;
            roll=(roll+motor.Speed*dt/.4f*Mathf.Rad2Deg)%360;

            for(int i=0;i<4;i++){
                var tire=parts["wheels"+i];
                var at=tire.localPosition;at.y=motor.Suspension.Height(i);tire.localPosition=at;
                tire.localRotation=Quaternion.Euler(0,i%2==0?motor.Suspension.Turn:0,0)*Quaternion.Euler(roll,0,0)*initial[i];
            }
            for(int i=0;i<2;i++){

                parts["blades"+i].localRotation=Quaternion.Euler(0,0,-(.04f+.79f*(1-Mathf.Cos(sweep)))*Mathf.Rad2Deg);
                parts["lights"+i].gameObject.SetActive(motor.Lights);
                parts["lamps"+i].GetComponent<Renderer>().material.SetFloat("_Glow",motor.Lights?3:0);
                parts["signals"+i].gameObject.SetActive(motor.Steer*(2*i-1)>.3f&&Time.time%.76f<.38f);
            }

            parts["Cargo"].gameObject.SetActive(cargo.Count>0);
        }
    }
}





