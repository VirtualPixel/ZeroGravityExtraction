using Photon.Pun;
using Photon.Realtime;

namespace ZeroGravityExtraction.Services
{
    // Lives on PunManager's GameObject and rides its shared PhotonView. Two jobs:
    //  - The host tells joining players it's running the mod, so a client only ever builds a grab
    //    spot when the host will actually act on it. Nothing is sent toward an unmodded host, so
    //    joining one stays completely silent — no spot, no traffic.
    //  - A client without host authority can ask the host to toggle a pad; only the host acts.
    public class ZeroGravityNet : MonoBehaviourPunCallbacks
    {
        // A client's belief is per-room: drop it on every room change and wait to hear it again,
        // so leaving a modded host for an unmodded one doesn't carry the flag over.
        public override void OnJoinedRoom() => ZeroGravityPadService.HostHasMod = false;

        public override void OnLeftRoom() => ZeroGravityPadService.HostHasMod = false;

        // Host side: greet each joiner so they know the host has the mod (covers late joiners too).
        public override void OnPlayerEnteredRoom(Player newPlayer)
        {
            if (SemiFunc.IsMasterClientOrSingleplayer())
                photonView.RPC("ZGE_HostPresent", newPlayer);
        }

        // Client side: trust this only from the host.
        [PunRPC]
        public void ZGE_HostPresent(PhotonMessageInfo info)
        {
            if (info.Sender != null && info.Sender.IsMasterClient)
                ZeroGravityPadService.HostHasMod = true;
        }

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
