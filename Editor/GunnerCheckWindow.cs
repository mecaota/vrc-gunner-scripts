using System.Collections.Generic;
using UdonSharp;
using UnityEditor;
using UnityEngine;

namespace Mecaota.Gunner.EditorTools
{
    /// <summary>
    /// シーン内の全 UdonSharpBehaviour に対するチェック結果を一覧表示するエディターウィンドウ。
    /// 行クリックで対象オブジェクトを選択し、外部パッケージも <see cref="IGunnerCheckProvider"/> の登録で結果を追加できる。
    /// </summary>
    public class GunnerCheckWindow : EditorWindow
    {
        Vector2 scroll;
        List<GunnerCheck> rows;

        [MenuItem("Tools/Gunner/Check Window", false, 0)]
        public static void Open()
        {
            var w = GetWindow<GunnerCheckWindow>();
            w.titleContent = new GUIContent("Gunner Check");
            w.Refresh();
            w.Show();
        }

        void OnEnable() => Refresh();

        void OnHierarchyChange()
        {
            Refresh();
            Repaint();
        }

        void Refresh()
        {
            rows = new List<GunnerCheck>();
            foreach (var b in GunnerEditorUtil.FindInScenes<UdonSharpBehaviour>()) rows.AddRange(GunnerChecks.Run(b));
            rows.Sort((a, b) => b.level.CompareTo(a.level));
        }

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                if (GUILayout.Button(GunnerL10n.Tr("button.recheck"), EditorStyles.toolbarButton, GUILayout.Width(80))) Refresh();
                GUILayout.FlexibleSpace();
            }
            if (rows == null) Refresh();
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (rows.Count == 0) EditorGUILayout.HelpBox(GunnerL10n.Tr("check.all_ok"), MessageType.Info);
            else if (GunnerChecks.DrawRows(rows, true))
            {
                Refresh();
                GUIUtility.ExitGUI();
            }
            EditorGUILayout.EndScrollView();
            GunnerL10n.DrawLanguagePopup();
        }
    }
}
