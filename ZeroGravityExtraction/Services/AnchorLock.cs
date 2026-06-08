using UnityEngine;

namespace ZeroGravityExtraction.Services
{
    // Welds the grab anchor to its spot: kinematic, frozen, and pinned to its baked local
    // position/size every step so neither the drone's pull nor a passing Semibot can shove it.
    public class AnchorLock : MonoBehaviour
    {
        private Rigidbody? _rb;

        private void Awake() => _rb = GetComponent<Rigidbody>();

        private void FixedUpdate() => Pin();
        private void LateUpdate() => Pin();

        private void Pin()
        {
            if (_rb != null)
            {
                _rb.isKinematic = true;
                _rb.constraints = RigidbodyConstraints.FreezeAll;
            }
            transform.localPosition = AnchorSettings.GrabOffset;
            transform.localRotation = Quaternion.identity;
            transform.localScale = Vector3.one * AnchorSettings.Size;
        }
    }
}
