using System.Collections.Generic;
using UnityEngine;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>
    /// 인원마다 위치·크기·등장 여부가 다른 맵 오브젝트에 붙이는 제작용 컴포넌트 (MapEditor 씬 전용).
    /// 없으면 모든 인원에서 같은 배치를 쓴다. 게임에서는 호스트가 확정한 맵만 쓰므로 프리팹에 넣지 않는다.
    /// Transform 은 지금 보고 있는 인원의 배치이고, 기본 배치는 baseValues 에 따로 보관한다.
    /// 인원 번호 0 = 기본.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MapObject))]
    public class PlayerCountLayout : MonoBehaviour
    {
        [Tooltip("인원별 값이 없을 때 쓰는 기본 배치")]
        [SerializeField] private PlayerCountValues baseValues = new PlayerCountValues();
        [SerializeField] private List<PlayerCountValues> values = new List<PlayerCountValues>();
        [Header("자동 채우기")]
        [SerializeField] private PlayerCountFormula formula = new PlayerCountFormula();

        private const string MoverMode = "mover.mode";

        public PlayerCountValues BaseValues => baseValues;
        public IReadOnlyList<PlayerCountValues> Values => values;
        public PlayerCountFormula Formula => formula;

        /// <summary>지금 보고 있는 인원 (MapAuthoring 에서 고른 값, 0 = 기본)</summary>
        public int ViewCount
        {
            get
            {
                var authoring = GetComponentInParent<MapAuthoring>(true);
                return authoring != null ? authoring.previewPlayerCount : 0;
            }
        }

        /// <summary>컴포넌트를 붙일 때: 현재 배치를 기본으로</summary>
        private void Reset()
        {
            baseValues = ReadCurrent(0, true);
            values.Clear();
        }

        private void OnEnable() => RefreshVisibility();
        private void Update() => RefreshVisibility();
        private void OnDisable() => SetRenderersHidden(false);

        /// <summary>그 인원에 직접 정한 값 (없으면 null)</summary>
        public PlayerCountValues Find(int playerCount) => values.Find(v => v.playerCount == playerCount);

        /// <summary>그 인원에서 실제로 쓰이는 값 (없으면 바로 아래 인원 → 기본). 0 = 기본</summary>
        public PlayerCountValues GetEffective(int playerCount)
        {
            for (int n = playerCount; n > 0; n--)
            {
                PlayerCountValues v = Find(n);
                if (v != null) return v;
            }
            return baseValues;
        }

        /// <summary>그 인원의 값을 만든다 (이미 있으면 그대로). 처음 값은 지금 쓰이는 값</summary>
        public PlayerCountValues GetOrCreate(int playerCount)
        {
            if (playerCount <= 0) return baseValues;
            PlayerCountValues v = Find(playerCount);
            if (v != null) return v;
            v = GetEffective(playerCount).Clone();
            v.playerCount = playerCount;
            values.Add(v);
            values.Sort((a, b) => a.playerCount.CompareTo(b.playerCount));
            return v;
        }

        /// <summary>현재 Transform·속성을 그 인원의 값으로 기록. 쓰이던 값과 같으면 아무것도 하지 않음. 0 = 기본</summary>
        public void CaptureView(int playerCount)
        {
            PlayerCountValues before = GetEffective(playerCount);
            PlayerCountValues now = ReadCurrent(playerCount, before.visible);
            if (now.SameLayout(before)) return;

            PlayerCountValues target = GetOrCreate(playerCount);
            target.position = now.position;
            target.scale = now.scale;
            target.moveOffset = now.moveOffset;
            target.requiredCount = now.requiredCount;
        }

        /// <summary>그 인원의 값을 Transform·속성에 적용해 씬에 보여준다. 0 = 기본</summary>
        public void ApplyView(int playerCount)
        {
            PlayerCountValues v = GetEffective(playerCount);
            transform.position = new Vector3(v.position.x, v.position.y, transform.position.z);
            transform.localScale = new Vector3(v.scale.x, v.scale.y, transform.localScale.z);

            foreach (var p in GetComponentsInChildren<IMapObjectProperties>(true))
            {
                var data = new MapObjectData { position = v.position, scale = v.scale };
                p.WriteProperties(data);
                bool mover = data.floats.ContainsKey(PlayerCountResolver.MoveOffsetX);
                bool plate = data.floats.ContainsKey(PlayerCountResolver.RequiredCount);
                if (!mover && !plate) continue;
                if (mover)
                {
                    data.SetFloat(PlayerCountResolver.MoveOffsetX, v.moveOffset.x);
                    data.SetFloat(PlayerCountResolver.MoveOffsetY, v.moveOffset.y);
                }
                if (plate) data.SetFloat(PlayerCountResolver.RequiredCount, v.requiredCount);
                p.ReadProperties(data);
            }
            RefreshVisibility();
        }

        /// <summary>그 인원의 값을 지운다 (아래 인원 또는 기본 값을 쓰게 됨)</summary>
        public void Remove(int playerCount) => values.RemoveAll(v => v.playerCount == playerCount);

        /// <summary>공식으로 1~8인 값을 한 번에 채운다. 이미 정한 등장 여부는 유지</summary>
        public void AutoFill()
        {
            MapObjectData data = GetComponent<MapObject>().Capture();
            bool isGate = data.floats.ContainsKey(MoverMode) && data.GetInt(MoverMode, 0) == 0;
            var filled = new List<PlayerCountValues>();
            for (int n = PlayerCountResolver.MinCount; n <= PlayerCountResolver.MaxCount; n++)
            {
                PlayerCountValues v = formula.Evaluate(baseValues, n, isGate);
                v.visible = GetEffective(n).visible;
                filled.Add(v);
            }
            values = filled;
        }

        /// <summary>내보내기: MapObject.Capture 결과를 기본 배치로 되돌리고 인원별 키를 추가</summary>
        public void WriteTo(MapObjectData data)
        {
            data.position = baseValues.position;
            data.scale = baseValues.scale;
            if (data.floats.ContainsKey(PlayerCountResolver.MoveOffsetX))
            {
                data.SetFloat(PlayerCountResolver.MoveOffsetX, baseValues.moveOffset.x);
                data.SetFloat(PlayerCountResolver.MoveOffsetY, baseValues.moveOffset.y);
            }
            if (data.floats.ContainsKey(PlayerCountResolver.RequiredCount))
                data.SetFloat(PlayerCountResolver.RequiredCount, baseValues.requiredCount);

            if (!baseValues.visible) data.SetBool(PlayerCountResolver.Key(0, PlayerCountResolver.Visible), false);
            foreach (var v in values) PlayerCountResolver.Write(data, v.playerCount, v);
        }

        /// <summary>불러오기: 기본 배치와 인원별 키를 읽는다</summary>
        public void ReadFrom(MapObjectData data)
        {
            baseValues = PlayerCountResolver.Read(data, 0);
            values.Clear();
            for (int n = PlayerCountResolver.MinCount; n <= PlayerCountResolver.MaxCount; n++)
                if (PlayerCountResolver.HasCount(data, n)) values.Add(PlayerCountResolver.Read(data, n));
            RefreshVisibility();
        }

        private PlayerCountValues ReadCurrent(int playerCount, bool visible)
        {
            MapObjectData data = GetComponent<MapObject>().Capture();
            return new PlayerCountValues
            {
                playerCount = playerCount,
                visible = visible,
                position = data.position,
                scale = data.scale,
                moveOffset = new Vector2(
                    data.GetFloat(PlayerCountResolver.MoveOffsetX, 0f),
                    data.GetFloat(PlayerCountResolver.MoveOffsetY, 0f)),
                requiredCount = Mathf.Max(1, data.GetInt(PlayerCountResolver.RequiredCount, 1)),
            };
        }

        // ---- 나오지 않는 오브젝트 표시 (편집 중에만, 씬에 저장되지 않음) ----

        /// <summary>보고 있는 인원에서 나오지 않으면 그림을 끄고, 대신 기즈모로 반투명하게 그린다</summary>
        public void RefreshVisibility()
        {
            if (Application.isPlaying) return;
            SetRenderersHidden(!GetEffective(ViewCount).visible);
        }

        private void SetRenderersHidden(bool hidden)
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = hidden;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (Application.isPlaying || GetEffective(ViewCount).visible) return;
            foreach (var r in GetComponentsInChildren<SpriteRenderer>())
            {
                if (r.sprite == null) continue;
                Color c = r.color;
                Gizmos.matrix = r.transform.localToWorldMatrix;
                Gizmos.color = new Color(c.r, c.g, c.b, 0.25f);
                Gizmos.DrawCube(r.sprite.bounds.center, r.sprite.bounds.size);
                Gizmos.color = new Color(c.r, c.g, c.b, 0.6f);
                Gizmos.DrawWireCube(r.sprite.bounds.center, r.sprite.bounds.size);
            }
            Gizmos.matrix = Matrix4x4.identity;
        }
#endif
    }
}
