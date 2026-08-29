using Photon.Pun;
using UnityEngine;
using ZeroGravityExtraction.Configuration;

namespace ZeroGravityExtraction.Services
{
    // Lives on the grab anchor. In button mode it toggles this pad's zero-gravity. Anyone, with
    // or without the mod, can flip it by touching the little sphere with a dead Semibot head.
    // Only heads count: early builds accepted any fast-moving object and pads kept flipping by
    // accident every time a tumble or a thrown valuable clipped the spot. A modded player can
    // also just grab it. The host owns the toggle and detects touches from synced positions.
    public class PadAnchor : MonoBehaviour
    {
        public bool ZeroGravityOn;
        public bool ButtonMode;
        public int PadViewId;
        public ExtractionPoint? Point;

        private const float ToggleCooldown = 0.5f;

        // Shared scratch for the per-frame overlap so the host doesn't allocate an array per pad
        // per frame. Only phys-grab layers are swept now, so 64 is far more than a stacked haul.
        private static readonly Collider[] PokeHits = new Collider[64];

        // A dead head is a phys grab object, and this is the mask the game's own searches for them
        // use (SemiFunc.PhysObjectsInRange, EnemyGrounded). Sweeping every layer instead meant the
        // buffer filled with the platform, the room volume and the tube before it ever reached a
        // head sitting on top of a pile of loot, which is exactly where the pile goes on this mod.
        private static int _pokeMask;

        private StaticGrabObject? _staticGrab;
        private bool _wasGrabbed;
        private bool _wasPoked;
        private float _cooldownTimer;

        private void Awake()
        {
            _staticGrab = GetComponent<StaticGrabObject>();
            if (_pokeMask == 0)
                _pokeMask = LayerMask.GetMask("PhysGrabObject", "PhysGrabObjectHinge", "PhysGrabObjectCart");
        }

        private void Update()
        {
            if (_cooldownTimer > 0f)
                _cooldownTimer -= Time.deltaTime;

            if (!ButtonMode)
            {
                _wasGrabbed = false;
                _wasPoked = false;
                return;
            }

            // Modded client: grabbing the button routes a toggle to the host.
            if (_staticGrab != null)
            {
                bool grabbed = PhysGrabber.instance != null && PhysGrabber.instance.grabbedStaticGrabObject == _staticGrab;
                if (grabbed && !_wasGrabbed)
                    GrabToggle();
                _wasGrabbed = grabbed;
            }

            // Anyone (no mod needed): the host flips it when something pokes the spot, unless the
            // non-host button is switched off, which leaves toggling to modded players grabbing it.
            if (SemiFunc.IsMasterClientOrSingleplayer() && PluginConfig.NonHostButton.Value)
                PokeCheck();
        }

        // Every flip lands here, whatever asked for it: a head touch, a modded grab, or a client's
        // request over the wire. One cooldown covers all of them, so a spammed request can't
        // machine-gun the toggle sound any more than a head resting on the spot can. Host only.
        internal void Toggle(string source)
        {
            if (_cooldownTimer > 0f)
                return;
            ZeroGravityOn = !ZeroGravityOn;
            _cooldownTimer = ToggleCooldown;
            ZeroGravityExtraction.LogInfo($"Pad zero-gravity toggled {(ZeroGravityOn ? "on" : "off")} ({source}).");
            ZeroGravityPadService.Instance?.PlayToggleSound(ZeroGravityOn, Point!);
        }

        private void PokeCheck()
        {
            bool poked = SomethingPoking();
            if (poked && !_wasPoked)
                Toggle("head");
            _wasPoked = poked;
        }

        // A tall thin column at the spot (so you don't have to land a precise throw on it).
        // Only a dead Semibot head counts, and a touch is enough: the speed gate existed to
        // filter accidental pokes from tumbles and thrown valuables, and head-only already
        // does that. The enter-edge check plus the cooldown keeps a head resting on the spot
        // from re-toggling until it leaves and comes back.
        private bool SomethingPoking()
        {
            float radius = AnchorSettings.Size;
            Vector3 top = transform.position + Vector3.up * (AnchorSettings.PokeHeight * 0.5f);
            Vector3 bottom = transform.position - Vector3.up * (AnchorSettings.PokeHeight * 0.5f);
            int count = Physics.OverlapCapsuleNonAlloc(top, bottom, radius, PokeHits, _pokeMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                Collider hit = PokeHits[i];
                if (hit.transform.IsChildOf(transform))
                    continue; // the anchor itself
                Rigidbody? rb = hit.attachedRigidbody;
                if (rb != null && rb.GetComponentInParent<PlayerDeathHead>() != null)
                    return true;
            }
            return false;
        }

        private void GrabToggle()
        {
            if (SemiFunc.IsMasterClientOrSingleplayer())
                Toggle("grab");
            else if (PunManager.instance != null && PadViewId != 0)
                PunManager.instance.photonView.RPC("ZGE_TogglePad", RpcTarget.MasterClient, PadViewId);
        }
    }
}
