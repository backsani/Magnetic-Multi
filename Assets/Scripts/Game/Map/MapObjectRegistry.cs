using System;
using System.Collections.Generic;
using UnityEngine;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>
    /// 맵 오브젝트 종류 → 프리팹. 맵 제작(불러오기)과 게임(호스트 생성) 모두 이 목록을 쓴다.
    /// 새 오브젝트 종류를 추가하면: MapObjectType 에 값 추가 → 프리팹에 MapObject(type) 부착 → 이 목록에 등록.
    /// </summary>
    [CreateAssetMenu(fileName = "MapObjectRegistry", menuName = "Magnetic Multi-Game/Map Object Registry")]
    public class MapObjectRegistry : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public MapObjectType type;
            public GameObject prefab;
        }

        public List<Entry> entries = new List<Entry>();

        public GameObject GetPrefab(MapObjectType type)
        {
            foreach (var e in entries) if (e.type == type) return e.prefab;
            return null;
        }

        public void Set(MapObjectType type, GameObject prefab)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].type != type) continue;
                entries[i] = new Entry { type = type, prefab = prefab };
                return;
            }
            entries.Add(new Entry { type = type, prefab = prefab });
        }
    }
}
