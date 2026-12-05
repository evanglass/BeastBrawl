using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Local custom-game screens use the existing Unity menu controls and artwork.
public sealed class LocalCustomGameUI : MonoBehaviour
{
    private LANConnect menu;
    private GameObject screen;
    private Button buttonTemplate;
    private Font font;
    private bool waitingForMembership;
    private float membershipDeadline;
    private bool virtualPlayer;
    private enum Connection { Local, Lan, Online }
    private Connection hostConnection;
    private bool browseLan;
    private LocalGameSession party;
    private string partyDestination;
    private bool openingConnection;
    private bool sentJoinRequest;
    private bool reopenParty;
    private LANController.LANGameInfo[] lanListings = Array.Empty<LANController.LANGameInfo>();
    private string lanAddress = "";
    private string joinedFrom;
    private string page;
    private string playerName = "";
    private string message = "";
    private int wins = 3, capacity = 4, teamSize = 2;
    private MatchGameMode mode;
    private readonly int[] customSlots = new int[MatchRules.MaxSlots];
    private readonly int[] simulationSlots = { 1, 2, 3, 4, -1, -1, -1, -1 };
    private CustomLobbyListing[] listings = Array.Empty<CustomLobbyListing>();
    private int browserPage, selectedLobby = -1;
    private Coroutine refreshRoutine;
    private bool publicConnection;
    private bool sendHostSettings;
    private bool joinedWaitingLobby;
    private LANController lan;
#if UNITY_EDITOR
    private bool simulation;
    private string simulationRounds = "10";
#endif
    private static readonly string[] scenes = SceneLoader.CustomArenas;
    private readonly string[] names = { "Arena 1", "Arena 2", "Arena 3", "Forest", "Enchanted Forest" };
    private readonly bool[] selected = { true, true, true, false, true };
    public bool IsOpen => screen != null;

    public void Open(bool isVirtualPlayer)
    {
        virtualPlayer = isVirtualPlayer;
        if (Application.platform == RuntimePlatform.WebGLPlayer) hostConnection = Connection.Online;
        lan = GetComponent<LANController>();
        party = GetComponent<LocalGameSession>();
        if (party == null) party = gameObject.AddComponent<LocalGameSession>();
        menu = FindFirstObjectByType<LANConnect>();
        if (menu == null || menu.LocalMainMenu == null) return;
        buttonTemplate = menu.LocalMainMenu.GetComponentInChildren<Button>(true);
        font = CrystalText.BodyFont;
        Show("play");
    }

    public void OpenBrowser()
    {
        if (menu == null) Open(false);
        if (menu == null) return;
        joinedWaitingLobby = false;
        message = "";
        Show("join");
        RefreshList();
    }

    private void Show(string next)
    {
        party?.StopEditing();
        page = next;
        waitingForMembership = false;
        if (screen != null) Destroy(screen);
        menu.LocalMainMenu.SetActive(false);
        screen = new GameObject("Custom Game Screen", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        screen.transform.SetParent(menu.LocalMainMenu.transform.parent, false);
        var rect = (RectTransform)screen.transform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        var bg = screen.GetComponent<Image>();
        bg.color = new Color32(15, 30, 46, 255);
#if !UNITY_SERVER || UNITY_EDITOR
        MenuTheme.StyleBackground(bg);
#endif
        screen.transform.SetAsLastSibling();
        Draw();
        if (next == "party" && !openingConnection && !waitingForMembership)
            party.Edit(PartyLimit(), () => { if (page == "party" && screen != null) Show("party"); });
    }

    private RectTransform Place(GameObject item, float x, float y, float width, float height)
    {
        item.transform.SetParent(screen.transform, false);
        var r = (RectTransform)item.transform;
        r.anchorMin = r.anchorMax = new Vector2(.5f, .5f);
        r.pivot = new Vector2(.5f, .5f);
        r.anchoredPosition = new Vector2(x, y);
        r.sizeDelta = new Vector2(width, height);
        return r;
    }

    private Text Label(string text, float x, float y, float width, int size = 30)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        Place(go, x, y, width, 54);
        var label = go.GetComponent<Text>();
        label.font = font; label.fontSize = size; label.color = Color.white;
        label.alignment = TextAnchor.MiddleCenter; label.text = text; label.raycastTarget = false;
        return label;
    }

    private void Title(string text, float x, float y, float width, int size)
    {
        var label = Label(text, x, y, width, size);
#if !UNITY_SERVER || UNITY_EDITOR
        MenuTheme.StyleTitle(label);
#endif
    }

    private void Action(string text, float x, float y, float width, UnityEngine.Events.UnityAction action)
    {
        if (buttonTemplate == null) return;
        var button = Instantiate(buttonTemplate, screen.transform);
        button.gameObject.name = text;
        Place(button.gameObject, x, y, width, 62);
        button.gameObject.SetActive(true);
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(action);
#if !UNITY_SERVER || UNITY_EDITOR
        if (text == "Back") MenuTheme.StyleBackButton(button);
        else MenuTheme.StyleButton(button);
#endif
        var label = button.GetComponentInChildren<Text>(true);
        if (label != null) { label.text = text; label.fontSize = 27; }
    }

    private void TextField(string objectName, string value, float x, float y, float width, Action<string> changed)
    {
        var input = Instantiate(menu.LocalNameTemplate, screen.transform);
        input.gameObject.name = objectName;
        Place(input.gameObject, x, y, width, 58);
        input.gameObject.SetActive(true);
        input.onValueChanged = new InputField.OnChangeEvent();
        input.onEndEdit = new InputField.EndEditEvent();
#if !UNITY_SERVER || UNITY_EDITOR
        MenuTheme.StyleInput(input);
#endif
        input.SetTextWithoutNotify(value);
        input.onValueChanged.AddListener(text => changed(text));
    }

    internal bool TryBack()
    {
        if (screen == null || screen.transform.Find("Back")?.GetComponent<Button>() is not Button back ||
            !back.isActiveAndEnabled || !back.IsInteractable()) return false;
        back.onClick.Invoke();
        return true;
    }

    private void Close()
    {
        party?.StopEditing();
        if (refreshRoutine != null) StopCoroutine(refreshRoutine);
        lan?.CancelFindGames();
        refreshRoutine = null;
        if (screen != null) Destroy(screen);
        screen = null;
        waitingForMembership = false;
        if (menu != null && menu.LocalMainMenu != null) menu.LocalMainMenu.SetActive(true);
    }

    private void Back(string target)
    {
        if (openingConnection) return;
        message = "";
        if (waitingForMembership && publicConnection && NetworkManager.Singleton?.IsListening == true)
            NetworkManager.Singleton.Shutdown();
        waitingForMembership = sendHostSettings = publicConnection = false;
        if (target == "") Close(); else Show(target);
    }

    private void Draw()
    {
        if (page == "play")
        {
            Title("PLAY GAME", 0, 320, 800, 48);
            Action("Online Game", 0, 160, 620, () => OpenParty("quick"));
            Action("Custom Game", 0, 60, 620, () => Back("custom"));
            Action("Back", 0, -300, 400, () => Back(""));
        }
        else if (page == "custom")
        {
            Title("CUSTOM GAME", 0, 320, 800, 48);
            Action("Start Custom Game", 0, 130, 620, () => {
                if (virtualPlayer) { message = "Start the game from Player 1."; Show("custom"); }
                else
                {
#if UNITY_EDITOR
                    simulation = false;
#endif
                    Back("host");
                }
            });
            Action("Browse Custom Games", 0, 30, 620, OpenBrowser);
#if UNITY_EDITOR
            if (CanOfferSimulation())
                Action("Simulation Tools", 0, -70, 620, () => { simulation = true; Back("host"); });
#endif
            Action("Back", 0, -300, 400, () => Back("play"));
        }
        else if (page == "party")
        {
            DrawParty();
        }
        else if (page == "join")
        {
            DrawBrowser();
        }
        else
        {
            DrawHost();
        }
        if (!string.IsNullOrEmpty(message)) CrystalText.Apply(Label(message, 0, -360, 1200, 24));
    }

    private void DrawBrowser()
    {
        Title("CUSTOM GAMES", 0, 355, 900, 48);
        if (Application.platform != RuntimePlatform.WebGLPlayer)
            Action(browseLan ? "Browse: LAN" : "Browse: Online", 0, 247, 450, () =>
            {
                browseLan = !browseLan;
                listings = Array.Empty<CustomLobbyListing>();
                lanListings = Array.Empty<LANController.LANGameInfo>();
                RefreshList();
            });
        if (browseLan)
        {
            TextField("LAN address", lanAddress, -215, -245, 515, value => lanAddress = value);
            Action("Connect by Address", 294, -245, 430, () =>
            {
                if (string.IsNullOrWhiteSpace(lanAddress)) { message = "Enter a LAN host address."; Show("join"); }
                else OpenParty("address");
            });
        }
        const int pageSize = 4;
        if (listings.Length == 0) CrystalText.Apply(Label("No joinable lobbies found.", 0, 65, 900, 26));
        for (int i = browserPage * pageSize; i < Mathf.Min(listings.Length, (browserPage + 1) * pageSize); i++)
        {
            int index = i;
            var listing = listings[i];
            string modeLabel = MatchRules.ModeLabel((MatchGameMode)listing.mode, listing.teamSize);
            Action($"{(selectedLobby == i ? "✓   " : "")}{listing.host}   ·   {modeLabel}   ·   " +
                $"{listing.occupied}/{listing.capacity}   ·   {listing.availableHumans} human open",
                0, 132 - (i % pageSize) * 67, 1250, () => { selectedLobby = index; Show("join"); });
        }
        Action("Refresh", -410, -180, 230, RefreshList);
        Action("Join Selected", 0, -180, 340, JoinSelected);
        if (listings.Length > pageSize)
            Action($"Page {browserPage + 1}/{(listings.Length + pageSize - 1) / pageSize}", 415, -180, 240,
                () => { browserPage = (browserPage + 1) % ((listings.Length + pageSize - 1) / pageSize); Show("join"); });
        Action("Back", 0, -310, 330, () => Back("custom"));
    }

    private void RefreshList()
    {
        if (lan == null || waitingForMembership) return;
        if (refreshRoutine != null) StopCoroutine(refreshRoutine);
        message = "Refreshing lobbies…";
        Show("join");
        if (browseLan)
        {
            lan.FindGames(result =>
            {
                if (screen == null || page != "join" || !browseLan || waitingForMembership) return;
                lanListings = result.ToArray();
                listings = Array.ConvertAll(lanListings, game => new CustomLobbyListing
                {
                    host = game.title, mode = game.mode, teamSize = game.teamSize,
                    occupied = game.playerCount, capacity = game.capacity == 0 ? 4 : game.capacity,
                    availableHumans = game.capacity == 0 ? Mathf.Max(0, 4 - game.playerCount) : game.availableHumans
                });
                selectedLobby = -1;
                browserPage = 0;
                message = "";
                Show("join");
            });
            return;
        }
        lan.CancelFindGames();
        refreshRoutine = StartCoroutine(lan.BrowseCustomLobbies((result, error) =>
        {
            if (screen == null || page != "join" || browseLan || waitingForMembership) return;
            listings = result;
            selectedLobby = -1;
            browserPage = 0;
            message = error ?? "";
            Show("join");
        }));
    }

    private void JoinSelected()
    {
        if (selectedLobby >= 0 && selectedLobby < listings.Length) OpenParty("join");
        else { message = "Select a lobby first."; Show("join"); }
    }

    private void OpenParty(string destination)
    {
        partyDestination = destination;
        Back("party");
    }

    private int PartyLimit() => partyDestination == "quick" ? 3 : LocalGameSession.MaxPlayers;

    private string PartyBackPage => partyDestination == "host" ? "host" :
        partyDestination == "quick" ? "play" : "join";

    private void DrawParty()
    {
        Title("LOCAL PARTY", 0, 365, 900, 46);
        Label("Press Confirm on a controller to join, or add keyboard and mouse.", 0, 270, 1200, 26);
        for (int i = 0; i < party.Count; i++)
        {
            int member = i;
            float y = 160 - i * 82;
            Label(party.DeviceLabel(i), -440, y, 420, 23);
            TextField("Player " + (i + 1) + " name", party.NameAt(i), 0, y, 460, value => party.SetName(member, value));
            Action("Remove", 405, y, 210, () => party.Remove(member));
        }
        Action("Add Keyboard and Mouse", -330, -205, 550, party.AddKeyboard);
        Action(partyDestination == "quick" ? "Find Match" : partyDestination == "host" ? "Open Lobby" : "Join Lobby",
            330, -205, 500, ConfirmParty);
        Action("Back", 0, -306, 330, () => Back(PartyBackPage));
    }

    private void ConfirmParty()
    {
        if (waitingForMembership || openingConnection) return;
        bool host = partyDestination == "host";
        int humans = Array.FindAll(SelectedRoster(botsOnly: false), slot => slot == MatchRules.Human).Length;
        bool spectating = host && humans == 0;
        int minimum = spectating ? 0 : 1;
        int maximum = host ? Mathf.Min(humans, PartyLimit()) : PartyLimit();
        if (partyDestination == "join" && selectedLobby >= 0)
            maximum = Mathf.Min(maximum, listings[selectedLobby].availableHumans);
        if (host && hostConnection == Connection.Local) minimum = maximum = humans;

        if (!spectating && (maximum > PartyLimit() || !party.CanEnter(minimum, maximum)))
        {
            message = minimum == maximum
                ? $"This setup needs {minimum} named local players with paired devices. Adjust the human slots or your party."
                : $"This game can accept {minimum}–{maximum} local players. Check names and devices.";
            Show("party");
            return;
        }

        string[] names = spectating ? Array.Empty<string>() : party.Names();
        playerName = names.Length > 0 ? names[0] : "Spectator";
        lan.SetPlayerName(playerName);
        if (host && hostConnection != Connection.Online)
        {
            openingConnection = true;
            message = "Opening lobby…";
            Show("party");
            StartCoroutine(lan.StartCustomHost(hostConnection == Connection.Local, names, started =>
            {
                openingConnection = false;
                if (started) WaitForLobby("party", "Opening lobby…", isPublic: true, configure: true);
                else { message = "Could not start the local host. Close any active game first."; Show("party"); }
            }));
            return;
        }

        openingConnection = true;
        message = "Connecting…";
        Show("party");
        StartCoroutine(ConnectParty(names));
    }

    private System.Collections.IEnumerator ConnectParty(string[] names)
    {
        yield return lan.ReleaseIdleEditorHost();
        openingConnection = false;
        bool host = partyDestination == "host";
        bool quick = partyDestination == "quick";
        bool connected;
        if (quick) connected = lan.JoinOnline(names);
        else if (host) connected = lan.ConnectPublicCustomLobby(null, names);
        else if (partyDestination == "address") connected = lan.JoinGame(lanAddress, lan.DefaultLanPort, names);
        else if (browseLan)
        {
            var entry = lanListings[selectedLobby];
            connected = lan.JoinGame(entry.ipAddress, entry.port, names);
        }
        else
        {
            var entry = listings[selectedLobby];
            if (string.IsNullOrEmpty(entry.id) && NetworkManager.Singleton?.IsConnectedClient == true)
            {
                var match = FindFirstObjectByType<MatchManager>();
                if (names.Length == 1 && match?.CustomAvailable == true)
                {
                    match.SubmitPlayerNameRpc(playerName);
                    WaitForLobby("party", "Joining lobby…", isPublic: false);
                    yield break;
                }
                connected = false;
            }
            else connected = !string.IsNullOrEmpty(entry.id) && lan.ConnectPublicCustomLobby(entry.id, names);
        }

        if (connected) WaitForLobby("party", quick ? "Finding a match…" : "Joining lobby…", isPublic: true, configure: host);
        else { message = "Could not start the connection. Check for an active game or try again."; Show("party"); }
    }

    private void WaitForLobby(string target, string status, bool isPublic, bool configure = false)
    {
        message = status;
        Show(target);
        publicConnection = isPublic;
        sendHostSettings = configure;
        sentJoinRequest = false;
        waitingForMembership = true;
        party.StopEditing();
        membershipDeadline = Time.unscaledTime + (isPublic ? 40f : 5f);
        foreach (var button in screen.GetComponentsInChildren<Button>())
            if (button.name != "Back") button.interactable = false;
        foreach (var input in screen.GetComponentsInChildren<InputField>())
            input.interactable = false;
    }

    private void DrawHost()
    {
        Title(
#if UNITY_EDITOR
            simulation ? "SIMULATION TOOLS" :
#endif
            "START CUSTOM GAME", 0, 430, 1100, 42);
#if UNITY_EDITOR
        if (!simulation)
#endif
        {
            Action("Connection: " + (hostConnection == Connection.Lan ? "LAN" : hostConnection.ToString()), 0, 345, 560, () =>
            {
                if (Application.platform == RuntimePlatform.WebGLPlayer)
                    hostConnection = Connection.Online;
                else hostConnection = (Connection)(((int)hostConnection + 1) % 3);
                Show("host");
            });
        }
        Title("ARENAS", -410, 200, 420, 28);
        for (int i = 0; i < scenes.Length; i++)
        {
            int index = i;
            bool available = SceneUtility.GetBuildIndexByScenePath("Assets/Scenes/" + scenes[i] + ".unity") >= 0;
            Action((selected[i] ? "✓  " : "○  ") + names[i] + (available ? "" : " (unavailable)"),
                -410, 134 - i * 65, 440, () => {
                    if (available) selected[index] = !selected[index];
                    else message = "This arena is not enabled in the active build profile.";
                    Show(page);
                });
        }
        bool botsOnly = false;
#if UNITY_EDITOR
        botsOnly = simulation;
#endif
        Title(botsOnly ? "SIMULATION OPTIONS" : "MATCH OPTIONS", 390, 210, 690, 28);
        Action(MatchRules.ModeLabel(mode, teamSize), 390, 145, 530, () =>
        {
            mode = mode == MatchGameMode.TeamFight ? MatchGameMode.FreeForAll : MatchGameMode.TeamFight;
            Show("host");
        });
        Action(mode == MatchGameMode.TeamFight ? $"Team size: {teamSize}v{teamSize}" : "Lobby size: " + capacity,
            390, 72, 530, () =>
            {
                if (mode == MatchGameMode.TeamFight) teamSize = teamSize == 4 ? 2 : teamSize + 1;
                else capacity = capacity == 4 ? 2 : capacity + 1;
                Show("host");
            });

        var roster = botsOnly ? simulationSlots : customSlots;
        int count = mode == MatchGameMode.TeamFight ? teamSize * 2 : capacity;
        for (int i = 0; i < count; i++)
        {
            int slot = i;
            int team = MatchRules.TeamForSlot(mode, teamSize, i);
            int row = team == 0 ? i : i % teamSize;
            float x = team == 0 ? 390 : team == 1 ? 220 : 566;
            // Resizing teams can move a saved Team 2 choice into another slot.
            if (roster[i] > 0 && !MatchRules.CharacterAllowed(roster[i], team))
                roster[i] = (int)PlayerVisual.OriginalCharacter((PlayerVisual.Character)roster[i]);
            string value = roster[i] == MatchRules.Human ? (hostConnection == Connection.Local ? "Local Human" : "Human / Open") :
                roster[i] == MatchRules.RandomBot ? "Random Bot" : PlayerVisual.CharacterName((PlayerVisual.Character)roster[i]) + " Bot";
            Action($"{(team > 0 ? "T" + team + " · " : "")}{row + 1}: {value}", x, -5 - row * 67,
                team == 0 ? 520 : 330, () =>
                {
                    int choice = roster[slot];
                    int next = MatchRules.NextCharacter(choice, team);
                    roster[slot] = choice == MatchRules.RandomBot
                        ? (botsOnly ? (int)PlayerVisual.Character.Eagle : MatchRules.Human)
                        : (next == MatchRules.Human ? MatchRules.RandomBot : next);
                    Show("host");
                });
        }
#if UNITY_EDITOR
        if (simulation)
        {
            Label("Rounds (10–100)", -415, -215, 410, 24);
            var input = Instantiate(menu.LocalNameTemplate, screen.transform);
            Place(input.gameObject, -415, -266, 300, 58);
            input.onValueChanged = new InputField.OnChangeEvent();
            input.onEndEdit = new InputField.EndEditEvent();
            input.contentType = InputField.ContentType.IntegerNumber;
            input.characterLimit = 3;
            if (input.placeholder is Text prompt) prompt.text = "Enter round count";
            MenuTheme.StyleInput(input);
            input.text = simulationRounds;
            input.onValueChanged.AddListener(value => simulationRounds = value);
            input.gameObject.SetActive(true);
            Action("Start Simulation", 315, -325, 455, StartSimulation);
        }
        else
#endif
        {
            Action("Crystals to win: " + wins, -409, -250, 440, () => { wins = wins % 3 + 1; Show("host"); });
            Action("Set Up Local Party", 315, -325, 455, OpenLobby);
        }
        Action("Back", -325, -325, 330, () => Back("custom"));
    }

    private int[] SelectedRoster(bool botsOnly)
    {
        int count = mode == MatchGameMode.TeamFight ? teamSize * 2 : capacity;
        var roster = new int[count];
        Array.Copy(botsOnly ? simulationSlots : customSlots, roster, count);
        return roster;
    }

    private void Update()
    {
        var network = NetworkManager.Singleton;
        var match = FindFirstObjectByType<MatchManager>();
        if (FindFirstObjectByType<SceneLoader>()?.ReturningToMenu == true) return;
        if (joinedWaitingLobby)
        {
            if (match != null && match.IsSpawned && match.CurrentPhase >= MatchManager.MatchPhase.LoadingArena)
                joinedWaitingLobby = false;
            else if (network?.IsConnectedClient != true || match == null || !match.HasLobbyMember(network.LocalClientId))
                ReturnFromLobby();
        }
        if (!waitingForMembership) return;

        if (network?.IsConnectedClient == true && match != null && match.IsSpawned)
        {
            if (sendHostSettings)
            {
                sendHostSettings = false;
                membershipDeadline = Time.unscaledTime + 5f;
                SendLobbySettings(match);
                sentJoinRequest = true;
            }
            else if (!sentJoinRequest)
            {
                match.SubmitPlayerNameRpc(playerName);
                sentJoinRequest = true;
            }
            if (match.HasLobbyMember(network.LocalClientId))
            {
                ShowJoinedLobby();
                return;
            }
        }

        if (Time.unscaledTime < membershipDeadline && (!publicConnection || network?.IsListening == true)) return;
        string reason = network?.DisconnectReason;
        if (publicConnection && network?.IsListening == true) StartCoroutine(CloseFailedConnection());
        publicConnection = sendHostSettings = false;
        message = !string.IsNullOrWhiteSpace(reason) ? reason :
            partyDestination == "host" ? "Could not open the lobby." : "Could not join. Check capacity and try again.";
        Show(page);
    }

    private System.Collections.IEnumerator CloseFailedConnection()
    {
        var network = NetworkManager.Singleton;
        network.Shutdown();
        while (network != null && network.IsListening) yield return null;
        lan?.ResetSession();
    }

    private void ShowJoinedLobby(bool trackMembership = true)
    {
        Close();
        joinedWaitingLobby = trackMembership;
        joinedFrom = partyDestination;
        menu.LocalMainMenu.SetActive(false);
    }

    private int SelectedArenaMask()
    {
        int arenaMask = 0;
        for (int i = 0; i < scenes.Length; i++)
            if (selected[i] && SceneUtility.GetBuildIndexByScenePath("Assets/Scenes/" + scenes[i] + ".unity") >= 0)
                arenaMask |= 1 << i;
        return arenaMask;
    }

#if UNITY_EDITOR
    private bool CanOfferSimulation() => !virtualPlayer && GameGlobals.Instance?.simulationMode == true &&
        lan?.IsLocalEditorSession == true;

    private void StartSimulation()
    {
        var match = FindFirstObjectByType<MatchManager>();
        int arenaMask = SelectedArenaMask();
        if (!int.TryParse(simulationRounds, out int rounds) || rounds < MatchManager.MinSimulationRounds ||
            rounds > MatchManager.MaxSimulationRounds)
            message = "Enter a round count from 10 to 100.";
        else if (arenaMask == 0) message = "Select at least one available arena.";
        else if (match == null || !match.StartSimulation(rounds, arenaMask, mode, teamSize, SelectedRoster(botsOnly: true)))
            message = "Could not start the simulation.";
        else
        {
            ShowJoinedLobby(trackMembership: false);
            return;
        }

        Show("host");
    }
#endif

    internal bool HasReturnPage => joinedFrom != null;
    internal bool CanPlayAgain => joinedFrom == "host" || joinedFrom == "quick";
    internal void RequestPlayAgain() => reopenParty = CanPlayAgain;

    internal void ReturnFromLobby()
    {
        joinedWaitingLobby = false;
        if (menu == null)
        {
            menu = FindFirstObjectByType<LANConnect>();
            if (menu == null) return;
            buttonTemplate = menu.LocalMainMenu.GetComponentInChildren<Button>(true);
        }
        string source = joinedFrom;
        joinedFrom = null;
        bool playAgain = reopenParty;
        reopenParty = false;
        if (source == "host" || source == "quick")
        {
            if (playAgain) OpenParty(source);
            else Back(source == "host" ? "host" : "play");
        }
        else OpenBrowser();
    }

    private void OpenLobby()
    {
        if (SelectedArenaMask() == 0)
        {
            message = "Select at least one available arena.";
            Show("host");
            return;
        }
        OpenParty("host");
    }

    private void SendLobbySettings(MatchManager match) =>
        match.CreateCustomLobbyRpc(playerName, wins, mode, teamSize, SelectedArenaMask(), SelectedRoster(botsOnly: false));
}
