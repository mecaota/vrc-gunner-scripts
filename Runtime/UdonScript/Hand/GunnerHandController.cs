using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Mecaota.Gunner
{
    // 手持ち発射器の本体。所持状態の切り替え、トリガー押下/解放、AfterRelease 当たり判定ウィンドウを管理する。
    // 同期状態は持たず、発射と照準の同期は rig が担当する。
    [UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
    public class GunnerHandController : UdonSharpBehaviour
    {
        public const int CollideAlways = 0, CollideAfterRelease = 1;

        public GunnerController rig;
        public GunnerPickupInput input;
        public GunnerMoveHold hold;               // 任意: 所持中にプレイヤーを固定したい場合に指定

        public int emitter = -1;                  // -1 = 単一射出口に限定しない(useEmitters または rig の既存マスクを使用)。0 以上なら所持中の照準・発射をその射出口のみに限定(useEmitters より優先)
        public int payload;                       // rig へ渡す整数 payload。解釈はレシーバー側で行う
        // CollideAfterRelease: トリガー押下中の連射は素通りし、放した後に残った粒子が streamHitInterval ごとに当たる。
        public int collideMode = CollideAlways;
        public float releaseWindow = 3f;          // CollideAfterRelease: トリガーを放した後に当たり判定を残す最大秒数
        public bool followBone;                   // 所持中のみ rig のボーン連動を有効にする(終了時に元へ戻す)
        public bool resetAimOnEnd = true;
        // 所持中に rig へ設定する照準対象マスク(ビット i = 射出口 i、rig._SetAimEmitters)。0 = 既存マスクを維持(初期状態では全射出口)。
        // このコンポーネントがマスクを設定した場合のみ、所持終了時に -1(全射出口)へ戻す。
        public int useEmitters;

        private bool active;
        private bool triggerDown;
        private bool streaming;
        private bool boneChanged;
        private bool emittersChanged;
        private bool closePending;
        private float closeAt;

        private void Update()
        {
            _Refresh();
            if (active) rig._SetAimTarget(input.transform.position + input.transform.forward * Mathf.Max(rig._Range(Mathf.Max(emitter, 0)), 1f));
            if (closePending) StepWindow();
        }

        private void OnDisable()
        {
            Deactivate();
            if (closePending)
            {
                // 以降の Update でウィンドウを閉じられないため、rig の当たり判定設定を即座に戻す。
                closePending = false;
                if (rig != null) rig._SetCollision(true);
            }
        }

        public override void OnPlayerRespawn(VRCPlayerApi player)
        {
            // リスポーン後も所持中であれば、次フレームの Update で再度有効化される。
            if (Utilities.IsValid(player) && player.isLocal) Deactivate();
        }

        // ピックアップの着脱時に入力側から、また所持状態変化に追従するため毎フレーム呼ばれる。持ち手変更や rig 無効化時も終了する。
        public void _Refresh()
        {
            bool want = Want();
            if (want == active) return;
            if (want) Activate();
            else Deactivate();
        }

        public void _OnUseDown()
        {
            _Refresh();
            if (!active || triggerDown) return;
            triggerDown = true;
            int use = emitter < 0 ? -1 : 1 << emitter;
            if ((use & ~rig.streamMask) != 0) rig._FireWith(emitter, payload);
            if ((use & rig.streamMask) == 0) return;
            if (collideMode == CollideAfterRelease)
            {
                closePending = false;
                rig._SetCollision(false);
            }
            rig._StartStreamWith(payload);
            streaming = true;  // preFireClip の _AnimFire 待機中も連射フラグを立てて StopStream() を受け付ける
        }

        public void _OnUseUp()
        {
            if (!triggerDown) return;
            triggerDown = false;
            if (!streaming) return;
            streaming = false;
            if (rig == null) return;
            rig.StopStream();
            if (collideMode == CollideAfterRelease) OpenWindow(true);
        }

        public bool _IsActive() { return active; }

        // ---------------- 有効化 / 無効化 ----------------

        private bool Want()
        {
            return rig != null && rig.gameObject.activeInHierarchy && input != null && input._Allowed();
        }

        private void Activate()
        {
            // followBone が有効な手持ちオブジェクトは、取得時に rig のオーナー権を取り、照準を最初から他端末へ同期する。
            // rig 側で最初から boneFollow が true の場合も下の _SetBoneFollow が呼ばれないため、ここで取得する。
            // followBone が false の場合は、初回発射時に rig 側でオーナー権を取得する。
            if (followBone) rig._TakeOwnership();
            active = true;
            triggerDown = false;
            if (hold != null) hold._Hold();
            int set = emitter >= 0 ? 1 << emitter : useEmitters;
            if (set != 0)
            {
                rig._SetAimEmitters(set);
                emittersChanged = true;
            }
            if (followBone && !rig._IsBoneFollowing())
            {
                rig._SetBoneFollow(true);
                boneChanged = rig._IsBoneFollowing();
            }
            if (collideMode == CollideAfterRelease && !closePending) rig._SetCollision(false);
        }

        // 冪等な終了処理。強制終了時はパーティクルが消えるまで当たり判定を off のままにする。
        private void Deactivate()
        {
            if (!active) return;
            active = false;
            triggerDown = false;
            bool wasStreaming = streaming;
            streaming = false;
            if (hold != null) hold._Release();
            if (rig == null) return;
            // 先に照準を解除する。続く停止とボーン連動解除が「照準なし」を同期し、他端末でも射出口が初期向きに戻る。
            if (resetAimOnEnd) rig.ResetAim();
            if (emittersChanged)
            {
                emittersChanged = false;
                rig._SetAimEmitters(-1);
            }
            if (wasStreaming)
            {
                rig.StopStream();
                if (collideMode == CollideAfterRelease) OpenWindow(false);
            }
            else if (collideMode == CollideAfterRelease && !closePending) rig._SetCollision(true);
            if (boneChanged)
            {
                boneChanged = false;
                if (Networking.IsOwner(rig.gameObject)) rig._SetBoneFollow(false);
            }
        }

        // ---------------- 毎フレーム ----------------

        private void OpenWindow(bool collide)
        {
            rig._SetCollision(collide);
            closePending = true;
            closeAt = Time.time + Mathf.Max(releaseWindow, 0.1f);
        }

        // 飛翔中のパーティクルが無くなればウィンドウを早期終了し、他人が後から始めた連射へ干渉しないようにする。
        private void StepWindow()
        {
            if (rig == null) { closePending = false; return; }
            if (Time.time < closeAt && rig._IsStreamInFlight()) return;
            closePending = false;
            rig._SetCollision(!(active && collideMode == CollideAfterRelease));
        }
    }
}
