using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Mecaota.Gunner.EditorTools
{
    /// <summary>
    /// GunnerController.fireAnimator に発射前アニメーション用レイヤーとパラメーターを同期する。
    /// LayerPrefix ("Gunner_") や ParamPrefix ("GunnerPre") で始まる要素は毎回削除して再生成するため、手動編集は次回同期時に上書きされる。
    /// </summary>
    public static class GunnerAnimatorSync
    {
        public const string LayerPrefix = "Gunner_";
        public const string ParamPrefix = "GunnerPre";

        /// <summary>fireAnimator の AnimatorController。未設定または AnimatorOverrideController の場合は null。</summary>
        public static AnimatorController ControllerOf(GunnerController rig) =>
            rig.fireAnimator != null ? rig.fireAnimator.runtimeAnimatorController as AnimatorController : null;

        // 同一部位を動かす射出口でレイヤーを分けると上位レイヤーの Rest ステートが下位レイヤーの動きを打ち消すため、preFireClip ごとに 1 レイヤーへまとめる。
        public static List<int[]> Groups(GunnerEmitter[] muzzles) =>
            Enumerable.Range(0, muzzles.Length).Where(i => muzzles[i] != null && muzzles[i].preFireClip != null)
                .GroupBy(i => muzzles[i].preFireClip).Select(g => g.ToArray()).ToList();

        public static void Sync(GunnerController rig)
        {
            var controller = ControllerOf(rig);
            if (controller == null)
            {
                Debug.LogError(GunnerL10n.Tr("GunnerController.syncAnimator.noController"), rig);
                return;
            }
            string label = GunnerL10n.Tr("GunnerController.syncAnimator");
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(label);
            int undoGroup = Undo.GetCurrentGroup();

            var layers = controller.layers;
            int at = System.Array.FindIndex(layers, l => l.name.StartsWith(LayerPrefix));
            for (int i = layers.Length - 1; i >= 0; i--)
            {
                if (!layers[i].name.StartsWith(LayerPrefix)) continue;
                var mask = layers[i].avatarMask;
                controller.RemoveLayer(i);
                if (mask != null && AssetDatabase.GetAssetPath(mask) == AssetDatabase.GetAssetPath(controller))
                    Undo.DestroyObjectImmediate(mask);
            }
            foreach (var p in controller.parameters)
                if (p.name.StartsWith(ParamPrefix)) controller.RemoveParameter(p);

            var muzzles = rig.muzzles ?? new GunnerEmitter[0];
            var groups = Groups(muzzles);
            foreach (int i in groups.SelectMany(g => g)) controller.AddParameter(ParamPrefix + i, AnimatorControllerParameterType.Bool);
            foreach (var group in groups) AddLayer(controller, muzzles, group, label);

            // 再同期時に既存の先頭レイヤー位置を維持し、手動追加レイヤーとの上下順を変えない。
            if (at >= 0)
            {
                var all = controller.layers.ToList();
                var added = all.GetRange(all.Count - groups.Count, groups.Count);
                all.RemoveRange(all.Count - groups.Count, groups.Count);
                all.InsertRange(at, added);
                Undo.RecordObject(controller, label);
                controller.layers = all.ToArray();
            }

            Undo.CollapseUndoOperations(undoGroup);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
        }

        static void AddLayer(AnimatorController controller, GunnerEmitter[] muzzles, int[] emitters, string label)
        {
            var pre = muzzles[emitters[0]].preFireClip;
            string name = controller.MakeUniqueLayerName(LayerPrefix + pre.name);
            var machine = new AnimatorStateMachine { name = name, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(machine, controller);
            Undo.RegisterCreatedObjectUndo(machine, label);
            // Rest ステートの Write Defaults による他レイヤーへの上書きを防ぐため、対象クリップが操作するパスのみに AvatarMask を限定する。
            var mask = MaskOf(name, emitters.Select(i => muzzles[i].postFireClip).Prepend(pre).ToArray());
            AssetDatabase.AddObjectToAsset(mask, controller);
            Undo.RegisterCreatedObjectUndo(mask, label);
            controller.AddLayer(new AnimatorControllerLayer { name = name, stateMachine = machine, avatarMask = mask, defaultWeight = 1f });

            var rest = machine.AddState("Rest");
            // 同一レイヤー内で射出口ごとに異なる postFireClip を再生できるよう、postFireClip ごとに preFireClip ステートを分ける。
            // UnityEngine.Object の未割り当て/破棄参照 (fake null) と C# null を同一グループとして扱う。
            foreach (var byPost in emitters.GroupBy(i => muzzles[i].postFireClip != null ? muzzles[i].postFireClip : null))
            {
                var preState = machine.AddState(pre.name);
                preState.motion = pre;
                var after = rest;
                if (byPost.Key != null)
                {
                    after = machine.AddState(byPost.Key.name);
                    after.motion = byPost.Key;
                    // 遷移時間 0 秒: Rest への遷移中に Any State からの遷移が阻害され、次の preFireClip 開始が遅れて _AnimFire 前に待機タイムアウトするのを防ぐ。
                    Timing(after.AddTransition(rest), true, 0f);
                }
                // Any State から遷移させ、postFireClip 再生中でも即座に preFireClip へ移れるようにする (GunnerController の待機時間内に _AnimFire を確実に発火させるため)。
                foreach (int i in byPost)
                {
                    var enter = Timing(machine.AddAnyStateTransition(preState), false, 0.05f);
                    enter.canTransitionToSelf = false;
                    enter.AddCondition(AnimatorConditionMode.If, 0f, ParamPrefix + i);
                }
                // 遷移条件を付けない: exitTime 1.0 判定と _AnimFire によるフラグ解除が同一フレームで重なった場合、次ループ (exitTime 2.0) まで抜けられなくなるのを防ぐ。
                Timing(preState.AddTransition(after), true, 0.05f);
            }
        }

        // Transform パスが 0 件の AvatarMask は全パスを有効化してしまうため、カーブが無いクリップではダミーパスを 1 つ入れて全パスを遮断する。
        static AvatarMask MaskOf(string name, params AnimationClip[] clips)
        {
            var paths = clips.Where(c => c != null)
                .SelectMany(c => AnimationUtility.GetCurveBindings(c).Concat(AnimationUtility.GetObjectReferenceCurveBindings(c)))
                .Select(b => b.path).Distinct().DefaultIfEmpty(LayerPrefix + "none").ToArray();
            var mask = new AvatarMask { name = name, hideFlags = HideFlags.HideInHierarchy, transformCount = paths.Length };
            for (int i = 0; i < paths.Length; i++)
            {
                mask.SetTransformPath(i, paths[i]);
                mask.SetTransformActive(i, true);
            }
            return mask;
        }

        static AnimatorStateTransition Timing(AnimatorStateTransition t, bool atEnd, float duration)
        {
            t.hasExitTime = atEnd;
            t.exitTime = 1f;
            t.hasFixedDuration = true;
            t.duration = duration;
            return t;
        }
    }
}
