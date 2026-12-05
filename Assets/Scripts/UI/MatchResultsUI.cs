using System;
using System.Text;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

public class MatchResultsUI : MonoBehaviour
{
    [Serializable]
    private class ResultRow
    {
        public GameObject root;
        public Image portrait;
        public Text playerName;
        public Image[] wins;
    }

    [SerializeField] private MatchManager matchManager;
    [SerializeField] private SceneLoader sceneLoader;
    [SerializeField] private GameObject panel;
    [SerializeField] private Text title;
    [SerializeField] private Text status;
    [SerializeField] private ResultRow[] rows;
    [SerializeField] private Image winnerPortrait;
    [SerializeField] private Image winnerAnimation;
    [SerializeField] private Button returnButton;
    [SerializeField] private Sprite[] beetleFrames;
    [SerializeField] private Sprite[] hawkFrames;
    [SerializeField] private Sprite[] blackBearFrames;
    [SerializeField] private Sprite[] pantherFrames;
    [SerializeField] private Sprite[] mambaFrames;
    [SerializeField] private Sprite[] eagleFrames;
    [SerializeField] private Sprite[] bearFrames;
    [SerializeField] private Sprite[] cougarFrames;
    [SerializeField] private Sprite[] snakeFrames;
    [SerializeField] private Sprite[] gemFrames;

    private NetworkManager networkManager;
    private Button playAgainButton;
    private bool disconnected;
    private bool leaving;
    private bool wasConnected;
    private bool wasFinished;
    private float victoryStarted;

    private void Start()
    {
        returnButton.onClick.AddListener(ReturnToMenu);
        playAgainButton = Instantiate(returnButton, returnButton.transform.parent);
        playAgainButton.name = "Play Again Button";
        playAgainButton.onClick = new Button.ButtonClickedEvent();
        playAgainButton.onClick.AddListener(() =>
        {
            FindFirstObjectByType<LocalCustomGameUI>()?.RequestPlayAgain();
            ReturnToMenu();
        });
        var playAgainRect = (RectTransform)playAgainButton.transform;
        playAgainRect.anchoredPosition += Vector2.up * (playAgainRect.rect.height + 12f);
        var playAgainText = playAgainButton.GetComponentInChildren<Text>(true);
        if (playAgainText != null) playAgainText.text = "Play Again";
        playAgainButton.gameObject.SetActive(false);
        CrystalText.Apply(title, display: true);
        CrystalText.Apply(status);
        status.supportRichText = true;
        foreach (var row in rows)
            CrystalText.Apply(row.playerName, CrystalText.PlayerName);
        networkManager = NetworkManager.Singleton;
        if (networkManager != null)
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;
    }

    private void OnDestroy()
    {
        if (networkManager != null)
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
    }

    private void OnClientDisconnected(ulong clientId)
    {
#if UNITY_EDITOR
        if (FindFirstObjectByType<LANController>()?.IsLocalEditorSession == true) return;
#endif
        if (!leaving && !sceneLoader.ReturningToMenu && wasConnected && networkManager != null && clientId == networkManager.LocalClientId)
            disconnected = true;
    }

    private void ReturnToMenu()
    {
        leaving = true;
        disconnected = false;
        wasConnected = false;
        panel.SetActive(false);
        sceneLoader.ReturnToMenu();
    }

    private void Update()
    {
        if (sceneLoader.ReturningToMenu)
        {
            disconnected = wasConnected = false;
            panel.SetActive(false);
            return;
        }
        if (leaving)
        {
            if (sceneLoader.ReturningToMenu)
                return;

            leaving = false;
        }

        if (FindFirstObjectByType<LocalCustomGameUI>()?.IsOpen == true)
        {
            disconnected = false;
            wasConnected = false;
            if (panel.activeSelf) panel.SetActive(false);
            return;
        }

        bool connected = matchManager != null && matchManager.IsSpawned && matchManager.IsClient &&
            networkManager != null && networkManager.IsConnectedClient;

        if (connected)
        {
            wasConnected = true;
        }

        MatchManager.MatchPhase phase = connected ? matchManager.CurrentPhase : MatchManager.MatchPhase.Lobby;
        connected = connected && matchManager.HasLobbyMember(networkManager.LocalClientId);
        bool results = connected && phase == MatchManager.MatchPhase.RoundResults;
        bool finished = connected && phase == MatchManager.MatchPhase.MatchFinished;
        if (finished && !wasFinished)
            victoryStarted = Time.unscaledTime;
        wasFinished = finished;
        bool aborted = disconnected || (connected && phase == MatchManager.MatchPhase.Aborted);
        bool visible = results || finished || aborted;

        if (panel.activeSelf != visible)
            panel.SetActive(visible);

        if (!visible)
            return;

        returnButton.gameObject.SetActive(finished || aborted);
        playAgainButton.gameObject.SetActive(finished && FindFirstObjectByType<LocalCustomGameUI>()?.CanPlayAgain == true);
        winnerPortrait.gameObject.SetActive(finished);
        winnerAnimation.gameObject.SetActive(finished);

        for (int i = 0; i < rows.Length; i++)
        {
            ResultRow row = rows[i];
            bool show = results && i < matchManager.PlayerCount;
            row.root.SetActive(show);
            if (!show)
                continue;

            MatchManager.LobbyPlayer player = matchManager.GetPlayer(i);
            row.playerName.text = matchManager.IsTeamFight ? $"T{player.team} · {player.playerName}" : player.playerName;
            Sprite[] frames = GetFrames(player.character);
            row.portrait.sprite = frames.Length > 0 ? frames[0] : null;

            for (int win = 0; win < row.wins.Length; win++)
                row.wins[win].gameObject.SetActive(win < player.wins);
        }

        if (aborted)
        {
            title.text = "MATCH ENDED";
            status.text = "A player disconnected or the arena could not be loaded.";
            return;
        }

        if (results)
        {
            RoundManager round = matchManager.GetComponent<RoundManager>();
            title.text = round.WinnerTeam != 0 ? $"TEAM {round.WinnerTeam} WINS THE ROUND" :
                round.WinnerId == -1 ? "DRAW" : "ROUND COMPLETE";
            double remaining = matchManager.PhaseDeadline - matchManager.MatchTime;
            status.text = $"NEXT ROUND IN  {Mathf.CeilToInt((float)Math.Max(0d, remaining))}";
            return;
        }

        title.text = "VICTORY";
        status.text = "";
        for (int i = 0; i < matchManager.PlayerCount; i++)
        {
            MatchManager.LobbyPlayer player = matchManager.GetPlayer(i);
            if (matchManager.IsTeamFight ? player.team != matchManager.MatchWinnerTeam :
                player.wins < matchManager.WinsRequired)
                continue;

            status.text = matchManager.IsTeamFight
                ? $"TEAM {matchManager.MatchWinnerTeam} WINS!\n{WinningTeamNames()}"
                : $"{ColorName(player.playerName)} WINS!";
            Sprite[] frames = GetFrames(player.character);
            if (frames.Length > 0)
            {
                winnerPortrait.sprite = frames[0];
            }
            if (gemFrames.Length > 0)
                winnerAnimation.sprite = gemFrames[Mathf.Min(Mathf.FloorToInt((Time.unscaledTime - victoryStarted) * 6f), gemFrames.Length - 1)];
            break;
        }
    }

    private string WinningTeamNames()
    {
        var names = new StringBuilder();
        for (int i = 0; i < matchManager.PlayerCount; i++)
        {
            var player = matchManager.GetPlayer(i);
            if (player.team != matchManager.MatchWinnerTeam) continue;
            if (names.Length != 0) names.Append("  ·  ");
            names.Append(ColorName(player.playerName));
        }
        return names.ToString();
    }

    private static string ColorName(string name)
    {
        string color = ColorUtility.ToHtmlStringRGB(CrystalText.PlayerName);
        return $"<color=#{color}>{name.Replace('<', '‹').Replace('>', '›')}</color>";
    }

    private Sprite[] GetFrames(PlayerVisual.Character character)
    {
        return character switch
        {
            PlayerVisual.Character.Eagle => eagleFrames,
            PlayerVisual.Character.Bear => bearFrames,
            PlayerVisual.Character.Cougar => cougarFrames,
            PlayerVisual.Character.Snake => snakeFrames,
            PlayerVisual.Character.Beetle => beetleFrames,
            _ => Array.Empty<Sprite>()
        };
    }
}
