using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Mecaota.Gunner.EditorTools
{
    /// <summary>チェック結果の重要度。Error = 動作不能、Warning = 意図しない挙動や負荷増加のおそれ。</summary>
    public enum GunnerCheckLevel { Warning, Error }

    /// <summary>バリデーションチェック 1 件の結果。重要度、ローカライズテーブル (strings.tsv) のキー、対象オブジェクト、任意の自動修正処理を持つ。</summary>
    public sealed class GunnerCheck
    {
        public GunnerCheckLevel level;
        public string key;          // ローカライズテーブル (strings.tsv) のキー。文中の "{0}" は arg で置換する
        public string arg;
        public Object target;       // チェックウィンドウで行をクリックした際に選択する対象
        public Action fix;          // null の場合は自動修正ボタンを表示しない

        public GunnerCheck(GunnerCheckLevel level, string key, Object target, Action fix = null, string arg = null)
        {
            this.level = level; this.key = key; this.target = target; this.fix = fix; this.arg = arg;
        }

        public string Text
        {
            get
            {
                string text = GunnerL10n.Tr(key);
                return arg != null && text.Contains("{0}") ? text.Replace("{0}", arg) : text;
            }
        }
    }

    /// <summary>
    /// コンポーネントのバリデーションチェックを提供するインターフェース。
    /// 外部パッケージでは実装クラスの [InitializeOnLoad] 静的コンストラクタから <see cref="GunnerChecks.Register"/> を呼び出し、対象外コンポーネントは無視する。
    /// </summary>
    public interface IGunnerCheckProvider
    {
        void Collect(Component component, List<GunnerCheck> into);
    }

    public static class GunnerChecks
    {
        static readonly List<IGunnerCheckProvider> providers = new List<IGunnerCheckProvider>();
        static GUIContent errorIcon, warnIcon;

        public static void Register(IGunnerCheckProvider provider)
        {
            if (provider != null && !providers.Contains(provider)) providers.Add(provider);
        }

        public static List<GunnerCheck> Run(Component component)
        {
            var list = new List<GunnerCheck>();
            if (component == null) return list;
            foreach (var p in providers)
            {
                try { p.Collect(component, list); }
                catch (Exception e) { Debug.LogException(e); }
            }
            list.Sort((a, b) => b.level.CompareTo(a.level));
            return list;
        }

        /// <summary>チェック結果の行を描画する。自動修正を実行した場合は true を返す (呼び出し元は当フレームの描画を中断する)。</summary>
        public static bool DrawRows(List<GunnerCheck> checks, bool selectOnClick = false)
        {
            if (errorIcon == null)
            {
                errorIcon = EditorGUIUtility.IconContent("console.erroricon.sml");
                warnIcon = EditorGUIUtility.IconContent("console.warnicon.sml");
            }
            bool fixedOne = false;
            foreach (var c in checks)
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label(c.level == GunnerCheckLevel.Error ? errorIcon : warnIcon, GUILayout.Width(18), GUILayout.Height(18));
                    var style = new GUIStyle(EditorStyles.label) { wordWrap = true };
                    if (selectOnClick)
                    {
                        string name = c.target != null ? c.target.name + ": " : "";
                        if (GUILayout.Button(name + c.Text, style) && c.target != null)
                        {
                            Selection.activeObject = c.target;
                            EditorGUIUtility.PingObject(c.target);
                        }
                    }
                    else GUILayout.Label(c.Text, style);
                    if (c.fix != null && GUILayout.Button(GunnerL10n.Tr("button.fix"), GUILayout.Width(60)))
                    {
                        c.fix();
                        fixedOne = true;
                    }
                }
                if (fixedOne) break;
            }
            return fixedOne;
        }
    }
}
