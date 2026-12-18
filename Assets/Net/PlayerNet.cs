using System;
using System.Collections.Generic;
using FishNet.Component.Transforming;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using Route;
using UnityEngine.Rendering.Universal;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Net
{
    public struct PlayerIntent
    {
        public Vector2 Move, Look;
        public float Scroll;
        public bool Sprint, Crouch, Jump, Use, Throw, Drop;
    }

    // Owner-authoritative first-person body. Position and yaw travel through a
    // client-authoritative NetworkTransform; pitch, crouch and name go owner → server → observers.
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerNet : NetworkBehaviour
    {
        public static PlayerNet Local {get; private set;}
        public static readonly List<PlayerNet> All = new();
        public static event Action<PlayerNet> LocalChanged;
        // Player settings (menu): mouse multiplier and vertical field of view of the local camera.
        public static float LookSensitivity = 1, FieldOfView = 74;

        public InputActionAsset controls;
        // Traveller resolves Route/Night by name; this reference is what puts the shader into builds.
        [SerializeField] Shader bodyShader;
        public float walkSpeed = 4, sprintSpeed = 7, crouchSpeed = 2, jumpSpeed = 5, gravity = 18;
        public float standHeight = 1.78f, crouchHeight = 1.24f, standEye = 1.54f, crouchEye = 1.02f;
        public float killHeight = -20;

        readonly SyncVar<string> displayName = new("");
        readonly SyncVar<sbyte> syncedPitch = new();
        readonly SyncVar<bool> syncedCrouch = new();

        public Func<PlayerIntent> IntentOverride;
        public string DisplayName => displayName.Value;
        public Camera View {get; private set;}
        public PlayerIntent Intent {get; private set;}
        public bool Crouched => IsOwner ? low : syncedCrouch.Value;
        public float Pitch => IsOwner ? look.y : syncedPitch.Value;
        public Vector3 Velocity => body.velocity;
        // Walking velocity the input asks for; differs from Velocity while pressed against something.
        public Vector3 IntendedVelocity {get; private set;}
        // Carried weight slows walking; set by Carrier.
        public float LoadFactor {get; set;} = 1;
        public Vector3 Eye => transform.position + Vector3.up * (Crouched ? crouchEye : standEye);

        CharacterController body;
        Traveller avatar;
        InputAction move;
        Vector2 look;
        Vector3 spawnPoint, lastPosition;
        float vertical, planarSpeed, eye, nextSend;
        bool low;
        sbyte sentPitch;
        bool sentCrouch;

        void Awake()
        {
            body = GetComponent<CharacterController>();
            lastPosition = transform.position;
        }

        // Registered for server and client alike, so a dedicated server also sees the party.
        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            All.Add(this);
        }

        public override void OnStopNetwork()
        {
            base.OnStopNetwork();
            All.Remove(this);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            avatar = new GameObject("Traveller").AddComponent<Traveller>();
            avatar.transform.SetParent(transform, false);
            name = IsOwner ? "LocalPlayer" : "RemotePlayer " + OwnerId;
            if (!IsOwner) return;

            Local = this;
            spawnPoint = transform.position;
            look = new Vector2(transform.eulerAngles.y, 0);
            eye = standEye;
            move = controls.FindAction("Player/Move", true).Clone();
            move.Enable();
            var view = new GameObject("View");
            view.transform.SetParent(transform, false);
            View = view.AddComponent<Camera>();
            View.fieldOfView = FieldOfView;
            var cameraData = View.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            View.nearClipPlane = .05f;
            view.AddComponent<AudioListener>();
            Cursor.lockState = CursorLockMode.Locked;
            GetComponent<Interactor>().enabled = true;
            GetComponent<Carrier>().enabled = true;
            SetName(NetSession.PlayerName);
            LocalChanged?.Invoke(this);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (Local != this) return;
            Local = null;
            move?.Dispose();
            move = null;
            Cursor.lockState = CursorLockMode.None;
            LocalChanged?.Invoke(null);
        }

        [ServerRpc]
        void SetName(string value)
        {
            value = (value ?? "").Trim();
            if (value.Length > 24) value = value.Substring(0, 24);
            displayName.Value = value.Length > 0 ? value : "Игрок " + OwnerId;
        }

        [ServerRpc]
        void SetPose(sbyte pitch, bool crouch)
        {
            syncedPitch.Value = (sbyte)Mathf.Clamp(pitch, -90, 90);
            syncedCrouch.Value = crouch;
        }

        PlayerIntent ReadDevices()
        {
            var k = Keyboard.current;
            var m = Mouse.current;
            var intent = new PlayerIntent {Move = move.ReadValue<Vector2>()};
            if (k != null)
            {
                if (k.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
                intent.Sprint = k.leftShiftKey.isPressed;
                intent.Crouch = k.leftCtrlKey.isPressed;
                intent.Jump = k.spaceKey.wasPressedThisFrame;
                intent.Use = k.eKey.wasPressedThisFrame;
            }
            if (m != null)
            {
                if (m.leftButton.wasPressedThisFrame && !NetSession.MenuOpen) Cursor.lockState = CursorLockMode.Locked;
                if (Cursor.lockState == CursorLockMode.Locked)
                {
                    intent.Look = m.delta.ReadValue() * (.105f * LookSensitivity);
                    intent.Throw = m.leftButton.wasPressedThisFrame;
                    intent.Drop = m.rightButton.wasPressedThisFrame;
                    intent.Scroll = Mathf.Clamp(m.scroll.ReadValue().y / 120, -3, 3);
                }
            }
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                intent.Move = Vector2.zero;
                intent.Jump = intent.Use = intent.Throw = intent.Drop = false;
            }
            return intent;
        }

        void Update()
        {
            if (!IsOwner || move == null) return;
            var intent = IntentOverride != null ? IntentOverride() : ReadDevices();
            if (!float.IsFinite(intent.Move.x) || !float.IsFinite(intent.Move.y)) intent.Move = Vector2.zero;
            if (!float.IsFinite(intent.Look.x) || !float.IsFinite(intent.Look.y)) intent.Look = Vector2.zero;
            Intent = intent;

            look.x += intent.Look.x;
            look.y = Mathf.Clamp(look.y - intent.Look.y, -73, 75);
            low = intent.Crouch || (low && !HeadroomFor(standHeight));
            body.height = low ? crouchHeight : standHeight;
            body.center = Vector3.up * (body.height * .5f);

            if (body.isGrounded) vertical = intent.Jump && !low ? jumpSpeed : -2;
            vertical -= gravity * Time.deltaTime;
            float speed = (low ? crouchSpeed : intent.Sprint ? sprintSpeed : walkSpeed) * LoadFactor;
            Vector3 direction = Quaternion.Euler(0, look.x, 0) * Vector3.ClampMagnitude(new Vector3(intent.Move.x, 0, intent.Move.y), 1);
            transform.rotation = Quaternion.Euler(0, look.x, 0);
            IntendedVelocity = direction * speed;
            body.Move((direction * speed + Vector3.up * vertical) * Time.deltaTime);
            if (transform.position.y < killHeight) Teleport(spawnPoint, look.x);

            sbyte pitch = (sbyte)Mathf.RoundToInt(look.y);
            if (Time.unscaledTime >= nextSend && (pitch != sentPitch || low != sentCrouch))
            {
                nextSend = Time.unscaledTime + .1f;
                sentPitch = pitch;
                sentCrouch = low;
                SetPose(pitch, low);
            }
        }

        static readonly Collider[] overlap = new Collider[8];

        bool HeadroomFor(float height)
        {
            float r = body.radius;
            Vector3 feet = transform.position;
            int count = Physics.OverlapCapsuleNonAlloc(feet + Vector3.up * (r + .05f), feet + Vector3.up * (height - r),
                r * .95f, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (overlap[i] != body) return false;
            return true;
        }

        public void Teleport(Vector3 position, float yaw)
        {
            if (!IsOwner) return;
            // Without this, observers glide to the new spot at a rate inferred from the previous motion.
            GetComponent<NetworkTransform>().Teleport();
            body.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            body.enabled = true;
            look = new Vector2(yaw, look.y);
            vertical = 0;
        }

        // Server moves a player (rescue, leash): the owning client performs the teleport.
        public void ServerTeleport(Vector3 position, float yaw)
        {
            if (IsServerInitialized && Owner.IsValid) TeleportOwner(Owner, position, yaw);
        }

        [TargetRpc]
        void TeleportOwner(NetworkConnection connection, Vector3 position, float yaw) => Teleport(position, yaw);

        public void LookAt(Vector3 point)
        {
            if (!IsOwner) return;
            Vector3 to = point - Eye;
            look.x = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            look.y = Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -73, 75);
            transform.rotation = Quaternion.Euler(0, look.x, 0);
            if (View) View.transform.rotation = Quaternion.Euler(look.y, look.x, 0);
        }

        void LateUpdate()
        {
            if (!avatar) return;
            Vector3 delta = transform.position - lastPosition;
            lastPosition = transform.position;
            float measured = Time.deltaTime > 0 ? new Vector2(delta.x, delta.z).magnitude / Time.deltaTime : 0;
            planarSpeed = Mathf.Lerp(planarSpeed, Mathf.Min(measured, 12), 1 - Mathf.Exp(-12 * Time.deltaTime));
            avatar.Pose(false, !IsOwner, planarSpeed, Crouched, Pitch, 0);
            if (!View) return;
            eye = Mathf.MoveTowards(eye, low ? crouchEye : standEye, Time.deltaTime * 4);
            View.transform.SetPositionAndRotation(transform.position + Vector3.up * eye, Quaternion.Euler(look.y, look.x, 0));
        }

        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!IsOwner || !hit.rigidbody || hit.moveDirection.y < -.3f) return;
            var prop = hit.rigidbody.GetComponent<Grabbable>();
            if (!prop) return;
            Vector3 push = new Vector3(hit.moveDirection.x, 0, hit.moveDirection.z) * IntendedVelocity.magnitude;
            prop.RequestNudge(push, hit.point);
        }

        void OnGUI()
        {
            if (IsOwner || !Local || !Local.View) return;
            Vector3 head = transform.position + Vector3.up * (Crouched ? 1.5f : 2.05f);
            Vector3 screen = Local.View.WorldToScreenPoint(head);
            if (screen.z <= 0 || screen.z > 40) return;
            var rect = new Rect(screen.x - 80, Screen.height - screen.y - 12, 160, 24);
            GUI.Label(rect, DisplayName, NetSession.CenteredLabel);
        }
    }
}
