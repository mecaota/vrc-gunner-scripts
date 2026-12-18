using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Mecaota.Gunner.EditorTools
{
    /// <summary>
    /// エディター専用のローカライズテーブル管理クラス (日本語 / 英語)。
    /// 外部パッケージは <see cref="AddTable"/> で独自の strings.tsv (列: key, ja, en) を追加登録できる。
    /// 指定言語で未定義の場合は ja → キー文字列の順にフォールバックする。インスペクターのラベルと説明は [Tooltip] ではなく <see cref="Tr"/> で描画する。
    /// </summary>
    public static class GunnerL10n
    {
        public const string Japanese = "ja";
        public const string English = "en";
        const string PrefKey = "Mecaota.Gunner.Language"; // "", "ja", "en" のいずれか。空文字はエディター言語に追従
        const string GunnerTableGuid = "a8c460bbc0ac4ae09789c3dfcacb83cd"; // Editor/strings.tsv

        static readonly List<string> tablePaths = new List<string>();
        static Dictionary<string, string[]> table; // key -> { ja, en }

        /// <summary>現在の表示言語。保存済み設定を優先し、未設定時はエディター言語 (日本語なら ja、それ以外は en) を返す。</summary>
        public static string Language
        {
            get
            {
                string saved = EditorPrefs.GetString(PrefKey, "");
                if (saved == Japanese || saved == English) return saved;
                return EditorPrefs.GetString("Editor.kEditorLocale", "") == "Japanese" ? Japanese : English;
            }
            set => EditorPrefs.SetString(PrefKey, value == Japanese || value == English ? value : "");
        }

        /// <summary>EditorPrefs に保存された生の選択値 ("" = エディター言語に合わせる / "ja" / "en")。</summary>
        public static string SavedChoice => EditorPrefs.GetString(PrefKey, "");

        /// <summary>インスペクターおよびチェックウィンドウ下部に言語選択ポップアップを描画する。</summary>
        public static void DrawLanguagePopup()
        {
            string saved = SavedChoice;
            int index = saved == Japanese ? 1 : saved == English ? 2 : 0;
            string[] options = { Tr("gunner.language.auto"), "日本語", "English" };
            int next = EditorGUILayout.Popup(Tr("gunner.language"), index, options);
            if (next == index) return;
            Language = next == 1 ? Japanese : next == 2 ? English : "";
            InternalEditorUtility.RepaintAllViews();
        }

        /// <summary>外部パッケージの strings.tsv アセットパスを追加登録する。重複キーは後から登録したテーブルで上書きする。</summary>
        public static void AddTable(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath) || tablePaths.Contains(assetPath)) return;
            tablePaths.Add(assetPath);
            table = null;
        }

        /// <summary>現在の言語に対応する翻訳文字列を返す。</summary>
        public static string Tr(string key) => Tr(key, Language);

        public static string Tr(string key, string language)
        {
            if (TryGet(key, language, out string text)) return text;
            if (language != Japanese && TryGet(key, Japanese, out text)) return text;
            return key;
        }

        /// <summary>指定言語のキー有無を確認する (フォールバックなし。検証用)。</summary>
        public static bool Has(string key, string language) => TryGet(key, language, out _);

        /// <summary>ツールチップ (&lt;key&gt;.tip) 付きの GUIContent を返す。未定義の場合はツールチップを空文字にする。</summary>
        public static GUIContent Content(string key)
        {
            string tip = Tr(key + ".tip");
            return new GUIContent(Tr(key), tip == key + ".tip" ? "" : tip);
        }

        public static void Reload() => table = null;

        static bool TryGet(string key, string language, out string text)
        {
            EnsureLoaded();
            text = null;
            if (key == null || !table.TryGetValue(key, out string[] row)) return false;
            text = language == Japanese ? row[0] : row[1];
            return !string.IsNullOrEmpty(text);
        }

        static void EnsureLoaded()
        {
            if (table != null) return;
            table = new Dictionary<string, string[]>();
            Load(AssetDatabase.GUIDToAssetPath(GunnerTableGuid));
            foreach (string path in tablePaths) Load(path);
        }

        static void Load(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath)) return;
            string fullPath = Path.GetFullPath(assetPath); // "Packages/<id>/..." 形式の仮想パスを物理パスへ解決する
            if (!File.Exists(fullPath)) return;
            string[] lines = File.ReadAllLines(fullPath, Encoding.UTF8);
            for (int i = 1; i < lines.Length; i++) // 0 行目はヘッダ行のためスキップ
            {
                if (lines[i].Length == 0 || lines[i][0] == '#') continue;
                string[] cols = lines[i].Split('\t');
                if (cols[0].Length == 0) continue;
                table[cols[0]] = new[] { Cell(cols, 1), Cell(cols, 2) };
            }
        }

        static string Cell(string[] cols, int i) => i < cols.Length ? cols[i].Replace("\\n", "\n") : "";

        [MenuItem("Tools/Gunner/Debug/Print Localization Test")]
        static void PrintTest()
        {
            Reload();
            Debug.Log($"[Gunner] locale='{EditorPrefs.GetString("Editor.kEditorLocale", "")}' language={Language}\n" +
                      $"ja: {Tr("gunner.test.hello", Japanese)}\nen: {Tr("gunner.test.hello", English)}\n" +
                      $"en missing -> ja: {Tr("gunner.test.missing_en", English)}\nunknown -> key: {Tr("gunner.test.unknown")}");
        }
    }
}
