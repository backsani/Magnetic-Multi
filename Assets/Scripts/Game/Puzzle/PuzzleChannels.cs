using System.Collections.Generic;
using MagneticMultiGame.Game.Player;

namespace MagneticMultiGame.Game.Puzzle
{
    /// <summary>
    /// 퍼즐 신호 채널 (호스트 전용).
    /// 버튼·스위치가 채널 번호에 신호를 넣고, 문·발판·자석은 같은 번호의 신호를 듣는다.
    /// 한 채널에 신호원이 여럿이면 하나라도 켜져 있으면 켜짐 (OR). 채널 0 = 연결 안 함.
    /// </summary>
    public static class PuzzleChannels
    {
        private static readonly Dictionary<int, HashSet<int>> activeSources = new Dictionary<int, HashSet<int>>();

        public static void SetSource(int channel, int sourceId, bool active)
        {
            if (channel <= 0) return;
            if (!activeSources.TryGetValue(channel, out var set))
            {
                set = new HashSet<int>();
                activeSources[channel] = set;
            }
            if (active) set.Add(sourceId);
            else set.Remove(sourceId);
        }

        public static bool IsActive(int channel) =>
            channel > 0 && activeSources.TryGetValue(channel, out var set) && set.Count > 0;

        public static void Reset() => activeSources.Clear();
    }

    /// <summary>플레이어가 W 로 조작하는 오브젝트 (스위치, 목표 문)</summary>
    public interface IInteractable
    {
        /// <summary>이 플레이어가 지금 조작할 수 있는지 (양쪽 PC 에서 호출)</summary>
        bool CanInteract(PlayerController player);
        /// <summary>호스트에서 실제 동작</summary>
        void ServerInteract(PlayerController player);
    }
}
