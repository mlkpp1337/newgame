using UnityEngine;
using UnityEngine.InputSystem;

namespace Route
{
    public sealed class RouteDriver:MonoBehaviour
    {
        public VanMotor van;
        public int Seed {get;set;}
        public Transform[] pumps;
        public CharacterController walker;
        public InputActionAsset controls;
        public bool Seated {get;private set;}=true;
        InputAction move;
        VanCargo cargo;
        bool brake;
        Traveller player;
        VanView view;
        SwingDoor nearby;
        bool low;
        int seat;
        Vector2 input,look,offset;
        float vertical,until;
        string message;
        static readonly Vector3[] Seats={new(-.53f,1.76f,.775f),new(.53f,1.76f,.87f),new(-.53f,1.76f,-.65f),new(.53f,1.76f,-.65f)};
        void Awake()
        {
            gameObject.AddComponent<NightLighting>();
            view=van.GetComponent<VanView>();
            GetComponent<Camera>().fieldOfView=74;
            player=new GameObject("Traveller").AddComponent<Traveller>();
            cargo=van.GetComponent<VanCargo>();
            move=controls.FindAction("Player/Move",true).Clone();
            move.Enable();
            walker.gameObject.SetActive(false);
            Cursor.lockState=CursorLockMode.Locked;
            van.Crashed+=impact=>Say("Удар  •  −"+(impact*2.5f).ToString("0")+"%");
        }
        void OnDestroy(){move?.Dispose();Cursor.lockState=CursorLockMode.None;}
        void Say(string text){message=text;until=Time.time+3;}
        void FixedUpdate()=>van.Step(Seated&&seat==0?input:Vector2.zero,!Seated||seat!=0||brake,Time.fixedDeltaTime);
        void Update()
        {
            var k=Keyboard.current;var m=Mouse.current;
            if(k==null)return;
            if(k.escapeKey.wasPressedThisFrame) Cursor.lockState=CursorLockMode.None;
            if(m!=null && m.leftButton.wasPressedThisFrame) Cursor.lockState=CursorLockMode.Locked;
            input=move.ReadValue<Vector2>();brake=k.leftShiftKey.isPressed;
            if(m!=null && Cursor.lockState==CursorLockMode.Locked){
                var d=m.delta.ReadValue()*.105f;
                look.x+=d.x;look.y=Mathf.Clamp(look.y-d.y,-73,75);
            }
            if(Seated){
                if(k.eKey.wasPressedThisFrame){Leave();return;}
                if(k.rKey.wasPressedThisFrame && Mathf.Abs(van.Speed)<.15f)van.OpenSide=van.Open?0:(seat%2==0?-1:1);
                if(k.tabKey.wasPressedThisFrame && Mathf.Abs(van.Speed)<.5f){
                    seat=(seat+1)%4; offset=look=Vector2.zero;
                }
                if(k.spaceKey.wasPressedThisFrame){
                    if(seat!=0){seat=0;offset=Vector2.zero;}
                    else{van.Engine=!van.Engine;van.Open=false;}
                }
                if(seat!=0){
                    offset+=input*Time.deltaTime*1.25f;
                    offset=new Vector2(Mathf.Clamp(offset.x,-.27f,.27f),Mathf.Clamp(offset.y,-.14f,.28f));
                    return;
                }
                if(m?.leftButton.wasPressedThisFrame==true||k.fKey.wasPressedThisFrame)van.Lights=!van.Lights;
                if(m?.rightButton.wasPressedThisFrame==true||k.hKey.wasPressedThisFrame)van.Horn();
            }else{
                if(k.rKey.wasPressedThisFrame && NearVan() && Mathf.Abs(van.Speed)<.15f)van.OpenSide=SideOpen()?0:Side();
                low=k.leftCtrlKey.isPressed;
                walker.height=low?1.24f:1.78f;
                walker.center=Vector3.up*(walker.height*.5f);
                nearby=FindDoor();
                if(walker.isGrounded)vertical=k.spaceKey.wasPressedThisFrame?5:-2;
                vertical-=18*Time.deltaTime;
                Vector3 direction=Quaternion.Euler(0,look.x,0)*new Vector3(input.x,0,input.y);
                walker.Move((direction*(low?2:brake?7:4)+Vector3.up*vertical)*Time.deltaTime);
                if(walker.transform.position.y< -7 || Mathf.Abs(walker.transform.position.x)>54.5f || walker.transform.position.z>399 || walker.transform.position.z< -39)Enter();
                else if(k.eKey.wasPressedThisFrame) Use(low,brake);
            }
        }
        SwingDoor FindDoor()
        {
            var origin=walker.transform.position+Vector3.up;
            SwingDoor door=null;
            float best=2.25f;
            foreach(var c in Physics.OverlapSphere(origin,2.2f,1)){
                var d=c.GetComponentInParent<SwingDoor>();
                if(!d)continue;
                var to=c.ClosestPoint(origin)-origin;
                float score=to.magnitude-.4f*Vector3.Dot(to.normalized,transform.forward);
                if(score<best){best=score;door=d;}
            }
            return door;
        }
        bool NearPump()
        {
            foreach(var pump in pumps)if(pump && Vector3.Distance(walker.transform.position+Vector3.up,pump.position)<2.5f)return true;
            return false;
        }
        bool NearVan()=>Vector3.Distance(van.GetComponent<BoxCollider>().ClosestPoint(walker.transform.position+Vector3.up),walker.transform.position+Vector3.up)<1.65f;
        int Side()=>van.transform.InverseTransformPoint(walker.transform.position).x<0?-1:1;
        bool SideOpen()=>van.OpenSide==Side();
        bool Rear()=>van.transform.InverseTransformPoint(walker.transform.position).z< -2.55f;
        void Use(bool service,bool load)
        {
            if(nearby){nearby.Set(!nearby.Open);return;}
            if(NearPump()){
                if(van.Engine||Vector3.Distance(van.transform.position,walker.transform.position)>12)Say("Подгоните автобус к колонке и заглушите мотор");
                else{van.Refuel();Say("Полный бак, канистра и запаска");}
                return;
            }
            if(!NearVan()||Mathf.Abs(van.Speed)>.5f)return;
            if(service)Say(van.Service(cargo));
            else if(Rear())Say(cargo.Transfer(load));
            else if(!SideOpen())van.OpenSide=Side();
            else if(!van.IsClear(Side()))Say("Дождитесь открытия двери или освободите проём");
            else Enter();
        }
        public void Enter()
        {
            van.Open=false;walker.gameObject.SetActive(false);Seated=true;seat=0;look=offset=Vector2.zero;
        }
        public void Leave()
        {
            if(Mathf.Abs(van.Speed)>.5f){Say("Для выхода остановите микроавтобус");return;}
            int preferred=seat%2==0?-1:1;
            foreach(int side in new[]{preferred,-preferred}){
                Vector3 p=van.transform.TransformPoint(new Vector3(side*1.95f,0, .82f));
                if(!Physics.Raycast(p+Vector3.up*.75f,Vector3.down,out var hit,1.75f,1))continue;
                p.y=hit.point.y+.08f;
                if(Physics.CheckCapsule(p+Vector3.up*.32f,p+Vector3.up*1.46f,.31f,1))continue;
                walker.transform.position=p;walker.gameObject.SetActive(true);
                Seated=false;van.OpenSide=side;vertical=0;low=false;nearby=null;look=new Vector2(van.transform.eulerAngles.y-side*90,5);return;
            }
            Say("Выход перекрыт");
        }
        void LateUpdate()
        {
            if(!Seated){
                var yaw=Quaternion.Euler(0,look.x,0);
                var aim=Quaternion.Euler(look.y,look.x,0);
                var feet=walker.transform.position;
                var focus=feet+Vector3.up*(low?1.02f:1.54f);
                player.transform.SetPositionAndRotation(feet,yaw);
                player.Pose(false,false,Vector3.ProjectOnPlane(walker.velocity,Vector3.up).magnitude,low,look.y,0);
                transform.SetPositionAndRotation(focus,aim);
                view.Hands.Pose(transform,false,0,walker.velocity.magnitude);return;
            }
            var t=van.transform;
            player.transform.SetPositionAndRotation(t.TransformPoint(Seats[seat]+new Vector3(offset.x,-1.36f,offset.y)),t.rotation);
            player.Pose(true,false,0,false,look.y,van.Steer);
            var rotation=t.rotation*Quaternion.Euler(look.y+12,look.x,0);
            transform.SetPositionAndRotation(t.TransformPoint(Seats[seat]+new Vector3(offset.x,0,offset.y)),rotation);
            view.Hands.Pose(transform,true,seat,0);
        }
        void OnGUI()
        {
            string status=$"{Mathf.Abs(van.Speed)*3.6f:0} км/ч    {van.Fuel:0.0} л    Кузов {van.Integrity:0}%    "+(van.Engine?"МОТОР":"СТОП")+(van.Flat?"    ПРОКОЛ • Ctrl+E снаружи":"");
            string prompt=Seated?(seat==0?"Пробел — мотор   WASD — ход   Shift — тормоз   R — дверь   E — выйти   F — свет   H — гудок   Tab — место":"Пробел — за руль    Tab — место    E — выйти"):
                nearby?(nearby.Open?"E — закрыть дверь":"E — открыть дверь"):NearPump()?"E — заправить и взять запаску":NearVan()?(Rear()?$"Багажник {cargo.Count}/6    E — взять    Shift+E — положить":(SideOpen()?"E — сесть    R — закрыть дверь":"E — открыть дверь"))+"    Ctrl+E — ремонт":"WASD — идти    Shift — бег    Ctrl — присесть    "+cargo.Inventory;
            GUI.Box(new Rect(14,14,520,30),status);
            if(Seed>0 && Screen.width>650) GUI.Box(new Rect(Screen.width-194,14,180,30),"Карта  "+Seed);
            GUI.Box(new Rect(14,Screen.height-46,Mathf.Min(Screen.width-28,790),30),prompt);
            if(Time.time<until)GUI.Box(new Rect(14,50,420,30),message);
        }
    }
}







