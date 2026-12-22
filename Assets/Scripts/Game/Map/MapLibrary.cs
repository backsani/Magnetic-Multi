using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>맵 파일 목록 항목</summary>
    public struct MapFileInfo
    {
        public string fileName;     // 예: "Default.map"
        public string displayName;  // 맵 안에 저장된 이름 (없으면 파일 이름)
    }

    /// <summary>
    /// StreamingAssets/Maps 폴더의 .map 파일 관리.
    /// 빌드 후에도 실행 파일 옆 *_Data/StreamingAssets/Maps 에 파일을 넣으면 맵을 추가할 수 있다.
    /// 맵 파일은 호스트만 읽고, 참가자에게는 네트워크로 전송한다 (InGameManager).
    /// </summary>
    public static class MapLibrary
    {
        public static string MapsFolder => Path.Combine(Application.streamingAssetsPath, "Maps");

        public static List<MapFileInfo> ListMaps()
        {
            var list = new List<MapFileInfo>();
            if (!Directory.Exists(MapsFolder)) return list;

            foreach (string path in Directory.GetFiles(MapsFolder, "*" + MapSerializer.FileExtension))
            {
                string file = Path.GetFileName(path);
                string name = null;
                try { name = MapSerializer.TryReadName(File.ReadAllBytes(path)); }
                catch (Exception) { /* 읽을 수 없는 파일은 이름만 표시 */ }
                list.Add(new MapFileInfo { fileName = file, displayName = string.IsNullOrEmpty(name) ? Path.GetFileNameWithoutExtension(file) : name });
            }
            // 스테이지 진행 순서와 같게 파일 이름 순
            list.Sort((a, b) => string.Compare(a.fileName, b.fileName, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        /// <summary>스테이지 진행 순서 = 파일 이름 순 (예: Stage01.map, Stage02.map ...)</summary>
        public static List<string> ListStageFiles()
        {
            var files = new List<string>();
            if (!Directory.Exists(MapsFolder)) return files;
            foreach (string path in Directory.GetFiles(MapsFolder, "*" + MapSerializer.FileExtension))
                files.Add(Path.GetFileName(path));
            files.Sort(StringComparer.OrdinalIgnoreCase);
            return files;
        }

        /// <summary>현재 스테이지 다음 파일. 마지막이면 null</summary>
        public static string GetNextStage(string current)
        {
            var files = ListStageFiles();
            int i = files.FindIndex(f => string.Equals(f, current, StringComparison.OrdinalIgnoreCase));
            return i >= 0 && i + 1 < files.Count ? files[i + 1] : null;
        }

        public static bool Exists(string fileName) => TryGetPath(fileName, out string path) && File.Exists(path);

        /// <summary>맵 파일 바이트. 없거나 읽을 수 없으면 null</summary>
        public static byte[] LoadBytes(string fileName)
        {
            if (!TryGetPath(fileName, out string path) || !File.Exists(path)) return null;
            try { return File.ReadAllBytes(path); }
            catch (Exception e)
            {
                Debug.LogError($"[맵] '{fileName}' 을 읽지 못했습니다: {e.Message}");
                return null;
            }
        }

        public static void Save(string fileName, MapData map)
        {
            if (!TryGetPath(fileName, out string path)) throw new ArgumentException("잘못된 맵 파일 이름입니다: " + fileName);
            Directory.CreateDirectory(MapsFolder);
            File.WriteAllBytes(path, MapSerializer.Write(map));
        }

        /// <summary>파일 이름만 허용 (로비 데이터로 받은 값이 다른 폴더를 가리키지 못하게)</summary>
        private static bool TryGetPath(string fileName, out string path)
        {
            path = null;
            if (string.IsNullOrWhiteSpace(fileName)) return false;
            if (fileName != Path.GetFileName(fileName) || fileName.Contains("..")) return false;
            if (!fileName.EndsWith(MapSerializer.FileExtension, StringComparison.OrdinalIgnoreCase)) return false;
            path = Path.Combine(MapsFolder, fileName);
            return true;
        }
    }
}
