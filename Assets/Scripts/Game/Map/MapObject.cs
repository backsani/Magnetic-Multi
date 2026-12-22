using System;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>
    /// 맵에 배치되는 오브젝트(자석·상자·버튼·문 등)의 루트 컴포넌트.
    ///
    /// 맵 제작: MapEditor 씬에서 프리팹을 배치하면 Capture() 가 위치·크기·자식 컴포넌트의 인스펙터 값(IMapObjectProperties)을 모은다.
    /// 게임: 호스트가 .map 의 오브젝트 레이어를 읽어 프리팹을 네트워크 생성하고 ObjectIndex/StageSerial 을 기록한다.
    ///       참가자는 같은 맵 바이너리를 받아 ObjectIndex 번째 데이터로 인스펙터 값을 복원한다 (값을 하나하나 동기화하지 않음).
    /// </summary>
    [DisallowMultipleComponent]
    public class MapObject : NetworkBehaviour
    {
        [SerializeField] private MapObjectType type;

        public readonly NetworkVariable<int> ObjectIndex = new NetworkVariable<int>(-1);
        public readonly NetworkVariable<int> StageSerial = new NetworkVariable<int>(0);

        public MapObjectType Type => type;
        public bool Applied { get; private set; }
        public MapObjectData Data { get; private set; }
        public event Action OnApplied;

        public override void OnNetworkSpawn()
        {
            if (IsServer) return; // 호스트는 생성 직전에 Apply 함
            MapContext.Changed += TryApply;
            TryApply();
        }

        public override void OnNetworkDespawn()
        {
            MapContext.Changed -= TryApply;
        }

        private void TryApply()
        {
            if (Applied || MapContext.Map == null || MapContext.Serial != StageSerial.Value) return;
            int i = ObjectIndex.Value;
            if (i < 0 || i >= MapContext.Map.objects.Count) return;
            Apply(MapContext.Map.objects[i]);
            MapContext.Changed -= TryApply;
        }

        /// <summary>맵 데이터로 위치·크기·인스펙터 값을 복원한다.</summary>
        public void Apply(MapObjectData data)
        {
            Data = data;
            transform.localScale = new Vector3(data.scale.x, data.scale.y, 1f);
            // 움직이는 오브젝트는 위치를 NetworkTransform 이 동기화하므로, 스폰 후에는 덮어쓰지 않는다
            if (!IsSpawned || GetComponent<NetworkTransform>() == null)
                transform.position = new Vector3(data.position.x, data.position.y, 0f);

            foreach (var p in GetComponentsInChildren<IMapObjectProperties>(true))
                p.ReadProperties(data);

            Applied = true;
            OnApplied?.Invoke();
        }

        /// <summary>맵 제작: 현재 배치 상태를 맵 데이터로</summary>
        public MapObjectData Capture()
        {
            var data = new MapObjectData
            {
                type = type,
                position = transform.position,
                scale = new Vector2(transform.localScale.x, transform.localScale.y),
            };
            foreach (var p in GetComponentsInChildren<IMapObjectProperties>(true))
                p.WriteProperties(data);
            return data;
        }
    }
}
