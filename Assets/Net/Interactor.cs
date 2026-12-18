using UnityEngine;

namespace Net
{
    // Owner-only focus and E press. PlayerNet enables it for the local player.
    [RequireComponent(typeof(PlayerNet))]
    public sealed class Interactor : MonoBehaviour
    {
        public float reach = 2.4f;
        public LayerMask mask = ~0;

        public Interactable Focus {get; private set;}
        PlayerNet player;

        void Awake()
        {
            player = GetComponent<PlayerNet>();
            enabled = false;
        }

        int enabledFrame;

        void OnEnable() => enabledFrame = Time.frameCount;
        void OnDisable() => Focus = null;

        void Update()
        {
            Focus = FindFocus();
            // Skip the frame Carrier hands control back, so the drop press does not re-grab.
            if (Focus && player.Intent.Use && Time.frameCount != enabledFrame) Use();
        }

        Interactable FindFocus()
        {
            if (!player.View) return null;
            var ray = new Ray(player.View.transform.position, player.View.transform.forward);
            if (!Physics.Raycast(ray, out var hit, reach, mask, QueryTriggerInteraction.Collide)) return null;
            return hit.collider.GetComponentInParent<Interactable>();
        }

        public void Use()
        {
            Focus = FindFocus();
            if (Focus && Focus.CanUse(player)) Focus.RequestUse();
        }

        void OnGUI()
        {
            if (!Focus) return;
            GUI.Box(new Rect(Screen.width * .5f - 150, Screen.height * .5f + 40, 300, 28), Focus.Prompt, NetSession.CenteredBox);
        }
    }
}
