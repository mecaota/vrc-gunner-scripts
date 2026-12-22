using UdonSharp;
using VRC.SDKBase;

namespace Mecaota.Gunner
{
    // 射撃中、ローカルプレイヤーを Immobilize で固定する。移動速度は変更しないため、移動速度を参照する他スクリプトと干渉しない。
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class GunnerMoveHold : UdonSharpBehaviour
    {
        public bool holdWhileActive = true;

        // true の間、_Release() でも Immobilize を解除しない。Immobilize は単一フラグのため、
        // 座席など他ギミックが固定中のプレイヤーを誤って解放しないよう外部からこのフラグで制御する。
        public bool releaseBlocked;

        [System.NonSerialized] public bool holding;    // このコンポーネントが Immobilize を有効化し、まだ解除していない状態

        public void _Hold()
        {
            if (!holdWhileActive || holding) return;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local)) return;
            local.Immobilize(true);
            holding = true;
        }

        public void _Release()
        {
            if (!holding) return;
            holding = false;
            if (releaseBlocked) return;
            VRCPlayerApi local = Networking.LocalPlayer;
            if (Utilities.IsValid(local)) local.Immobilize(false);
        }
    }
}
