using System.Collections.Generic;
using Magnetic.SteamLobby;
using MagneticMultiGame.Game.Map;
using UnityEngine;
using UnityEngine.UI;

namespace MagneticMultiGame.Game.Lobby
{
    /// <summary>
    /// 로비 화면의 맵 선택.
    /// - 호스트: StreamingAssets/Maps 의 .map 목록에서 고르면 로비 데이터에 기록 (참가자에게 표시)
    /// - 참가자: 호스트가 고른 맵 이름만 표시
    /// 맵을 고르지 않았거나 파일이 없으면 게임을 시작할 수 없게 ServerManager 시작 조건에 등록한다.
    /// </summary>
    public class MapSelector : MonoBehaviour
    {
        [SerializeField] private GameObject root;
        [SerializeField] private Dropdown dropdown;
        [Tooltip("참가자에게 보여 줄 맵 이름 (호스트는 드롭다운)")]
        [SerializeField] private Text mapNameText;

        private ServerManager sm;
        private List<MapFileInfo> maps = new List<MapFileInfo>();
        private bool suppressEvent;

        private void Start()
        {
            sm = ServerManager.Instance;
            if (sm == null) { if (root) root.SetActive(false); return; }

            maps = MapLibrary.ListMaps();
            if (dropdown)
            {
                suppressEvent = true;
                dropdown.ClearOptions();
                var options = new List<string>();
                foreach (var m in maps) options.Add(m.displayName);
                if (options.Count == 0) options.Add("(맵 없음)");
                dropdown.AddOptions(options);
                suppressEvent = false;
                dropdown.onValueChanged.AddListener(OnDropdownChanged);
            }

            sm.AdditionalStartCheck = CheckCanStart;
            sm.OnStateChanged += HandleStateChanged;
            sm.Lobby.OnLobbyDataChanged += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (sm == null) return;
            if (sm.AdditionalStartCheck == CheckCanStart) sm.AdditionalStartCheck = null;
            sm.OnStateChanged -= HandleStateChanged;
            if (sm.Lobby != null) sm.Lobby.OnLobbyDataChanged -= Refresh;
        }

        private void HandleStateChanged(SessionState _) => Refresh();

        private void Refresh()
        {
            bool inLobby = sm.InSession;
            if (root) root.SetActive(inLobby);
            if (!inLobby) return;

            string selected = sm.GetSessionData(GameSessionKeys.Map);

            if (sm.IsHost)
            {
                // 호스트: 아직 안 골랐거나 없는 파일이면 첫 번째 맵을 기본값으로
                int index = maps.FindIndex(m => m.fileName == selected);
                if (index < 0 && maps.Count > 0) { index = 0; Select(0); }

                if (dropdown)
                {
                    dropdown.gameObject.SetActive(true);
                    dropdown.interactable = sm.State == SessionState.InLobby && maps.Count > 0;
                    if (index >= 0 && dropdown.value != index)
                    {
                        suppressEvent = true;
                        dropdown.value = index;
                        suppressEvent = false;
                    }
                }
                if (mapNameText) mapNameText.gameObject.SetActive(false);
            }
            else
            {
                if (dropdown) dropdown.gameObject.SetActive(false);
                if (mapNameText)
                {
                    mapNameText.gameObject.SetActive(true);
                    string name = sm.GetSessionData(GameSessionKeys.MapName);
                    mapNameText.text = "맵: " + (string.IsNullOrEmpty(name) ? "(호스트가 고르는 중)" : name);
                }
            }
        }

        private void OnDropdownChanged(int index)
        {
            if (suppressEvent || sm == null || !sm.IsHost) return;
            Select(index);
        }

        private void Select(int index)
        {
            if (index < 0 || index >= maps.Count) return;
            sm.SetSessionData(GameSessionKeys.Map, maps[index].fileName);
            sm.SetSessionData(GameSessionKeys.MapName, maps[index].displayName);
            SteamLog.Info(SteamLogCategory.Session, $"맵을 '{maps[index].displayName}' 로 정했습니다.");
        }

        private string CheckCanStart()
        {
            string file = sm.GetSessionData(GameSessionKeys.Map);
            if (string.IsNullOrEmpty(file)) return "맵을 선택하세요.";
            if (!MapLibrary.Exists(file)) return $"맵 파일 '{file}' 을 찾을 수 없습니다.";
            return null;
        }
    }
}
