using System;
using System.Collections.Generic;
using System.IO;
using MagneticMultiGame.Game.Map;
using UnityEditor;
using UnityEngine;

namespace MagneticMultiGame.EditorTools
{
    /// <summary>MapAuthoring 인스펙터에 내보내기/불러오기 버튼 추가</summary>
    [CustomEditor(typeof(MapAuthoring))]
    public class MapAuthoringEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();
            var authoring = (MapAuthoring)target;

            DrawPlayerCountSelector(authoring);

            EditorGUILayout.Space(10);
            EditorGUILayout.HelpBox(
                "Tile Palette 창(Window > 2D > Tile Palette)에서 팔레트를 만들고 Assets/Map/Tiles 의 타일을 끌어다 놓은 뒤 그립니다.\n" +
                "- Ground: 바닥 / 벽\n- Decoration: 장식\n- Spawn: 플레이어 시작 위치\n" +
                $"저장 위치: StreamingAssets/Maps/{authoring.FileNameWithExtension}", MessageType.Info);

            if (GUILayout.Button("바이너리(.map)로 내보내기", GUILayout.Height(32))) Export(authoring);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("StreamingAssets 의 .map 불러오기")) ImportWithDialog(authoring);
            if (GUILayout.Button("Maps 폴더 열기")) EditorUtility.RevealInFinder(MapLibrary.MapsFolder);
            EditorGUILayout.EndHorizontal();
        }

        private static readonly string[] PlayerCountLabels = { "기본", "1", "2", "3", "4", "5", "6", "7", "8" };

        private static void DrawPlayerCountSelector(MapAuthoring authoring)
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("인원별 배치 (보고 편집할 인원)", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                int selected = GUILayout.Toolbar(authoring.previewPlayerCount, PlayerCountLabels);
                if (selected != authoring.previewPlayerCount) SelectPlayerCount(authoring, selected);
            }
            EditorGUILayout.HelpBox(
                "PlayerCountLayout 이 붙은 오브젝트를 옮기거나 키우면 고른 인원의 값으로 자동 저장됩니다. 없는 오브젝트는 모든 인원에 적용됩니다.\n" +
                "Play 하면 고른 인원의 배치로 시작합니다 (기본: 나 + TestPlayer 칸 수).", MessageType.None);
        }

        /// <summary>보고 편집할 인원을 바꾼다 (Undo 한 번으로 되돌릴 수 있음)</summary>
        public static void SelectPlayerCount(MapAuthoring authoring, int playerCount)
        {
            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName("Select Player Count");
            Undo.RecordObject(authoring, "Select Player Count");
            foreach (var layout in authoring.GetLayouts()) PlayerCountLayoutEditor.RecordUndo(layout, "Select Player Count");
            authoring.SetPreviewPlayerCount(playerCount);
            Undo.FlushUndoRecordObjects();
            SceneView.RepaintAll();
        }

        /// <summary>목표 문이 하나도 나오지 않는 인원 (1~8)</summary>
        public static List<int> FindCountsWithoutGoal(MapData map)
        {
            var missing = new List<int>();
            for (int n = PlayerCountResolver.MinCount; n <= PlayerCountResolver.MaxCount; n++)
                if (!PlayerCountResolver.Resolve(map, n).objects.Exists(o => o.type == MapObjectType.GoalDoor)) missing.Add(n);
            return missing;
        }

        public static void Export(MapAuthoring authoring)
        {
            try
            {
                MapData map = authoring.ToMapData();
                if (map.spawns.Count == 0 &&
                    !EditorUtility.DisplayDialog("맵 내보내기", "스폰 지점이 없습니다. 바닥 칸 중 하나에서 시작하게 됩니다. 계속할까요?", "내보내기", "취소"))
                    return;

                List<int> noGoal = FindCountsWithoutGoal(map);
                if (noGoal.Count > 0 &&
                    !EditorUtility.DisplayDialog("맵 내보내기", $"목표 문이 나오지 않아 클리어할 수 없는 인원이 있습니다: {string.Join(", ", noGoal)}인\n계속할까요?", "내보내기", "취소"))
                    return;

                string file = authoring.FileNameWithExtension;
                MapLibrary.Save(file, map);
                AssetDatabase.Refresh();
                Debug.Log($"[맵] '{map.name}' 을 내보냈습니다: StreamingAssets/Maps/{file} ({map.width}x{map.height}, 스폰 {map.spawns.Count}곳)");
                EditorUtility.DisplayDialog("맵 내보내기", $"저장했습니다.\nStreamingAssets/Maps/{file}\n크기 {map.width}x{map.height}, 스폰 {map.spawns.Count}곳", "확인");
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("맵 내보내기 실패", e.Message, "확인");
            }
        }

        private static void ImportWithDialog(MapAuthoring authoring)
        {
            string path = EditorUtility.OpenFilePanel("맵 불러오기", MapLibrary.MapsFolder, "map");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                MapData map = MapSerializer.Read(File.ReadAllBytes(path));
                Undo.RegisterFullObjectHierarchyUndo(authoring.gameObject, "Import Map");
                authoring.FromMapData(map);
                authoring.fileName = Path.GetFileNameWithoutExtension(path);
                EditorUtility.SetDirty(authoring);
                Debug.Log($"[맵] '{map.name}' 을 불러왔습니다 ({map.width}x{map.height}).");
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("맵 불러오기 실패", e.Message, "확인");
            }
        }
    }
}
