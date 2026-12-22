using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using MagneticMultiGame.Steam;
using MagneticMultiGame.UI;

namespace MagneticMultiGame.EditorTools
{
    /// <summary>
    /// Lobby 씬 UI 생성기. 메뉴 [Tools > Magnetic > Build Lobby UI]
    /// - LobbyCanvas / EventSystem 생성 (기존 LobbyCanvas 는 교체)
    /// - LobbyListItem / LobbyMemberItem 프리팹 생성 (Assets/Prefabs/UI)
    /// - LobbyController 의 모든 참조 자동 연결 후 씬 저장
    /// 다시 실행하면 UI 가 처음 상태로 재생성되므로, 수작업 수정 후에는 재실행에 주의.
    /// </summary>
    public static class LobbyUIBuilder
    {
        private const string LobbyScenePath = "Assets/Scenes/Lobby.unity";
        private const string PrefabFolder = "Assets/Prefabs/UI";
        private const string CanvasName = "LobbyCanvas";

        // Hub 씬과 같은 톤의 팔레트
        private static readonly Color BgColor = new Color(0.08f, 0.09f, 0.11f, 1f);
        private static readonly Color HeaderColor = new Color(0.12f, 0.13f, 0.15f, 1f);
        private static readonly Color PanelColor = new Color(0.15f, 0.16f, 0.19f, 0.95f);
        private static readonly Color ItemColor = new Color(0.21f, 0.23f, 0.26f, 1f);
        private static readonly Color InputColor = new Color(0.1f, 0.1f, 0.12f, 1f);
        private static readonly Color TextColor = new Color(0.9f, 0.88f, 0.82f, 1f);
        private static readonly Color SubTextColor = new Color(0.65f, 0.63f, 0.58f, 1f);
        private static readonly Color AccentColor = new Color(0.75f, 0.72f, 0.62f, 1f);
        private static readonly Color GreenColor = new Color(0.4f, 0.6f, 0.35f, 1f);
        private static readonly Color BlueColor = new Color(0.3f, 0.48f, 0.75f, 1f);
        private static readonly Color RedColor = new Color(0.68f, 0.36f, 0.32f, 1f);
        private static readonly Color KhakiColor = new Color(0.62f, 0.56f, 0.38f, 1f);

        private static Font font;
        private static Sprite uiSprite, bgSprite, inputSprite, checkSprite;

        [MenuItem("Tools/Magnetic/Build Lobby UI")]
        public static void Build()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Build Lobby UI", "플레이 모드에서는 실행할 수 없습니다.", "확인");
                return;
            }

            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != LobbyScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(LobbyScenePath, OpenSceneMode.Single);
            }

            GameObject existing = GameObject.Find(CanvasName);
            if (existing != null)
            {
                if (!EditorUtility.DisplayDialog("Build Lobby UI",
                        "기존 LobbyCanvas 를 삭제하고 새로 만듭니다. 계속할까요?", "재생성", "취소"))
                    return;
                Undo.DestroyObjectImmediate(existing);
            }

            LoadResources();

            Button lobbyItemPrefab = CreateLobbyItemPrefab();
            GameObject memberItemPrefab = CreateMemberItemPrefab();

            var refs = new Refs();
            GameObject canvas = BuildCanvas(refs);
            Undo.RegisterCreatedObjectUndo(canvas, "Build Lobby UI");
            EnsureEventSystem();

            refs.lobbyListItemPrefab = lobbyItemPrefab;
            refs.memberItemPrefab = memberItemPrefab;
            WireController(refs);
            HideDebugOverlayByDefault();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Selection.activeGameObject = canvas;
            Debug.Log("[LobbyUIBuilder] Lobby UI 생성 완료. 씬이 저장되었습니다.");
        }

        // =====================================================================
        // Layout
        // =====================================================================
        private class Refs
        {
            public GameObject browserRoot, roomRoot, memberItemPrefab;
            public InputField lobbyNameInput, lobbyIdInput, chatInput;
            public Toggle friendsOnlyToggle;
            public Button createButton, joinByIdButton, refreshButton, copyIdButton, readyButton, startButton,
                inviteButton, leaveButton, chatSendButton, backButton, lobbyListItemPrefab;
            public Text refreshButtonText, emptyListText, roomTitleText, lobbyIdText, readyButtonText, chatLogText,
                statusText, playerNameText;
            public Transform lobbyListContent, memberListContent;
            public ScrollRect chatScroll;
        }

        private static GameObject BuildCanvas(Refs r)
        {
            // Canvas
            GameObject canvasGo = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            Transform root = canvasGo.transform;

            // Background
            Stretch(Img(UI("Background", root), BgColor, null).rectTransform);

            // ---------------- Header (top 110) ----------------
            RectTransform header = Img(UI("Header", root), HeaderColor, null).rectTransform;
            TopBar(header, 110);
            Text title = Txt(header, "Title", "작전 로비", 48, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            Rect(title.rectTransform, new Vector2(0, 0), new Vector2(0.5f, 1), new Vector2(50, 0), Vector2.zero);
            r.playerNameText = Txt(header, "PlayerName", "지휘관", 28, TextColor, TextAnchor.MiddleRight);
            Rect(r.playerNameText.rectTransform, new Vector2(0.4f, 0), new Vector2(1, 1), Vector2.zero, new Vector2(-300, 0));
            r.backButton = Btn(header, "BackButton", "← 기지로", ItemColor, 28, out _);
            Rect(r.backButton.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-270, -35), new Vector2(-40, 35));

            // ---------------- Status bar (bottom 60) ----------------
            RectTransform status = Img(UI("StatusBar", root), HeaderColor, null).rectTransform;
            Rect(status, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 60));
            r.statusText = Txt(status, "StatusText", "", 26, TextColor, TextAnchor.MiddleLeft);
            Rect(r.statusText.rectTransform, Vector2.zero, Vector2.one, new Vector2(50, 0), new Vector2(-50, 0));

            BuildBrowser(root, r);
            BuildRoom(root, r);
            r.roomRoot.SetActive(false);
            return canvasGo;
        }

        private static void BuildBrowser(Transform root, Refs r)
        {
            RectTransform browser = UI("BrowserRoot", root);
            Rect(browser, Vector2.zero, Vector2.one, new Vector2(40, 90), new Vector2(-40, -140));
            r.browserRoot = browser.gameObject;

            // ---- 왼쪽: 로비 만들기 / ID 참가 ----
            RectTransform left = Img(UI("CreatePanel", browser), PanelColor, uiSprite).rectTransform;
            Rect(left, new Vector2(0, 0), new Vector2(0, 1), Vector2.zero, new Vector2(620, 0));
            VLayout(left.gameObject, 36, 20);

            Txt(left, "Heading", "새 작전 개설", 38, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold).gameObject.AddComponent<LayoutElement>().preferredHeight = 60;
            Label(left, "로비 이름");
            r.lobbyNameInput = MakeInput(left, "LobbyNameInput", "비워두면 '닉네임's Lobby'", 30);
            r.lobbyNameInput.characterLimit = 40;
            Pref(r.lobbyNameInput.gameObject, 80);
            r.friendsOnlyToggle = MakeToggle(left, "FriendsOnlyToggle", "친구만 참가 가능");
            Pref(r.friendsOnlyToggle.gameObject, 60);
            r.createButton = Btn(left, "CreateButton", "로비 만들기", GreenColor, 38, out _);
            Pref(r.createButton.gameObject, 100);

            Spacer(left, 30);
            Txt(left, "JoinHeading", "로비 ID 로 참가", 34, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold).gameObject.AddComponent<LayoutElement>().preferredHeight = 56;
            Label(left, "친구에게 받은 로비 ID 를 입력하세요");

            RectTransform joinRow = UI("JoinRow", left);
            Pref(joinRow.gameObject, 80);
            var hl = joinRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 14; hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true;
            r.lobbyIdInput = MakeInput(joinRow, "LobbyIdInput", "로비 ID", 28);
            r.lobbyIdInput.contentType = InputField.ContentType.IntegerNumber;
            r.lobbyIdInput.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            r.joinByIdButton = Btn(joinRow, "JoinByIdButton", "참가", BlueColor, 32, out _);
            r.joinByIdButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 170;

            // ---- 오른쪽: 로비 목록 ----
            RectTransform right = Img(UI("LobbyListPanel", browser), PanelColor, uiSprite).rectTransform;
            Rect(right, new Vector2(0, 0), new Vector2(1, 1), new Vector2(650, 0), Vector2.zero);

            Text listTitle = Txt(right, "Heading", "공개 로비 목록", 38, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            Rect(listTitle.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -100), new Vector2(-300, -20));
            r.refreshButton = Btn(right, "RefreshButton", "새로고침", ItemColor, 30, out r.refreshButtonText);
            Rect(r.refreshButton.GetComponent<RectTransform>(), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-276, -96), new Vector2(-36, -24));

            ScrollRect list = Scroll(right, "LobbyList", out RectTransform content);
            Rect(list.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(30, 30), new Vector2(-30, -120));
            r.lobbyListContent = content;

            r.emptyListText = Txt(right, "EmptyText", "열린 로비가 없습니다.", 32, SubTextColor, TextAnchor.MiddleCenter);
            Rect(r.emptyListText.rectTransform, Vector2.zero, Vector2.one, new Vector2(30, 30), new Vector2(-30, -120));
        }

        private static void BuildRoom(Transform root, Refs r)
        {
            RectTransform room = UI("RoomRoot", root);
            Rect(room, Vector2.zero, Vector2.one, new Vector2(40, 90), new Vector2(-40, -140));
            r.roomRoot = room.gameObject;

            // ---- 상단: 로비 이름 / ID ----
            RectTransform info = Img(UI("RoomInfo", room), PanelColor, uiSprite).rectTransform;
            Rect(info, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -120), Vector2.zero);
            r.roomTitleText = Txt(info, "RoomTitle", "로비", 44, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            Rect(r.roomTitleText.rectTransform, Vector2.zero, new Vector2(0.55f, 1), new Vector2(36, 0), Vector2.zero);
            r.lobbyIdText = Txt(info, "LobbyId", "로비 ID", 26, SubTextColor, TextAnchor.MiddleRight);
            Rect(r.lobbyIdText.rectTransform, new Vector2(0.5f, 0), new Vector2(1, 1), Vector2.zero, new Vector2(-250, 0));
            r.copyIdButton = Btn(info, "CopyIdButton", "ID 복사", ItemColor, 28, out _);
            Rect(r.copyIdButton.GetComponent<RectTransform>(), new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-226, -36), new Vector2(-30, 36));

            // ---- 하단: 액션 바 ----
            RectTransform actions = UI("ActionBar", room);
            Rect(actions, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 110));
            var hl = actions.gameObject.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 24; hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true; hl.childControlHeight = true; hl.childForceExpandWidth = false; hl.childForceExpandHeight = true;
            r.readyButton = Btn(actions, "ReadyButton", "준비 완료", GreenColor, 38, out r.readyButtonText);
            r.readyButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 360;
            r.inviteButton = Btn(actions, "InviteButton", "친구 초대", BlueColor, 34, out _);
            r.inviteButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 300;
            r.startButton = Btn(actions, "StartButton", "작전 개시", KhakiColor, 38, out _);
            r.startButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 360;
            UI("Flex", actions).gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            r.leaveButton = Btn(actions, "LeaveButton", "로비 나가기", RedColor, 32, out _);
            r.leaveButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 300;

            // ---- 왼쪽: 멤버 ----
            RectTransform members = Img(UI("MemberPanel", room), PanelColor, uiSprite).rectTransform;
            Rect(members, new Vector2(0, 0), new Vector2(0.55f, 1), new Vector2(0, 135), new Vector2(-15, -145));
            Text memTitle = Txt(members, "Heading", "분대원", 36, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            Rect(memTitle.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -90), new Vector2(-36, -16));
            RectTransform memList = UI("MemberList", members);
            Rect(memList, Vector2.zero, Vector2.one, new Vector2(30, 30), new Vector2(-30, -100));
            var vl = memList.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 14; vl.childControlWidth = true; vl.childControlHeight = true;
            vl.childForceExpandWidth = true; vl.childForceExpandHeight = false; vl.childAlignment = TextAnchor.UpperCenter;
            r.memberListContent = memList;

            // ---- 오른쪽: 채팅 ----
            RectTransform chat = Img(UI("ChatPanel", room), PanelColor, uiSprite).rectTransform;
            Rect(chat, new Vector2(0.55f, 0), new Vector2(1, 1), new Vector2(15, 135), new Vector2(0, -145));
            Text chatTitle = Txt(chat, "Heading", "통신", 36, AccentColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            Rect(chatTitle.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(36, -90), new Vector2(-36, -16));

            r.chatScroll = Scroll(chat, "ChatLog", out RectTransform chatContent);
            Rect(r.chatScroll.GetComponent<RectTransform>(), Vector2.zero, Vector2.one, new Vector2(30, 120), new Vector2(-30, -100));
            r.chatLogText = Txt(chatContent, "ChatText", "", 28, TextColor, TextAnchor.UpperLeft);
            r.chatLogText.supportRichText = true;
            r.chatLogText.horizontalOverflow = HorizontalWrapMode.Wrap;
            r.chatLogText.verticalOverflow = VerticalWrapMode.Overflow;

            RectTransform chatRow = UI("ChatInputRow", chat);
            Rect(chatRow, new Vector2(0, 0), new Vector2(1, 0), new Vector2(30, 30), new Vector2(-30, 100));
            var chl = chatRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            chl.spacing = 14; chl.childControlWidth = true; chl.childControlHeight = true; chl.childForceExpandWidth = false; chl.childForceExpandHeight = true;
            r.chatInput = MakeInput(chatRow, "ChatInput", "메시지 입력 후 Enter", 28);
            r.chatInput.characterLimit = 200;
            r.chatInput.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            r.chatSendButton = Btn(chatRow, "ChatSendButton", "전송", ItemColor, 30, out _);
            r.chatSendButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 150;
        }

        // =====================================================================
        // Prefabs
        // =====================================================================
        private static Button CreateLobbyItemPrefab()
        {
            GameObject go = new GameObject("LobbyListItem", typeof(RectTransform));
            Image bg = Img(go.GetComponent<RectTransform>(), ItemColor, uiSprite);
            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = bg;
            SetButtonColors(btn);
            Pref(go, 110);

            Text name = Txt(go.transform, "Name", "Lobby Name", 34, TextColor, TextAnchor.MiddleLeft, FontStyle.Bold);
            Rect(name.rectTransform, Vector2.zero, new Vector2(0.6f, 1), new Vector2(32, 0), Vector2.zero);
            Text info = Txt(go.transform, "Info", "1 / 4   호스트", 28, SubTextColor, TextAnchor.MiddleRight);
            Rect(info.rectTransform, new Vector2(0.55f, 0), Vector2.one, Vector2.zero, new Vector2(-32, 0));

            return SavePrefab(go, "LobbyListItem").GetComponent<Button>();
        }

        private static GameObject CreateMemberItemPrefab()
        {
            GameObject go = new GameObject("LobbyMemberItem", typeof(RectTransform));
            Img(go.GetComponent<RectTransform>(), ItemColor, uiSprite).raycastTarget = false;
            Pref(go, 100);

            Text name = Txt(go.transform, "Name", "Player", 34, TextColor, TextAnchor.MiddleLeft);
            Rect(name.rectTransform, Vector2.zero, new Vector2(0.7f, 1), new Vector2(32, 0), Vector2.zero);
            Text status = Txt(go.transform, "Status", "대기 중", 30, AccentColor, TextAnchor.MiddleRight, FontStyle.Bold);
            Rect(status.rectTransform, new Vector2(0.65f, 0), Vector2.one, Vector2.zero, new Vector2(-32, 0));

            return SavePrefab(go, "LobbyMemberItem");
        }

        private static GameObject SavePrefab(GameObject go, string name)
        {
            if (!AssetDatabase.IsValidFolder(PrefabFolder))
            {
                Directory.CreateDirectory(PrefabFolder);
                AssetDatabase.Refresh();
            }
            string path = $"{PrefabFolder}/{name}.prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        // =====================================================================
        // Scene wiring
        // =====================================================================
        private static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            Undo.RegisterCreatedObjectUndo(es, "Create EventSystem");
        }

        private static void WireController(Refs r)
        {
            var controller = Object.FindFirstObjectByType<LobbyController>(FindObjectsInactive.Include);
            if (controller == null)
            {
                var go = new GameObject("LobbyController");
                controller = go.AddComponent<LobbyController>();
                Undo.RegisterCreatedObjectUndo(go, "Create LobbyController");
            }

            var so = new SerializedObject(controller);
            void Set(string prop, Object value)
            {
                SerializedProperty p = so.FindProperty(prop);
                if (p == null) { Debug.LogWarning($"[LobbyUIBuilder] LobbyController 에 '{prop}' 필드가 없습니다."); return; }
                p.objectReferenceValue = value;
            }

            Set("browserRoot", r.browserRoot);
            Set("lobbyNameInput", r.lobbyNameInput);
            Set("friendsOnlyToggle", r.friendsOnlyToggle);
            Set("createButton", r.createButton);
            Set("lobbyIdInput", r.lobbyIdInput);
            Set("joinByIdButton", r.joinByIdButton);
            Set("refreshButton", r.refreshButton);
            Set("refreshButtonText", r.refreshButtonText);
            Set("lobbyListContent", r.lobbyListContent);
            Set("lobbyListItemPrefab", r.lobbyListItemPrefab);
            Set("emptyListText", r.emptyListText);

            Set("roomRoot", r.roomRoot);
            Set("roomTitleText", r.roomTitleText);
            Set("lobbyIdText", r.lobbyIdText);
            Set("copyIdButton", r.copyIdButton);
            Set("memberListContent", r.memberListContent);
            Set("memberItemPrefab", r.memberItemPrefab);
            Set("membersText", null);
            Set("readyButton", r.readyButton);
            Set("readyButtonText", r.readyButtonText);
            Set("startButton", r.startButton);
            Set("inviteButton", r.inviteButton);
            Set("leaveButton", r.leaveButton);
            Set("chatInput", r.chatInput);
            Set("chatSendButton", r.chatSendButton);
            Set("chatLogText", r.chatLogText);
            Set("chatScroll", r.chatScroll);

            Set("statusText", r.statusText);
            Set("playerNameText", r.playerNameText);
            Set("backButton", r.backButton);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(controller);
        }

        /// <summary>정식 UI 와 겹치지 않도록 디버그 패널은 기본 숨김 (F1 로 표시)</summary>
        private static void HideDebugOverlayByDefault()
        {
            var overlay = Object.FindFirstObjectByType<SteamDebugOverlay>(FindObjectsInactive.Include);
            if (overlay == null) return;
            var so = new SerializedObject(overlay);
            SerializedProperty p = so.FindProperty("visibleOnStart");
            if (p != null) { p.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
        }

        // =====================================================================
        // Widget helpers
        // =====================================================================
        private static void LoadResources()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            bgSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
            inputSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd");
            checkSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd");
        }

        private static RectTransform UI(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        private static void Rect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
        }

        private static void Stretch(RectTransform rt) => Rect(rt, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

        private static void TopBar(RectTransform rt, float height) =>
            Rect(rt, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -height), Vector2.zero);

        private static Image Img(RectTransform rt, Color color, Sprite sprite)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (sprite != null) { img.sprite = sprite; img.type = Image.Type.Sliced; }
            return img;
        }

        private static Text Txt(Transform parent, string name, string value, int size, Color color, TextAnchor align, FontStyle style = FontStyle.Normal)
        {
            RectTransform rt = UI(name, parent);
            Stretch(rt);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = value;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }

        private static void Label(Transform parent, string value)
        {
            Text t = Txt(parent, "Label", value, 26, SubTextColor, TextAnchor.MiddleLeft);
            Pref(t.gameObject, 36);
        }

        private static void Spacer(Transform parent, float height) => Pref(UI("Spacer", parent).gameObject, height);

        private static void Pref(GameObject go, float height)
        {
            var le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
        }

        private static void VLayout(GameObject go, int padding, float spacing)
        {
            var vl = go.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(padding, padding, padding, padding);
            vl.spacing = spacing;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
        }

        private static void SetButtonColors(Button btn)
        {
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.18f, 1.18f, 1.18f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);
            cb.colorMultiplier = 1.2f;
            btn.colors = cb;
        }

        private static Button Btn(Transform parent, string name, string label, Color color, int fontSize, out Text labelText)
        {
            RectTransform rt = UI(name, parent);
            Image img = Img(rt, color, uiSprite);
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            SetButtonColors(btn);
            labelText = Txt(rt, "Label", label, fontSize, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            return btn;
        }

        private static InputField MakeInput(Transform parent, string name, string placeholder, int fontSize)
        {
            RectTransform rt = UI(name, parent);
            Image bg = Img(rt, InputColor, inputSprite);
            var input = rt.gameObject.AddComponent<InputField>();
            input.targetGraphic = bg;

            Text text = Txt(rt, "Text", "", fontSize, TextColor, TextAnchor.MiddleLeft);
            Rect(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(20, 6), new Vector2(-20, -6));
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;

            Text ph = Txt(rt, "Placeholder", placeholder, fontSize, new Color(1, 1, 1, 0.3f), TextAnchor.MiddleLeft, FontStyle.Italic);
            Rect(ph.rectTransform, Vector2.zero, Vector2.one, new Vector2(20, 6), new Vector2(-20, -6));

            input.textComponent = text;
            input.placeholder = ph;
            input.caretWidth = 3;
            input.customCaretColor = true;
            input.caretColor = AccentColor;
            return input;
        }

        private static Toggle MakeToggle(Transform parent, string name, string label)
        {
            RectTransform rt = UI(name, parent);
            var toggle = rt.gameObject.AddComponent<Toggle>();

            RectTransform box = UI("Box", rt);
            Rect(box, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, -22), new Vector2(44, 22));
            Image boxImg = Img(box, InputColor, bgSprite);

            RectTransform check = UI("Checkmark", box);
            Rect(check, Vector2.zero, Vector2.one, new Vector2(4, 4), new Vector2(-4, -4));
            Image checkImg = check.gameObject.AddComponent<Image>();
            checkImg.sprite = checkSprite;
            checkImg.color = AccentColor;

            Text text = Txt(rt, "Label", label, 28, TextColor, TextAnchor.MiddleLeft);
            Rect(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(64, 0), Vector2.zero);
            text.raycastTarget = true; // 라벨 클릭으로도 토글

            toggle.targetGraphic = boxImg;
            toggle.graphic = checkImg;
            toggle.isOn = false;
            return toggle;
        }

        private static ScrollRect Scroll(Transform parent, string name, out RectTransform content)
        {
            RectTransform rt = UI(name, parent);
            var scroll = rt.gameObject.AddComponent<ScrollRect>();

            RectTransform viewport = UI("Viewport", rt);
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            // 빈 영역에서도 드래그/휠 스크롤이 되도록 투명 Image
            Img(viewport, new Color(0, 0, 0, 0), null);

            content = UI("Content", viewport);
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = Vector2.zero;
            content.offsetMax = Vector2.zero;
            var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
            vl.spacing = 12;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40;
            return scroll;
        }
    }
}

namespace MagneticMultiGame.EditorTools
{
    /// <summary>
    /// 빌드 직전 검사: Lobby 씬이 빌드에 포함되어 있는데 LobbyCanvas 가 없으면 빌드를 중단한다.
    /// (UI 를 생성하지 않은 채 빌드해서 빈 화면이 나오는 문제 방지)
    /// </summary>
    public class LobbyUIBuildCheck : UnityEditor.Build.IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
            {
                if (!s.enabled || !s.path.EndsWith("/Lobby.unity")) continue;

                Scene open = SceneManager.GetSceneByPath(s.path);
                if (open.IsValid() && open.isDirty)
                    throw new UnityEditor.Build.BuildFailedException(
                        "Lobby 씬에 저장하지 않은 변경 사항이 있습니다. 씬을 저장한 뒤 다시 빌드하세요.");

                string text = File.ReadAllText(s.path);
                if (!text.Contains("m_Name: LobbyCanvas"))
                    throw new UnityEditor.Build.BuildFailedException(
                        "Lobby 씬에 UI(LobbyCanvas)가 없습니다. 메뉴 [Tools > Magnetic > Build Lobby UI] 를 먼저 실행하세요.");
            }
        }
    }
}
