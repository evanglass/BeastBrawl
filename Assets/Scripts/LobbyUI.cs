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

    private LocalGameSession localControllers;
    private Button localStart;
    private Button localBack;
    private Text localBackText;
    private Canvas canvas;
    private int normalSortingOrder;

    internal Button LocalBackButton => localControllers != null ? localBack : null;
    internal Button PreferredLocalButton =>
        localControllers != null && localStart.isActiveAndEnabled && localStart.interactable ? localStart : LocalBackButton;

    internal void ShowLocalControllers(LocalGameSession session)
    {
        if (localStart == null)
        {
            localStart = CloneReadyButton("Start Local Match Button", "Start Match");
            localStart.onClick.AddListener(() => localControllers?.StartMatch());
            localBack = CloneReadyButton("Local Game Back Button", "Back");
            localBackText = localBack.GetComponentInChildren<Text>(true);
            localBack.onClick.AddListener(() => localControllers?.GoBack());
        }

        localControllers = session;
        canvas.sortingOrder = 21000;
        statusText.text = session.IsSettingUp
            ? "LOCAL GAME  •  PRESS CONFIRM TO JOIN"
            : "CONTROLLER DISCONNECTED  •  PRESS CONFIRM TO REJOIN";
        localBackText.text = session.IsSettingUp ? "Back" : "Return to Menu";
        var readyRect = (RectTransform)readyButton.transform;
        float offset = session.IsSettingUp ? readyRect.sizeDelta.x / 2f + 16f : 0f;
        ((RectTransform)localStart.transform).anchoredPosition = readyRect.anchoredPosition + Vector2.right * offset;
        ((RectTransform)localBack.transform).anchoredPosition = readyRect.anchoredPosition + Vector2.left * offset;
        localStart.interactable = false;
        RefreshLocalControllers();
        localBack.Select();
    }

    internal void ShowLocalStartError() => statusText.text = "COULD NOT START LOCAL GAME. TRY AGAIN.";

    internal void HideLocalControllers()
    {
        if (localControllers == null)
            return;

        localControllers = null;
        localStart.gameObject.SetActive(false);
        localBack.gameObject.SetActive(false);
        lobbyPanel.SetActive(false);
        canvas.sortingOrder = normalSortingOrder;
    }

    private Button CloneReadyButton(string name, string label)
    {
        Button button = Instantiate(readyButton, readyButton.transform.parent);
        button.name = name;
        button.onClick = new Button.ButtonClickedEvent();
        button.GetComponentInChildren<Text>(true).text = label;
        button.gameObject.SetActive(false);
        return button;
    }

    private void RefreshLocalControllers()
    {
        bool setup = localControllers.IsSettingUp;
        lobbyPanel.SetActive(true);
        panelBackground.color = Color.white;
        readyButton.gameObject.SetActive(false);
        localStart.gameObject.SetActive(setup);
        localBack.gameObject.SetActive(true);

        for (int slot = 0; slot < playerCards.Length; slot++)
        {
            bool joined = localControllers.HasController(slot);
            PlayerCard card = playerCards[slot];
            card.background.gameObject.SetActive(true);
            SetPlayerCard(card, $"Player {slot + 1}",
                joined ? localControllers.GetCharacter(slot) : PlayerVisual.Character.None,
                joined ? "" : setup ? "PRESS CONFIRM" : "RECONNECT", joined && slot == 0);
        }

        bool canStart = localControllers.CanStart;
        if (canStart != localStart.interactable)
        {
            localStart.interactable = canStart;
            (canStart ? localStart : localBack).Select();
        }
    }

    private void Awake()
    {
        canvas = GetComponent<Canvas>();
        normalSortingOrder = canvas.sortingOrder;
        readyButton.onClick.AddListener(ReadyUp);
    }

    private void ReadyUp()
    {
        if (matchManager != null && matchManager.IsSpawned && matchManager.CurrentPhase == MatchManager.MatchPhase.Overview)
            matchManager.SetReadyRpc();
    }

    private void Update()
    {
        if (localControllers != null)
        {
            RefreshLocalControllers();
            return;
        }

        bool showLobby = matchManager != null && matchManager.IsSpawned && matchManager.IsClient &&
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsConnectedClient &&
            (matchManager.CurrentPhase == MatchManager.MatchPhase.Lobby ||
             matchManager.CurrentPhase == MatchManager.MatchPhase.LobbyCountdown ||
             matchManager.CurrentPhase == MatchManager.MatchPhase.LoadingArena ||
             matchManager.CurrentPhase == MatchManager.MatchPhase.Overview ||
             matchManager.CurrentPhase == MatchManager.MatchPhase.RoundCountdown);

        bool overview = showLobby && matchManager.CurrentPhase == MatchManager.MatchPhase.Overview &&
            matchManager.MatchTime >= matchManager.PhaseDeadline;
        bool countdown = showLobby && matchManager.CurrentPhase == MatchManager.MatchPhase.RoundCountdown;

        if (showLobby && matchManager.CurrentPhase == MatchManager.MatchPhase.Overview && !overview)
            showLobby = false;

        if (lobbyPanel.activeSelf != showLobby)
            lobbyPanel.SetActive(showLobby);

        if (!showLobby)
            return;

        panelBackground.color = new Color32(255, 255, 255, countdown ? (byte)0 : (byte)255);
        bool localGame = matchManager.IsLocalGame;
        readyButton.gameObject.SetActive(overview && !localGame);

        bool localReady = false;

        for (int i = 0; i < playerCards.Length; i++)
        {
            PlayerCard card = playerCards[i];
            card.background.gameObject.SetActive(!countdown);
            bool occupied = i < matchManager.PlayerCount;

            if (!occupied)
            {
                SetPlayerCard(card, "Waiting for player", PlayerVisual.Character.None, "", false);
                continue;
            }

            MatchManager.LobbyPlayer player = matchManager.GetPlayer(i);
            bool localPlayer = !localGame && player.clientId == NetworkManager.Singleton.LocalClientId;
            if (localPlayer)
                localReady = player.ready;

            string detail = overview
                ? (localPlayer ? "YOU  •  " : "") + (player.ready ? "READY" : "NOT READY")
                : localPlayer ? "YOU" : "";
            SetPlayerCard(card, player.playerName, player.character, detail, localPlayer);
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
            statusText.text = localGame ? "PRESS CONFIRM ON EACH CONTROLLER" : "READY UP";
        }
        else if (countdown)
        {
            RoundManager round = matchManager.GetComponent<RoundManager>();
            double remaining = round.FightStartTime - round.MatchTime;
            statusText.text = round.FightStartTime > 0 ? Mathf.Max(1, Mathf.CeilToInt((float)remaining)).ToString() : "";
        }
        else
        {
            statusText.text = "WAITING FOR PLAYERS";
        }
    }

    private void SetPlayerCard(PlayerCard card, string name, PlayerVisual.Character character, string detail, bool highlighted)
    {
        bool occupied = character != PlayerVisual.Character.None;
        Color color = occupied ? (highlighted ? localCardColor : playerCardColor) : emptyCardColor;
        card.background.color = card.background.sprite != null
            ? Color.Lerp(color, Color.white, occupied ? .75f : .65f) : color;
        card.playerName.text = name;
        card.characterName.text = occupied ? character.ToString().ToUpperInvariant() : "";
        card.playerNumber.text = detail;
        card.iconLabel.text = occupied ? "" : "+";
        card.portrait.sprite = GetPortrait(character);
        card.portrait.enabled = card.portrait.sprite != null;
    }

    private Sprite GetPortrait(PlayerVisual.Character character)
    {
        return character switch
        {
            PlayerVisual.Character.Eagle => eaglePortrait,
            PlayerVisual.Character.Bear => bearPortrait,
            PlayerVisual.Character.Cougar => cougarPortrait,
            PlayerVisual.Character.Snake => snakePortrait,
            _ => null
        };
    }
}
