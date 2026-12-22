using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace Mecaota.Gunner
{
    // 本体: 設定、ヒット同期、射撃、当たり判定、飛翔制御、照準・ボーン連動、毎フレーム更新。
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class GunnerController : UdonSharpBehaviour
    {
        // ---------------- 定数 ----------------

        public const int KindNone = 0;
        public const int KindWorld = 1;
        public const int KindMoving = 2;
        public const int KindPlayer = 3;
        public const int FireSingle = 0;
        public const int FireStream = 1;
        public const int AimNone = 0;
        public const int AimTarget = 2;      // 1 と 3 は削除済み旧定数の欠番。同期値のため番号は詰めない
        public const int MaxEmitters = 16;

        /// <summary>
        /// 同期リングバッファの長さ。ビルド間で統一する必要があり、PC と Android で一致させる。
        /// maxHits はローカルで保持する最新ヒット件数のみを制限する。
        /// </summary>
        public const int SyncSlots = 16;

        /// <summary>
        /// 同期記録に格納できるターゲット識別子の上限(16 bit)。playerId がこれを超えたプレイヤーは
        /// プレイヤーヒットとして記録せず、背景など後ろのコライダーへ貫通させる。
        /// </summary>
        public const int MaxTargetIndex = 0xFFFF;

        // hMeta のビット配置(31 bit。符号ビット不使用のため非負)。
        private const int EmitterShift = 0;
        private const int EmitterMask = 0xF;
        private const int KindShift = 4;
        private const int KindMask = 0x7;
        private const int BoneShift = 7;
        private const int BoneMask = 0x7F;
        private const int BoneNoneCode = 0x7F;
        private const int IndexShift = 14;
        private const int IndexMask = 0xFFFF;
        private const int InstantBit = 1 << 30;

        // hWriter のビット配置: 記録者(playerId 下位 12 bit)とサーバー時刻(16 ms 単位、19 bit、約 2.3 時間で一周)。
        // 同一 seq の競合や、Late Joiner における新規・既存記録の判別に使う。
        private const int TickShift = 4;
        private const int TickMask = 0x7FFFF;
        private const int TickMs = 16;
        private const int WriterIdShift = 19;
        private const int WriterIdMask = 0xFFF;
        private const int JoinMarginMs = 1000;  // 参加時刻よりこの時間以内の古い記録はリアルタイムヒットとみなす

        private const int PlayerLayers = (1 << 9) | (1 << 10);
        private const int CastBuffer = 32;
        private const float PreFireSlack = 0.1f;    // preFireClip 長への加算秒数。Animator の遷移遅延で _AnimFire を取りこぼさないための余裕
        private const float SendInterval = 0.2f;   // 連射ヒットと照準の送信間隔(最大 5 Hz)
        private const float AimSyncTan = 0.0087f; // tan 0.5°。照準点が rig からの距離のこの割合を超えて動いたら同期する
        private const float BodyRadiusMin = 0.08f;  // メートル。小柄なアバターにも当てる下限
        private const float BodyRadiusMax = 0.5f;   // メートル。巨大アバターが周囲の弾を過度に吸わない上限
        private const float ImpactProbe = 0.3f;     // メートル
        private const float ImpactLift = 0.02f;     // メートル。着弾パーティクルが面に埋まらないオフセット
        // 真上/真下付近のヨー反転防止(ジンバルガード): 初期向きから上下にこの角度(度)を超えるとヨーを直前値に固定する。
        // 可動域がこれ以下の射出口(既定 60°)では発動しない。
        private const float FlipPitch = 80f;
        // boneMaxSpeeds 使用時、追従速度が 0 から上限に達するまでの時間(秒)。最大加速度 = 上限 / BoneRampTime。
        private const float BoneRampTime = 0.25f;
        // boneMaxSpeeds 使用時、目標角度との差と速度が十分小さければ目標へピタリと止める閾値(度)。
        private const float SettleAngle = 0.01f;
        // boneMaxSpeeds 使用時、1 フレームのステップ時間上限(秒)。フレーム落ち時のオーバーシュート防止。
        private const float BoneStepMax = 0.1f;
        private const int CatchUpMax = 3;        // スパイク後の 1 フレームあたり連射粒子生成数の上限

        // ---------------- セットアップ(エディタが書く) ----------------

        public GunnerEmitter[] muzzles;           // 並び順が射出口番号(同期記録と GunnerPre<n> が参照)
        public Transform[] movers;                // 追従対象の動くオブジェクト(自身または子への着弾が追従)
        public GunnerHitReceiver[] receivers;    // イベント通知先のレシーバー一覧。実行中は _Register で追加

        public int maxHits = 16;                  // ローカルで保持する履歴件数(1..SyncSlots)。同期配列長は 16 固定
        // ヒット対象レイヤーは射出口パーティクルの Collision > Collides With(Collision 無効時も参照)。プレイヤーにはオーナー含め常に当たる
        public float playerRadius = 0.12f;        // 体の半径(ターゲットの目の高さに対する割合)
        public bool recheckOnImpact = true;       // 単発着弾時、撃たれた本人の端末で体との交差を再判定する
        public float recheckSlack = 0.1f;         // 再判定時に体の半径へ加える余裕(m)。静止中にかすめた弾の外れ防止用
        public bool boneFollow;                   // ボーン連動の初期値。BoneFollowOn / Off で動的に変更・同期
        public Animator fireAnimator;             // 任意: preFireClip 再生用 Animator。空なら即発射(Sync Animator で構築)

        // ---------------- 射出口ごとの設定値(_LoadMuzzles でコピー) ----------------

        // 毎フレーム他の Behaviour フィールドを参照しないよう、内部配列へキャッシュする。
        [System.NonSerialized] public Transform[] emitters;         // GunnerAutoAim からも参照
        private ParticleSystem[] shotParticles;
        private Transform[][] turns;
        private float[][] turnLimits;
        private int[] fireModes;
        // リンク単位で、ボーンを動かしている先頭射出口(linkLead)の値を使う。
        private float[] boneStrengths;
        private float[] boneSmooths;
        private float[] boneMinSpeeds;
        // 0 より大きいとき、角速度を上限でクランプし加速度も BoneRampTime 秒で上限に達するまでに制限する。
        private float[] boneMaxSpeeds;
        // 同期せず、各端末が NotifyFire / NotifyHit を受けてローカル再生する。
        private AudioSource[] fireSources;
        private AudioSource[] impactSources;
        private AudioClip[] fireClips;
        private AudioClip[] impactClips;
        private float[] fireMinIntervals;
        private float[] impactMinIntervals;
        private ParticleSystem[] impactParticles;
        private int[] impactBursts;
        private float[] shotSpeeds;
        private float[] maxRanges;
        private float[] castRadii;
        private float[] streamRates;
        private float[] streamHitIntervals;
        private int[] streamCollides;

        // ---------------- 同期(Manual) ----------------

        [UdonSynced] private int hSeq;                         // 累計記録数。seq q に対応するスロットは (q - 1) % SyncSlots
        [UdonSynced] private int[] hMeta = new int[0];
        [UdonSynced] private int[] hPayload = new int[0];
        [UdonSynced] private Vector3[] hLocal = new Vector3[0]; // ワールド座標、またはターゲットのローカル座標
        [UdonSynced] private int[] hWriter = new int[0];       // 記録者とサーバー時刻(ビット構成は定数定義を参照)
        [UdonSynced] private int[] mSeq = new int[0];          // 射出口ごとのミス弾数
        [UdonSynced] private Vector3[] mDir = new Vector3[0];  // 射出口ごとの最新ミス弾の方向
        [UdonSynced] private int mPayload;                     // 最新ミス弾の payload(全射出口で共有)
        [UdonSynced] private int stopSeq;
        [UdonSynced] private bool streamOn;
        [UdonSynced] private int streamPayload;
        [UdonSynced] private byte aimSyncMode;
        [UdonSynced] private Vector3 aimSync;
        [UdonSynced] private ushort aimEmitSync;               // 照準対象マスク(ビット i = 射出口 i、0 = 全体)。照準と一緒に同期
        [UdonSynced] private byte boneMode;                    // 0 = boneFollow 初期値のまま、1 = off、2 = on

        // ---------------- レシーバー用(現在のヒット情報) ----------------

        [System.NonSerialized] public int hitSlot = -1;
        [System.NonSerialized] public int hitSeq;
        [System.NonSerialized] public int hitEmitter = -1;
        [System.NonSerialized] public int hitKind;
        [System.NonSerialized] public int hitIndex = -1;       // movers インデックスまたは playerId
        [System.NonSerialized] public int hitBone = -1;        // HumanBodyBones の int。-1 = プレイヤー根元
        [System.NonSerialized] public Vector3 hitLocal;
        [System.NonSerialized] public Vector3 hitPoint;
        [System.NonSerialized] public float hitDistance;
        [System.NonSerialized] public int hitPayload;
        [System.NonSerialized] public bool hitReplay;
        [System.NonSerialized] public bool hitStream;
        // ターゲット解決不可(プレイヤー退出、movers 不在)時は false。その場合 hitPoint は最後に解決できたワールド座標、
        // 一度も解決していなければ Vector3.zero。
        [System.NonSerialized] public bool hitResolved;

        // ---------------- レシーバー用(_OnFire の情報) ----------------

        [System.NonSerialized] public int fireEmitter = -1;    // 連射開始時は -1(対象射出口全体)
        [System.NonSerialized] public bool fireStream;         // 連射開始なら true
        [System.NonSerialized] public bool fireReplay;         // 入室時から継続中の連射なら true(発射音を鳴らさない判定に使う)
        // 発射時の payload。ヒット弾は記録値、ミス弾は発射値、連射は連射値。
        // ミス弾の payload は rig に 1 つだけ同期するため、送信前に別値で撃ち直すと他端末では後の値になる。
        [System.NonSerialized] public int firePayload;

        // スロットごと。wantsLateStep レシーバーが存在するときのみ _OnGunnerLateStep 前に更新(Init 後は再確保しない)。
        [System.NonSerialized] public Vector3[] hitStart;
        [System.NonSerialized] public Vector3[] hitWorld;
        [System.NonSerialized] public bool[] hitLive;

        // ---------------- 端末ごとの状態 ----------------

        private bool initialized;
        private bool baselined;
        private int slots;
        private int emitterCount;
        [System.NonSerialized] public int streamMask;  // fireMode が Stream の射出口マスク(ビット i = 射出口 i)
        private int preEmitter = -1;    // オーナー: preFireClip 再生中の射出口番号(-1 = 再生なし)
        private int prePayload;
        private float preUntil;
        private int used;               // クランプ後の maxHits(ローカルで保持する最新記録数)
        private int headSeq;            // ローカルで認識している最新 seq(最後に受信した hSeq またはローカル書き込み値)
        private int sentSeq;            // シリアライズ完了済みの最新 hSeq
        private int pendingSeq;         // OnPreSerialization 時点で控えた hSeq
        private int joinMs;             // この端末の初期化時サーバー時刻(Late Joiner 判定基準)
        private int seenStop;
        private int[] seenMiss;
        // スロットごとのローカルキャッシュ: スロット破棄時は同期配列側が既に次の記録へ上書きされている場合があり、
        // _OnHitGone 通知時にレシーバーへ破棄前の値を渡すために保持する。
        private int[] slotSeq;          // 0 = 空
        private int[] kMeta;
        private int[] kPayload;
        private Vector3[] kLocal;
        private Vector3[] kWorld;       // このスロットで最後に解決できたワールド座標
        private Vector3[] launchWorld;  // 単発を Launch(s) した時点で解決されたワールド座標(recheckOnImpact で使用)
        private int[] kWriter;
        private float[] arriveAt;       // 0 未満 = 到達待ちなし
        private bool[] arrived;
        private bool[] slotDropped;     // recheckOnImpact により破棄されたスロット(_OnHit 未送信)
        private bool[] slotReplay;
        private bool[] flightOn;        // 射出口ごと: 単発の飛翔中は連射パーティクルを出さない
        private float[] flightStart;
        private float[] flightLength;
        private int[] flightSlot;       // -1 = ミス弾

        private int aimMode;
        private Vector3 aimVector;
        private int aimEmitters;        // ローカルの照準対象マスク(_SetAimEmitters で設定)。0 = 全射出口
        private float[] aimHoldYaw;     // 射出口ごと: ジンバルガードで保持中のヨー角(可動域が FlipPitch 超の射出口で使用)
        // 連射: 射出口ごとの粒子経路リングバッファ(各 cap 個)。オーナーがヒット判定に使用。
        private int cap;
        private bool[] streamActive;
        private float[] nextEmitAt;
        private float[] nextHitAt;
        private float[] checkFrom;
        private bool[] look;
        private bool[] baseCollision;
        private int[] ringHead;
        private Vector3[] rOrigin;
        private Vector3[] rDir;
        private float[] rTime;
        private bool[] rAlive;
        private bool streamMine;
        private bool streamWas;
        private bool collideOn = true;
        private int collideMask;
        private bool dirty;             // オーナー: 未送信のヒット記録変更あり
        private bool aimPending;        // オーナー: 未送信の照準変更あり
        private float nextSendAt;

        private GunnerHitReceiver[] lateReceivers = new GunnerHitReceiver[0];

        private Transform[] restRef;    // 射出口ごと: 初期向き算出の基準 Transform
        private Quaternion[] restRel;
        private Quaternion[] restLocal; // Init 時に 1 回だけ取得(照準前の初期ローカル回転)
        private int[] linkOf;           // 射出口ごと: ボーンリンク番号(-1 = 連動なし)
        private Transform[] links;      // リンクごと: 先端ボーン
        private int[] linkLead;
        private bool[] linkHeld;
        // リンクごとのボーンチェーン(上位から順、末尾が先端ボーン)。chain* は全リンク分を連結した配列。
        private int[] linkChainStart;
        private int[] linkChainCount;
        private Transform[] chainBone;
        private Quaternion[] chainBase;     // ボーンの初期ローカル回転(Animator 更新があれば再取得)
        private Quaternion[] chainWritten;
        private Quaternion[] chainRel;      // 各ボーンから見た先端ボーンの初期相対回転(初期化時 1 回)。先頭射出口の回転を掛ける際に適用
        // リンクごとの最上位チェーンボーン〜先端ボーンまでのパス(中間ボーン含む)。初期姿勢復元に使用。
        private int[] linkPathStart;
        private int[] linkPathCount;
        private Transform[] pathBone;
        private int[] pathChain;            // chain* インデックス(-1 = 非リンク中間ボーン)
        private const int MaxAncestors = 64;
        private float[] followYaw;
        private float[] followPitch;
        // リンクごと: boneMaxSpeeds 使用時の追従角速度(deg/s)。
        private float[] followVelYaw;
        private float[] followVelPitch;
        private bool aimedOnce;         // 1 度でも照準回転され、初期向きへ戻す必要があるか

        private int[] probeBones = { 0, 7, 8, 54, 9, 10, 13, 15, 17, 14, 16, 18, 1, 3, 5, 2, 4, 6 };
        private Vector3 wish;           // Wish / Resolve の出力先(U# ユーザーメソッドは out 引数不可のため)

        // 全プレイヤー位置キャッシュ(連射の複数経路判定向けに 1 フレーム 1 回更新)。
        private VRCPlayerApi[] players = new VRCPlayerApi[16];
        private Vector3[] pFeet = new Vector3[16];
        private Vector3[] pHead = new Vector3[16];
        private float[] pRadius = new float[16];
        private int pCount;
        private int pFrame = -1;

        private RaycastHit[] castHits = new RaycastHit[CastBuffer];

        // 当たり判定結果(オーナー)。ボーンとローカル座標は確定時のみ FinishKept() で計算。
        private int castKind;
        private int castIndex;
        private Vector3 castPoint;
        private Vector3 castLocal;
        private float castDistance;
        private VRCPlayerApi castPlayer;
        // WriteRecord() 用に確定した最新のヒット判定結果(Shoot / StreamCollide の KeepCast で保持)。
        private int keepKind;
        private int keepIndex;
        private Vector3 keepPoint;
        private Vector3 keepLocal;
        private float keepDistance;
        private VRCPlayerApi keepPlayer;
        private int recBone;            // FinishKept の結果

        // ================= 初期化と無効化 =================

        private void Start()
        {
            Init();
            // 非オーナーは初回同期を待つ。オーナーは新規参加者に送信する(OnPlayerJoined)。
            if (Networking.IsOwner(gameObject)) baselined = true;
        }

        private void Init()
        {
            if (initialized) return;
            initialized = true;
            slots = SyncSlots;
            used = Mathf.Clamp(maxHits, 1, SyncSlots);
            joinMs = Networking.GetServerTimeInMilliseconds();
            emitterCount = muzzles != null ? Mathf.Min(muzzles.Length, MaxEmitters) : 0;
            _LoadMuzzles();
            if (receivers == null) receivers = new GunnerHitReceiver[0];
            for (int i = 0; i < emitterCount; i++)
            {
                if (Number(streamCollides, i, 1) != 0) collideMask |= 1 << i;
                if (Number(fireModes, i, FireSingle) == FireStream) streamMask |= 1 << i;
            }
            EnsureSyncArrays();

            seenMiss = new int[emitterCount];
            for (int i = 0; i < emitterCount; i++) seenMiss[i] = i < mSeq.Length ? mSeq[i] : 0;
            slotSeq = new int[slots];
            kMeta = new int[slots];
            kPayload = new int[slots];
            kLocal = new Vector3[slots];
            kWorld = new Vector3[slots];
            launchWorld = new Vector3[slots];
            kWriter = new int[slots];
            arriveAt = new float[slots];
            arrived = new bool[slots];
            slotDropped = new bool[slots];
            slotReplay = new bool[slots];
            for (int s = 0; s < slots; s++) arriveAt[s] = -1f;
            hitStart = new Vector3[slots];
            hitWorld = new Vector3[slots];
            hitLive = new bool[slots];
            flightOn = new bool[emitterCount];
            flightLength = new float[emitterCount];
            flightSlot = new int[emitterCount];
            flightStart = new float[emitterCount];
            for (int i = 0; i < emitterCount; i++) flightSlot[i] = -1;
            aimHoldYaw = new float[emitterCount];

            restLocal = new Quaternion[emitterCount];
            for (int i = 0; i < emitterCount; i++) if (emitters[i] != null) restLocal[i] = emitters[i].localRotation;
            InitAimFrames();
            RecountLate();
            InitStream();
        }

        private void InitStream()
        {
            int n = emitterCount;
            cap = 4;
            for (int e = 0; e < n; e++)
            {
                if (emitters[e] == null) continue;
                cap = Mathf.Max(cap, Mathf.CeilToInt(maxRanges[e] / _Speed(e) * streamRates[e]) + 2);
            }
            cap = Mathf.Min(cap, 128);
            streamActive = new bool[n];
            nextEmitAt = new float[n];
            nextHitAt = new float[n];
            checkFrom = new float[n];
            look = new bool[n];
            baseCollision = new bool[n];
            ringHead = new int[n];
            rOrigin = new Vector3[n * cap];
            rDir = new Vector3[n * cap];
            rTime = new float[n * cap];
            rAlive = new bool[n * cap];
            for (int e = 0; e < n; e++)
            {
                ParticleSystem ps = Particles(shotParticles, e);
                if (ps == null) continue;
                ParticleSystem.CollisionModule collision = ps.collision;
                baseCollision[e] = collision.enabled;
            }
        }

        /// <summary>muzzles の設定を内部配列へコピーする。Play 中の変更反映にエディタが呼ぶ(射出口数・fireMode・連動構成・連射バッファ長は起動時固定)。</summary>
        public void _LoadMuzzles()
        {
            int n = emitterCount;
            emitters = new Transform[n];
            shotParticles = new ParticleSystem[n];
            turns = new Transform[n][];
            turnLimits = new float[n][];
            fireModes = new int[n];
            boneStrengths = new float[n];
            boneSmooths = new float[n];
            boneMinSpeeds = new float[n];
            boneMaxSpeeds = new float[n];
            fireSources = new AudioSource[n];
            impactSources = new AudioSource[n];
            fireClips = new AudioClip[n];
            impactClips = new AudioClip[n];
            fireMinIntervals = new float[n];
            impactMinIntervals = new float[n];
            impactParticles = new ParticleSystem[n];
            impactBursts = new int[n];
            shotSpeeds = new float[n];
            maxRanges = new float[n];
            castRadii = new float[n];
            streamRates = new float[n];
            streamHitIntervals = new float[n];
            streamCollides = new int[n];
            for (int i = 0; i < n; i++)
            {
                GunnerEmitter m = muzzles[i];
                turns[i] = new Transform[0];
                turnLimits[i] = new float[0];
                if (m == null) continue;
                if (m.turns != null) turns[i] = m.turns;
                if (m.turnLimits != null) turnLimits[i] = m.turnLimits;
                if (turns[i].Length > 0) emitters[i] = turns[i][0];
                shotParticles[i] = m.shotParticle;
                fireModes[i] = m.fireMode;
                boneStrengths[i] = m.boneStrength;
                boneSmooths[i] = m.boneSmooth;
                boneMinSpeeds[i] = m.boneMinSpeed;
                boneMaxSpeeds[i] = m.boneMaxSpeed;
                fireSources[i] = m.fireSource;
                impactSources[i] = m.impactSource;
                fireClips[i] = m.fireClip;
                impactClips[i] = m.impactClip;
                fireMinIntervals[i] = m.fireMinInterval;
                impactMinIntervals[i] = m.impactMinInterval;
                impactParticles[i] = m.impactParticle;
                impactBursts[i] = m.impactBurst;
                shotSpeeds[i] = m.shotSpeed;
                maxRanges[i] = Mathf.Max(m.maxRange, 0.01f);
                castRadii[i] = m.castRadius;
                streamRates[i] = Mathf.Max(m.streamRate, 0.1f);
                streamHitIntervals[i] = Mathf.Max(m.streamHitInterval, 0.02f);
                streamCollides[i] = m.streamCollide ? 1 : 0;
            }
        }

        // 大きさが合っていれば既存同期配列を維持し、Init より前に受信したデータを消さない。
        private void EnsureSyncArrays()
        {
            int n = SyncSlots;
            if (hMeta == null || hMeta.Length != n || hPayload == null || hPayload.Length != n || hLocal == null || hLocal.Length != n
                || hWriter == null || hWriter.Length != n)
            {
                hMeta = new int[n];
                hPayload = new int[n];
                hLocal = new Vector3[n];
                hWriter = new int[n];
            }
            int e = emitterCount;
            if (mSeq == null || mSeq.Length != e || mDir == null || mDir.Length != e)
            {
                mSeq = new int[e];
                mDir = new Vector3[e];
            }
        }

        // Init 時に取得した初期姿勢から基準座標系を構築する(呼び出し前にリンク済みボーンを解放して初期姿勢に戻すこと)。
        private void InitAimFrames()
        {
            int e = emitterCount;
            restRef = new Transform[e];
            restRel = new Quaternion[e];
            linkOf = new int[e];
            Transform[] found = new Transform[e];
            int[] lead = new int[e];
            int count = 0;
            for (int i = 0; i < e; i++)
            {
                linkOf[i] = -1;
                restRel[i] = Quaternion.identity;
                Transform m = emitters[i];
                if (m == null) continue;
                Transform bone = turns[i].Length > 1 ? turns[i][1] : null;
                if (bone == null)
                {
                    restRef[i] = m.parent;
                    restRel[i] = restLocal[i];
                    continue;
                }
                // 先端ボーン基準の初期相対回転。射出口がボーンの子孫でなくても動作する。
                restRef[i] = bone;
                restRel[i] = Quaternion.Inverse(bone.rotation) * m.rotation;
                int at = -1;
                for (int b = 0; b < count; b++) if (found[b] == bone) { at = b; break; }
                if (at < 0)
                {
                    at = count;
                    found[count] = bone;
                    lead[count] = i;
                    count++;
                }
                linkOf[i] = at;
            }
            links = new Transform[count];
            linkLead = new int[count];
            linkHeld = new bool[count];
            followYaw = new float[count];
            followPitch = new float[count];
            followVelYaw = new float[count];
            followVelPitch = new float[count];
            for (int b = 0; b < count; b++)
            {
                links[b] = found[b];
                linkLead[b] = lead[b];
            }
            BuildChains(count);
        }

        // リンクごとのボーンチェーンとパスを構築する。追加ボーンは先端ボーンの祖先のみ有効で、
        // 非祖先・他リンク使用済み・他リンク先端ボーンは無視する(Check でエラー表示)。
        private void BuildChains(int count)
        {
            int extraCount = 0;
            for (int e = 0; e < emitterCount; e++) extraCount += turns[e].Length;
            linkChainStart = new int[count];
            linkChainCount = new int[count];
            linkPathStart = new int[count];
            linkPathCount = new int[count];
            int[] top = new int[count];
            Transform[] claimed = new Transform[count + extraCount];
            int[] claimedBy = new int[count + extraCount];
            int claimedCount = 0;
            for (int b = 0; b < count; b++)
            {
                claimed[claimedCount] = links[b];
                claimedBy[claimedCount] = -1; // 先端ボーン自体はどのチェーンの追加要素にもしない
                claimedCount++;
            }
            Transform[] anc = new Transform[MaxAncestors];
            int chainTotal = 0;
            int pathTotal = 0;
            for (int b = 0; b < count; b++)
            {
                int depth = Ancestors(links[b], anc);
                int t = -1;
                for (int a = 0; a < depth; a++)
                {
                    Transform up = anc[a];
                    if (!IsExtraOf(up, b)) continue;
                    if (ClaimIndex(up, claimed, claimedCount) >= 0) continue;
                    claimed[claimedCount] = up;
                    claimedBy[claimedCount] = b;
                    claimedCount++;
                    t = a;
                    chainTotal++;
                }
                top[b] = t;
                chainTotal++;
                pathTotal += t + 2;
            }
            chainBone = new Transform[chainTotal];
            chainBase = new Quaternion[chainTotal];
            chainWritten = new Quaternion[chainTotal];
            chainRel = new Quaternion[chainTotal];
            pathBone = new Transform[pathTotal];
            pathChain = new int[pathTotal];
            int ci = 0;
            int pi = 0;
            for (int b = 0; b < count; b++)
            {
                Ancestors(links[b], anc);
                Quaternion restFrame = links[b].rotation;
                linkChainStart[b] = ci;
                linkPathStart[b] = pi;
                for (int a = top[b]; a >= 0; a--)
                {
                    Transform up = anc[a];
                    int at = ClaimIndex(up, claimed, claimedCount);
                    pathBone[pi] = up;
                    if (at >= 0 && claimedBy[at] == b)
                    {
                        chainBone[ci] = up;
                        chainBase[ci] = up.localRotation;
                        chainWritten[ci] = chainBase[ci];
                        chainRel[ci] = Quaternion.Inverse(up.rotation) * restFrame;
                        pathChain[pi] = ci;
                        ci++;
                    }
                    else pathChain[pi] = -1;
                    pi++;
                }
                Transform bone = links[b];
                chainBone[ci] = bone;
                chainBase[ci] = bone.localRotation;
                chainWritten[ci] = chainBase[ci];
                chainRel[ci] = Quaternion.identity;
                pathBone[pi] = bone;
                pathChain[pi] = ci;
                ci++;
                pi++;
                linkChainCount[b] = ci - linkChainStart[b];
                linkPathCount[b] = pi - linkPathStart[b];
            }
        }

        private int Ancestors(Transform t, Transform[] into)
        {
            int n = 0;
            Transform p = t != null ? t.parent : null;
            while (p != null && n < into.Length)
            {
                into[n] = p;
                n++;
                p = p.parent;
            }
            return n;
        }

        private bool IsExtraOf(Transform t, int b)
        {
            for (int e = 0; e < emitterCount; e++)
            {
                if (linkOf[e] != b) continue;
                Transform[] list = turns[e];
                for (int k = 2; k < list.Length; k++) if (list[k] == t) return true;
            }
            return false;
        }

        private int ClaimIndex(Transform t, Transform[] claimed, int count)
        {
            for (int i = 0; i < count; i++) if (claimed[i] == t) return i;
            return -1;
        }

        private void OnDisable()
        {
            // PostLateUpdate が動かなくなるため、連動ボーンを即座に初期姿勢へ戻す。
            if (initialized) ReleaseLinks();
            StopSources(fireSources);
            StopSources(impactSources);
        }

        private void ReleaseLinks()
        {
            if (links == null) return;
            for (int b = 0; b < links.Length; b++)
            {
                followYaw[b] = 0f;
                followPitch[b] = 0f;
                followVelYaw[b] = 0f;
                followVelPitch[b] = 0f;
                if (!linkHeld[b]) continue;
                linkHeld[b] = false;
                RestoreChain(b);
            }
        }

        // チェーン内の全ボーンを初期ローカル回転へ戻す。
        private void RestoreChain(int b)
        {
            int start = linkChainStart[b];
            int end = start + linkChainCount[b];
            for (int j = start; j < end; j++) if (chainBone[j] != null) chainBone[j].localRotation = chainBase[j];
        }

        // ================= レシーバー =================

        /// <summary>実行中にレシーバーを receivers へ追加する(重複登録はしない)。</summary>
        public void _Register(GunnerHitReceiver receiver)
        {
            if (receiver == null) return;
            if (receivers == null) receivers = new GunnerHitReceiver[0];
            for (int i = 0; i < receivers.Length; i++) if (receivers[i] == receiver) return;
            GunnerHitReceiver[] grown = new GunnerHitReceiver[receivers.Length + 1];
            for (int i = 0; i < receivers.Length; i++) grown[i] = receivers[i];
            grown[receivers.Length] = receiver;
            receivers = grown;
            RecountLate();
        }

        // wantsLateStep は毎フレームではなくここでキャッシュする。実行中に切り替えた場合は再度呼ぶ。
        public void _RefreshReceivers() { RecountLate(); }

        private void RecountLate()
        {
            GunnerHitReceiver[] list = receivers;
            int count = 0;
            for (int i = 0; i < list.Length; i++) if (list[i] != null && list[i].wantsLateStep) count++;
            GunnerHitReceiver[] late = new GunnerHitReceiver[count];
            int j = 0;
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == null || !list[i].wantsLateStep) continue;
                late[j] = list[i];
                j++;
            }
            lateReceivers = late;
        }

        // コールバック内で _Register が呼ばれて配列が差し替わっても安全なよう、開始時の配列参照を走査する。
        private void NotifyHit()
        {
            PlayImpact();
            GunnerHitReceiver[] list = receivers;
            for (int i = 0; i < list.Length; i++) if (list[i] != null) list[i]._OnHit(this);
        }

        private void NotifyGone()
        {
            GunnerHitReceiver[] list = receivers;
            for (int i = 0; i < list.Length; i++) if (list[i] != null) list[i]._OnHitGone(this);
        }

        // パーティクル有無にかかわらず各端末で発射時に 1 回呼ぶ(パーティクルなし rig の発射音再生にも対応)。
        private void NotifyFire(int e, bool isStream, bool replay, int payload)
        {
            fireEmitter = e;
            fireStream = isStream;
            fireReplay = replay;
            firePayload = payload;
            PlayFireSound(e, replay);
            GunnerHitReceiver[] list = receivers;
            for (int i = 0; i < list.Length; i++) if (list[i] != null) list[i]._OnFire(this);
        }

        // ================= 音 =================

        // 発射音 AudioSource は移動しない。e < 0(連射開始)は同期済み aimEmitSync 内の先頭 Stream 射出口から再生。
        // Late Joiner 時に既に続いていた連射(replay)は新規発射ではないため鳴らさない。
        private void PlayFireSound(int e, bool replay)
        {
            if (replay) return;
            int at = e;
            if (at < 0)
            {
                for (int i = 0; i < emitterCount; i++)
                {
                    if (!ValidEmitter(i) || (StreamSet(aimEmitSync) & (1 << i)) == 0 || Source(fireSources, i) == null) continue;
                    at = i;
                    break;
                }
            }
            if (!ValidEmitter(at)) return;
            PlaySound(Source(fireSources, at), Clip(fireClips, at), Value(fireMinIntervals, at, 0f));
        }

        private void PlayImpact()
        {
            if (hitReplay || !hitResolved) return;
            EmitImpactParticles();
            AudioSource source = Source(impactSources, hitEmitter);
            if (PlaySound(source, Clip(impactClips, hitEmitter), Value(impactMinIntervals, hitEmitter, 0f))) source.transform.position = hitPoint;
        }

        // 同期データに法線が含まれないため、Raycast で再取得する。
        private void EmitImpactParticles()
        {
            ParticleSystem ps = Particles(impactParticles, hitEmitter);
            if (ps == null) return;
            Vector3 point = hitPoint;
            Vector3 incoming = Vector3.forward;
            if (ValidEmitter(hitEmitter))
            {
                Vector3 to = point - emitters[hitEmitter].position;
                if (to.sqrMagnitude > 0.000001f) incoming = to.normalized;
            }
            Vector3 normal = -incoming;
            RaycastHit hit;
            if (hitKind != KindPlayer
                && Physics.Raycast(point - incoming * ImpactProbe, incoming, out hit, ImpactProbe * 2f, HitMask(hitEmitter), QueryTriggerInteraction.Ignore))
            {
                normal = hit.normal;
                point = hit.point;
            }
            ps.transform.SetPositionAndRotation(point + normal * ImpactLift, Quaternion.LookRotation(normal));
            ps.Emit(Mathf.Max(1, Number(impactBursts, hitEmitter, 0)));
        }

        // 最短間隔経過後は再生中でも頭から鳴らし直す(AudioSource 位置を個別に動かすため PlayOneShot は使わない)。
        private bool PlaySound(AudioSource source, AudioClip clip, float minInterval)
        {
            if (source == null || (source.isPlaying && source.time < minInterval)) return false;
            source.Stop();
            if (clip != null) source.clip = clip;
            source.Play();
            return true;
        }

        private void StopSources(AudioSource[] sources)
        {
            if (sources == null) return;
            for (int i = 0; i < sources.Length; i++) if (sources[i] != null) sources[i].Stop();
        }

        // ================= 公開 API =================

        /// <summary>Single 射出口の一斉発射(照準対象内の全 Single 射出口。payload = 0)。</summary>
        public void Fire() { _FireWith(-1, 0); }

        // emitter < 0: 照準対象内の全 Single 射出口を一斉発射。emitter >= 0: fireMode や照準対象に関係なく指定射出口で単発発射
        // (照準対象外は初期向きで発射)。payload は rig 側では解釈せずレシーバーへそのまま渡す。
        public void _FireWith(int emitter, int payload)
        {
            Init();
            if (emitter < 0)
            {
                _FireVolley(payload, ~streamMask, null);
                return;
            }
            if (!ValidEmitter(emitter) || !TakeOwnership() || WaitPreFire(1 << emitter, payload)) return;
            if (Shoot(emitter, payload, null)) _Commit();
        }

        // preFireClip を再生し、_AnimFire イベントで発射する。mask 内で preFireClip を持つ最初の射出口を再生する。
        // false = クリップなし(即発射)。true = イベント待ち、または他クリップ再生中のため入力を破棄。
        private bool WaitPreFire(int mask, int payload)
        {
            if (fireAnimator == null) return false;
            for (int i = 0; i < emitterCount; i++)
            {
                if ((mask & (1 << i)) == 0 || muzzles[i] == null || muzzles[i].preFireClip == null) continue;
                if (preEmitter >= 0) return true;
                preEmitter = i;
                prePayload = payload;
                preUntil = Time.time + muzzles[i].preFireClip.length + PreFireSlack;
                fireAnimator.SetBool("GunnerPre" + i, true);
                return true;
            }
            return false;
        }

        // preFireClip の Animation Event(SendCustomEvent)から呼ばれる。全端末で呼ばれるが、発射処理は待機中のオーナー端末のみ実行。
        public void _AnimFire()
        {
            // GunnerPre が既に false なら、この再生では発射済みかキャンセル済み。
            if (preEmitter < 0 || !Networking.IsOwner(gameObject) || !fireAnimator.GetBool("GunnerPre" + preEmitter)) return;
            fireAnimator.SetBool("GunnerPre" + preEmitter, false);
            if (streamMine && !streamOn) StreamGo();
            else if (Shoot(preEmitter, prePayload, null)) _Commit();
        }

        /// <summary>preFireClip が再生中なら true(発射後からクリップ終了までも含む)。</summary>
        public bool _IsPreFiring() { return preEmitter >= 0; }

        private void ClearPreFire()
        {
            fireAnimator.SetBool("GunnerPre" + preEmitter, false);
            preEmitter = -1;
            if (!streamOn) streamMine = false;  // _AnimFire が来なかった連射待ちは開始せずに破棄
        }

        // 指定条件で一斉発射する。rig の状態は変更しない。
        // mask: 発射候補マスク(ビット i = 射出口 i、-1 = 全体)。aimEmitters との積集合に含まれる射出口のみ発射。
        // offsets: 射出口ごとの角度オフセット(度。x = 右+, y = 上+)。可動域クランプなし、オーナー端末のみ使用。
        public void _FireVolley(int payload, int mask, Vector2[] offsets)
        {
            Init();
            if (!TakeOwnership()) return;
            bool any = false;
            for (int i = 0; i < emitterCount; i++)
            {
                if ((mask & (1 << i)) == 0 || !InAim(i, aimEmitters)) continue;
                if (Shoot(i, payload, offsets)) any = true;
            }
            if (any) _Commit();
        }

        /// <summary>連射を開始する(payload = 0)。</summary>
        public void StartStream() { _StartStreamWith(0); }

        /// <summary>
        /// payload 付きで連射を開始する(オーナー権を取得)。照準対象に Stream 射出口が無ければ何もしない。
        /// preFireClip があれば _AnimFire で開始し、他クリップ再生中は単発と同じ規則で無視または即開始する。
        /// 既に連射中なら payload と照準のみ再送信し、開始待ち中なら何もしない。
        /// </summary>
        public void _StartStreamWith(int payload)
        {
            Init();
            int set = StreamSet(aimEmitters);
            if (set == 0 || (streamMine && !streamOn) || !TakeOwnership()) return;
            bool busy = preEmitter >= 0;
            bool wait = !streamOn && WaitPreFire(set, payload);
            if (busy && wait) return;
            streamMine = true;
            streamPayload = payload;
            if (!wait) StreamGo();
        }

        private void StreamGo()
        {
            aimSyncMode = (byte)aimMode;
            aimSync = aimVector;
            aimEmitSync = (ushort)aimEmitters;
            if (!streamOn)
            {
                streamOn = true;
                streamWas = true;
                StreamBegin(Time.time);
                NotifyFire(-1, true, false, streamPayload);
            }
            aimPending = false;
            SendNow();
        }

        // この端末で開始した連射のみ停止する(他者の遅延操作で新しい連射を止めないため)。
        public void StopStream()
        {
            Init();
            bool mine = streamMine;
            streamMine = false;
            if (!mine || !Networking.IsOwner(gameObject)) return;
            if (!streamOn)
            {
                // 開始待ちキャンセル: GunnerPre を下げると _AnimFire が来ても開始しない(クリップ自体は末尾まで再生)。
                fireAnimator.SetBool("GunnerPre" + preEmitter, false);
                return;
            }
            streamOn = false;
            streamWas = false;
            ClearSyncedAimIfUnused();
            SendNow();
        }

        // オーナー: 連射もボーン連動も無効になったら、他端末の照準を初期向きへ戻すため同期を解除する。
        private void ClearSyncedAimIfUnused()
        {
            if (AimSynced()) return;
            aimSyncMode = (byte)AimNone;
            aimPending = false;
        }

        private bool AimSynced() { return (streamOn && streamMine) || (BoneOn() && links.Length > 0); }

        // 飛翔中のみ停止: 未到達の弾を破棄し、到達済みのヒット履歴は残す。
        public void StopFire()
        {
            Init();
            if (!TakeOwnership()) return;
            for (int s = 0; s < slots; s++) if (slotSeq[s] != 0 && !arrived[s]) RetireSlot(s);
            stopSeq++;
            seenStop = stopSeq;
            StopAllFlights();
            _Commit();
        }

        /// <summary>飛翔中の弾と到達済みヒット履歴をすべて消去する(オーナー権を取得)。</summary>
        public void ClearHits()
        {
            Init();
            if (!TakeOwnership()) return;
            for (int s = 0; s < slots; s++) RetireSlot(s);
            stopSeq++;
            seenStop = stopSeq;
            StopAllFlights();
            _Commit();
        }

        // オーナーのみ: ヒット履歴の同期を即座に送信する。
        public void _Commit()
        {
            if (!Networking.IsOwner(gameObject)) return;
            dirty = false;
            SendNow();
        }

        // 発射前に事前オーナー取得が必要なコンポーネント(例: GunnerHandController)向け。true = オーナー。
        public bool _TakeOwnership()
        {
            Init();
            return TakeOwnership();
        }

        /// <summary>Stream 射出口は連射開始(TriggerUp で停止)、Single 射出口は 1 発発射する。</summary>
        public void TriggerDown()
        {
            StartStream();
            Fire();
        }

        /// <summary>この端末で開始した連射を停止する。</summary>
        public void TriggerUp() { StopStream(); }

        // オーナーのみ: 連射パーティクルの当たり判定有無を設定する。off 中に飛んだ区間は on に戻しても判定しない。
        public void _SetCollision(bool on)
        {
            Init();
            collideOn = on;
        }

        /// <summary>連射中なら true(開始者を問わない同期値)。</summary>
        public bool _IsStreaming() { return streamOn; }

        /// <summary>連射パーティクルがまだ射程内を飛翔中なら true。</summary>
        public bool _IsStreamInFlight()
        {
            if (!initialized) return false;
            float now = Time.time;
            for (int k = 0; k < rAlive.Length; k++) if (rAlive[k] && (now - rTime[k]) * _Speed(k / cap) <= maxRanges[k / cap]) return true;
            return false;
        }

        /// <summary>ボーン連動が現在有効なら true。</summary>
        public bool _IsBoneFollowing() { return BoneOn(); }

        // ---------------- 照準 ----------------
        // 照準設定だけではオーナー権を取得しない。オーナーの照準は連射中またはボーン連動中に同期し、
        // 非オーナーのローカル照準はその端末上でのみ反映する。

        /// <summary>指定したワールド座標を狙う(射出口ごとにその点へ向く)。</summary>
        public void _SetAimTarget(Vector3 worldPoint)
        {
            Init();
            aimMode = AimTarget;
            aimVector = worldPoint;
        }

        /// <summary>照準を解除し、射出口を初期向きへ戻す。</summary>
        public void ResetAim()
        {
            Init();
            aimMode = AimNone;
        }

        // 照準対象マスクを設定する(ビット i = 射出口 i)。-1・0・有効射出口を含まない値は全射出口(既定)。
        // 対象外の射出口は初期向きへ戻り(連動ボーンも滑らかに戻る)、連射と一斉射も対象内の射出口のみ使用する。
        // オーナー権は取らず、オーナーのマスクは照準と一緒に同期する。切替時のチャタリング防止は呼び出し側で行う。
        public void _SetAimEmitters(int mask)
        {
            Init();
            int all = emitterCount >= 16 ? 0xFFFF : (1 << emitterCount) - 1;
            int m = mask & all;
            if (m == all) m = 0;
            aimEmitters = m;
        }

        /// <summary>ボーン連動を有効にする(_SetBoneFollow(true))。</summary>
        public void BoneFollowOn() { _SetBoneFollow(true); }

        /// <summary>ボーン連動を無効にする(_SetBoneFollow(false))。</summary>
        public void BoneFollowOff() { _SetBoneFollow(false); }

        /// <summary>ボーン連動を切り替える(オーナー権を取得して全端末へ同期)。</summary>
        public void _SetBoneFollow(bool on)
        {
            Init();
            if (BoneOn() == on || !TakeOwnership()) return;
            boneMode = (byte)(on ? 2 : 1);
            if (!(streamOn && streamMine))
            {
                aimSyncMode = (byte)aimMode;
                aimSync = aimVector;
                aimEmitSync = (ushort)aimEmitters;
            }
            ClearSyncedAimIfUnused();
            aimPending = false;
            SendNow();
        }

        // ================= 射撃(オーナー) =================

        private bool TakeOwnership()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local)) return false;
            // 初回同期前に書き込むと全端末の履歴を空で上書きしてしまうため、受信完了まで拒否する。
            if (!baselined && !Networking.IsOwner(gameObject)) return false;
            if (!Networking.IsOwner(gameObject)) Networking.SetOwner(local, gameObject);
            if (!Networking.IsOwner(gameObject)) return false;
            baselined = true;
            EnsureSyncArrays();
            return true;
        }

        private bool Shoot(int e, int payload, Vector2[] offsets)
        {
            if (!ValidEmitter(e)) return false;
            // PostLateUpdate 外の入力から呼ばれるため先に現在の照準を反映する(対象外は初期向き)。
            AimEmitter(e, InAim(e, aimEmitters) ? aimMode : AimNone, aimVector);
            Vector3 origin = emitters[e].position;
            Vector3 dir = emitters[e].forward;
            if (offsets != null && e < offsets.Length)
            {
                Vector2 off = offsets[e];
                if (off.x != 0f || off.y != 0f) dir = emitters[e].rotation * (Quaternion.Euler(-off.y, off.x, 0f) * Vector3.forward);
            }
            if (!Cast(e, origin, dir, _Range(e)))
            {
                mSeq[e] = mSeq[e] + 1;
                mDir[e] = dir;
                mPayload = payload;
                seenMiss[e] = mSeq[e];
                // _OnFire でレシーバーが変更した見た目を上書きしないよう、PrepareFly の後に NotifyFire を呼ぶ。
                PrepareFly(e);
                NotifyFire(e, false, false, payload);
                Fly(e, -1, dir, _Range(e));
                return true;
            }
            KeepCast();
            int s = WriteRecord(e, payload, false);
            Launch(s);
            return true;
        }

        private void KeepCast()
        {
            keepKind = castKind;
            keepIndex = castIndex;
            keepPoint = castPoint;
            keepLocal = castLocal;
            keepDistance = castDistance;
            keepPlayer = castPlayer;
        }

        // 連射・オーナー: 確定したヒットを記録し、ローカルへ即時反映したうえで次の間引き送信で送る。
        private void StreamHit(int emitter)
        {
            if (!ValidEmitter(emitter) || !Networking.IsOwner(gameObject)) return;
            // 未送信スロットをリングバッファが上書きする場合は記録をスキップし、全端末へ届かないヒットが発生するのを防ぐ。
            if (WouldEvictUnsent()) return;
            int s = WriteRecord(emitter, streamPayload, true);
            arriveAt[s] = Time.time;
            dirty = true;
        }

        // 保持中の判定結果を次のスロットへ書き込む。seq 更新により古い記録は各端末で破棄される。
        private int WriteRecord(int e, int payload, bool instant)
        {
            int s = hSeq % slots;
            DropSlot(s);
            hMeta[s] = 0;
            FinishKept();
            int seq = hSeq + 1;
            hitSlot = s;
            hitSeq = seq;
            hitEmitter = e;
            hitKind = keepKind;
            hitIndex = keepKind == KindMoving || keepKind == KindPlayer ? keepIndex : -1;
            hitBone = recBone;
            hitLocal = keepLocal;
            hitPoint = keepPoint;
            hitDistance = keepDistance;
            hitPayload = payload;
            hitReplay = false;
            hitStream = instant;
            hitResolved = true;
            hSeq = seq;
            headSeq = seq;
            hMeta[s] = Pack(e, keepKind, recBone, keepIndex, instant);
            hPayload[s] = hitPayload;
            hLocal[s] = keepLocal;
            hWriter[s] = WriterMark();
            // ソロインスタンスや ClientSim では OnPostSerialization が呼ばれないため、ここで送信済みとみなす。
            if (VRCPlayerApi.GetPlayerCount() <= 1) sentSeq = seq;
            HoldSlot(s, seq);
            kWorld[s] = keepPoint;
            ForgetUnused();
            return s;
        }

        private bool WouldEvictUnsent() { return hSeq + 1 - slots > sentSeq; }

        private int WriterMark()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            int id = Utilities.IsValid(local) ? local.playerId : 0;
            int tick = (Networking.GetServerTimeInMilliseconds() >> TickShift) & TickMask;
            return ((id & WriterIdMask) << WriterIdShift) | tick;
        }

        // 記録時刻からの経過ミリ秒(約 2.3 時間で一周)。
        private int WriterAgeMs(int mark)
        {
            int now = (Networking.GetServerTimeInMilliseconds() >> TickShift) & TickMask;
            return ((now - (mark & TickMask)) & TickMask) * TickMs;
        }

        // ローカル処理: maxHits を超えて古くなったスロットは破棄する(他端末向けに同期配列自体は維持)。
        private void ForgetUnused()
        {
            if (used >= slots) return;
            for (int s = 0; s < slots; s++) if (slotSeq[s] != 0 && slotSeq[s] <= hSeq - used) DropSlot(s);
        }

        // プレイヤーへのヒットに対し、最近傍ボーンとそのローカル座標をこの記録について確定する。
        private void FinishKept()
        {
            recBone = -1;
            if (keepKind != KindPlayer) return;
            if (!Utilities.IsValid(keepPlayer))
            {
                // 判定からここまでにプレイヤーが退出した場合はワールドヒットとして残す。
                keepKind = KindWorld;
                keepLocal = keepPoint;
                return;
            }
            recBone = NearestBone(keepPlayer, keepPoint);
            if (recBone < 0) keepLocal = Quaternion.Inverse(keepPlayer.GetRotation()) * (keepPoint - keepPlayer.GetPosition());
            else
            {
                HumanBodyBones bone = (HumanBodyBones)recBone;
                keepLocal = Quaternion.Inverse(keepPlayer.GetBoneRotation(bone)) * (keepPoint - keepPlayer.GetBonePosition(bone));
            }
        }

        // スロット s に seq の同期データを保持し、到達時刻を待つ。
        private void HoldSlot(int s, int seq)
        {
            slotSeq[s] = seq;
            kMeta[s] = hMeta[s];
            kPayload[s] = hPayload[s];
            kLocal[s] = hLocal[s];
            kWriter[s] = hWriter[s];
            // 座標解決前に位置が確定しているのは KindWorld のみ。未解決時は hitResolved = false で通知する。
            kWorld[s] = MetaKind(hMeta[s]) == KindWorld ? hLocal[s] : Vector3.zero;
            arrived[s] = false;
            slotDropped[s] = false;
            arriveAt[s] = -1f;
            slotReplay[s] = false;
        }

        private void RetireSlot(int s)
        {
            DropSlot(s);
            hMeta[s] = 0;
            hPayload[s] = 0;
            hLocal[s] = Vector3.zero;
            hWriter[s] = 0;
        }

        // ローカル処理: スロット s を無効化する。既に _OnHit を受信していたレシーバーにのみ _OnHitGone を通知する。
        private void DropSlot(int s)
        {
            if (slotSeq[s] == 0) return;
            bool wasArrived = arrived[s] && !slotDropped[s];
            if (wasArrived) LoadHit(s);
            slotSeq[s] = 0;
            arriveAt[s] = -1f;
            arrived[s] = false;
            slotDropped[s] = false;
            for (int i = 0; i < emitterCount; i++) if (flightOn[i] && flightSlot[i] == s) StopFlight(i);
            if (wasArrived) NotifyGone();
        }

        // ================= ヒット記録 =================

        private int Pack(int e, int kind, int bone, int index, bool instant)
        {
            int b = bone < 0 ? BoneNoneCode : (bone & BoneMask);
            int i = kind == KindMoving || kind == KindPlayer ? index & IndexMask : 0;
            int m = ((e & EmitterMask) << EmitterShift) | ((kind & KindMask) << KindShift) | (b << BoneShift) | (i << IndexShift);
            if (instant) m |= InstantBit;
            return m;
        }

        private int MetaEmitter(int m) { return (m >> EmitterShift) & EmitterMask; }

        private int MetaKind(int m) { return (m >> KindShift) & KindMask; }

        private int MetaBone(int m)
        {
            int b = (m >> BoneShift) & BoneMask;
            return b == BoneNoneCode ? -1 : b;
        }

        private int MetaIndex(int m)
        {
            int kind = MetaKind(m);
            if (kind != KindMoving && kind != KindPlayer) return -1;
            return (m >> IndexShift) & IndexMask;
        }

        private bool MetaInstant(int m) { return (m & InstantBit) != 0; }

        private void LoadHit(int s)
        {
            int m = kMeta[s];
            hitSlot = s;
            hitSeq = slotSeq[s];
            hitEmitter = MetaEmitter(m);
            hitKind = MetaKind(m);
            hitIndex = MetaIndex(m);
            hitBone = MetaBone(m);
            hitLocal = kLocal[s];
            hitPayload = kPayload[s];
            hitStream = MetaInstant(m);
            hitReplay = slotReplay[s];
            hitResolved = Resolve(m, kLocal[s]);
            if (hitResolved) kWorld[s] = wish;
            hitPoint = kWorld[s];
            hitDistance = ValidEmitter(hitEmitter) ? Vector3.Distance(emitters[hitEmitter].position, hitPoint) : 0f;
        }

        // 記録座標をワールド座標 wish へ解決する(ターゲット不在なら false)。
        private bool Resolve(int m, Vector3 local)
        {
            int kind = MetaKind(m);
            if (kind == KindWorld) { wish = local; return true; }
            if (kind == KindMoving)
            {
                int k = MetaIndex(m);
                if (movers == null || k < 0 || k >= movers.Length || movers[k] == null) return false;
                wish = movers[k].TransformPoint(local);
                return true;
            }
            if (kind == KindPlayer)
            {
                VRCPlayerApi player = VRCPlayerApi.GetPlayerById(MetaIndex(m));
                if (!Utilities.IsValid(player)) return false;
                int b = MetaBone(m);
                if (b >= 0)
                {
                    // Constraint 追従の Transform は 1 フレーム遅れるため、ボーン姿勢を直接読む。
                    HumanBodyBones bone = (HumanBodyBones)b;
                    Vector3 pos = player.GetBonePosition(bone);
                    if (pos != Vector3.zero) { wish = pos + player.GetBoneRotation(bone) * local; return true; }
                }
                wish = player.GetPosition() + player.GetRotation() * local;
                return true;
            }
            return false;
        }

        // ================= 当たり判定 =================

        // origin + dir * (0..range) 上の最近傍ヒットを探索(自 rig 以外のコライダー、次いでプレイヤー)。
        private bool Cast(int e, Vector3 origin, Vector3 dir, float range)
        {
            castKind = KindNone;
            castIndex = -1;
            castLocal = Vector3.zero;
            castPoint = origin;
            castDistance = 0f;
            castPlayer = null;
            if (range <= 0f) return false;
            float radius = Value(castRadii, e, 0.05f);
            int count = Physics.SphereCastNonAlloc(origin, radius, dir, castHits, range, HitMask(e), QueryTriggerInteraction.Ignore);
            int best = -1;
            float reach = range;
            Transform self = transform;
            for (int i = 0; i < count && i < castHits.Length; i++)
            {
                Transform t = castHits[i].transform;
                if (t == null || t.IsChildOf(self)) continue;
                if (best < 0 || castHits[i].distance < reach)
                {
                    best = i;
                    reach = castHits[i].distance;
                }
            }
            if (PlayerTouch(origin, dir, reach, radius)) return true;
            if (best < 0) return false;
            // コライダー内部からの SphereCast は距離 0・座標ゼロになるため origin を使う。
            castPoint = castHits[best].distance > 0f ? castHits[best].point : origin;
            castDistance = castHits[best].distance;
            int mover = MoverOf(castHits[best].transform);
            if (mover >= 0)
            {
                castKind = KindMoving;
                castIndex = mover;
                castLocal = movers[mover].InverseTransformPoint(castPoint);
                return true;
            }
            castKind = KindWorld;
            castLocal = castPoint;
            return true;
        }

        private int MoverOf(Transform t)
        {
            if (movers == null || t == null) return -1;
            for (int k = 0; k < movers.Length; k++) if (movers[k] != null && t.IsChildOf(movers[k])) return k;
            return -1;
        }

        // 全プレイヤーの足・頭・半径を 1 フレームに 1 回キャッシュ(連射の多数経路判定で共有)。
        private void ReadPlayers()
        {
            int frame = Time.frameCount;
            if (frame == pFrame) return;
            pFrame = frame;
            int count = VRCPlayerApi.GetPlayerCount();
            if (players.Length < count)
            {
                int size = count + 8;
                players = new VRCPlayerApi[size];
                pFeet = new Vector3[size];
                pHead = new Vector3[size];
                pRadius = new float[size];
            }
            VRCPlayerApi.GetPlayers(players);
            pCount = Mathf.Min(count, players.Length);
            for (int p = 0; p < pCount; p++)
            {
                VRCPlayerApi player = players[p];
                pRadius[p] = -1f;
                if (!Utilities.IsValid(player)) continue;
                if (player.playerId > MaxTargetIndex) continue;
                float eye = Mathf.Max(player.GetAvatarEyeHeightAsMeters(), 0.2f);
                Vector3 feet = player.GetPosition();
                Vector3 head = player.GetBonePosition(HumanBodyBones.Head);
                if (head == Vector3.zero) head = feet + Vector3.up * eye;
                pFeet[p] = feet;
                pHead[p] = head;
                pRadius[p] = Mathf.Clamp(eye * playerRadius, BodyRadiusMin, BodyRadiusMax);
            }
        }

        // アバターのコライダーは追従しないため、足〜頭のカプセルでプレイヤー判定を行う。
        private bool PlayerTouch(Vector3 origin, Vector3 dir, float reach, float shotRadius)
        {
            ReadPlayers();
            int best = -1;
            float bestAlong = reach;
            Vector3 bestPoint = Vector3.zero;
            for (int p = 0; p < pCount; p++)
            {
                if (pRadius[p] < 0f) continue;
                float radius = pRadius[p] + shotRadius;
                float along = SegmentApproach(origin, dir, reach, pFeet[p], pHead[p]);
                if (along >= bestAlong) continue;
                Vector3 onShot = origin + dir * along;
                Vector3 onBody = ClosestOnSegment(pFeet[p], pHead[p], onShot);
                if ((onShot - onBody).sqrMagnitude > radius * radius) continue;
                best = p;
                bestAlong = along;
                bestPoint = onShot;
            }
            if (best < 0 || !Utilities.IsValid(players[best])) return false;
            castKind = KindPlayer;
            castPlayer = players[best];
            castIndex = castPlayer.playerId;
            castPoint = bestPoint;
            castDistance = bestAlong;
            return true;
        }

        // 着弾時刻にローカルプレイヤーの体カプセルと point が交差しているか(未取得時は外れ扱いにしない)。
        private bool LocalBodyHas(Vector3 point, int e)
        {
            ReadPlayers();
            for (int p = 0; p < pCount; p++)
            {
                if (pRadius[p] < 0f) continue;
                VRCPlayerApi player = players[p];
                if (!Utilities.IsValid(player) || !player.isLocal) continue;
                Vector3 onBody = ClosestOnSegment(pFeet[p], pHead[p], point);
                float radius = pRadius[p] + Value(castRadii, e, 0.05f) + recheckSlack;
                return (point - onBody).sqrMagnitude <= radius * radius;
            }
            return true;
        }

        // レイ区間(0..reach)上で線分 a-b に最も近い距離を返す。
        private float SegmentApproach(Vector3 origin, Vector3 dir, float reach, Vector3 a, Vector3 b)
        {
            Vector3 seg = b - a;
            float ss = Vector3.Dot(seg, seg);
            if (ss < 0.000001f) return Mathf.Clamp(Vector3.Dot(a - origin, dir), 0f, reach);
            Vector3 w = origin - a;
            float ds = Vector3.Dot(dir, seg);
            float denom = ss - ds * ds;
            float along = denom > 0.000001f ? (ds * Vector3.Dot(seg, w) - ss * Vector3.Dot(dir, w)) / denom : 0f;
            along = Mathf.Clamp(along, 0f, reach);
            // 端点でクランプされた場合に弾線分上の最近接点が変わるため、1 回だけ再投影する。
            Vector3 onBody = ClosestOnSegment(a, b, origin + dir * along);
            return Mathf.Clamp(Vector3.Dot(onBody - origin, dir), 0f, reach);
        }

        private Vector3 ClosestOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 seg = b - a;
            float ss = Vector3.Dot(seg, seg);
            if (ss < 0.000001f) return a;
            return a + seg * Mathf.Clamp01(Vector3.Dot(p - a, seg) / ss);
        }

        private int NearestBone(VRCPlayerApi player, Vector3 point)
        {
            int best = -1;
            float bestSq = 1e30f;
            for (int i = 0; i < probeBones.Length; i++)
            {
                Vector3 pos = player.GetBonePosition((HumanBodyBones)probeBones[i]);
                if (pos == Vector3.zero) continue;
                float sq = (pos - point).sqrMagnitude;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = probeBones[i];
                }
            }
            return best;
        }

        // ================= 飛翔中の単発(全端末) =================

        private void Launch(int s)
        {
            int e = MetaEmitter(kMeta[s]);
            arrived[s] = false;
            slotDropped[s] = false;
            slotReplay[s] = false;
            launchWorld[s] = kWorld[s];
            bool valid = ValidEmitter(e);
            bool resolved = valid && Resolve(kMeta[s], kLocal[s]);
            Vector3 point = wish;
            // _OnFire でレシーバーが行う見た目変更を消さないよう、通知前に単発設定へ戻す。
            bool flies = resolved && (point - emitters[e].position).magnitude > 0.0001f;
            if (flies) PrepareFly(e);
            if (valid) NotifyFire(e, false, false, kPayload[s]);
            if (!resolved)
            {
                arriveAt[s] = Time.time;
                return;
            }
            kWorld[s] = point;
            launchWorld[s] = point;
            Vector3 to = point - emitters[e].position;
            float dist = to.magnitude;
            arriveAt[s] = Time.time + dist / _Speed(e);
            if (flies && dist > 0.0001f) Fly(e, s, to / dist, dist);
        }

        // 連射と共有しているパーティクルを単発設定へ戻す(連射粒子もクリア)。Fly・_OnFire より前に呼ぶ。
        private void PrepareFly(int e)
        {
            ParticleSystem ps = Particles(shotParticles, e);
            if (ps == null || !ValidEmitter(e)) return;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            StreamForget(e);
            if (!look[e]) return;
            look[e] = false;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            ParticleSystem.CollisionModule collision = ps.collision;
            collision.enabled = baseCollision[e];
        }

        // 呼び出し前に PrepareFly() を済ませておく。
        private void Fly(int e, int slot, Vector3 dir, float dist)
        {
            ParticleSystem ps = Particles(shotParticles, e);
            if (ps == null || !ValidEmitter(e)) return;
            if (dir.sqrMagnitude < 0.000001f) dir = emitters[e].forward;
            ps.transform.SetPositionAndRotation(emitters[e].position, Quaternion.LookRotation(dir));
            ParticleSystem.MainModule main = ps.main;
            main.startSpeedMultiplier = _Speed(e);
            main.startLifetimeMultiplier = dist / _Speed(e);
            ps.Play(true);
            flightOn[e] = true;
            flightSlot[e] = slot;
            flightStart[e] = Time.time;
            flightLength[e] = dist;
        }

        private void StopFlight(int e)
        {
            if (!flightOn[e]) return;
            flightOn[e] = false;
            flightSlot[e] = -1;
            ParticleSystem ps = Particles(shotParticles, e);
            if (ps != null) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void StopAllFlights()
        {
            for (int i = 0; i < emitterCount; i++)
            {
                StopFlight(i);
                StreamClear(i);
            }
        }

        // ================= 同期 =================

        public override void OnDeserialization()
        {
            Init();
            int n = Mathf.Min(slots, Mathf.Min(Mathf.Min(hMeta.Length, hPayload.Length), Mathf.Min(hLocal.Length, hWriter.Length)));
            int e = Mathf.Min(emitterCount, Mathf.Min(mSeq.Length, mDir.Length));
            float now = Time.time;
            bool first = !baselined;
            baselined = true;
            if (!first && stopSeq != seenStop) StopAllFlights();
            seenStop = stopSeq;
            int sinceJoin = Networking.GetServerTimeInMilliseconds() - joinMs;
            // 毎回全スロットを受信データと照合し、同時書き込みの競合で負けたローカル記録が残らないようにする。
            for (int s = 0; s < n; s++)
            {
                int q = SeqOfSlot(s);
                if (q <= 0 || q <= hSeq - used || MetaKind(hMeta[s]) == KindNone)
                {
                    DropSlot(s);
                    continue;
                }
                int heldSeq = slotSeq[s];
                if (heldSeq == q && SameAsHeld(s)) continue;
                DropSlot(s);
                HoldSlot(s, q);
                bool fresh;
                if (first)
                {
                    // Late Joiner: 参加後に記録されたとみなせるものだけを新規ヒットとして扱う。
                    fresh = WriterAgeMs(kWriter[s]) <= sinceJoin + JoinMarginMs;
                }
                else if (q > headSeq) fresh = true;          // ローカルで未確認の新しい seq
                else if (q == heldSeq) fresh = true;         // 同一 seq の別記録者: 競合で書き換わった正規データ
                else fresh = false;                          // 巻き戻しまたは既読の記録
                if (!fresh)
                {
                    arriveAt[s] = now;
                    slotReplay[s] = true;
                }
                else if (MetaInstant(kMeta[s])) arriveAt[s] = now;
                else Launch(s);
            }
            headSeq = hSeq;
            for (int i = 0; i < e; i++)
            {
                if (mSeq[i] == seenMiss[i]) continue;
                // 減少時はローカル書き込みのロールバック。スキップせず同期値に合わせる。
                bool newer = !first && mSeq[i] > seenMiss[i];
                seenMiss[i] = mSeq[i];
                if (newer && ValidEmitter(i))
                {
                    PrepareFly(i);
                    NotifyFire(i, false, false, mPayload);
                    Fly(i, -1, mDir[i], _Range(i));
                }
            }
            ApplyStreamState(first);
        }

        private bool SameAsHeld(int s)
        {
            return kMeta[s] == hMeta[s] && kPayload[s] == hPayload[s] && kLocal[s] == hLocal[s] && kWriter[s] == hWriter[s];
        }

        // スロット s に対応する最新の seq(0 = 未使用)。
        private int SeqOfSlot(int s)
        {
            if (hSeq <= 0) return 0;
            int newestSlot = (hSeq - 1) % slots;
            int back = (newestSlot - s + slots) % slots;
            return hSeq - back;
        }

        // first = 初回受信。入室時から継続中の連射には replay フラグを立てて発射音を鳴らさない。
        private void ApplyStreamState(bool first)
        {
            if (streamOn && !streamWas)
            {
                StreamBegin(Time.time);
                NotifyFire(-1, true, first, streamPayload);
            }
            streamWas = streamOn;
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (!initialized || !Utilities.IsValid(player) || !Networking.IsOwner(gameObject)) return;
            if (RetirePlayer(player.playerId)) _Commit();
        }

        // オーナー: プレイヤーへのヒット記録を破棄する(id < 0 なら退出済み全プレイヤー分)。変更があれば true。
        private bool RetirePlayer(int id)
        {
            bool changed = false;
            for (int s = 0; s < slots; s++)
            {
                if (MetaKind(hMeta[s]) != KindPlayer) continue;
                int pid = MetaIndex(hMeta[s]);
                if (id >= 0 ? pid != id : Utilities.IsValid(VRCPlayerApi.GetPlayerById(pid))) continue;
                RetireSlot(s);
                changed = true;
            }
            return changed;
        }

        public override void OnOwnershipTransferred(VRCPlayerApi player)
        {
            Init();
            if (Utilities.IsValid(player))
            {
                if (!player.isLocal)
                {
                    streamMine = false;
                    dirty = false;
                    aimPending = false;
                }
                else
                {
                    baselined = true;
                    EnsureSyncArrays();
                    // 前オーナー分の記録は送信済みとみなし、今後の書き込みのみ未送信とする。
                    sentSeq = hSeq;
                    if (hSeq > headSeq) headSeq = hSeq;
                    bool send = false;
                    // この端末で開始していない連射(前オーナー退出やオーナー権取得時)を停止する。
                    if (streamOn && !streamMine)
                    {
                        streamOn = false;
                        streamWas = false;
                        send = true;
                    }
                    // 前オーナーが OnPlayerLeft 前に退出した場合に備え、不在プレイヤーの記録を破棄する。
                    if (RetirePlayer(-1)) dirty = true;
                    if (dirty) _Commit();
                    else if (send) SendNow();
                }
            }
            GunnerHitReceiver[] list = receivers;
            for (int i = 0; i < list.Length; i++) if (list[i] != null) list[i]._OnGunnerOwner(this);
        }

        private void SendNow()
        {
            nextSendAt = Time.time + SendInterval;
            RequestSerialization();
        }

        public override void OnPreSerialization() { pendingSeq = hSeq; }

        public override void OnPostSerialization(SerializationResult result)
        {
            if (result.success) sentSeq = pendingSeq;
        }

        // 新規参加者が初期状態受信前に撃たないよう、オーナーは参加ごとに現状を送信する。
        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            if (!initialized || !Utilities.IsValid(player) || player.isLocal || !Networking.IsOwner(gameObject)) return;
            if (dirty) _Commit();
            else SendNow();
        }

        // ================= 毎フレーム更新 =================

        public override void PostLateUpdate()
        {
            if (!initialized) return;
            float now = Time.time;
            bool owner = Networking.IsOwner(gameObject);
            // preFireClip のタイムアウトまたはオーナー喪失時は発射せず状態を解除する。
            if (preEmitter >= 0 && (!owner || now >= preUntil)) ClearPreFire();

            // 1. ボーン連動と照準: 各射出口にこのフレームの姿勢を適用する。
            int mode = aimMode;
            Vector3 vec = aimVector;
            int emit = aimEmitters;
            if (mode == AimNone && !owner)
            {
                mode = aimSyncMode;
                vec = aimSync;
                emit = aimEmitSync;
            }
            StepLinks(Time.deltaTime, mode, vec, emit);
            ApplyAimAll(mode, vec, emit);

            // 2. 連射ステップと間引き送信(連射ヒットと照準で共有)。
            StreamStep(now, owner, owner && collideOn ? collideMask : 0, StreamSet(owner ? aimEmitters : aimEmitSync));
            if (owner && AimSynced() && AimChanged())
            {
                aimSyncMode = (byte)aimMode;
                aimSync = aimVector;
                aimEmitSync = (ushort)aimEmitters;
                aimPending = true;
            }
            else if (owner && !AimSynced() && aimSyncMode != AimNone)
            {
                // 古い同期照準が残って他端末の射出口が回ったままになるのを防ぐため解除する。
                aimSyncMode = (byte)AimNone;
                aimPending = true;
            }
            // 未受信スロットが上書きされそうな場合は送信間隔を待たず即座に送る。
            bool urgent = dirty && WouldEvictUnsent();
            if (owner && (dirty || aimPending) && (now >= nextSendAt || urgent) && !Networking.IsClogged)
            {
                aimPending = false;
                if (dirty) _Commit();
                else SendNow();
            }

            // 3. 単発の飛翔状態と着弾通知。
            for (int i = 0; i < emitterCount; i++)
            {
                if (!flightOn[i]) continue;
                if ((now - flightStart[i]) * _Speed(i) >= flightLength[i])
                {
                    flightOn[i] = false;
                    flightSlot[i] = -1;
                }
            }
            for (int s = 0; s < slots; s++)
            {
                if (slotSeq[s] == 0 || arrived[s] || arriveAt[s] < 0f || now < arriveAt[s]) continue;
                arrived[s] = true;
                arriveAt[s] = -1f;
                LoadHit(s);
                VRCPlayerApi local = Networking.LocalPlayer;
                bool drop = recheckOnImpact && !hitStream && !hitReplay && ValidEmitter(hitEmitter)
                    && hitKind == KindPlayer && Utilities.IsValid(local) && hitIndex == local.playerId
                    && !LocalBodyHas(launchWorld[s], hitEmitter);
                if (drop) slotDropped[s] = true;
                else NotifyHit();
                slotReplay[s] = false;
            }

            // 4. ヒット端点の計算と wantsLateStep レシーバー呼び出し(該当レシーバーが無ければスキップ)。
            GunnerHitReceiver[] late = lateReceivers;
            if (late.Length == 0) return;
            for (int s = 0; s < slots; s++)
            {
                int em = MetaEmitter(kMeta[s]);
                bool live = slotSeq[s] != 0 && arrived[s] && !slotDropped[s] && ValidEmitter(em) && Resolve(kMeta[s], kLocal[s]);
                hitLive[s] = live;
                if (!live) continue;
                hitStart[s] = emitters[em].position;
                hitWorld[s] = wish;
                kWorld[s] = wish;
            }
            for (int i = 0; i < late.Length; i++) if (late[i] != null) late[i]._OnGunnerLateStep(this);
        }

        // 最後に同期変数へ設定した値と比較する。
        private bool AimChanged()
        {
            if (aimMode != aimSyncMode) return true;
            if (aimMode != AimNone && aimEmitters != aimEmitSync) return true;
            if (aimMode == AimTarget) return (aimVector - aimSync).sqrMagnitude > AimSyncTan * AimSyncTan * (aimSync - transform.position).sqrMagnitude;
            return false;
        }

        // ================= 照準とボーン連動 =================

        // (mode, vec) の目標方向を射出口 i の可動域円錐に収めて wish へ設定。false = 照準なし。
        private bool Wish(int mode, Vector3 vec, int i)
        {
            if (mode != AimTarget) return false;
            Vector3 w = vec - emitters[i].position;
            if (w.sqrMagnitude < 0.000001f) return false;
            w = w.normalized;
            Vector3 rest = RestWorld(i) * Vector3.forward;
            float limit = AimLimit(i);
            if (Vector3.Angle(rest, w) > limit) w = Vector3.RotateTowards(rest, w, limit * Mathf.Deg2Rad, 0f);
            wish = w;
            return true;
        }

        // ワールド空間の初期姿勢を返す。連動中のボーンは初期回転で計算する。
        private Quaternion RestWorld(int i)
        {
            Transform r = restRef[i];
            if (r == null) return restRel[i];
            int b = linkOf[i];
            if (b < 0 || !linkHeld[b]) return r.rotation * restRel[i];
            // パス最上位ボーンの親を基準にローカル回転を合成する(チェーンボーンは初期値、中間ボーンは現在値)。
            // 親ボーンの回転に影響されない基準を得るための計算(ボーン 1 本なら単純な計算と一致)。
            int start = linkPathStart[b];
            int end = start + linkPathCount[b];
            Transform topBone = pathBone[start];
            if (topBone == null) return r.rotation * restRel[i];
            Transform up = topBone.parent;
            Quaternion rot = up != null ? up.rotation : Quaternion.identity;
            for (int k = start; k < end; k++)
            {
                int j = pathChain[k];
                if (j >= 0) rot = rot * chainBase[j];
                else if (pathBone[k] != null) rot = rot * pathBone[k].localRotation;
            }
            return rot * restRel[i];
        }

        // 全端末: 追従角を目標へ補間し、ボーンチェーンへ割合配分する。基準座標系のみで計算するためドリフトしない。
        // emit: 照準対象マスク。先頭射出口が対象外なら滑らかに初期姿勢へ戻る。
        private void StepLinks(float dt, int mode, Vector3 vec, int emit)
        {
            bool on = BoneOn();
            for (int b = 0; b < links.Length; b++)
            {
                Transform bone = links[b];
                if (bone == null) continue;
                int cs = linkChainStart[b];
                int ce = cs + linkChainCount[b];
                if (!linkHeld[b])
                {
                    if (!on || mode == AimNone) continue;
                    for (int j = cs; j < ce; j++) if (chainBone[j] != null) chainBase[j] = chainBone[j].localRotation;
                    // 連動中は基準となる初期座標系が変わらないよう先頭射出口を維持する。
                    for (int e = emitterCount - 1; e >= 0; e--) if (linkOf[e] == b && InAim(e, emit)) linkLead[b] = e;
                    linkHeld[b] = true;
                    followYaw[b] = 0f;
                    followPitch[b] = 0f;
                    followVelYaw[b] = 0f;
                    followVelPitch[b] = 0f;
                }
                else
                {
                    // Animator がボーンを書き換えた場合はその回転を新しい基準とする。
                    for (int j = cs; j < ce; j++)
                    {
                        Transform cb = chainBone[j];
                        if (cb == null) continue;
                        Quaternion local = cb.localRotation;
                        if (local != chainWritten[j]) chainBase[j] = local;
                    }
                }
                int lead = linkLead[b];
                int cn = 0;
                for (int j = cs; j < ce; j++) if (Row(lead, chainBone[j]) > 0) cn++;
                float ty = 0f;
                float tp = 0f;
                bool aimed = on && mode != AimNone && InAim(lead, emit) && ValidEmitter(lead) && Wish(mode, vec, lead);
                bool wide = Wide(lead);
                if (aimed && wide)
                {
                    // 可動域 90°超のリンク: 初期向きからの最短回転を軸と角度で保持する(真後ろの特異点以外でヨー跳びしない)。
                    Vector3 v = Quaternion.Inverse(RestWorld(lead)) * wish;
                    float rho = Mathf.Sqrt(v.x * v.x + v.y * v.y);
                    if (rho > 0.000001f)
                    {
                        float theta = Mathf.Atan2(rho, v.z) * Mathf.Rad2Deg;
                        ty = theta * v.x / rho;
                        tp = theta * v.y / rho;
                    }
                }
                else if (aimed)
                {
                    Vector3 v = Quaternion.Inverse(RestWorld(lead)) * wish;
                    ty = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                    tp = Mathf.Atan2(v.y, Mathf.Sqrt(v.x * v.x + v.z * v.z)) * Mathf.Rad2Deg;
                    // ジンバルガード: 真上/真下付近ではヨーが不定になるため現在値を維持する(可動域 FlipPitch 以下では未使用)。
                    if (tp > FlipPitch || tp < -FlipPitch) ty = followYaw[b];
                }
                float dy = ty - followYaw[b];
                float dp = tp - followPitch[b];
                float left = Mathf.Sqrt(dy * dy + dp * dp);
                if (Value(boneMaxSpeeds, lead, 0f) > 0f) StepFollowLimited(b, ty, tp, dy, dp, left, dt);
                else
                {
                    float step = Mathf.Max(Value(boneMinSpeeds, lead, 30f), left * Value(boneSmooths, lead, 10f)) * dt;
                    if (left <= step)
                    {
                        followYaw[b] = ty;
                        followPitch[b] = tp;
                    }
                    else
                    {
                        followYaw[b] = followYaw[b] + dy * step / left;
                        followPitch[b] = followPitch[b] + dp * step / left;
                    }
                }
                if (!aimed && followYaw[b] == 0f && followPitch[b] == 0f)
                {
                    RestoreChain(b);
                    linkHeld[b] = false;
                    continue;
                }
                float k = Mathf.Clamp01(Value(boneStrengths, lead, 1f));
                float fy = followYaw[b] * k;
                float fp = followPitch[b] * k;
                float len = Mathf.Sqrt(fy * fy + fp * fp);
                // 先頭射出口の turns に含まれないボーンは初期姿勢のまま維持する。
                for (int j = cs; j < ce; j++)
                {
                    Transform cb = chainBone[j];
                    int row = Row(lead, cb);
                    if (row < 1) continue;
                    // チェーン全体の回転上限(可動域 × 本数)でクランプしてから n 等分する。
                    float limit = Value(turnLimits[lead], row, 0f) * cn;
                    float s = len > limit ? limit / len : 1f;
                    Quaternion q = wide ? AxisTurn(fy * s, fp * s) : Quaternion.Euler(-fp * s, fy * s, 0f);
                    if (cn > 1) q = Quaternion.Slerp(Quaternion.identity, q, 1f / cn);
                    // 回転を先頭射出口の初期座標系から各ボーンのローカル空間へ変換する。
                    Quaternion rel = chainRel[j] * restRel[lead];
                    cb.localRotation = chainBase[j] * rel * q * Quaternion.Inverse(rel);
                    chainWritten[j] = cb.localRotation;
                }
            }
        }

        // boneMaxSpeeds 有効時の追従補間: 速度上限と加速度上限内で目標へ寄せ、減速限界でクランプしてオーバーシュートを抑える。
        private void StepFollowLimited(int b, float ty, float tp, float dy, float dp, float left, float dt)
        {
            // 長いフレームスパイクで速度が急変しないよう刻み幅を制限する。
            float h = dt < BoneStepMax ? dt : BoneStepMax;
            if (h <= 0f) return;
            int lead = linkLead[b];
            float max = Value(boneMaxSpeeds, lead, 0f);
            float accel = max / BoneRampTime;
            float want = Mathf.Min(Mathf.Max(Value(boneMinSpeeds, lead, 30f), left * Value(boneSmooths, lead, 10f)), max);
            // 連続減速の到達可能速度と 1 フレームで目標を越えない速度の両方で上限を抑える。
            want = Mathf.Min(want, Mathf.Sqrt(2f * accel * left));
            want = Mathf.Min(want, left / h);
            float wy = 0f;
            float wp = 0f;
            if (left > 0.000001f)
            {
                wy = dy / left * want;
                wp = dp / left * want;
            }
            // 目標速度へ向かって accel * h の範囲内で加減速する。
            float cy = wy - followVelYaw[b];
            float cp = wp - followVelPitch[b];
            float change = Mathf.Sqrt(cy * cy + cp * cp);
            float most = accel * h;
            if (change > most)
            {
                cy = cy * most / change;
                cp = cp * most / change;
            }
            followVelYaw[b] = followVelYaw[b] + cy;
            followVelPitch[b] = followVelPitch[b] + cp;
            followYaw[b] = followYaw[b] + followVelYaw[b] * h;
            followPitch[b] = followPitch[b] + followVelPitch[b] * h;
            float ry = ty - followYaw[b];
            float rp = tp - followPitch[b];
            // 目標通過または停止圏内かつ 1 フレーム減速範囲内のとき、目標値ぴったりで停止する(初期姿勢復帰時に 0 で解放可能にする)。
            bool passed = ry * dy + rp * dp <= 0f;
            float vy = followVelYaw[b];
            float vp = followVelPitch[b];
            bool settled = ry * ry + rp * rp < SettleAngle * SettleAngle && vy * vy + vp * vp <= most * most;
            if (passed || settled)
            {
                followYaw[b] = ty;
                followPitch[b] = tp;
                followVelYaw[b] = 0f;
                followVelPitch[b] = 0f;
            }
        }

        // emit: 照準対象マスク。対象外は照準なし扱い(連動ボーン復帰中はボーンへ追従)。
        private void ApplyAimAll(int mode, Vector3 vec, int emit)
        {
            if (mode == AimNone && !aimedOnce) return;
            bool any = false;
            for (int i = 0; i < emitterCount; i++) if (AimEmitter(i, InAim(i, emit) ? mode : AimNone, vec)) any = true;
            aimedOnce = any;
        }

        // 連動射出口は補間済みボーン角に追従し、非連動は目標へ即時向く。true = 初期向きから回転中。
        private bool AimEmitter(int i, int mode, Vector3 vec)
        {
            Transform m = emitters[i];
            if (m == null) return false;
            int b = linkOf[i];
            Quaternion restRot = RestWorld(i);
            Vector3 up = restRot * Vector3.up;
            if (b >= 0 && linkHeld[b] && Wide(linkLead[b]))
            {
                // 軸と角度による回転を前と上の両方に掛け、真上通過時のロール回転を抑える。
                int lead = linkLead[b];
                Quaternion leadRest = RestWorld(lead);
                Quaternion delta = leadRest * AxisTurn(followYaw[b], followPitch[b]) * Quaternion.Inverse(leadRest);
                m.rotation = Quaternion.LookRotation(delta * (leadRest * Vector3.forward), delta * up);
                return true;
            }
            if (b >= 0 && linkHeld[b])
            {
                int lead = linkLead[b];
                float fp = followPitch[b];
                Quaternion turn = Quaternion.Euler(-fp, followYaw[b], 0f);
                Quaternion leadRest = RestWorld(lead);
                Vector3 dir = leadRest * (turn * Vector3.forward);
                // ジンバルガード: 上下が FlipPitch 超のとき up ベクトルをボーン角度から算出して平行退化を防ぐ。
                if (fp > FlipPitch || fp < -FlipPitch) up = leadRest * (turn * Vector3.up);
                m.rotation = Quaternion.LookRotation(dir, up);
                return true;
            }
            if (mode != AimNone && Wish(mode, vec, i))
            {
                if (Wide(i))
                {
                    // 可動域 90°超の射出口: 初期向きからの最短回転で頭越し時のロールを防ぐ。
                    Quaternion swing = Quaternion.FromToRotation(restRot * Vector3.forward, wish);
                    m.rotation = Quaternion.LookRotation(wish, swing * up);
                    return true;
                }
                if (AimLimit(i) > FlipPitch) up = SteadyUp(i, restRot, up);
                m.rotation = Quaternion.LookRotation(wish, up);
                return true;
            }
            m.localRotation = restLocal[i];
            return false;
        }

        // ジンバルガード(非連動射出口): FlipPitch 超のとき保持したヨーで up を生成し、以下ではヨーのみ更新する。
        private Vector3 SteadyUp(int i, Quaternion restRot, Vector3 up)
        {
            Vector3 v = Quaternion.Inverse(restRot) * wish;
            float p = Mathf.Atan2(v.y, Mathf.Sqrt(v.x * v.x + v.z * v.z)) * Mathf.Rad2Deg;
            if (p > FlipPitch || p < -FlipPitch) return restRot * (Quaternion.Euler(-p, aimHoldYaw[i], 0f) * Vector3.up);
            aimHoldYaw[i] = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
            return up;
        }

        // 可動域 90°超の判定。該当射出口(およびリンク)は軸と角度で照準を保持する(連動時は約 170°まで)。
        private bool Wide(int i) { return AimLimit(i) > 90f; }

        // (yaw, pitch) 度を初期座標系での軸・角度回転へ変換する(小角度では Euler(-pitch, yaw, 0) とほぼ等価)。
        private Quaternion AxisTurn(float yaw, float pitch)
        {
            float angle = Mathf.Sqrt(yaw * yaw + pitch * pitch);
            if (angle < 0.000001f) return Quaternion.identity;
            return Quaternion.AngleAxis(angle, new Vector3(-pitch / angle, yaw / angle, 0f));
        }

        private float AimLimit(int i) { return Value(turnLimits[i], 0, 0f); }

        // 射出口 i が照準対象マスク内なら true(0 = 全射出口)。
        private bool InAim(int i, int mask) { return mask == 0 || (mask & (1 << i)) != 0; }

        // t が射出口 e の turns の何行目かを返す(-1 = なし)。
        private int Row(int e, Transform t) { return t != null ? ClaimIndex(t, turns[e], turns[e].Length) : -1; }

        // 照準対象(0 = 全射出口)のうち fireMode が Stream の射出口マスク。
        private int StreamSet(int aim) { return (aim == 0 ? -1 : aim) & streamMask; }

        private bool BoneOn() { return boneMode == 0 ? boneFollow : boneMode == 2; }

        // ================= 連射 =================

        private void StreamBegin(float now)
        {
            for (int e = 0; e < emitterCount; e++) nextEmitAt[e] = now;
        }

        // 射出口 e の連射パーティクルを消去する(StopFire / ClearHits 用)。
        private void StreamClear(int e)
        {
            if (!StreamAny(e)) return;
            ParticleSystem ps = Particles(shotParticles, e);
            if (ps != null && !flightOn[e]) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            StreamForget(e);
        }

        private void StreamStep(float now, bool owner, int collide, int mask)
        {
            for (int e = 0; e < emitterCount; e++)
            {
                if (emitters[e] == null) continue;
                bool emitHere = streamOn && (mask & (1 << e)) != 0;
                if (emitHere && flightOn[e]) nextEmitAt[e] = now; // 単発が粒子を使用中のため追いつかずに再開
                else if (emitHere)
                {
                    float interval = 1f / streamRates[e];
                    int k = 0;
                    while (now >= nextEmitAt[e] && k < CatchUpMax) { StreamEmit(e, now); nextEmitAt[e] += interval; k++; }
                    if (now >= nextEmitAt[e]) nextEmitAt[e] = now + interval;
                }
                else if (streamOn) nextEmitAt[e] = now; // 対象外: 復帰時に溜まった分を一気に出さない
                StreamAge(e, now);
                if (owner && (collide & (1 << e)) != 0 && streamActive[e]) StreamCollide(e, now);
                checkFrom[e] = now;
            }
        }

        private void StreamAge(int e, float now)
        {
            int at = e * cap;
            float speed = _Speed(e);
            bool any = false;
            for (int r = 0; r < cap; r++)
            {
                int q = at + r;
                if (!rAlive[q]) continue;
                if ((now - rTime[q]) * speed > maxRanges[e]) { rAlive[q] = false; continue; }
                any = true;
            }
            streamActive[e] = any;
        }

        // オーナー: 生存中の経路ごとに前フレームからの移動区間を判定し、最速ヒット時刻の接触を採用する。
        private void StreamCollide(int e, float now)
        {
            if (now < nextHitAt[e]) return;
            float speed = _Speed(e);
            int at = e * cap;
            int bestQ = -1;
            float bestWhen = 1e30f;
            for (int r = 0; r < cap; r++)
            {
                int q = at + r;
                if (!rAlive[q]) continue;
                float a = (Mathf.Max(checkFrom[e], rTime[q]) - rTime[q]) * speed;
                float b = Mathf.Min((now - rTime[q]) * speed, maxRanges[e]);
                if (b - a <= 0.0001f) continue;
                if (!Cast(e, rOrigin[q] + rDir[q] * a, rDir[q], b - a)) continue;
                float when = rTime[q] + (a + castDistance) / speed;
                if (when >= bestWhen) continue;
                bestWhen = when;
                bestQ = q;
                // 次の Cast で cast* が上書きされるため、現時点の最良結果を退避する。
                KeepCast();
            }
            if (bestQ < 0) return;
            StreamHit(e);
            rAlive[bestQ] = false;
            nextHitAt[e] = now + streamHitIntervals[e];
        }

        private void StreamEmit(int e, float now)
        {
            ParticleSystem ps = Particles(shotParticles, e);
            if (ps == null) return;
            if (!look[e]) UseStreamLook(e, ps);
            Transform m = emitters[e];
            Vector3 origin = m.position;
            Vector3 dir = m.forward;
            ps.transform.SetPositionAndRotation(origin, m.rotation);
            ParticleSystem.MainModule main = ps.main;
            main.startSpeedMultiplier = _Speed(e);
            main.startLifetimeMultiplier = maxRanges[e] / _Speed(e);
            if (!ps.isPlaying) ps.Play(true);
            ps.Emit(1);
            int k = e * cap + ringHead[e];
            ringHead[e] = (ringHead[e] + 1) % cap;
            rOrigin[k] = origin; rDir[k] = dir; rTime[k] = now; rAlive[k] = true;
        }

        private void UseStreamLook(int e, ParticleSystem ps)
        {
            look[e] = true;
            // Emit() のみで放出するため、Play() 時の自動バーストを無効化する。
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = false;
            // 元の Collision 設定を維持し、連射パーティクルが壁などで止まるようにする。
            ParticleSystem.CollisionModule collision = ps.collision;
            collision.enabled = baseCollision[e];
            ParticleSystem.MainModule main = ps.main;
            if (main.maxParticles < cap + 1) main.maxParticles = cap + 1;
        }

        private void StreamForget(int e)
        {
            int at = e * cap;
            for (int i = 0; i < cap; i++) rAlive[at + i] = false;
            streamActive[e] = false;
        }

        private bool StreamAny(int e)
        {
            int at = e * cap;
            for (int i = 0; i < cap; i++) if (rAlive[at + i]) return true;
            return false;
        }

        // ================= ヘルパー =================

        private bool ValidEmitter(int e) { return e >= 0 && e < emitterCount && emitters[e] != null; }

        private ParticleSystem Particles(ParticleSystem[] a, int e) { return a != null && e >= 0 && e < a.Length ? a[e] : null; }

        private AudioSource Source(AudioSource[] a, int e) { return a != null && e >= 0 && e < a.Length ? a[e] : null; }

        private AudioClip Clip(AudioClip[] a, int e) { return a != null && e >= 0 && e < a.Length ? a[e] : null; }

        private float Value(float[] a, int e, float empty) { return a != null && e >= 0 && e < a.Length ? a[e] : empty; }

        private int Number(int[] a, int e, int empty) { return a != null && e >= 0 && e < a.Length ? a[e] : empty; }

        // shotParticle 未設定の射出口はワールドコライダーへ当てない(プレイヤー判定のみ行う)。
        private int HitMask(int e)
        {
            ParticleSystem ps = Particles(shotParticles, e);
            return ps != null ? ps.collision.collidesWith.value & ~PlayerLayers : 0;
        }

        public float _Speed(int e) { return Mathf.Max(Value(shotSpeeds, e, 25f), 0.01f); }

        public float _Range(int e) { return Value(maxRanges, e, 30f); }

        /// <summary>有効な射出口数(emitters 長、最大 MaxEmitters)。</summary>
        public int _EmitterCount() { return emitterCount; }
    }
}
