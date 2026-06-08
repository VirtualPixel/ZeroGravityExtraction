using Photon.Pun;
using UnityEngine;

namespace ZeroGravityExtraction.Services
{
    // Lives on PunManager so a client without host authority can ask the host to toggle a pad's
    // zero-gravity. The host is the only one that acts on it.
    public class ZeroGravityNet : MonoBehaviour
    {
        [PunRPC]
        public void ZGE_TogglePad(int padViewId, PhotonMessageInfo info = default)
        {
            if (!SemiFunc.IsMasterClientOrSingleplayer())
                return;
            PhotonView view = PhotonView.Find(padViewId);
            if (view == null)
                return;
            var point = view.GetComponent<ExtractionPoint>();
            if (point != null)
                ZeroGravityPadService.Instance?.TogglePadByPoint(point);
        }
    }
}
