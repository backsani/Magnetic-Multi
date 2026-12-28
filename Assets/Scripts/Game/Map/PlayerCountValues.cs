using System;
using UnityEngine;

namespace MagneticMultiGame.Game.Map
{
    /// <summary>
    /// 한 인원(1~8)에서 쓰는 배치 값. PlayerCountLayout 이 인원마다 하나씩 가진다.
    /// 값이 없는 인원은 바로 아래 인원의 값을, 그것도 없으면 기본 배치를 쓴다.
    /// </summary>
    [Serializable]
    public class PlayerCountValues
    {
        [Range(PlayerCountResolver.MinCount, PlayerCountResolver.MaxCount)] public int playerCount = PlayerCountResolver.MinCount;
        [Tooltip("이 인원에서 오브젝트가 나오는지")]
        public bool visible = true;
        public Vector2 position;
        public Vector2 scale = Vector2.one;
        [Tooltip("문·발판의 이동량 (ChannelMover 가 있을 때만 사용)")]
        public Vector2 moveOffset;
        [Tooltip("압력판의 필요 수 (PressurePlate 가 있을 때만 사용)")]
        [Min(1)] public int requiredCount = 1;

        public PlayerCountValues Clone() => (PlayerCountValues)MemberwiseClone();

        /// <summary>인원 번호를 뺀 배치 값이 같은지</summary>
        public bool SameLayout(PlayerCountValues other) =>
            visible == other.visible && position == other.position && scale == other.scale &&
            moveOffset == other.moveOffset && requiredCount == other.requiredCount;
    }

    /// <summary>자동 채우기에서 크기를 바꿀 때 고정할 쪽</summary>
    public enum PlayerCountAnchor : byte
    {
        Bottom = 0,
        Center = 1,
        Top = 2,
    }

    /// <summary>자동 채우기 공식: 값 = 기본 배치 + 증가량 × (인원 - 기준 인원)</summary>
    [Serializable]
    public class PlayerCountFormula
    {
        [Tooltip("기본 배치를 그대로 쓰는 인원")]
        [Range(PlayerCountResolver.MinCount, PlayerCountResolver.MaxCount)] public int baseCount = 2;
        [Tooltip("1명마다 더할 크기 (플레이어 키 0.9)")]
        public Vector2 sizeStep = new Vector2(0f, 0.9f);
        [Tooltip("1명마다 더할 위치 (턱 위의 문·열쇠처럼 크기는 그대로 두고 올릴 때)")]
        public Vector2 positionStep;
        public PlayerCountAnchor anchor = PlayerCountAnchor.Bottom;

        private const float MinSize = 0.1f;

        /// <summary>
        /// 그 인원의 배치를 계산한다. 크기는 0.1 보다 작아지지 않는다.
        /// extendMoveOffset: 문처럼 자기 크기만큼 비켜야 하는 오브젝트는 커진 만큼 더 움직이게 함
        /// </summary>
        public PlayerCountValues Evaluate(PlayerCountValues source, int playerCount, bool extendMoveOffset)
        {
            int steps = playerCount - baseCount;
            PlayerCountValues v = source.Clone();
            v.playerCount = playerCount;
            v.scale = new Vector2(
                Mathf.Max(MinSize, source.scale.x + sizeStep.x * steps),
                Mathf.Max(MinSize, source.scale.y + sizeStep.y * steps));
            Vector2 grown = v.scale - source.scale;

            v.position = source.position + positionStep * steps;
            if (anchor == PlayerCountAnchor.Bottom) v.position.y += grown.y * 0.5f;
            else if (anchor == PlayerCountAnchor.Top) v.position.y -= grown.y * 0.5f;

            if (extendMoveOffset)
            {
                if (source.moveOffset.x != 0f) v.moveOffset.x += Mathf.Sign(source.moveOffset.x) * grown.x;
                if (source.moveOffset.y != 0f) v.moveOffset.y += Mathf.Sign(source.moveOffset.y) * grown.y;
            }
            return v;
        }
    }
}
