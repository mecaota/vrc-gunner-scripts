using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Mecaota.Gunner
{
    // VRC_Pickup の持ち手とトリガー入力のみを検出する。Pickup イベントを受信するため VRC_Pickup と同じ GameObject に配置する。
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class GunnerPickupInput : UdonSharpBehaviour
    {
        public const int HandLeft = 0, HandRight = 1, HandEither = 2;

        public GunnerHandController controller;
        public VRC_Pickup pickup;                 // 空なら同じ GameObject の VRC_Pickup を取得
        public int hand = HandLeft;               // VR 時のみ有効な撃てる手。デスクトップはどちらの手でも可

        [System.NonSerialized] public bool held;

        private bool vrKnown, vr;

        private void Start()
        {
            if (pickup == null) pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        }

        // ローカルプレイヤーが許可された手で所持中なら true(デスクトップは所持中なら常に true)。
        public bool _Allowed()
        {
            if (!held || pickup == null) return false;
            VRC_Pickup.PickupHand current = pickup.currentHand;
            if (current == VRC_Pickup.PickupHand.None) return false;
            if (!IsVR()) return true;
            if (hand == HandEither) return true;
            if (hand == HandRight) return current == VRC_Pickup.PickupHand.Right;
            return current == VRC_Pickup.PickupHand.Left;
        }

        private bool IsVR()
        {
            if (vrKnown) return vr;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local)) return false;
            vr = local.IsUserInVR();
            vrKnown = true;
            return vr;
        }

        public override void OnPickup()
        {
            held = true;
            if (controller != null) controller._Refresh();
        }

        public override void OnDrop()
        {
            held = false;
            if (controller != null) controller._Refresh();
        }

        public override void OnPickupUseDown()
        {
            if (controller != null) controller._OnUseDown();
        }

        public override void OnPickupUseUp()
        {
            if (controller != null) controller._OnUseUp();
        }
    }
}
