using System.Linq;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;

namespace Mecaota.Gunner.EditorTools
{
    /// <summary>GunnerEmitter のカスタムインスペクターおよびシーンハンドル (姿勢・射程・照準可動範囲)。</summary>
    [CustomEditor(typeof(GunnerEmitter)), CanEditMultipleObjects]
    public class GunnerEmitterEditor : GunnerInspectorBase
    {
        static readonly Color FanFill = new Color(1f, 0.6f, 0.1f, 0.12f);
        static readonly Color FanLine = new Color(1f, 0.6f, 0.1f, 0.8f);
        static readonly Color RangeLine = new Color(0.3f, 0.8f, 1f, 0.9f);

        public override void OnInspectorGUI()
        {
            EditorGUI.BeginChangeCheck();
            base.OnInspectorGUI();
            // GunnerController は起動時に GunnerEmitter の設定値を配列へコピーするため、Play モード中の編集時は再読み込みを実行する。
            if (EditorGUI.EndChangeCheck() && Application.isPlaying) Reload();
        }

        protected override void DrawBody()
        {
            var muzzle = (GunnerEmitter)target;
            var rig = RigOf(muzzle, out int index);
            if (targets.Length == 1 && rig != null)
                EditorGUILayout.LabelField(string.Format(T("GunnerEmitter.owner"), index, rig.name), EditorStyles.wordWrappedMiniLabel);

            ListField("turns", (e, i) => new GUIContent(i == 0 ? T("GunnerEmitter.turns.aim") : (i + 1).ToString()), int.MaxValue, "turnLimits", 60f);
            Field("shotParticle");
            Field("fireMode");

            Heading("GunnerEmitter.card.fire");
            Fields("fireSource", "fireClip", "fireMinInterval", "shotSpeed", "maxRange", "castRadius", "preFireClip", "postFireClip");

            Heading("GunnerEmitter.card.impact");
            Fields("impactSource", "impactClip", "impactMinInterval", "impactParticle", "impactBurst");

            Heading("GunnerEmitter.card.stream");
            Fields("streamRate", "streamHitInterval", "streamCollide");

            DrawFollow(muzzle);
        }

        void Fields(params string[] names)
        {
            foreach (var name in names) Field(name);
        }

        void Heading(string key)
        {
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField(T(key), EditorStyles.boldLabel);
        }

        void DrawFollow(GunnerEmitter muzzle)
        {
            if (Tip(muzzle) == null) return;
            var fold = serializedObject.FindProperty("boneStrength");
            fold.isExpanded = EditorGUILayout.Foldout(fold.isExpanded, T("GunnerEmitter.card.follow"), true);
            if (!fold.isExpanded) return;
            Fields("boneStrength", "boneSmooth", "boneMinSpeed", "boneMaxSpeed");
        }

        void Reload()
        {
            foreach (var rig in GunnerEditorUtil.FindInScenes<GunnerController>())
            {
                if (rig.muzzles == null || !targets.Any(t => System.Array.IndexOf(rig.muzzles, t) >= 0)) continue;
                var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(rig);
                if (backing != null) backing.SendCustomEvent(nameof(GunnerController._LoadMuzzles));
            }
        }

        /// <summary>指定した muzzle を muzzles に持つ GunnerController とそのインデックスを返す。見つからない場合は null。</summary>
        internal static GunnerController RigOf(GunnerEmitter muzzle, out int index)
        {
            foreach (var rig in GunnerEditorUtil.FindInScenes<GunnerController>())
            {
                index = rig.muzzles != null ? System.Array.IndexOf(rig.muzzles, muzzle) : -1;
                if (index >= 0) return rig;
            }
            index = -1;
            return null;
        }

        /// <summary>turns 配列の先頭要素 (射出基準 Transform) を返す。未設定時は null。</summary>
        internal static Transform Aim(GunnerEmitter muzzle) => muzzle != null && muzzle.turns != null && muzzle.turns.Length > 0 ? muzzle.turns[0] : null;

        /// <summary>turns 配列の 2 番目要素 (ボーン連動の先端ボーン) を返す。非連動時は null。</summary>
        internal static Transform Tip(GunnerEmitter muzzle) => muzzle != null && muzzle.turns != null && muzzle.turns.Length > 1 ? muzzle.turns[1] : null;

        internal static float AimLimit(GunnerEmitter muzzle) => muzzle.turnLimits != null && muzzle.turnLimits.Length > 0 ? muzzle.turnLimits[0] : 0f;

        void OnSceneGUI()
        {
            var muzzle = (GunnerEmitter)target;
            RigOf(muzzle, out int index);
            DrawHandles(muzzle, index);
            var em = Aim(muzzle);
            if (em == null || Event.current.type != EventType.Repaint) return;
            Handles.color = RangeLine;
            // 移動ギズモの Z 軸と重ならない長さで方向矢印を描画する。
            Handles.ArrowHandleCap(0, em.position, em.rotation, HandleUtility.GetHandleSize(em.position) * 2f, EventType.Repaint);
        }

        /// <summary>射出基準 Transform と射程・照準可動範囲のシーンハンドルを描画する。射出基準が自身の場合は Unity 標準ギズモと競合するため姿勢ハンドルを省略する。</summary>
        private static void DrawHandles(GunnerEmitter muzzle, int index)
        {
            var em = Aim(muzzle);
            if (em == null) return;
            Vector3 pos = em.position;
            Vector3 fwd = em.forward;
            Vector3 up = em.up;
            Vector3 right = em.right;
            float size = HandleUtility.GetHandleSize(pos);
            float range = Mathf.Max(0f, muzzle.maxRange);
            float angle = Mathf.Clamp(AimLimit(muzzle), 0f, 180f);
            float fan = Mathf.Min(range, size * 1.5f);

            // 初期向き (+Z) を基準に、水平・垂直方向の照準可動範囲を扇形で描画する。
            Handles.color = FanFill;
            Handles.DrawSolidArc(pos, up, Quaternion.AngleAxis(-angle, up) * fwd, angle * 2f, fan);
            Handles.DrawSolidArc(pos, right, Quaternion.AngleAxis(-angle, right) * fwd, angle * 2f, fan);
            Handles.color = FanLine;
            Handles.DrawWireArc(pos, up, Quaternion.AngleAxis(-angle, up) * fwd, angle * 2f, fan);
            Handles.DrawWireArc(pos, right, Quaternion.AngleAxis(-angle, right) * fwd, angle * 2f, fan);

            Handles.color = RangeLine;
            Handles.DrawDottedLine(pos, pos + fwd * range, 4f);
            Handles.Label(pos + up * size * 0.3f, (index >= 0 ? index + " " : "") + muzzle.name);

            if (Application.isPlaying) return;

            bool own = em == muzzle.transform;
            if (!own && Tools.current == Tool.Move)
            {
                EditorGUI.BeginChangeCheck();
                Vector3 p = Handles.PositionHandle(pos, Tools.pivotRotation == PivotRotation.Local ? em.rotation : Quaternion.identity);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(em, "Gunner: move emitter");
                    em.position = p;
                }
            }
            else if (!own && Tools.current == Tool.Rotate)
            {
                EditorGUI.BeginChangeCheck();
                Quaternion r = Handles.RotationHandle(em.rotation, pos);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(em, "Gunner: turn emitter");
                    em.rotation = r;
                }
            }

            Handles.color = RangeLine;
            EditorGUI.BeginChangeCheck();
            Vector3 tip = Handles.Slider(pos + fwd * range, fwd, size * 0.12f, Handles.SphereHandleCap, 0f);
            if (EditorGUI.EndChangeCheck())
            {
                float nextRange = Mathf.Max(0.1f, Vector3.Dot(tip - pos, fwd));
                GunnerEditorUtil.Edit(muzzle, so => so.FindProperty("maxRange").floatValue = nextRange);
            }

            Handles.color = FanLine;
            Vector3 edge = pos + Quaternion.AngleAxis(angle, up) * fwd * fan;
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.FreeMoveHandle(edge, size * 0.08f, Vector3.zero, Handles.DotHandleCap);
            if (EditorGUI.EndChangeCheck())
            {
                Vector3 flat = Vector3.ProjectOnPlane(moved - pos, up);
                if (flat.sqrMagnitude > 1e-8f)
                {
                    float nextAngle = Mathf.Round(Mathf.Clamp(Vector3.Angle(fwd, flat), 1f, 180f));
                    GunnerEditorUtil.Edit(muzzle, so => so.FindProperty("turnLimits").GetArrayElementAtIndex(0).floatValue = nextAngle);
                }
            }
        }
    }
}
