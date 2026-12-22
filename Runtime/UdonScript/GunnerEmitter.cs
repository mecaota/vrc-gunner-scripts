using UdonSharp;
using UnityEngine;

namespace Mecaota.Gunner
{
    // 射出口 1 つの設定。GunnerController が Init() で読み込む。
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class GunnerEmitter : UdonSharpBehaviour
    {
        public Transform[] turns = new Transform[0];  // 1 行目 = 発射位置・照準(+Z = 初期向き)、2 行目以降 = 先端 → 根元のボーン
        public float[] turnLimits = new float[0];    // 行ごとの可動域(度)
        public ParticleSystem shotParticle;       // Simulation Space は World
        public int fireMode = GunnerController.FireSingle;

        public AudioSource fireSource;
        public AudioClip fireClip;
        public float fireMinInterval;
        public float shotSpeed = 25f;
        public float maxRange = 30f;
        public float castRadius = 0.05f;
        public AnimationClip preFireClip;
        public AnimationClip postFireClip;

        public AudioSource impactSource;
        public AudioClip impactClip;
        public float impactMinInterval;
        public ParticleSystem impactParticle;
        public int impactBurst = 1;

        public float streamRate = 12f;
        public float streamHitInterval = 0.25f;
        public bool streamCollide = true;

        public float boneStrength = 1f;
        public float boneSmooth = 10f;
        public float boneMinSpeed = 30f;
        public float boneMaxSpeed;

        // 旧フィールド。Check の Fix で turns / turnLimits へ移行するための保持用(次回破壊的変更で削除)。
        [HideInInspector] public Transform pivot;
        [HideInInspector] public Transform[] linkBones = new Transform[0];
        [HideInInspector] public float aimMaxAngle;
        [HideInInspector] public float boneYawMax = 30f;
    }
}
