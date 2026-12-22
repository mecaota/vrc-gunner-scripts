using System;
using System.Collections.Generic;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Mecaota.Gunner.EditorTools
{
    /// <summary>
    /// Gunner コンポーネント共通のインスペクター基底クラス。
    /// UdonSharp ヘッダ、バリデーションチェック結果、ローカライズテーブル (strings.tsv、キー形式 "&lt;Type&gt;.&lt;field&gt;") に基づく各フィールド、言語選択 UI の順で描画する。
    /// "&lt;key&gt;.opt" ("A|B|C" 形式) が定義された int フィールドはポップアップで表示する。
    /// </summary>
    public abstract class GunnerInspectorBase : Editor
    {
        readonly HashSet<string> missing = new HashSet<string>();
        protected readonly List<GunnerCheck> checks = new List<GunnerCheck>();
        string typeName;

        protected string TypeName => typeName ?? (typeName = target.GetType().Name);

        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(targets)) return;
            missing.Clear();
            string about = TypeName + ".about";
            if (GunnerL10n.Tr(about) != about) EditorGUILayout.LabelField(GunnerL10n.Tr(about), EditorStyles.wordWrappedMiniLabel);

            // 複数選択時は先頭だけでなく選択中の全コンポーネントをチェックする。
            checks.Clear();
            foreach (var t in targets) checks.AddRange(GunnerChecks.Run(t as Component));
            if (GunnerChecks.DrawRows(checks, targets.Length > 1)) GUIUtility.ExitGUI();

            serializedObject.Update();
            EditorGUI.BeginChangeCheck();
            DrawBody();
            if (EditorGUI.EndChangeCheck() || serializedObject.hasModifiedProperties)
            {
                serializedObject.ApplyModifiedProperties();
                foreach (var t in targets) GunnerEditorUtil.CommitProxy(t as UdonSharpBehaviour);
            }

            DrawMissingRow();
            EditorGUILayout.Space();
            GunnerL10n.DrawLanguagePopup();
        }

        /// <summary>既定の描画内容。表示対象のシリアライズ済みフィールドを宣言順に描画する。</summary>
        protected virtual void DrawBody()
        {
            var it = serializedObject.GetIterator();
            bool enter = true;
            while (it.NextVisible(enter))
            {
                enter = false;
                if (it.name == "m_Script") continue;
                Field(it.name);
            }
        }

        protected SerializedProperty Field(string name)
        {
            var p = serializedObject.FindProperty(name);
            if (p == null) return null;
            string key = KeyFor(name);
            var label = Label(key);
            string optKey = key + ".opt";
            if (p.propertyType == SerializedPropertyType.Integer && GunnerL10n.Tr(optKey) != optKey)
            {
                string[] options = GunnerL10n.Tr(optKey).Split('|');
                EditorGUI.showMixedValue = p.hasMultipleDifferentValues;
                EditorGUI.BeginChangeCheck();
                int v = EditorGUILayout.Popup(label, Mathf.Clamp(p.intValue, 0, options.Length - 1), options);
                if (EditorGUI.EndChangeCheck()) p.intValue = v;
                EditorGUI.showMixedValue = false;
            }
            else EditorGUILayout.PropertyField(p, label, true);
            return p;
        }

        // 継承階層を下位からたどり、ローカライズキーが存在する最も具体的な型名を採用する (外部パッケージの派生クラスが基底のラベルを継承できるようにするため)。
        string KeyFor(string field)
        {
            for (var t = target.GetType(); t != null && t != typeof(UdonSharpBehaviour); t = t.BaseType)
            {
                string key = t.Name + "." + field;
                if (GunnerL10n.Has(key, GunnerL10n.Japanese) || GunnerL10n.Has(key, GunnerL10n.English)) return key;
            }
            return TypeName + "." + field;
        }

        readonly Dictionary<string, ReorderableList> lists = new Dictionary<string, ReorderableList>();

        /// <summary>
        /// 並べ替え・追加・削除に対応した配列リストを描画する。
        /// side を指定すると同インデックスで連動する並列配列を行右端に描画し、要素追加時は前要素の複製を避けて null と sideNew で初期化する。
        /// </summary>
        protected void ListField(string main, Func<SerializedProperty, int, GUIContent> rowLabel = null, int max = int.MaxValue, string side = null, float sideNew = 0f)
        {
            if (targets.Length > 1)
            {
                EditorGUILayout.HelpBox(T("list.multi"), MessageType.Info);
                return;
            }
            if (!lists.TryGetValue(main, out var list))
            {
                const float SideWidth = 60f;
                SerializedProperty Side() => side != null ? serializedObject.FindProperty(side) : null;
                list = lists[main] = new ReorderableList(serializedObject, serializedObject.FindProperty(main), true, true, true, true)
                {
                    drawHeaderCallback = r =>
                    {
                        EditorGUI.LabelField(r, Label(KeyFor(main)));
                        if (side != null) EditorGUI.LabelField(new Rect(r.xMax - SideWidth, r.y, SideWidth, r.height), Label(KeyFor(side)));
                    },
                    drawElementCallback = (r, i, active, focused) =>
                    {
                        r.y += 2f;
                        r.height = EditorGUIUtility.singleLineHeight;
                        var s = Side();
                        if (s != null && i < s.arraySize)
                        {
                            EditorGUI.PropertyField(new Rect(r.xMax - SideWidth, r.y, SideWidth, r.height), s.GetArrayElementAtIndex(i), GUIContent.none);
                            r.width -= SideWidth + 4f;
                        }
                        var e = list.serializedProperty.GetArrayElementAtIndex(i);
                        EditorGUI.PropertyField(r, e, rowLabel != null ? rowLabel(e, i) : new GUIContent(i.ToString()));
                    },
                    onCanAddCallback = l => l.count < max,
                    onAddCallback = l =>
                    {
                        GunnerEditorUtil.Append(l.serializedProperty, null);
                        var s = Side();
                        if (s == null) return;
                        s.arraySize = l.count;
                        s.GetArrayElementAtIndex(l.count - 1).floatValue = sideNew;
                    },
                    // 配列から要素参照のみを削除し、参照先の GameObject 自体は削除しない。
                    onRemoveCallback = l =>
                    {
                        var s = Side();
                        if (s != null && l.index < s.arraySize) GunnerEditorUtil.RemoveAt(s, l.index);
                        GunnerEditorUtil.RemoveAt(l.serializedProperty, l.index);
                        l.index = Mathf.Min(l.index, l.count - 1);
                    },
                    onReorderCallbackWithDetails = (l, from, to) => Side()?.MoveArrayElement(from, to),
                };
            }
            list.DoLayoutList();
        }

        protected GUIContent Label(string key)
        {
            if (!GunnerL10n.Has(key, GunnerL10n.Language)) missing.Add(key);
            return GunnerL10n.Content(key);
        }

        protected string T(string key)
        {
            if (!GunnerL10n.Has(key, GunnerL10n.Language)) missing.Add(key);
            return GunnerL10n.Tr(key);
        }

        protected bool Foldout(string key, bool openByDefault = true)
        {
            string state = "Mecaota.Gunner.Fold." + key;
            bool open = SessionState.GetBool(state, openByDefault);
            bool next = EditorGUILayout.Foldout(open, T(key), true, EditorStyles.foldoutHeader);
            if (next != open) SessionState.SetBool(state, next);
            return next;
        }

        void DrawMissingRow()
        {
            if (missing.Count == 0) return;
            var row = new GunnerCheck(GunnerCheckLevel.Warning, "check.l10n.missing", target, null, string.Join(", ", missing));
            GunnerChecks.DrawRows(new List<GunnerCheck> { row });
        }
    }

    [CustomEditor(typeof(GunnerHandController)), CanEditMultipleObjects]
    public class GunnerHandControllerEditor : GunnerInspectorBase { }

    [CustomEditor(typeof(GunnerPickupInput)), CanEditMultipleObjects]
    public class GunnerPickupInputEditor : GunnerInspectorBase { }

    [CustomEditor(typeof(GunnerMoveHold)), CanEditMultipleObjects]
    public class GunnerMoveHoldEditor : GunnerInspectorBase { }

    // 外部パッケージの GunnerHitReceiver 派生クラスにも、独自 CustomEditor が無ければ共通レイアウトを適用する。
    [CustomEditor(typeof(GunnerHitReceiver), true), CanEditMultipleObjects]
    public class GunnerHitReceiverEditor : GunnerInspectorBase { }
}
