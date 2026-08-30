using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using ZeroGravityExtraction.Configuration;

namespace ZeroGravityExtraction.Services
{
    // Host-only. Re-uses the zero-gravity staff's own effect: while something sits in an active
    // extraction pad, the host spawns the staff's SemiAffect on it. The host owns physics, so the
    // lifting and tumbling syncs to everyone; the sparkle particles show on the host's screen.
    // Once an object leaves the pad it stops being refreshed and settles back down.
    public class ZeroGravityPadService : MonoBehaviour
    {
        // One pulse floats a target for AffectTime seconds (the game then doubles it). Keep it
        // short so leaving the pad settles quickly; refresh before it lapses to stay airborne.
        private const float AffectTime = 1.5f;
        private const float TickInterval = 0.5f;

        private readonly struct FloatTarget
        {
            public readonly int Key;
            public readonly int ViewId;     // the networked path addresses targets by PhotonView
            public readonly Vector3 Position;
            public readonly PhysGrabObject? PhysObject;
            public readonly PlayerAvatar? Player;

            public FloatTarget(int key, int viewId, Vector3 position, PhysGrabObject? physObject, PlayerAvatar? player)
            {
                Key = key;
                ViewId = viewId;
                Position = position;
                PhysObject = physObject;
                Player = player;
            }
        }

        internal static ZeroGravityPadService? Instance;

        // Room property the host stamps once it's running. A client stays hands-off until it sees
        // it: joining an unmodded host must not spawn a grab spot that looks interactive but does
        // nothing. Photon hands room properties to every client on join and on change, so a late
        // joiner gets it no matter which scene they're loading through, and it dies with the room.
        private const string RoomKey = "zge_host";

        private GameObject? _affectPrefab;
        private string? _orbResourcePath;
        private bool _resolveFailed;
        private int _resolveAttempts;
        private bool _anchorsFailed;

        private readonly HashSet<int> _seen = new();
        private readonly List<int> _stale = new();
        private readonly List<FloatTarget> _targets = new();
        private readonly Dictionary<int, GameObject> _anchors = new();
        private readonly HashSet<int> _anchorsWanted = new();
        private readonly Dictionary<int, SemiAffect> _activeAffects = new();

        // Drones we switched over to grabbing non-valuables, holding what each had before.
        private readonly Dictionary<ItemDrone, bool> _dronesEncouraged = new();
        private readonly List<ItemDrone> _dronesToRelease = new();

        // Networked-pulse state (multiplayer only). Re-fire the area effect just before the last
        // batch lapses; _pulsed tracks who's currently covered so newcomers fire right away.
        private const float NetworkPulseInterval = AffectTime * 2f - 0.5f;
        private float _nextPulse;
        private int _playerCount;
        private readonly HashSet<int> _pulsed = new();
        private readonly List<int> _viewIds = new();
        private readonly List<float> _times = new();

        private void OnEnable()
        {
            Instance = this;
            StartCoroutine(Loop());
        }

        private void OnDestroy()
        {
            // The service is DontDestroyOnLoad so this normally never runs, but if
            // anything does tear us down, leave no orphan: clear the singleton and
            // the creating patch's static so the next RoundDirector.Start rebuilds.
            if (Instance == this) Instance = null;
            Patches.RoundDirectorStartPatch.ServiceGone(this);
        }

        // Called by RoundDirectorStartPatch when a new level's RoundDirector spawns.
        // The anchors and affects from the previous level died with their scene;
        // their dictionary entries must not linger and match recycled instance IDs.
        internal void ResetLevelState()
        {
            _anchors.Clear();
            _anchorsWanted.Clear();
            _activeAffects.Clear();
            _dronesEncouraged.Clear(); // last level's drones went with the scene
            _pulsed.Clear();
            _nextPulse = 0f;
            _playerCount = 0;
            _anchorsFailed = false;
        }

        private IEnumerator Loop()
        {
            var wait = new WaitForSeconds(TickInterval);
            while (true)
            {
                yield return wait;
                Tick();
            }
        }

        private void Tick()
        {
            if (!PluginConfig.Enabled.Value)
            {
                SwitchOff();
                return;
            }
            // The shop's till is an ExtractionPoint and it registers itself in the same list, so
            // without this a grab spot lands on it and your shopping can be floated off the pad
            // mid-purchase. The truck and the lobby are out for the same reason. Levels only.
            if (RoundDirector.instance == null || !SemiFunc.RunIsLevel())
                return;

            // Build anchors only where they'll do something: when we're the host, or when the host
            // has stamped the room. A client in an unmodded host's game must not get a grab spot
            // it can poke or grab to no effect.
            bool host = SemiFunc.IsMasterClientOrSingleplayer();
            if (host)
                StampRoom(true);
            if (host || RoomStamped())
                EnsureAnchors();
            else
                DropAnchors(null); // the host cleared the stamp, so our grab spots do nothing now

            // Only the host runs the float and owns the toggle state. It simulates physics, so the
            // lifting and tumbling syncs to everyone, and it drives the effect the other clients
            // spawn for themselves.
            if (!host)
                return;
            if (_resolveFailed)
                return;
            if (_affectPrefab == null && !TryResolveEffect())
                return;

            _targets.Clear();
            _seen.Clear();
            if (PluginConfig.VanillaPlus.Value)
            {
                CollectDroneZoneTargets();
            }
            else
            {
                CollectButtonToggledTargets();
                ReleaseDrones(keepDeployed: false); // Vanilla+ went off mid-run
            }

            if (SemiFunc.IsMultiplayer())
            {
                // Spawn the affects on every client, modded or not, through the game's own
                // networked area effect, so everyone sees the sparkle and float.
                NetworkPulse();
            }
            else
            {
                // Singleplayer: one refreshable local affect per target (the networked RPC's
                // singleplayer branch relies on DoAreaOfEffect, which we don't drive). Smooth, and
                // pruning stops it on exit / clears tumble wings.
                foreach (FloatTarget target in _targets)
                    ApplyFloat(target);
                PruneLeftBehind();
            }
        }

        // The master switch flipped off mid-run has to actually stop things. Singleplayer affects
        // are kept alive on purpose (see ApplyFloat) and only die when pruned, so without this a
        // pad that was on keeps floating until the level ends; and a grab spot left standing would
        // still take toggles. Clients also get told the host is no longer running it.
        private void SwitchOff()
        {
            if (SemiFunc.IsMasterClientOrSingleplayer())
                StampRoom(false);
            if (_activeAffects.Count == 0 && _anchors.Count == 0 && _dronesEncouraged.Count == 0)
                return;
            _seen.Clear();
            PruneLeftBehind();
            DropAnchors(null);
            ReleaseDrones(keepDeployed: false);
            _pulsed.Clear();
            ZeroGravityExtraction.LogInfo("Switched off: anchors and affects torn down.");
        }

        // Host side: write (or clear) the presence flag on the room. Cheap to call every tick,
        // it's a dictionary lookup unless something actually changed.
        private static void StampRoom(bool present)
        {
            if (!SemiFunc.IsMultiplayer())
                return;
            Room? room = PhotonNetwork.CurrentRoom;
            if (room == null || room.CustomProperties.ContainsKey(RoomKey) == present)
                return;
            room.SetCustomProperties(new ExitGames.Client.Photon.Hashtable { { RoomKey, present ? BuildInfo.Version : null } });
            ZeroGravityExtraction.LogVerbose(present ? "Room stamped: host runs the mod." : "Room stamp cleared.");
        }

        // Client side: has the host stamped this room?
        private static bool RoomStamped()
        {
            Room? room = PhotonNetwork.CurrentRoom;
            return room != null && room.CustomProperties.ContainsKey(RoomKey);
        }

        // Vanilla+ mode: each active pad floats a tall column at its centre, but only while a
        // switched-on zero-gravity drone is actually latched onto that pad, and only that drone's
        // battery drains. The column is tall so lifted objects don't rise out and start bobbing.
        private void CollectDroneZoneTargets()
        {
            foreach (GameObject pointObject in RoundDirector.instance.extractionPointList)
            {
                ExtractionPoint? point = ActivePoint(pointObject);
                if (point != null && IsPadPowered(point))
                    FloatColumn(point);
            }

            EncourageDronesToGrabAnchors();
        }

        // Vanilla+ off mode: each pad floats its whole volume while its anchor button is toggled on.
        private void CollectButtonToggledTargets()
        {
            foreach (GameObject pointObject in RoundDirector.instance.extractionPointList)
            {
                ExtractionPoint? point = ActivePoint(pointObject);
                if (point == null)
                    continue;
                if (!_anchors.TryGetValue(point.GetInstanceID(), out GameObject anchor) || anchor == null)
                    continue;
                var padAnchor = anchor.GetComponent<PadAnchor>();
                if (padAnchor != null && padAnchor.ZeroGravityOn)
                    FloatPadVolume(point);
            }
        }

        // An extraction point with a live room volume, or null if it isn't currently in play.
        private static ExtractionPoint? ActivePoint(GameObject pointObject)
        {
            if (pointObject == null)
                return null;
            var point = pointObject.GetComponent<ExtractionPoint>();
            if (point == null || point.roomVolume == null || !point.roomVolume.activeInHierarchy)
                return null;
            return point;
        }

        // Host-side: a client asked to toggle this pad, so flip its anchor's state.
        internal void TogglePadByPoint(ExtractionPoint point)
        {
            if (!_anchors.TryGetValue(point.GetInstanceID(), out GameObject anchor) || anchor == null)
                return;
            var padAnchor = anchor.GetComponent<PadAnchor>();
            if (padAnchor != null)
                padAnchor.Toggle("remote");
        }

        // The zero-gravity drone's own power on/off sounds, played through the game's audio so they
        // sit in the world at the pad. Full volume, with the falloff range widened so the sound
        // still reads at full strength from where you're standing rather than fading at the edge.
        private const float ToggleVolume = 1f;
        private const float ToggleFalloff = 3f;
        private Sound? _onSound;
        private Sound? _offSound;
        private bool _soundsResolved;

        internal void PlayToggleSound(bool on, ExtractionPoint point)
        {
            ResolveToggleSounds();
            Vector3 position = AnchorPosition(point);
            Sound? sound = on ? _onSound : _offSound;
            if (sound != null)
                sound.Play(position, ToggleVolume, ToggleFalloff);
            else if (point != null)
                (on ? point.soundButton : point.soundCancel)?.Play(position);
        }

        // The grab spot itself, so the toggle sound comes from the pad rather than your head.
        private Vector3 AnchorPosition(ExtractionPoint point)
        {
            if (point != null && _anchors.TryGetValue(point.GetInstanceID(), out GameObject anchor) && anchor != null)
                return anchor.transform.position;
            if (point != null)
                return point.transform.position;
            return Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        }

        private void ResolveToggleSounds()
        {
            if (_soundsResolved || StatsManager.instance == null)
                return;

            foreach (Item item in StatsManager.instance.itemDictionary.Values)
            {
                GameObject? prefab = item != null ? item.prefab?.Prefab : null;
                var drone = prefab != null ? prefab.GetComponentInChildren<ItemDrone>(true) : null;
                if (drone == null || drone.GetComponentInChildren<ItemDroneZeroGravity>(true) == null)
                    continue;
                ItemDroneSounds sounds = drone.itemDroneSounds; // serialized reference, not a child
                if (sounds == null)
                    continue;
                _onSound = sounds.DroneStart;
                _offSound = sounds.DroneEnd;
                _soundsResolved = true;
                return;
            }
        }

        // Create the grab anchor on every active pad, in either mode (drone target / button), and
        // take the spot back off any pad that has stopped being active.
        private void EnsureAnchors()
        {
            _anchorsWanted.Clear();
            foreach (GameObject pointObject in RoundDirector.instance.extractionPointList)
            {
                ExtractionPoint? point = ActivePoint(pointObject);
                if (point == null)
                    continue;
                _anchorsWanted.Add(point.GetInstanceID());
                EnsureAnchor(point);
            }
            DropAnchors(_anchorsWanted);
        }

        // A finished extraction switches its room volume off, which is how ActivePoint stops
        // returning that pad. Its grab spot has to go with it: left standing it still reads as a
        // button, still answers a head touch and still plays the drone sound, on a pad that can't
        // float anything any more. Pass null to take every spot down.
        private void DropAnchors(HashSet<int>? keep)
        {
            if (_anchors.Count == 0)
                return;
            _stale.Clear();
            foreach (KeyValuePair<int, GameObject> entry in _anchors)
            {
                if (keep != null && keep.Contains(entry.Key))
                    continue;
                if (entry.Value != null)
                    Object.Destroy(entry.Value);
                _stale.Add(entry.Key);
            }
            foreach (int key in _stale)
                _anchors.Remove(key);
        }

        // Make every deployed zero-gravity drone willing to grab non-valuables, so its own search
        // latches onto the invisible anchor sitting on the pad. Whatever the drone had that set to
        // is remembered and handed back when it's packed up again: leaving it flipped meant a drone
        // that had been out once kept passing over loot for the rest of the run.
        private void EncourageDronesToGrabAnchors()
        {
            foreach (ItemDrone drone in ItemDrone.activeDrones)
            {
                if (drone == null || !drone.itemActivated || drone.GetComponent<ItemDroneZeroGravity>() == null)
                    continue;
                if (_dronesEncouraged.ContainsKey(drone))
                    continue;
                _dronesEncouraged[drone] = drone.targetNonValuables;
                drone.targetNonValuables = true;
            }

            ReleaseDrones(keepDeployed: true);
        }

        // Put targeting back the way we found it. With keepDeployed the drones that are still
        // switched on and out keep ours; without it every drone we touched gets its own back.
        private void ReleaseDrones(bool keepDeployed)
        {
            if (_dronesEncouraged.Count == 0)
                return;
            _dronesToRelease.Clear();
            foreach (KeyValuePair<ItemDrone, bool> entry in _dronesEncouraged)
            {
                ItemDrone drone = entry.Key;
                if (keepDeployed && StillDeployed(drone))
                    continue;
                _dronesToRelease.Add(drone);
                if (drone != null)
                    drone.targetNonValuables = entry.Value;
            }
            foreach (ItemDrone drone in _dronesToRelease)
                _dronesEncouraged.Remove(drone);
        }

        private static bool StillDeployed(ItemDrone drone)
        {
            return drone != null && drone.itemActivated && ItemDrone.activeDrones.Contains(drone);
        }

        // A tiny, invisible, immovable object pinned at the pad's grab spot. It carries exactly
        // the pieces the drone's search needs (collider + PhysGrabObjectCollider + Rigidbody +
        // PhotonView + PhysGrabObject) so a deployed drone treats it like something to grab.
        private void EnsureAnchor(ExtractionPoint point)
        {
            if (_anchorsFailed)
                return;
            int key = point.GetInstanceID();
            bool buttonMode = !PluginConfig.VanillaPlus.Value;

            if (_anchors.TryGetValue(key, out GameObject existing) && existing != null)
            {
                var current = existing.GetComponent<PadAnchor>();
                if (current != null && current.ButtonMode == buttonMode)
                    return;
                Object.Destroy(existing); // mode changed, rebuild as the other kind
                _anchors.Remove(key);
            }

            try
            {
                Transform parent = point.platform != null ? point.platform : point.transform;
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "ZeroGravityExtraction_Anchor";
                // The grab raycast only accepts this tag/layer for either interaction.
                go.tag = "Phys Grab Object";
                go.layer = LayerMask.NameToLayer("PhysGrabObject");
                go.transform.SetParent(parent, worldPositionStays: false);
                // Place it at the grab spot up front so its grab point is computed here, not at
                // the pad origin. AnchorLock then keeps it pinned there.
                go.transform.localPosition = AnchorSettings.GrabOffset;
                go.transform.localRotation = Quaternion.identity;
                go.GetComponent<Renderer>().enabled = false; // invisible; the spot is the loot point
                go.AddComponent<PhotonView>();

                if (buttonMode)
                {
                    // Press-in-place button, like the extraction button. No PhysGrabObject, so the
                    // gravity gun resolves the grab to this instead of picking it up.
                    var staticGrab = go.AddComponent<StaticGrabObject>();
                    staticGrab.colliderTransform = go.transform;
                    staticGrab.uiPosition = go.transform;
                    staticGrab.hoverText = "Zero Gravity";
                }
                else
                {
                    // Drone target: a grabbable physics object the deployed drone latches onto.
                    go.AddComponent<Rigidbody>();
                    go.AddComponent<PhysGrabObject>();
                    go.AddComponent<PhysGrabObjectCollider>();
                }

                var padAnchor = go.AddComponent<PadAnchor>();
                padAnchor.ButtonMode = buttonMode;
                padAnchor.Point = point;
                padAnchor.PadViewId = point.photonView != null ? point.photonView.ViewID : 0;
                go.AddComponent<AnchorLock>();

                _anchors[key] = go;
                ZeroGravityExtraction.LogVerbose($"Anchor placed on pad {key} ({(buttonMode ? "button" : "drone")}).");
            }
            catch (System.Exception e)
            {
                _anchorsFailed = true;
                ZeroGravityExtraction.Logger.LogWarning($"Anchor creation failed: {e.Message}");
            }
        }

        // A vertical column centred on the pad floor: wide as the radius, tall as the zone height,
        // oriented to the pad so the whole thing is defined relative to the extraction.
        private void FloatColumn(ExtractionPoint point)
        {
            Transform anchor = point.platform != null ? point.platform : point.transform;
            float height = AnchorSettings.ZoneHeight;
            Vector3 basePoint = anchor.TransformPoint(new Vector3(AnchorSettings.GrabOffset.x, 0f, AnchorSettings.GrabOffset.z));
            Vector3 center = basePoint + anchor.up * (height * 0.5f);
            var half = new Vector3(AnchorSettings.ZoneRadius, height * 0.5f, AnchorSettings.ZoneRadius);

            foreach (Collider hit in Physics.OverlapBox(center, half, anchor.rotation, ~0, QueryTriggerInteraction.Collide))
                Consider(hit);
        }

        // Float everything inside one pad's room volume. Volumes can be box or mesh colliders,
        // so overlap each one's world bounds rather than assuming a shape.
        private void FloatPadVolume(ExtractionPoint point)
        {
            foreach (Collider volume in point.roomVolume.GetComponentsInChildren<Collider>())
            {
                Bounds bounds = volume.bounds;
                foreach (Collider hit in Physics.OverlapBox(bounds.center, bounds.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Collide))
                    Consider(hit);
            }
        }

        // A pad is powered only while a switched-on zero-gravity drone has actually latched onto
        // this pad's anchor (the grab point), not merely sitting in the area. The drone drains
        // itself at its normal rate while attached, so we don't touch its battery.
        private bool IsPadPowered(ExtractionPoint point)
        {
            if (!_anchors.TryGetValue(point.GetInstanceID(), out GameObject anchor) || anchor == null)
                return false;
            var anchorPhys = anchor.GetComponent<PhysGrabObject>();
            if (anchorPhys == null)
                return false;

            foreach (ItemDrone drone in ItemDrone.activeDrones)
            {
                if (drone == null || !drone.itemActivated || drone.GetComponent<ItemDroneZeroGravity>() == null)
                    continue;
                var battery = drone.GetComponent<ItemBattery>();
                if (battery == null || battery.batteryLife <= 0f)
                    continue;
                if (drone.magnetActive && drone.magnetTargetPhysGrabObject == anchorPhys)
                    return true;
            }
            return false;
        }

        private void Consider(Collider hit)
        {
            var player = hit.GetComponentInParent<PlayerAvatar>();
            if (player != null)
            {
                if (PluginConfig.FloatPlayers.Value)
                    Register(player.GetInstanceID(), ViewIdOf(player.photonView), player.transform.position, player.tumble.physGrabObject, player);
                return;
            }

            var enemy = hit.GetComponentInParent<EnemyParent>();
            if (enemy != null)
            {
                if (PluginConfig.FloatEnemies.Value)
                    Register(enemy.GetInstanceID(), ViewIdOf(enemy.photonView), enemy.transform.position, enemy.GetComponentInChildren<PhysGrabObject>(), null);
                return;
            }

            var physObject = hit.GetComponentInParent<PhysGrabObject>();
            if (physObject != null && PhysObjectAllowed(physObject))
                Register(physObject.GetInstanceID(), ViewIdOf(physObject.photonView), physObject.transform.position, physObject, null);
        }

        private static int ViewIdOf(PhotonView? view) => view != null ? view.ViewID : 0;

        // Sort a grabbable into valuable / weapon / item and honour that category's toggle.
        private static bool PhysObjectAllowed(PhysGrabObject physObject)
        {
            if (physObject.GetComponent<ValuableObject>() != null)
                return PluginConfig.FloatValuables.Value;

            var attributes = physObject.GetComponent<ItemAttributes>();
            if (attributes != null && attributes.item != null && IsWeapon(attributes.item.itemType))
                return PluginConfig.FloatWeapons.Value;

            return PluginConfig.FloatItems.Value;
        }

        private static bool IsWeapon(SemiFunc.itemType type)
        {
            return type == SemiFunc.itemType.gun
                || type == SemiFunc.itemType.melee
                || type == SemiFunc.itemType.launcher
                || type == SemiFunc.itemType.grenade
                || type == SemiFunc.itemType.mine;
        }

        private void Register(int key, int viewId, Vector3 position, PhysGrabObject? physObject, PlayerAvatar? player)
        {
            if (_seen.Add(key))
                _targets.Add(new FloatTarget(key, viewId, position, physObject, player));
        }

        // Multiplayer: drive the game's networked area effect so every client (modded or not)
        // spawns the real affect. Re-fire the whole batch when it's about to lapse; in between,
        // affect only newcomers so a freshly-arrived object doesn't hang unfloated until the cycle.
        private void NetworkPulse()
        {
            // Someone who joined mid-float missed the last batch: CreateAffectsRPC isn't buffered,
            // so they'd watch a pad's worth of loot hang in the air with no sparkle on it until the
            // cycle came round. A change in the headcount forces the next pulse to be a full one.
            int players = PhotonNetwork.CurrentRoom != null ? PhotonNetwork.CurrentRoom.PlayerCount : 0;
            if (players != _playerCount)
            {
                _playerCount = players;
                _nextPulse = 0f;
            }

            if (_targets.Count == 0)
            {
                _pulsed.Clear();
                return;
            }

            bool full = Time.time >= _nextPulse;
            _viewIds.Clear();
            _times.Clear();
            foreach (FloatTarget target in _targets)
            {
                if (target.ViewId == 0)
                    continue;
                if (!full && _pulsed.Contains(target.Key))
                    continue; // already floating, leave it be until the next full refresh
                _viewIds.Add(target.ViewId);
                _times.Add(AffectTime);
            }

            if (_viewIds.Count > 0)
                FireOrb(_viewIds.ToArray(), _times.ToArray());

            if (full)
            {
                _nextPulse = Time.time + NetworkPulseInterval;
                _pulsed.Clear();
            }
            foreach (FloatTarget target in _targets)
                _pulsed.Add(target.Key);
        }

        // Borrow the staff's networked orb purely as a host for its area-effect RPC: spawn it out of
        // sight, stop it flying, fire CreateAffectsRPC at our targets, then clean the orb up. The
        // affects it spawns are independent objects that live out their own timer on each client.
        private void FireOrb(int[] viewIds, float[] times)
        {
            if (string.IsNullOrEmpty(_orbResourcePath))
                return;

            var hidden = new Vector3(0f, -1000f, 0f);
            GameObject orb = PhotonNetwork.Instantiate(_orbResourcePath, hidden, Quaternion.identity, 0);
            if (orb == null)
                return; // PUN logs its own error and hands back null when the pool can't find the path

            var projectile = orb.GetComponent<SlowProjectile>();
            if (projectile != null)
                projectile.enabled = false;

            var area = orb.GetComponentInChildren<SemiAreaOfEffect>(true);
            if (area == null || area.photonView == null)
            {
                PhotonNetwork.Destroy(orb);
                return;
            }

            area.photonView.RPC("CreateAffectsRPC", RpcTarget.All, viewIds, times, hidden, Vector3.up);
            StartCoroutine(DestroyOrbLater(orb));
        }

        private IEnumerator DestroyOrbLater(GameObject orb)
        {
            yield return new WaitForSeconds(1f); // let the RPC reach everyone before removing it
            if (orb != null)
                PhotonNetwork.Destroy(orb);
        }

        private void ApplyFloat(FloatTarget target)
        {
            // One staff affect per target, kept alive for the sparkle + zero-g. Passing the avatar
            // (null for objects/enemies) lets the affect run its full player handling: tumble,
            // wings and the input-driven drift that lets a floating Semibot still steer itself.
            // Its particles are set to not auto-destroy, so it survives between ticks.
            if (target.PhysObject == null)
                return;
            if (_activeAffects.TryGetValue(target.Key, out SemiAffect existing) && existing != null)
            {
                existing.timer = existing.timerTotal;
                return;
            }

            var affect = Object.Instantiate(_affectPrefab!, target.Position, Quaternion.identity)
                .GetComponent<SemiAffect>();
            affect.direction = Vector3.up;
            affect.positionOfOriginalAreaOfEffect = target.Position;
            affect.SetupSingleplayer(target.PhysObject.transform, target.PhysObject, AffectTime, target.Player);
            foreach (ParticleSystem ps in affect.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = ps.main;
                main.stopAction = ParticleSystemStopAction.None;
            }
            _activeAffects[target.Key] = affect;
        }

        // Destroy the affect for anything that has left every pad. The affects no longer
        // self-destroy, so this is what makes the float stop on exit.
        private void PruneLeftBehind()
        {
            if (_activeAffects.Count == 0)
                return;
            _stale.Clear();
            foreach (KeyValuePair<int, SemiAffect> entry in _activeAffects)
                if (!_seen.Contains(entry.Key))
                {
                    if (entry.Value != null)
                        Object.Destroy(entry.Value.gameObject);
                    _stale.Add(entry.Key);
                }
            foreach (int key in _stale)
                _activeAffects.Remove(key);
        }

        // Borrow the zero-gravity staff's effect prefab at runtime instead of hardcoding it:
        // item -> staff -> launched orb -> the area effect that carries the floating affect.
        // The staff only has to exist in the item list; nobody needs to own it.
        //
        // Other mods can register items that carry the same component chain, and iteration order
        // over a modded itemDictionary isn't fixed, so the pick is ranked rather than first-wins,
        // and never by name. FireOrb hands the orb's path to PhotonNetwork.Instantiate, the same
        // call the staff itself makes in ItemStaffZeroGravity.CastSpell, and MultiplayerPool resolves
        // that path with Resources.Load<GameObject> or, for an "AssetBundles/..." path, a loaded
        // bundle. So:
        //  - a bundle-backed orb (Bundle set) or one with no path is skipped outright: the pool can
        //    only find it if the bundle happens to be loaded, and the affect chain is theirs anyway;
        //  - an orb that plain Resources.Load answers for is the vanilla staff's. Taken on sight;
        //  - an orb only the typed load answers for is still spawnable through the pool, so it's
        //    kept as a fallback in case a lobby has a replacement staff and no vanilla one.
        private bool TryResolveEffect()
        {
            StatsManager stats = StatsManager.instance;
            if (stats == null || stats.itemDictionary.Count == 0)
                return false; // items load at run start; keep trying until they're there

            bool sawStaff = false;
            int skipped = 0;
            Item? fallbackItem = null;
            GameObject? fallbackAffect = null;
            string? fallbackPath = null;
            foreach (Item item in stats.itemDictionary.Values)
            {
                GameObject? itemPrefab = item != null ? item.prefab?.Prefab : null;
                var staff = itemPrefab != null ? itemPrefab.GetComponentInChildren<ItemStaffZeroGravity>(true) : null;
                if (staff == null)
                    continue;

                sawStaff = true;
                PrefabRef? projectile = staff.projectilePrefab;
                if (projectile == null || projectile.Bundle != null || !projectile.IsValid())
                {
                    skipped++;
                    continue;
                }

                GameObject? orb = projectile.Prefab;
                var area = orb != null ? orb.GetComponentInChildren<SemiAreaOfEffect>(true) : null;
                GameObject? affectPrefab = area?.semiAffectPrefab?.Prefab;
                if (affectPrefab == null || affectPrefab.GetComponentInChildren<SemiAffectZeroGravity>(true) == null)
                    continue;

                // The two loads are not the same question. Resources.Load<GameObject>(path) compiles
                // to Resources.Load(path, typeof(GameObject)), which is the overload REPOLib patches
                // to hand back the prefabs mods register with it, so it answers for a look-alike as
                // readily as for the staff. The untyped Resources.Load(path) asks for typeof(Object),
                // which that patch passes straight through, so it only answers for an orb that really
                // sits in a Resources folder. That, and nothing else, is the vanilla staff.
                string path = projectile.ResourcePath;
                if (Resources.Load(path) != null)
                {
                    Adopt(item!, affectPrefab, path, skipped, "vanilla");
                    return true;
                }
                if (fallbackItem == null && Resources.Load<GameObject>(path) != null)
                {
                    fallbackItem = item;
                    fallbackAffect = affectPrefab;
                    fallbackPath = path;
                }
            }

            if (fallbackItem != null)
            {
                Adopt(fallbackItem, fallbackAffect!, fallbackPath!, skipped, "registered by another mod, no vanilla staff found");
                return true;
            }

            // A populated dictionary with no usable effect means the chain really isn't there.
            // Give it a few run-start ticks first to rule out a partial load, then give up loudly.
            if (++_resolveAttempts >= 5)
            {
                _resolveFailed = true;
                ZeroGravityExtraction.Logger.LogWarning(
                    $"Zero-gravity staff effect not found (scanned {stats.itemDictionary.Count} items, staff present: {sawStaff}, bundle look-alikes skipped: {skipped}); floating disabled.");
            }
            return false;
        }

        private void Adopt(Item item, GameObject affectPrefab, string orbPath, int skipped, string how)
        {
            _affectPrefab = affectPrefab;
            _orbResourcePath = orbPath;
            ZeroGravityExtraction.LogInfo($"Resolved zero-gravity effect from '{item.name}' ({how}; bundle look-alikes skipped: {skipped}).");
        }
    }
}
