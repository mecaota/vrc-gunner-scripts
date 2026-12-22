using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Mecaota.Gunner
{
    // 足元が検知エリア(BoxCollider)内のプレイヤーを rig で自動照準・発射する。GunnerController と同じ GameObject には置かない。
    // ターゲット検索と発射は rig のオーナー端末のみ実行する(_FireWith はオーナー権を奪うため全端末で呼ばない)。
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GunnerAutoAim : UdonSharpBehaviour
    {
        private const float MinEyeHeight = 0.2f;

        public GunnerController rig;                     // 制御対象の rig
        public BoxCollider zone;                  // 検知エリア。空なら同じ GameObject の BoxCollider を使用
        public float interval = 0.2f;             // ターゲット検索と照準の更新間隔(秒)
        public float fireInterval = 3f;           // 発射間隔(秒)
        public float aimHeight = 0.7f;            // 狙う高さ(ターゲットの目の高さに対する割合)
        public GameObject[] emitterSwitches = new GameObject[0]; // 射出口ごとの有効/無効 GameObject。非アクティブなら無効、未設定なら常時有効
        public int[] firePayloads;                // 射出口ごとの payload。未設定や範囲外は 0

        private VRCPlayerApi[] players = new VRCPlayerApi[16];
        private float nextTickAt;
        private bool wasOwner;
        private bool aiming;            // オーナー側: この端末で rig に照準を設定中(待機中や対象不在時に 1 回解除する)
        private float lastFireAt = -1000f;

        private void Start()
        {
            if (zone == null) zone = GetComponent<BoxCollider>();
        }

        private void OnDisable()
        {
            // ローカルの照準だけ解除する(オーナー権取得や同期はしない)。オーナーなら次の送信で同期も戻る。
            if (aiming && rig != null) StopAim();
            aiming = false;
            // 再有効化時も、オーナー取得直後と同様に fireInterval 待ってから撃つ。
            wasOwner = false;
        }

        private void Update()
        {
            float now = Time.time;
            if (now < nextTickAt) return;
            nextTickAt = now + Mathf.Max(interval, 0.02f);
            if (rig == null || zone == null) return;

            bool owner = Networking.IsOwner(rig.gameObject);
            if (owner && !wasOwner)
            {
                // 前オーナーの照準が残っている場合があるため、オーナー交代直後に 1 回リセットする。
                aiming = true;
                // オーナー交代直後は即座に撃たず、前オーナーの直前発射と連射にならないよう fireInterval 待つ。
                lastFireAt = now;
            }
            if (!owner)
            {
                // 非オーナー端末は発射やオーナー権取得を行わない。
                // 元オーナー時代に書き込んだローカル照準が新オーナーの同期照準より優先されないよう、ローカル値のみ戻す(ResetAim / _SetAimEmitters は非同期)。
                if (aiming) StopAim();
                wasOwner = false;
                aiming = false;
                return;
            }
            wasOwner = true;
            Step(now);
        }

        private void Step(float now)
        {
            // preFireClip の再生完了までは照準を維持する。
            if (rig._IsPreFiring()) return;
            // 発射予定の 1〜2 tick 前から照準を開始し、fireInterval 到達で発射する(フレームずれ対策で 2 tick 分の余裕を取る)。それ以外は初期向きへ戻す。
            float waited = now - lastFireAt;
            int e = -1;
            Vector3 point = Vector3.zero;
            if (waited >= fireInterval - 2f * Mathf.Max(interval, 0.02f))
            {
                // 1. 検知エリア内で中心に最も近いプレイヤーを選択。
                Vector3 center = zone.transform.TransformPoint(zone.center);
                VRCPlayerApi target = null;
                float best = float.MaxValue;
                int count = VRCPlayerApi.GetPlayerCount();
                if (players.Length < count) players = new VRCPlayerApi[count + 8];
                VRCPlayerApi.GetPlayers(players);
                for (int i = 0; i < count; i++)
                {
                    VRCPlayerApi p = players[i];
                    if (!Utilities.IsValid(p)) continue;
                    Vector3 pos = p.GetPosition();
                    if (!InZone(pos)) continue;
                    float d = (pos - center).sqrMagnitude;
                    if (d >= best) continue;
                    best = d;
                    target = p;
                }
                // 2. 照準点に最も近い有効な射出口を選択(壁や射程は判定しない)。
                if (target != null)
                {
                    float eye = Mathf.Max(target.GetAvatarEyeHeightAsMeters(), MinEyeHeight);
                    point = target.GetPosition() + Vector3.up * (eye * aimHeight);
                    e = NearestEmitter(point);
                }
            }
            if (e < 0)
            {
                if (aiming) StopAim();
                aiming = false;
                return;
            }

            // 3. 選んだ射出口だけを対象にして照準し、発射間隔に達していれば発射する。
            rig._SetAimEmitters(1 << e);
            rig._SetAimTarget(point);
            aiming = true;
            if (waited < fireInterval) return;
            lastFireAt = now;
            rig._FireWith(e, firePayloads != null && e < firePayloads.Length ? firePayloads[e] : 0);
        }

        private int NearestEmitter(Vector3 point)
        {
            Transform[] list = rig.emitters;
            if (list == null) return -1;
            int count = Mathf.Min(list.Length, rig._EmitterCount());
            int pick = -1;
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (list[i] == null || (i < emitterSwitches.Length && emitterSwitches[i] != null && !emitterSwitches[i].activeInHierarchy)) continue;
                float d = (list[i].position - point).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                pick = i;
            }
            return pick;
        }

        // BoxCollider のローカル空間で比較するため、回転・スケールにも対応する。
        private bool InZone(Vector3 position)
        {
            Vector3 p = zone.transform.InverseTransformPoint(position) - zone.center;
            Vector3 h = zone.size * 0.5f;
            return Mathf.Abs(p.x) <= h.x && Mathf.Abs(p.y) <= h.y && Mathf.Abs(p.z) <= h.z;
        }

        // 照準を解除し、射出口を初期向きへ戻す。
        private void StopAim()
        {
            rig.ResetAim();
            rig._SetAimEmitters(-1);
        }
    }
}
