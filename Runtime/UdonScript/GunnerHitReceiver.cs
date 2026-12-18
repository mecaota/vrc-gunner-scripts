using UdonSharp;

namespace Mecaota.Gunner
{
    // GunnerController のイベントを受けるレシーバー基底クラス。必要なメソッドのみ override し、ヒット情報は rig の hit* フィールドから参照する。
    public abstract class GunnerHitReceiver : UdonSharpBehaviour
    {
        // true のとき毎フレーム _OnGunnerLateStep を呼び、hitStart / hitWorld / hitLive を更新する(既定 false)。
        // ヒット時のみ反応するレシーバーだけなら false のままにし、毎フレームの座標計算を省く。
        public bool wantsLateStep;

        // 全端末: ヒット到達時(rig.hitReplay が true なら Late Joiner 向け復元のため演出・音を再生しない)。
        public virtual void _OnHit(GunnerController rig) { }

        // 全端末: 到達済みのヒットが破棄・削除・上書きされたとき。
        public virtual void _OnHitGone(GunnerController rig) { }

        // 全端末: 単発発射時または連射開始時。詳細は rig の fireEmitter / fireStream / fireReplay / firePayload を参照。
        // 発射処理の途中で呼ばれるため、この中から再発射や履歴クリアを行わない。
        public virtual void _OnFire(GunnerController rig) { }

        // 全端末: wantsLateStep が true のとき毎フレーム PostLateUpdate の最後に呼ばれる。
        public virtual void _OnGunnerLateStep(GunnerController rig) { }

        // 全端末: rig のオーナー変更時(オーナー判定は Networking.IsOwner(rig.gameObject) で行う)。
        public virtual void _OnGunnerOwner(GunnerController rig) { }
    }
}
