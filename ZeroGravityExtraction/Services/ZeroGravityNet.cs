using Photon.Pun;
using UnityEngine;

namespace ZeroGravityExtraction.Services
{
    // Lives on PunManager's GameObject and rides its shared PhotonView. A client without host
    // authority asks the host to toggle a pad through here; only the host acts on it. Whether the
    // host runs the mod at all is a room property the host stamps (see ZeroGravityPadService), so
    // nothing has to be sent toward a joiner while they're still loading.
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
