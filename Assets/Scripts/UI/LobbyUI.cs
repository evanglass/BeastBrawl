using System.Text;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

public class LobbyUI : MonoBehaviour
{
    [System.Serializable]
    private class PlayerCard
    {
        public Image background;
        public Text playerName;
        public Text characterName;
        public Text playerNumber;
        public Text iconLabel;
        public Image portrait;
    }

    [SerializeField]
    private MatchManager matchManager;

    [SerializeField]
    private GameObject lobbyPanel;

    [SerializeField]
    private Text statusText;

    [SerializeField]
    private Image panelBackground;

    [SerializeField]
    private Button readyButton;

    [SerializeField]
    private Text readyButtonText;

    [SerializeField]
    private PlayerCard[] playerCards;

    [SerializeField] private Sprite beetlePortrait;
    [SerializeField] private Sprite hawkPortrait;
    [SerializeField] private Sprite blackBearPortrait;
    [SerializeField] private Sprite pantherPortrait;
    [SerializeField] private Sprite mambaPortrait;

    [SerializeField]
    private Sprite eaglePortrait;

    [SerializeField]
    private Sprite bearPortrait;

    [SerializeField]
    private Sprite cougarPortrait;

    [SerializeField]
    private Sprite snakePortrait;

    [SerializeField]
    private Color emptyCardColor = new Color32(21, 29, 40, 255);

    [SerializeField]
    private Color playerCardColor = new Color32(37, 58, 94, 255);

    [SerializeField]
    private Color localCardColor = new Color32(60, 94, 139, 255);

    private Text[] teamRosters;
    private Button switchTeamButton;
    private Button leaveLobbyButton;
    private Button characterButton;
    private int selectedCharacter;
    private int selectedTeam;
    private int selectedLocalSlot;
    private Button fighterButton;
    private Text reconnectHint;

    private void Awake()
    {
        readyButton.onClick.AddListener(ReadyUp);
        var notice = new GameObject("Controller reconnect notice", typeof(RectTransform), typeof(Text));
        notice.transform.SetParent(lobbyPanel.transform.parent, false);
        var rect = (RectTransform)notice.transform;
        rect.anchorMin = new Vector2(0f, .92f);
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        reconnectHint = notice.GetComponent<Text>();
        CrystalText.Apply(reconnectHint, display: true);
        reconnectHint.text = "CONTROLLER DISCONNECTED · PRESS CONFIRM ON A REPLACEMENT DEVICE";
        reconnectHint.alignment = TextAnchor.MiddleCenter;
        reconnectHint.fontSize = 26;
        reconnectHint.color = Color.white;
        reconnectHint.raycastTarget = false;
        notice.SetActive(false);
        foreach (var card in playerCards)
        {
            card.characterName.fontSize = Mathf.Max(card.characterName.fontSize, 22);
            card.characterName.color = new Color32(235, 237, 233, 255);
        }
    }

    private void Start() => CrystalText.Apply(statusText, display: true);

    private void CreateCustomControls()
    {
        if (teamRosters != null) return;
        teamRosters = new Text[2];
        for (int i = 0; i < teamRosters.Length; i++)
        {
            var obj = new GameObject("Team " + (i + 1) + " Roster", typeof(RectTransform), typeof(Text));
            obj.transform.SetParent(lobbyPanel.transform, false);
            var rect = (RectTransform)obj.transform;
            rect.anchorMin = new Vector2(.08f + i * .45f, .24f);
            rect.anchorMax = new Vector2(.47f + i * .45f, .73f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var text = obj.GetComponent<Text>();
            text.font = CrystalText.BodyFont;
            text.fontSize = 28;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 13;
            text.resizeTextMaxSize = 28;
            text.alignment = TextAnchor.UpperCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            teamRosters[i] = text;
        }

        switchTeamButton = MakeLobbyButton("SWITCH TEAM", -180, () => matchManager.SwitchTeamRpc(selectedLocalSlot));
        leaveLobbyButton = MakeLobbyButton("Back", 0, LeaveLobby);
#if !UNITY_SERVER || UNITY_EDITOR
        MenuTheme.StyleBackButton(leaveLobbyButton);
#endif
        fighterButton = MakeLobbyButton("FIGHTER", 0, () =>
        {
            var party = LocalGameSession.Current;
            selectedLocalSlot = (selectedLocalSlot + 1) % Mathf.Max(1, party?.Count ?? 1);
        });
        var fighterRect = (RectTransform)fighterButton.transform;
        fighterRect.anchoredPosition = new Vector2(0, 184);
        fighterRect.sizeDelta = new Vector2(400, 52);
        characterButton = MakeLobbyButton("CHARACTER", 0, () =>
        {
            int next = MatchRules.NextCharacter(selectedCharacter, selectedTeam);
            matchManager.ChooseCustomCharacterRpc(next == MatchRules.Human ? (int)PlayerVisual.Character.Eagle : next, selectedLocalSlot);
        });
        var characterRect = (RectTransform)characterButton.transform;
        characterRect.anchoredPosition = new Vector2(0, 123);
        characterRect.sizeDelta = new Vector2(400, 52);
    }

    private Button MakeLobbyButton(string label, float x, UnityEngine.Events.UnityAction action)
    {
        var button = Instantiate(readyButton, lobbyPanel.transform);
        var rect = (RectTransform)button.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, 0);
        rect.anchoredPosition = new Vector2(x, 60);
        rect.sizeDelta = new Vector2(310, 56);
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(action);
        var text = button.GetComponentInChildren<Text>(true);
        if (text != null) text.text = label;
        return button;
    }

    internal bool TryBack()
    {
        if (leaveLobbyButton == null || !leaveLobbyButton.isActiveAndEnabled || !leaveLobbyButton.IsInteractable())
            return false;
        leaveLobbyButton.onClick.Invoke();
        return true;
    }

    private void LeaveLobby()
    {
        var network = NetworkManager.Singleton;
        var lan = FindFirstObjectByType<LANController>();
        var menu = lan != null ? lan.GetComponent<LocalCustomGameUI>() : null;
#if UNITY_EDITOR
        if (lan?.IsLocalEditorSession == true && network?.IsHost == false && !LANController.HasExplicitLocalParty)
        {
            matchManager.LeaveCustomLobbyRpc();
            menu?.OpenBrowser();
            return;
        }
#endif
        FindFirstObjectByType<SceneLoader>()?.ReturnToMenu();
    }

    private void UpdateCustomControls(bool overview, bool countdown)
    {
        CreateCustomControls();
        int partyCount = matchManager.HasPairedParty(NetworkManager.Singleton.LocalClientId) ?
            LocalGameSession.Current?.Count ?? 1 : 1;
        if (selectedLocalSlot >= partyCount) selectedLocalSlot = 0;
        bool teams = matchManager.IsTeamFight && !countdown;
        for (int team = 1; team <= 2; team++)
        {
            var text = teamRosters[team - 1];
            text.gameObject.SetActive(teams);
            if (!teams) continue;
            var roster = new StringBuilder(team == 1 ? "TEAM 1\n\n" : "TEAM 2\n\n");
            for (int i = 0; i < matchManager.TeamSize; i++)
            {
                int slot = (team - 1) * matchManager.TeamSize + i;
                if (!matchManager.TryGetSlot(slot, out var player))
                    roster.AppendLine($"{i + 1}.  Open human slot");
                else
                {
                    bool local = !player.isBot && player.clientId == NetworkManager.Singleton.LocalClientId;
                    string role = player.isBot ? " · BOT" : local ? " · YOU" : "";
                    string ready = overview && !player.isBot ? (player.ready ? " · READY" : " · NOT READY") : "";
                    roster.AppendLine($"{i + 1}.  {player.playerName} · {PlayerVisual.CharacterName(player.character)}{role}{ready}");
                }
            }
            text.text = roster.ToString();
        }

        var phase = matchManager.CurrentPhase;
        ulong localId = NetworkManager.Singleton.LocalClientId;
        switchTeamButton.gameObject.SetActive(teams && phase == MatchManager.MatchPhase.Lobby);
        switchTeamButton.interactable = matchManager.CanSwitchTeam(localId, selectedLocalSlot);
        bool canChoose = matchManager.CanChooseCustomCharacter(localId);
        characterButton.gameObject.SetActive(canChoose);
        fighterButton.gameObject.SetActive(canChoose && partyCount > 1);
        if (fighterButton.gameObject.activeSelf)
            fighterButton.GetComponentInChildren<Text>(true).text = "EDIT FIGHTER " + (selectedLocalSlot + 1);
        if (canChoose)
        {
            for (int slot = 0; slot < matchManager.RequiredPlayers; slot++)
            {
                if (!matchManager.TryGetSlot(slot, out var player) || player.isBot || player.clientId != localId || player.localSlot != selectedLocalSlot) continue;
                selectedCharacter = (int)player.character;
                selectedTeam = player.team;
                var characterLabel = characterButton.GetComponentInChildren<Text>(true);
                if (characterLabel != null) characterLabel.text = "CHARACTER · " + PlayerVisual.CharacterName(player.character);
                break;
            }
        }
        bool canLeave = phase == MatchManager.MatchPhase.Lobby || phase == MatchManager.MatchPhase.LobbyCountdown ||
            (matchManager.IsLocalGame && LocalGameSession.Current?.WaitingForDevice == true);
        leaveLobbyButton.gameObject.SetActive(canLeave);

    }

    private void ReadyUp()
    {
        if (matchManager != null && matchManager.IsSpawned && matchManager.CurrentPhase == MatchManager.MatchPhase.Overview)
            matchManager.SetReadyRpc();
    }

    private void Update()
    {
        bool reconnect = LocalGameSession.Current?.WaitingForDevice == true &&
            matchManager != null && matchManager.IsSpawned &&
            matchManager.CurrentPhase < MatchManager.MatchPhase.MatchFinished;
        if (reconnectHint.gameObject.activeSelf != reconnect) reconnectHint.gameObject.SetActive(reconnect);
        bool showLobby = matchManager != null && matchManager.IsSpawned && matchManager.IsClient &&
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsConnectedClient &&
            (matchManager.CurrentPhase == MatchManager.MatchPhase.Lobby ||
             matchManager.CurrentPhase == MatchManager.MatchPhase.LobbyCountdown ||
             matchManager.CurrentPhase == MatchManager.MatchPhase.LoadingArena ||
             matchManager.CurrentPhase == MatchManager.MatchPhase.Overview ||
             matchManager.CurrentPhase == MatchManager.MatchPhase.RoundCountdown);

        // A connected test client may not have joined a lobby yet.
        if (showLobby) showLobby = matchManager.HasLobbyMember(NetworkManager.Singleton.LocalClientId);
        var customScreen = FindFirstObjectByType<LocalCustomGameUI>();
        if (customScreen != null && customScreen.IsOpen) showLobby = false;

        bool overview = showLobby && matchManager.CurrentPhase == MatchManager.MatchPhase.Overview &&
            matchManager.MatchTime >= matchManager.PhaseDeadline;
        bool countdown = showLobby && matchManager.CurrentPhase == MatchManager.MatchPhase.RoundCountdown;

        if (showLobby && matchManager.CurrentPhase == MatchManager.MatchPhase.Overview && !overview)
            showLobby = false;

        if (!showLobby && reconnect && matchManager.IsLocalGame)
        {
            CreateCustomControls();
            lobbyPanel.SetActive(true);
            readyButton.gameObject.SetActive(false);
            characterButton.gameObject.SetActive(false);
            fighterButton.gameObject.SetActive(false);
            switchTeamButton.gameObject.SetActive(false);
            foreach (var card in playerCards) card.background.gameObject.SetActive(false);
            foreach (var roster in teamRosters) roster.gameObject.SetActive(false);
            panelBackground.color = new Color32(15, 30, 46, 228);
            statusText.text = "LOCAL GAME PAUSED";
            leaveLobbyButton.gameObject.SetActive(true);
            return;
        }

        if (lobbyPanel.activeSelf != showLobby)
            lobbyPanel.SetActive(showLobby);

        if (!showLobby)
            return;

        panelBackground.color = new Color32(255, 255, 255, countdown ? (byte)0 : (byte)255);
        readyButton.gameObject.SetActive(overview && matchManager.HasHuman(NetworkManager.Singleton.LocalClientId));

        bool localReady = false;
        for (int i = 0; i < matchManager.PlayerCount; i++)
        {
            var member = matchManager.GetPlayer(i);
            if (!member.isBot && member.clientId == NetworkManager.Singleton.LocalClientId && member.localSlot == 0) localReady = member.ready;
        }
        UpdateCustomControls(overview, countdown);

        for (int i = 0; i < playerCards.Length; i++)
        {
            PlayerCard card = playerCards[i];
            card.background.gameObject.SetActive(!matchManager.IsTeamFight && !countdown && i < matchManager.RequiredPlayers);
            bool occupied = matchManager.TryGetSlot(i, out var player);

            if (!occupied)
            {
                card.background.color = card.background.sprite != null ? Color.Lerp(emptyCardColor, Color.white, .65f) : emptyCardColor;
                card.playerName.text = "Waiting for player";
                card.characterName.text = "";
                card.playerNumber.text = "";
                card.iconLabel.text = "+";
                card.portrait.enabled = false;
                continue;
            }

            bool localPlayer = player.clientId == NetworkManager.Singleton.LocalClientId;


            Color cardColor = localPlayer ? localCardColor : playerCardColor;
            card.background.color = card.background.sprite != null ? Color.Lerp(cardColor, Color.white, .75f) : cardColor;
            card.playerName.text = player.playerName;
            card.characterName.text = PlayerVisual.CharacterName(player.character).ToUpperInvariant();
            card.playerNumber.text = overview
                ? (localPlayer ? "YOU  •  " : "") + (player.ready ? "READY" : "NOT READY")
                : localPlayer ? "YOU" : "";
            card.iconLabel.text = "";
            card.portrait.sprite = GetPortrait(player.character);
            card.portrait.enabled = card.portrait.sprite != null;
        }

        readyButton.interactable = !localReady;
        readyButtonText.text = localReady ? "READY" : "READY UP";

        if (matchManager.CurrentPhase == MatchManager.MatchPhase.LobbyCountdown)
        {
            double remaining = matchManager.PhaseDeadline - matchManager.MatchTime;
            statusText.text = $"MATCH STARTING IN  {Mathf.CeilToInt((float)System.Math.Max(0d, remaining))}";
        }
        else if (matchManager.CurrentPhase == MatchManager.MatchPhase.LoadingArena)
        {
            statusText.text = "GETTING THE ARENA READY";
        }
        else if (overview)
        {
            statusText.text = "READY UP";
        }
        else if (countdown)
        {
            RoundManager round = matchManager.GetComponent<RoundManager>();
            double remaining = round.FightStartTime - matchManager.MatchTime;
            statusText.text = round.FightStartTime > 0 ? Mathf.Max(1, Mathf.CeilToInt((float)remaining)).ToString() : "";
        }
        else
        {
            statusText.text = matchManager.IsTeamFight
                ? $"{MatchRules.ModeLabel(matchManager.GameMode, matchManager.TeamSize)}  ·  {matchManager.PlayerCount}/{matchManager.RequiredPlayers}"
                : $"WAITING FOR PLAYERS  {matchManager.PlayerCount}/{matchManager.RequiredPlayers}";
        }
    }

    private Sprite GetPortrait(PlayerVisual.Character character)
    {
        return character switch
        {
            PlayerVisual.Character.Eagle => eaglePortrait,
            PlayerVisual.Character.Bear => bearPortrait,
            PlayerVisual.Character.Cougar => cougarPortrait,
            PlayerVisual.Character.Snake => snakePortrait,
            PlayerVisual.Character.Beetle => beetlePortrait,
            PlayerVisual.Character.Hawk => hawkPortrait,
            PlayerVisual.Character.BlackBear => blackBearPortrait,
            PlayerVisual.Character.Panther => pantherPortrait,
            PlayerVisual.Character.Mamba => mambaPortrait,
            _ => null
        };
    }
}
