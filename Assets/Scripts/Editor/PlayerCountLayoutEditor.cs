using System.Collections.Generic;
using MagneticMultiGame.Game.Map;
using UnityEditor;
using UnityEngine;

namespace MagneticMultiGame.EditorTools
{
    /// <summary>
    /// PlayerCountLayout 인스펙터: 인원별 값 편집·지우기, 자동 채우기.
    /// 씬에서 옮기거나 키운 내용은 보고 있는 인원의 값으로 자동 저장한다 (같은 Undo 단계).
    /// </summary>
    [CustomEditor(typeof(PlayerCountLayout))]
    public class PlayerCountLayoutEditor : UnityEditor.Editor
    {
        [InitializeOnLoadMethod]
        private static void HookAutoCapture()
        {
            Undo.postprocessModifications -= CaptureModifiedLayouts;
            Undo.postprocessModifications += CaptureModifiedLayouts;
        }

        private static UndoPropertyModification[] CaptureModifiedLayouts(UndoPropertyModification[] modifications)
        {
            if (Application.isPlaying) return modifications;
            HashSet<PlayerCountLayout> changed = null;
            foreach (var m in modifications)
            {
                var component = m.currentValue != null ? m.currentValue.target as Component : null;
                if (component == null || !(component is Transform || component is IMapObjectProperties)) continue;
                // 여러 개를 묶은 부모를 옮긴 경우까지 포함
                foreach (var layout in component.GetComponentsInChildren<PlayerCountLayout>(true))
                    (changed ??= new HashSet<PlayerCountLayout>()).Add(layout);
            }
            if (changed == null) return modifications;

            foreach (var layout in changed)
            {
                Undo.RegisterCompleteObjectUndo(layout, "Player Count Layout");
                layout.CaptureView(layout.ViewCount);
                EditorUtility.SetDirty(layout);
            }
            return modifications;
        }

        /// <summary>ApplyView 가 바꾸는 것(Transform·속성 컴포넌트)까지 Undo 에 기록</summary>
        public static void RecordUndo(PlayerCountLayout layout, string name)
        {
            Undo.RecordObject(layout, name);
            Undo.RecordObject(layout.transform, name);
            foreach (var p in layout.GetComponentsInChildren<IMapObjectProperties>(true))
                if (p is Component c) Undo.RecordObject(c, name);
        }

        public override void OnInspectorGUI()
        {
            var layout = (PlayerCountLayout)target;
            int view = layout.ViewCount;
            MapObjectData data = layout.GetComponent<MapObject>().Capture();
            bool hasMover = data.floats.ContainsKey(PlayerCountResolver.MoveOffsetX);
            bool hasPlate = data.floats.ContainsKey(PlayerCountResolver.RequiredCount);

            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                EditorGUILayout.HelpBox(
                    $"지금 보는 인원: {Label(view)}. 씬에서 옮기거나 키우면 이 인원의 값으로 저장됩니다.\n" +
                    "값이 없는 인원은 바로 아래 인원의 값을, 그것도 없으면 기본 배치를 씁니다.", MessageType.Info);

                for (int n = 0; n <= PlayerCountResolver.MaxCount; n++) DrawCount(layout, n, view, hasMover, hasPlate);
                DrawFormula(layout, view);
            }
        }

        private static string Label(int playerCount) => playerCount == 0 ? "기본" : $"{playerCount}인";

        private void DrawCount(PlayerCountLayout layout, int n, int view, bool hasMover, bool hasPlate)
        {
            PlayerCountValues own = n == 0 ? layout.BaseValues : layout.Find(n);
            using (new EditorGUILayout.VerticalScope(n == view ? EditorStyles.helpBox : GUIStyle.none))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(Label(n), EditorStyles.boldLabel, GUILayout.Width(50));
                    if (own == null)
                    {
                        PlayerCountValues source = layout.GetEffective(n);
                        string from = ReferenceEquals(source, layout.BaseValues) ? "기본" : Label(source.playerCount);
                        EditorGUILayout.LabelField($"→ {from} 값 사용");
                        if (GUILayout.Button("값 추가", GUILayout.Width(70))) Change(layout, view, () => layout.GetOrCreate(n));
                        return;
                    }
                    GUILayout.FlexibleSpace();
                    if (n > 0 && GUILayout.Button("지우기", GUILayout.Width(70)))
                    {
                        Change(layout, view, () => layout.Remove(n));
                        return;
                    }
                }

                EditorGUI.BeginChangeCheck();
                bool visible = EditorGUILayout.Toggle("등장", own.visible);
                Vector2 position = EditorGUILayout.Vector2Field("위치", own.position);
                Vector2 scale = EditorGUILayout.Vector2Field("크기", own.scale);
                Vector2 offset = hasMover ? EditorGUILayout.Vector2Field("이동량", own.moveOffset) : own.moveOffset;
                int required = hasPlate ? Mathf.Max(1, EditorGUILayout.IntField("필요 수", own.requiredCount)) : own.requiredCount;
                if (EditorGUI.EndChangeCheck())
                {
                    Change(layout, view, () =>
                    {
                        own.visible = visible;
                        own.position = position;
                        own.scale = scale;
                        own.moveOffset = offset;
                        own.requiredCount = required;
                    });
                }
            }
        }

        private void DrawFormula(PlayerCountLayout layout, int view)
        {
            EditorGUILayout.Space(8);
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("formula"), new GUIContent("공식"), true);
            serializedObject.ApplyModifiedProperties();
            EditorGUILayout.HelpBox("값 = 기본 배치 + 증가량 × (인원 - 기준 인원). 문은 커진 만큼 이동량도 늘어납니다. 기존 1~8인 값은 등장 여부만 남기고 바뀝니다.", MessageType.None);
            if (GUILayout.Button("1~8인 자동 채우기", GUILayout.Height(26))) Change(layout, view, layout.AutoFill);
        }

        private static void Change(PlayerCountLayout layout, int view, System.Action action)
        {
            RecordUndo(layout, "Player Count Layout");
            action();
            layout.ApplyView(view);
            EditorUtility.SetDirty(layout);
            SceneView.RepaintAll();
        }
    }
}
