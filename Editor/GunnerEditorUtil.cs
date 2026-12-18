using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.Udon;
using VRC.Udon.Common;
using VRC.Udon.Common.Interfaces;
using Object = UnityEngine.Object;

namespace Mecaota.Gunner.EditorTools
{
    /// <summary>インスペクターおよびバリデーションチェックで共有するエディターユーティリティ。</summary>
    public static class GunnerEditorUtil
    {
        /// <summary>
        /// UdonSharpBehaviour プロキシへの変更をバッキング UdonBehaviour へ反映し、Prefab オーバーライドとシーンの Dirty 状態を記録する。
        /// 編集モード中のバッキング側は古い既定値を保持している場合があるため、逆方向の同期は行わない。
        /// </summary>
        public static void CommitProxy(UdonSharpBehaviour proxy)
        {
            if (proxy == null) return;
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy);
            if (backing != null)
            {
                Undo.RecordObject(backing, "Gunner");
                // CopyProxyToUdon より先に配列を publicVariables へ直接書き込み、
                // 書き込み先がプログラム既定ヒープ (GetRealProgram キャッシュ) ではなくインスタンス側の複製配列になるようにする。
                SyncBackingArrays(proxy, backing);
                UdonSharpEditorUtility.CopyProxyToUdon(proxy, ProxySerializationPolicy.RootOnly);
                PrefabUtility.RecordPrefabInstancePropertyModifications(backing);
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(proxy);
            if (proxy.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(proxy.gameObject.scene);
        }

        // バッキング側の変数型と C# 型が一致し、publicVariables へ直接書き込める値配列型
        static readonly Type[] ValueArrayTypes =
        {
            typeof(int[]), typeof(float[]), typeof(bool[]), typeof(string[]),
            typeof(Vector2[]), typeof(Vector3[]), typeof(Vector4[]), typeof(Color[]),
        };

        /// <summary>
        /// プロキシの値配列フィールドをバッキング UdonBehaviour の publicVariables へ同期し、更新件数を返す。
        /// UdonSharp の CopyProxyToUdon (ArraySerializer.Write) は同長配列に対して既存配列へ要素を書き込むため、
        /// publicVariables に変数が未登録だとプログラム既定ヒープを書き換えてしまう。本処理を先に呼んで複製配列を登録し、確実にインスタンス側へ保存させる。
        /// </summary>
        public static int SyncBackingArrays(UdonSharpBehaviour proxy, UdonBehaviour backing)
        {
            if (proxy == null || backing == null || backing.publicVariables == null) return 0;
            var vars = backing.publicVariables;
            int written = 0;
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (var t = proxy.GetType(); t != null && t != typeof(UdonSharpBehaviour); t = t.BaseType)
            {
                foreach (var f in t.GetFields(Flags))
                {
                    if (Array.IndexOf(ValueArrayTypes, f.FieldType) < 0) continue;
                    // FieldAttributes.NotSerialized (0x80) が付いた [System.NonSerialized] フィールドは対象外
                    if (f.IsStatic || f.IsInitOnly || ((int)f.Attributes & 0x80) != 0) continue;
                    if (!f.IsPublic && f.GetCustomAttribute<SerializeField>() == null) continue;
                    var value = f.GetValue(proxy) as Array;
                    if (value == null) continue;   // null は後続の CopyProxyToUdon に任せる
                    if (vars.TryGetVariableValue(f.Name, out object now) && SameArray(now as Array, value)) continue;
                    var copy = (Array)value.Clone();
                    if (!vars.TrySetVariableValue(f.Name, copy))
                    {
                        var variable = (IUdonVariable)Activator.CreateInstance(typeof(UdonVariable<>).MakeGenericType(f.FieldType), f.Name, copy);
                        if (!vars.TryAddVariable(variable) && !(vars.RemoveVariable(f.Name) && vars.TryAddVariable(variable)))
                        {
                            Debug.LogWarning("[Gunner] could not write the array '" + f.Name + "' to the UdonBehaviour", backing);
                            continue;
                        }
                    }
                    written++;
                }
            }
            if (written > 0) EditorUtility.SetDirty(backing);
            return written;
        }

        static bool SameArray(Array a, Array b)
        {
            if (a == null || b == null || a.GetType() != b.GetType() || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!Equals(a.GetValue(i), b.GetValue(i))) return false;
            return true;
        }

        /// <summary>UdonSharpBehaviour を SerializedObject 経由で編集し、バッキング UdonBehaviour へ反映する。</summary>
        public static void Edit(UdonSharpBehaviour target, System.Action<SerializedObject> change)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            so.Update();
            change(so);
            so.ApplyModifiedProperties();
            CommitProxy(target);
        }

        public static T GetOrAddUdon<T>(GameObject go) where T : UdonSharpBehaviour
        {
            var found = go.GetComponent<T>();
            return found != null ? found : UdonSharpUndo.AddComponent<T>(go);
        }

        public static GameObject CreateChild(Transform parent, string name)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Gunner: " + name);
            if (parent != null)
            {
                go.transform.SetParent(parent, false);
                go.layer = parent.gameObject.layer;
            }
            return go;
        }

        // ---------------- SerializedProperty 配列操作 ----------------

        public static void Append(SerializedProperty array, Object value)
        {
            int i = array.arraySize;
            array.arraySize = i + 1;
            array.GetArrayElementAtIndex(i).objectReferenceValue = value;
        }

        public static bool Contains(SerializedProperty array, Object value)
        {
            for (int i = 0; i < array.arraySize; i++)
                if (array.GetArrayElementAtIndex(i).objectReferenceValue == value) return true;
            return false;
        }

        public static void RemoveNulls(SerializedObject so, string array)
        {
            var main = so.FindProperty(array);
            for (int i = main.arraySize - 1; i >= 0; i--)
                if (main.GetArrayElementAtIndex(i).objectReferenceValue == null) RemoveAt(main, i);
        }

        internal static void RemoveAt(SerializedProperty array, int index)
        {
            // ObjectReference 要素が非 null の場合、1 回目の DeleteArrayElementAtIndex は参照を null 化するのみのため、先に null を代入してから削除する。
            var e = array.GetArrayElementAtIndex(index);
            if (e.propertyType == SerializedPropertyType.ObjectReference) e.objectReferenceValue = null;
            array.DeleteArrayElementAtIndex(index);
        }

        // ---------------- ParticleSystem ----------------

        /// <summary>射出口配下にデフォルト弾用 ParticleSystem を生成する (World 空間・1 発 1 粒・トレイル付き)。</summary>
        public static ParticleSystem CreateShotParticles(Transform emitter)
        {
            var go = CreateChild(emitter, "Shot");
            var ps = Undo.AddComponent<ParticleSystem>(go);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.1f;
            main.startLifetime = 1f;      // 寿命は発射時に GunnerController が距離から設定する
            main.startSpeed = 25f;        // 速度は発射時に GunnerController が shotSpeed から設定する
            main.startSize = 0.1f;
            main.gravityModifier = 0f;
            main.maxParticles = 64;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });

            var shape = ps.shape;
            shape.enabled = false;        // +Z 方向へ直進

            var collision = ps.collision;
            collision.collidesWith = ~((1 << 2) | (1 << 13));   // 当たり判定レイヤー (Ignore Raycast と Pickup を除外)。ParticleSystem の Collision が無効でも Raycast / SphereCast で参照する

            var trails = ps.trails;
            trails.enabled = true;
            trails.lifetime = 0.3f;
            trails.minVertexDistance = 0.02f;
            trails.sizeAffectsWidth = false;
            trails.widthOverTrail = 0.08f;   // トレイル幅 (m)

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            var mat = DefaultParticleMaterial();
            if (renderer != null && mat != null)
            {
                renderer.sharedMaterial = mat;
                renderer.trailMaterial = mat;
            }
            return ps;
        }

        public static Material DefaultParticleMaterial()
        {
            return AssetDatabase.GetBuiltinExtraResource<Material>("Default-ParticleSystem.mat");
        }

        public static void MakeWorldSpace(ParticleSystem ps)
        {
            if (ps == null) return;
            Undo.RecordObject(ps, "Gunner: World space");
            var main = ps.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            EditorUtility.SetDirty(ps);
        }

        public static void StopAutoPlay(ParticleSystem ps)
        {
            if (ps == null) return;
            Undo.RecordObject(ps, "Gunner: no auto play");
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            EditorUtility.SetDirty(ps);
        }

        // ---------------- シーン検索 ----------------

        public static List<T> FindInScenes<T>() where T : Component
        {
            var list = new List<T>();
            foreach (var c in Resources.FindObjectsOfTypeAll<T>())
            {
                if (c == null || EditorUtility.IsPersistent(c)) continue;
                if (c.hideFlags != HideFlags.None) continue;
                if (!c.gameObject.scene.IsValid()) continue;
                list.Add(c);
            }
            return list;
        }

        /// <summary>いずれかの射出口の shotParticle.collision.collidesWith に指定レイヤーが含まれるかを返す。</summary>
        public static bool HitsLayer(GunnerController rig, int layer) =>
            (rig.muzzles ?? new GunnerEmitter[0]).Any(m => m != null && m.shotParticle != null && (m.shotParticle.collision.collidesWith.value & (1 << layer)) != 0);
    }
}
