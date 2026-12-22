using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;
using E = Mecaota.Gunner.EditorTools.GunnerCheckLevel;

namespace Mecaota.Gunner.EditorTools
{
    /// <summary>Gunner パッケージ標準コンポーネントのバリデーションチェック。</summary>
    [InitializeOnLoad]
    public sealed class GunnerBuiltinChecks : IGunnerCheckProvider
    {
        const int ManyHits = GunnerController.SyncSlots;

        static GunnerBuiltinChecks() => GunnerChecks.Register(new GunnerBuiltinChecks());

        public void Collect(Component c, List<GunnerCheck> into)
        {
            switch (c)
            {
                case GunnerController rig: Rig(rig, into); break;
                case GunnerEmitter muzzle: Emitter(muzzle, into); break;
                case GunnerHandController hand: Hand(hand, into); break;
                case GunnerPickupInput input: PickupInput(input, into); break;
            }
        }

        // ---------------- GunnerController ----------------

        static void Rig(GunnerController rig, List<GunnerCheck> into)
        {
            var muzzles = rig.muzzles ?? new GunnerEmitter[0];
            if (muzzles.Length == 0)
                into.Add(new GunnerCheck(E.Error, "check.rig.no_emitter", rig));
            if (muzzles.Length > GunnerController.MaxEmitters)
                into.Add(new GunnerCheck(E.Error, "check.rig.too_many_emitters", rig, null, GunnerController.MaxEmitters.ToString()));
            if (muzzles.Contains(null))
                into.Add(new GunnerCheck(E.Error, "check.rig.null_emitter", rig,
                    () => GunnerEditorUtil.Edit(rig, so => GunnerEditorUtil.RemoveNulls(so, "muzzles"))));

            // 着弾音用 AudioSource は着弾点へ移動させるため、rig 配下では再生中に rig の移動へ追従し、rig や射出口と同一 GameObject では本体ごと移動させてしまう。
            foreach (var source in muzzles.Where(m => m != null).Select(m => m.impactSource).Distinct())
                if (source != null && source.transform.IsChildOf(rig.transform))
                    into.Add(new GunnerCheck(E.Warning, "check.rig.impact_in_rig", source, null, source.name));

            if (rig.maxHits < 1)
                into.Add(new GunnerCheck(E.Error, "check.rig.hits_zero", rig,
                    () => GunnerEditorUtil.Edit(rig, so => so.FindProperty("maxHits").intValue = 16)));
            else if (rig.maxHits > ManyHits)
                into.Add(new GunnerCheck(E.Warning, "check.rig.many_hits", rig, null, ManyHits.ToString()));

            if (rig.GetComponent<VRCObjectSync>() != null)
                into.Add(new GunnerCheck(E.Error, "check.rig.object_sync", rig));

            Receivers(rig, into);
            SharedBones(rig, into);
            PreFireSynced(rig, muzzles, into);

            if (rig.movers != null)
                foreach (var m in rig.movers)
                    if (m == null)
                    {
                        into.Add(new GunnerCheck(E.Warning, "check.rig.null_mover", rig,
                            () => GunnerEditorUtil.Edit(rig, so => GunnerEditorUtil.RemoveNulls(so, "movers"))));
                        break;
                    }
        }

        static void Receivers(GunnerController rig, List<GunnerCheck> into)
        {
            var listed = rig.receivers ?? new GunnerHitReceiver[0];
            bool hasNull = false;
            foreach (var r in listed) if (r == null) hasNull = true;
            if (hasNull)
                into.Add(new GunnerCheck(E.Warning, "check.rig.null_receiver", rig,
                    () => GunnerEditorUtil.Edit(rig, so => GunnerEditorUtil.RemoveNulls(so, "receivers"))));

            foreach (var r in rig.GetComponentsInChildren<GunnerHitReceiver>(true))
            {
                if (System.Array.IndexOf(listed, r) >= 0) continue;
                var receiver = r;
                into.Add(new GunnerCheck(E.Warning, "check.rig.receiver_unlisted", r, () => AddReceiver(rig, receiver), r.name));
            }
        }

        // UnityEngine.Object の未割り当て/破棄参照 (fake null) を C# の null に正規化する。ValueTuple の比較では両者が等価とみなされないため。
        static Motion Real(Motion m) { return m != null ? m : null; }

        // Animator 同期後に射出口構成やクリップを変更すると、発射前アニメが再生されない、または別射出口のアニメが再生される不整合が起きる。
        static void PreFireSynced(GunnerController rig, GunnerEmitter[] muzzles, List<GunnerCheck> into)
        {
            var controller = GunnerAnimatorSync.ControllerOf(rig);
            if (controller == null) return;
            var want = new HashSet<(string, Motion, Motion)>(GunnerAnimatorSync.Groups(muzzles).SelectMany(g =>
                g.Select(i => (GunnerAnimatorSync.ParamPrefix + i, Real(muzzles[i].preFireClip), Real(muzzles[i].postFireClip)))));
            var names = new HashSet<string>(controller.parameters.Select(p => p.name));
            var have = new HashSet<(string, Motion, Motion)>();
            foreach (var layer in controller.layers)
            {
                if (!layer.name.StartsWith(GunnerAnimatorSync.LayerPrefix) || layer.stateMachine == null) continue;
                foreach (var t in layer.stateMachine.anyStateTransitions)
                {
                    var pre = t.destinationState;
                    if (pre == null || t.conditions.Length == 0 || !names.Contains(t.conditions[0].parameter)) continue;
                    // 旧形式のステートマシンでは終了遷移に条件が付いているため、未再同期として不一致扱いにする。
                    if (pre.transitions.Length == 0 || pre.transitions[0].conditions.Length > 0) continue;
                    var after = pre.transitions[0].destinationState;
                    have.Add((t.conditions[0].parameter, Real(pre.motion), after != null ? Real(after.motion) : null));
                }
            }
            if (!want.SetEquals(have))
                into.Add(new GunnerCheck(E.Warning, "check.rig.animator_unsynced", rig, () => GunnerAnimatorSync.Sync(rig)));
        }

        const int LongChain = 6;

        // ボーンチェーンは同一先端ボーンを持つ射出口間で共有される。別チェーンに重複して含まれるボーンがあると回転が二重に適用される。
        static void SharedBones(GunnerController rig, List<GunnerCheck> into)
        {
            var muzzles = (rig.muzzles ?? new GunnerEmitter[0]).Where(m => GunnerEmitterEditor.Tip(m) != null).ToList();
            var tips = new HashSet<Transform>(muzzles.Select(GunnerEmitterEditor.Tip));
            var chainOf = new Dictionary<Transform, Transform>(); // 上位ボーン -> 所属チェーンの先端ボーン
            var counts = new Dictionary<Transform, int>();
            foreach (var m in muzzles)
            {
                var tip = GunnerEmitterEditor.Tip(m);
                for (int k = 2; k < m.turns.Length; k++)
                {
                    var bone = m.turns[k];
                    if (bone == null || bone == tip || !tip.IsChildOf(bone)) continue;
                    if (tips.Contains(bone) || (chainOf.TryGetValue(bone, out var other) && other != tip))
                    {
                        into.Add(new GunnerCheck(E.Error, "check.rig.extra_shared", m, null, m.name + ": " + bone.name));
                        continue;
                    }
                    if (chainOf.ContainsKey(bone)) continue;
                    chainOf[bone] = tip;
                    counts[tip] = (counts.TryGetValue(tip, out int c) ? c : 0) + 1;
                }
            }
            foreach (var pair in counts)
            {
                int total = pair.Value + 1; // 先端ボーンを含む総数
                if (total > LongChain)
                    into.Add(new GunnerCheck(E.Warning, "check.rig.chain_long", rig, null, pair.Key.name + " (" + total + ")"));
            }
        }

        // ---------------- GunnerEmitter ----------------

        static void Emitter(GunnerEmitter m, List<GunnerCheck> into)
        {
            var rig = GunnerEmitterEditor.RigOf(m, out _);
            if (rig == null)
            {
                var parent = m.GetComponentInParent<GunnerController>(true);
                System.Action fix = null;
                if (parent != null) fix = () => GunnerEditorUtil.Edit(parent, so => GunnerEditorUtil.Append(so.FindProperty("muzzles"), m));
                into.Add(new GunnerCheck(E.Warning, "check.emitter.unlisted", m, fix));
            }
            Transform aim = GunnerEmitterEditor.Aim(m);
            if (aim == null)
                into.Add(new GunnerCheck(E.Error, "check.emitter.no_pivot", m, () => GunnerEditorUtil.Edit(m, so => FixTurns(m, so))));

            var ps = m.shotParticle;
            if (ps == null)
            {
                Transform at = aim != null ? aim : m.transform;
                into.Add(new GunnerCheck(E.Warning, "check.rig.no_particle", m, () =>
                {
                    var created = GunnerEditorUtil.CreateShotParticles(at);
                    GunnerEditorUtil.Edit(m, so => so.FindProperty("shotParticle").objectReferenceValue = created);
                }, m.name));
            }
            else
            {
                var main = ps.main;
                if (main.simulationSpace != ParticleSystemSimulationSpace.World)
                    into.Add(new GunnerCheck(E.Error, "check.particle.not_world", ps, () => GunnerEditorUtil.MakeWorldSpace(ps), ps.name));
                if (main.playOnAwake || main.loop)
                    into.Add(new GunnerCheck(E.Warning, "check.particle.autoplay", ps, () => GunnerEditorUtil.StopAutoPlay(ps), ps.name));
            }

            var impact = m.impactParticle;
            if (impact != null && impact.main.simulationSpace != ParticleSystemSimulationSpace.World)
                into.Add(new GunnerCheck(E.Error, "check.particle.not_world", impact, () => GunnerEditorUtil.MakeWorldSpace(impact), impact.name));

            // ボーン連動する射出口の照準角度上限は 170 度まで。180 度付近では回転軸が一意に定まらずボーンが急反転するおそれがある。
            const float LinkMax = 170f;
            float angle = GunnerEmitterEditor.AimLimit(m);
            if (angle > 180f)
                into.Add(new GunnerCheck(E.Warning, "check.rig.angle_over", m,
                    () => GunnerEditorUtil.Edit(m, so => so.FindProperty("turnLimits").GetArrayElementAtIndex(0).floatValue = 180f), angle.ToString("0.#")));
            else if (angle > LinkMax)
                into.Add(new GunnerCheck(E.Warning, "check.rig.angle_link", m,
                    () => GunnerEditorUtil.Edit(m, so => so.FindProperty("turnLimits").GetArrayElementAtIndex(0).floatValue = LinkMax), angle.ToString("0.#")));

            var clip = m.preFireClip;
            if (clip != null && rig != null && rig.fireAnimator != null && !AnimationUtility.GetAnimationEvents(clip).Any(e => e.functionName == "SendCustomEvent" && e.stringParameter == nameof(GunnerController._AnimFire)))
                into.Add(new GunnerCheck(E.Warning, "check.emitter.no_anim_fire", m, null, clip.name));

            LinkBones(m, into);
        }

        // 実行時はエラー対象のボーンを無視し、有効なボーンのみでチェーンを構成する。
        static void LinkBones(GunnerEmitter m, List<GunnerCheck> into)
        {
            var bones = m.turns ?? new Transform[0];
            if (bones.Skip(1).Contains(null))
                into.Add(new GunnerCheck(E.Warning, "check.rig.extra_null", m, () => GunnerEditorUtil.Edit(m, so =>
                {
                    for (int k = bones.Length - 1; k >= 1; k--) if (bones[k] == null) RemoveRow(so, k);
                })));
            var tip = GunnerEmitterEditor.Tip(m);
            if (tip == null) return;
            var seen = new HashSet<Transform>();
            for (int k = 2; k < bones.Length; k++)
            {
                var bone = bones[k];
                if (bone == null) continue;
                int index = k;
                System.Action remove = () => GunnerEditorUtil.Edit(m, so => RemoveRow(so, index));
                string label = (k + 1) + " (" + bone.name + ")";
                if (!seen.Add(bone) || bone == tip)
                    into.Add(new GunnerCheck(E.Error, "check.rig.extra_duplicate", m, remove, label));
                else if (!tip.IsChildOf(bone))
                    into.Add(new GunnerCheck(E.Error, "check.rig.extra_not_ancestor", m, remove, label));
            }
        }

        static void RemoveRow(SerializedObject so, int row)
        {
            var limits = so.FindProperty("turnLimits");
            if (row < limits.arraySize) GunnerEditorUtil.RemoveAt(limits, row);
            GunnerEditorUtil.RemoveAt(so.FindProperty("turns"), row);
        }

        // 旧フィールド (pivot / linkBones / aimMaxAngle / boneYawMax) が残っていれば turns / turnLimits へ移行する。未設定なら 1 行目に射出口自身を設定する。
        static void FixTurns(GunnerEmitter m, SerializedObject so)
        {
            var turns = so.FindProperty("turns");
            var limits = so.FindProperty("turnLimits");
            var bones = m.pivot != null && m.linkBones != null ? m.linkBones : new Transform[0];
            if (m.pivot != null || turns.arraySize == 0)
            {
                turns.arraySize = limits.arraySize = bones.Length + 1;
                limits.GetArrayElementAtIndex(0).floatValue = m.aimMaxAngle > 0f ? m.aimMaxAngle : 60f;
            }
            turns.GetArrayElementAtIndex(0).objectReferenceValue = m.pivot != null ? m.pivot : m.transform;
            so.FindProperty("pivot").objectReferenceValue = null;
            for (int k = 0; k < bones.Length; k++)
            {
                turns.GetArrayElementAtIndex(k + 1).objectReferenceValue = bones[bones.Length - 1 - k];
                limits.GetArrayElementAtIndex(k + 1).floatValue = m.boneYawMax > 0f ? m.boneYawMax : 30f;
            }
        }

        static bool IsStream(GunnerController rig, int i) => rig.muzzles != null && i < rig.muzzles.Length && rig.muzzles[i] != null && rig.muzzles[i].fireMode == GunnerController.FireStream;

        // mask: 集計対象の射出口ビットマスク (0 = 全射出口)。
        static int StreamCount(GunnerController rig, int mask)
        {
            int count = rig.muzzles != null ? Mathf.Min(rig.muzzles.Length, GunnerController.MaxEmitters) : 0;
            int n = 0;
            for (int i = 0; i < count; i++) if (IsStream(rig, i) && (mask == 0 || (mask & (1 << i)) != 0)) n++;
            return n;
        }

        static void AddReceiver(GunnerController rig, GunnerHitReceiver r)
        {
            GunnerEditorUtil.Edit(rig, so =>
            {
                var list = so.FindProperty("receivers");
                if (!GunnerEditorUtil.Contains(list, r)) GunnerEditorUtil.Append(list, r);
            });
        }

        // ---------------- GunnerHandController / GunnerPickupInput ----------------

        static void Hand(GunnerHandController hand, List<GunnerCheck> into)
        {
            if (hand.rig == null)
            {
                var rigs = GunnerEditorUtil.FindInScenes<GunnerController>();
                System.Action fix = null;
                if (rigs.Count == 1) fix = () => GunnerEditorUtil.Edit(hand, so => so.FindProperty("rig").objectReferenceValue = rigs[0]);
                into.Add(new GunnerCheck(E.Error, "check.hand.no_rig", hand, fix));
            }
            if (hand.input == null)
                into.Add(new GunnerCheck(E.Error, "check.hand.no_input", hand, () =>
                {
                    var input = GunnerEditorUtil.GetOrAddUdon<GunnerPickupInput>(hand.gameObject);
                    GunnerEditorUtil.Edit(input, so => so.FindProperty("controller").objectReferenceValue = hand);
                    GunnerEditorUtil.Edit(hand, so => so.FindProperty("input").objectReferenceValue = input);
                }));
            else if (hand.input.controller != hand)
                into.Add(new GunnerCheck(E.Error, "check.hand.input_unwired", hand,
                    () => GunnerEditorUtil.Edit(hand.input, so => so.FindProperty("controller").objectReferenceValue = hand)));

            var rig = hand.rig;
            if (rig != null)
            {
                int set = hand.emitter >= 0 ? 1 << hand.emitter : hand.useEmitters;
                int streams = StreamCount(rig, set);
                if (hand.collideMode == GunnerHandController.CollideAfterRelease && streams == 0)
                    into.Add(new GunnerCheck(E.Warning, "check.hand.window_single", hand,
                        () => GunnerEditorUtil.Edit(hand, so => so.FindProperty("collideMode").intValue = GunnerHandController.CollideAlways)));
                if (set == 0 && streams >= 2)
                    into.Add(new GunnerCheck(E.Warning, "check.hand.all_emitters", hand, null, streams.ToString()));
                var ball = hand.input != null ? hand.input.GetComponent<Collider>() : null;
                if (ball != null && GunnerEditorUtil.HitsLayer(rig, ball.gameObject.layer))
                {
                    int layer = ball.gameObject.layer;
                    into.Add(new GunnerCheck(E.Warning, "check.hand.mask_hits_ball", hand,
                        () => ExcludeLayer(rig, layer), LayerMask.LayerToName(layer)));
                }
            }
        }

        // 全射出口の shotParticle の Collision > Collides With から指定レイヤーを除外する。
        static void ExcludeLayer(GunnerController rig, int layer)
        {
            foreach (var muzzle in rig.muzzles ?? new GunnerEmitter[0])
            {
                var ps = muzzle != null ? muzzle.shotParticle : null;
                if (ps == null) continue;
                Undo.RecordObject(ps, "Gunner: hit layers");
                var collision = ps.collision;
                collision.collidesWith = collision.collidesWith.value & ~(1 << layer);
                EditorUtility.SetDirty(ps);
            }
        }

        static void PickupInput(GunnerPickupInput input, List<GunnerCheck> into)
        {
            if (input.controller == null)
            {
                var hand = input.GetComponent<GunnerHandController>();
                System.Action fix = null;
                if (hand != null) fix = () => GunnerEditorUtil.Edit(input, so => so.FindProperty("controller").objectReferenceValue = hand);
                into.Add(new GunnerCheck(E.Error, "check.input.no_controller", input, fix));
            }
            var pickup = input.GetComponent<VRC_Pickup>();
            if (pickup == null)
            {
                into.Add(new GunnerCheck(E.Error, "check.input.no_pickup", input));
                return;
            }
            if (input.pickup != null && input.pickup != pickup)
                into.Add(new GunnerCheck(E.Error, "check.input.pickup_elsewhere", input,
                    () => GunnerEditorUtil.Edit(input, so => so.FindProperty("pickup").objectReferenceValue = pickup)));
            if (pickup.AutoHold != VRC_Pickup.AutoHoldMode.Yes)
                into.Add(new GunnerCheck(E.Error, "check.input.autohold", pickup, () =>
                {
                    Undo.RecordObject(pickup, "Gunner: AutoHold");
                    pickup.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
                    EditorUtility.SetDirty(pickup);
                }));
            if (input.GetComponent<VRCObjectSync>() == null)
                into.Add(new GunnerCheck(E.Warning, "check.input.no_object_sync", input,
                    () => Undo.AddComponent<VRCObjectSync>(input.gameObject)));
        }
    }
}
