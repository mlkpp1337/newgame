using UnityEngine;

namespace Net
{
    // Owner-only hold drive. Mass sets how fast the prop catches the hold point, how much it slows
    // the carrier and whether it can be thrown. E or RMB drops, LMB throws, the wheel sets distance.
    [RequireComponent(typeof(PlayerNet), typeof(Interactor))]
    public sealed class Carrier : MonoBehaviour
    {
        public float minDistance = .8f, maxDistance = 2f, breakDistance = 1.6f, breakTime = .4f;

        public Grabbable Held {get; private set;}
        public Vector3 HoldPoint => player.View.transform.position + player.View.transform.forward * distance;

        PlayerNet player;
        Interactor interactor;
        Quaternion relative;
        float distance, stuck;

        void Awake()
        {
            player = GetComponent<PlayerNet>();
            interactor = GetComponent<Interactor>();
            enabled = false;
        }

        void OnDisable() => Detach();

        public static float ThrowSpeed(float mass) => Mathf.Clamp(28 / Mathf.Sqrt(Mathf.Max(mass, .1f)), 2, 14);
        public static float LoadFactor(float mass) => 1 - Mathf.Clamp01((mass - 2) / (Grabbable.MaxMass - 2)) * .55f;

        void Update()
        {
            if (!player.View) return;
            if (!Held)
            {
                foreach (var g in Grabbable.All)
                    if (g.IsOwner && g.State == GrabState.Held && g.Holder == player && !g.ReleasedLocally) {Attach(g); break;}
                return;
            }
            if (!Held.IsOwner || Held.State != GrabState.Held) {Detach(); return;}
            var intent = player.Intent;
            distance = Mathf.Clamp(distance + intent.Scroll * .15f, minDistance, maxDistance);
            if (intent.Throw) Release(true);
            else if (intent.Use || intent.Drop) Release(false);
        }

        void Attach(Grabbable g)
        {
            Held = g;
            stuck = 0;
            var view = player.View.transform;
            distance = Mathf.Clamp(Vector3.Distance(view.position, g.Body.worldCenterOfMass), minDistance, maxDistance);
            relative = Quaternion.Inverse(Quaternion.Euler(0, view.eulerAngles.y, 0)) * g.Body.rotation;
            g.Body.useGravity = false;
            g.Body.interpolation = RigidbodyInterpolation.Interpolate;
            g.IgnoreHolder(GetComponent<CharacterController>());
            interactor.enabled = false;
            player.LoadFactor = LoadFactor(g.Body.mass);
        }

        void Detach()
        {
            Held = null;
            if (player) player.LoadFactor = 1;
            if (interactor && player && player.View) interactor.enabled = true;
        }

        public void Release(bool toss)
        {
            var g = Held;
            if (!g) return;
            Detach();
            Vector3 velocity = g.Body.linearVelocity;
            if (toss && !g.Heavy) velocity += player.View.transform.forward * ThrowSpeed(g.Body.mass);
            else velocity = Vector3.ClampMagnitude(velocity, 3);
            g.Body.useGravity = true;
            g.Body.linearVelocity = velocity;
            g.OwnerReleased();
        }

        void FixedUpdate()
        {
            if (!Held || !Held.IsOwner || !player.View) return;
            var body = Held.Body;
            Vector3 error = HoldPoint - body.worldCenterOfMass;
            float dt = Time.fixedDeltaTime;
            // A fast turn swings the hold point away for a moment; only a prop stuck behind geometry is dropped.
            stuck = error.magnitude > breakDistance ? stuck + dt : 0;
            if (stuck > breakTime) {Release(false); return;}
            float heft = Mathf.Clamp01((body.mass - 1) / (Grabbable.MaxMass - 1));
            Vector3 desired = player.Velocity + Vector3.ClampMagnitude(error * 12, Mathf.Lerp(14, 3.5f, heft));
            body.linearVelocity = Vector3.MoveTowards(body.linearVelocity, desired, Mathf.Lerp(140, 30, heft) * dt);

            var target = Quaternion.Euler(0, player.View.transform.eulerAngles.y, 0) * relative;
            (target * Quaternion.Inverse(body.rotation)).ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180) angle -= 360;
            Vector3 spin = float.IsFinite(axis.x) && Mathf.Abs(angle) > .01f
                ? Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad * 10), Mathf.Lerp(14, 4, heft)) : Vector3.zero;
            body.angularVelocity = Vector3.MoveTowards(body.angularVelocity, spin, Mathf.Lerp(160, 40, heft) * dt);
        }
    }
}
