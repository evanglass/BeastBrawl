using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Networking;
using System;
using System.Collections;
using System.Collections.Generic;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.Net;
using System.Net.Sockets;
using System.Text;
#endif

public class LANController : MonoBehaviour
{
    [SerializeField]
    private ushort port = 7777;

    [Serializable]
    private sealed class ServerPreset
    {
        public string name;
        public string baseUrl;
    }

    [SerializeField] private ServerPreset[] onlineServers =
    {
        new() { name = "Main Server", baseUrl = "https://129.146.35.223.sslip.io" },
        new() { name = "AWS Server", baseUrl = "https://server.daratsianakis.com" },
        new() { name = "Local Benchmark", baseUrl = "http://127.0.0.1:18774" }
    };

    internal const ushort OnlineProtocol = 1;
    internal const string ServerUnavailableMessage = "Game Servers Not Available";
    internal const string ServerUnavailableDetail = "Check your connection and/or try again later.";
    private const string ServerPreference = "FeralFighters.OnlineServer";
    private const float HealthCacheSeconds = 10f;

    internal enum ServerStatus { Unknown, Checking, Available, Unreachable, Incompatible }

    private readonly List<(string Name, Uri Base)> serverOptions = new();
    private int selectedServer;
    private int probingRevision = -1;
    private float checkedAt;
    private float responseMilliseconds;
    private bool commandLineServer;
    internal int ServerRevision { get; private set; }
    internal ServerStatus OnlineStatus { get; private set; }
    internal float ServerResponseMilliseconds => responseMilliseconds;
    internal string ServerName => serverOptions.Count == 0 ? "No Server Configured" : serverOptions[selectedServer].Name;
    internal Uri ServerBase => serverOptions.Count == 0 ? null : serverOptions[selectedServer].Base;
    internal bool CanChangeServer => !commandLineServer && serverOptions.Count > 1 &&
        (nm?.IsListening != true || (IsLocalEditorHost() && nm.IsHost && nm.ConnectedClientsIds.Count <= 1 &&
            FindFirstObjectByType<MatchManager>()?.CustomGame != true));

    [Serializable]
    private sealed class HealthResponse
    {
        public string status;
        public string service;
        public int protocol;
    }

    [SerializeField]
    private ushort dedicatedServerPort = 18774;

    [SerializeField]
    private ushort discoveryPort = 47777;

    [SerializeField]
    private float discoveryDuration = 2f;

    private const string discoveryRequest = "FERAL_FIGHTERS_DISCOVER_V1";
    private const string discoveryResponse = "FERAL_FIGHTERS_HOST_V1";

    private NetworkManager nm;
    private readonly HashSet<ulong> botWorkers = new();
    private string botWorkerToken;
    private ulong? customCreator;
    private readonly Dictionary<ulong, string[]> approvedParties = new();
    private readonly Dictionary<ulong, int> reservations = new();
    private const string PartyPrefix = "party:";
    private bool preparingCustomHost;
    internal bool IsOfflineHost { get; private set; }
    internal static bool HasExplicitLocalParty { get; private set; }

    [Serializable]
    private sealed class PartyPayload
    {
        public string[] names;
    }

    internal bool TryGetParty(ulong clientId, out string[] names) => approvedParties.TryGetValue(clientId, out names);
    internal void ForgetParty(ulong clientId)
    {
        approvedParties.Remove(clientId);
        reservations.Remove(clientId);
    }

    private void SetLocalParty(string[] names)
    {
        if (names?.Length == 0) names = null;
        HasExplicitLocalParty = names != null;
        nm.NetworkConfig.ConnectionData = names == null ? Array.Empty<byte>() :
            System.Text.Encoding.UTF8.GetBytes(PartyPrefix + JsonUtility.ToJson(new PartyPayload { names = names }));
    }

    private static bool ReadParty(byte[] bytes, out string[] names)
    {
        names = null;
        if (bytes == null || bytes.Length == 0) return true;
        if (bytes.Length > 640) return false;
        string payload = System.Text.Encoding.UTF8.GetString(bytes);
        if (!payload.StartsWith(PartyPrefix, StringComparison.Ordinal)) return false;
        try { names = JsonUtility.FromJson<PartyPayload>(payload.Substring(PartyPrefix.Length))?.names; }
        catch (ArgumentException) { return false; }
        return names != null && names.Length >= 1 && names.Length <= LocalGameSession.MaxPlayers &&
            Array.TrueForAll(names, MatchManager.ValidName);
    }

    internal bool IsBotWorker(ulong clientId) => botWorkers.Contains(clientId);

    internal List<ulong> GetConnectedBotWorkers()
    {
        var workers = new List<ulong>();
        foreach (ulong id in nm.ConnectedClientsIds)
            if (IsBotWorker(id)) workers.Add(id);
        return workers;
    }

    private Coroutine searchRoutine;

#if UNITY_EDITOR
    public const string LocalEditorScenePath = "Assets/NGO_Minimal_Setup/NGO_Setup.unity";
    internal bool IsLocalEditorSession { get; private set; }
    private bool virtualPlayer;
    private bool editorHarnessHosting;
#endif
    internal ushort DefaultLanPort => port;
    public bool CustomLobbyMode { get; private set; }

    public string PlayerName { get; private set; } = "";

    public bool SetPlayerName(string playerName)
    {
        if (string.IsNullOrWhiteSpace(playerName))
            return false;

        playerName = playerName.Trim();
        if (playerName.Length > 20 || playerName.IndexOfAny(new[] { '\r', '\n', '<', '>' }) >= 0)
            return false;

        PlayerName = playerName;
        return true;
    }

#if !UNITY_WEBGL || UNITY_EDITOR
    private UdpClient discoveryHost;
    private UdpClient discoveryClient;
#endif

    public struct LANGameInfo
    {
        public string ipAddress;
        public ushort port;
        public string title;
        public int playerCount;
        public int capacity;
        public int availableHumans;
        public int mode;
        public int teamSize;
    }

    [Serializable]
    private class DiscoveryResponse
    {
        public string protocol;
        public ushort port;
        public string title;
        public int playerCount;
        public int capacity;
        public int availableHumans;
        public int mode;
        public int teamSize;
    }

    private void Awake()
    {
        LoadServerPresets();
        ConfigureNetworking();
    }

    private void ConfigureNetworking()
    {
        nm = NetworkManager.Singleton;

        if (nm != null && !nm.IsListening)
        {
            nm.NetworkConfig.ProtocolVersion = OnlineProtocol;
            nm.NetworkConfig.ConnectionApproval = true;
            nm.ConnectionApprovalCallback = ApproveConnection;
            nm.OnClientDisconnectCallback -= ForgetParty;
            nm.OnClientDisconnectCallback += ForgetParty;
        }
    }

    private void Start()
    {
#if UNITY_EDITOR
        if (gameObject.scene.path == LocalEditorScenePath && gameObject.scene == SceneManager.GetActiveScene())
        {
            IsLocalEditorSession = true;
            virtualPlayer = Array.IndexOf(Environment.GetCommandLineArgs(), "--virtual-project-clone") >= 0;
            Application.runInBackground = true;
            StartCoroutine(RunLocalEditorSession());
        }
#elif UNITY_SERVER
        ConfigureNetworking();
        if (nm == null)
        {
            Debug.LogError("Cannot start the dedicated server: no NetworkManager was found.");
            return;
        }

        UnityTransport transport = nm.GetComponent<UnityTransport>();
        if (transport == null)
        {
            Debug.LogError("Cannot start the dedicated server: no UnityTransport was found.");
            return;
        }

        transport.UseWebSockets = true;
        transport.UseEncryption = false;
        string[] args = Environment.GetCommandLineArgs();
        CustomLobbyMode = Array.IndexOf(args, "-custom-games") >= 0;
        botWorkerToken = Environment.GetEnvironmentVariable("FERAL_BOT_WORKER_TOKEN");
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == "-port" && ushort.TryParse(args[i + 1], out ushort roomPort) && roomPort > 0)
                dedicatedServerPort = roomPort;
        transport.SetConnectionData("127.0.0.1", dedicatedServerPort, "127.0.0.1");
        if (Array.IndexOf(args, "-bot-worker") >= 0)
        {
            if (string.IsNullOrEmpty(botWorkerToken))
            {
                Debug.LogError("Bot worker requires FERAL_BOT_WORKER_TOKEN.");
                return;
            }
            nm.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(botWorkerToken);
            if (!nm.StartClient()) Debug.LogError("Could not start the bot worker.");
            return;
        }

        if (!nm.StartServer())
            Debug.LogError("Could not start the dedicated server.");
        else if (CustomLobbyMode)
        {
            nm.SceneManager.SetClientSynchronizationMode(UnityEngine.SceneManagement.LoadSceneMode.Additive);
            nm.OnClientDisconnectCallback += clientId =>
            {
                if (clientId == customCreator) customCreator = null;
            };
        }
#endif
    }

    private void LoadServerPresets()
    {
#if !UNITY_SERVER || UNITY_EDITOR
        foreach (var preset in onlineServers ?? Array.Empty<ServerPreset>())
            if (preset != null && TryServerUrl(preset.baseUrl, out var url) && !serverOptions.Exists(item => item.Base.Equals(url)))
                serverOptions.Add((string.IsNullOrWhiteSpace(preset.name) ? url.Host : preset.name, url));

        string saved = PlayerPrefs.GetString(ServerPreference, "");
        int preferred = serverOptions.FindIndex(item => item.Base.AbsoluteUri == saved);
        if (preferred >= 0) selectedServer = preferred;

        string[] args = Environment.GetCommandLineArgs();
        int urlArgument = Array.IndexOf(args, "-feral-server-url");
        Uri overrideUrl = null;
        if (urlArgument >= 0 && urlArgument + 1 < args.Length)
            TryServerUrl(args[urlArgument + 1], out overrideUrl);
        else
        {
            int endpoint = Array.IndexOf(args, "-custom-endpoint");
            if (endpoint >= 0 && endpoint + 2 < args.Length &&
                ushort.TryParse(args[endpoint + 2], out ushort port) && port != 0)
                TryServerUrl($"https://{args[endpoint + 1]}:{port}/", out overrideUrl);
        }
        if (overrideUrl != null)
        {
            serverOptions.Add(("Command-Line Server", overrideUrl));
            selectedServer = serverOptions.Count - 1;
            commandLineServer = true;
        }
#endif
    }

    private static bool TryServerUrl(string value, out Uri result)
    {
        result = null;
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var url) || url.Host.Length == 0 ||
            url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0 || url.Port < 1) return false;
        bool allowed = url.Scheme == Uri.UriSchemeHttps;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        allowed |= url.Scheme == Uri.UriSchemeHttp &&
            (url.Host == "127.0.0.1" || url.Host == "localhost") &&
            Application.platform != RuntimePlatform.WebGLPlayer;
#endif
        if (!allowed) return false;
        result = new Uri(url.AbsoluteUri.TrimEnd('/') + "/");
        return true;
    }

    internal void CycleServer()
    {
        if (!CanChangeServer) return;
        selectedServer = (selectedServer + 1) % serverOptions.Count;
        PlayerPrefs.SetString(ServerPreference, ServerBase.AbsoluteUri);
        PlayerPrefs.Save();
        ServerRevision++;
        OnlineStatus = ServerStatus.Unknown;
    }

    internal void WarmOnlineAvailability()
    {
        if (ServerBase != null)
            StartCoroutine(CheckOnlineAvailability(null));
    }

    internal IEnumerator CheckOnlineAvailability(Action<bool> completed, bool refresh = false)
    {
        int revision = ServerRevision;
        Uri server = ServerBase;
        if (server == null)
        {
            OnlineStatus = ServerStatus.Unreachable;
            completed?.Invoke(false);
            yield break;
        }
        if (probingRevision != revision)
        {
            float cache = OnlineStatus == ServerStatus.Available ? HealthCacheSeconds : 2f;
            if (!refresh && OnlineStatus != ServerStatus.Unknown && Time.realtimeSinceStartup - checkedAt < cache)
            {
                completed?.Invoke(OnlineStatus == ServerStatus.Available);
                yield break;
            }
            probingRevision = revision;
            StartCoroutine(ProbeOnline(server, revision));
        }
        while (probingRevision == revision && ServerRevision == revision) yield return null;
        completed?.Invoke(ServerRevision == revision && OnlineStatus == ServerStatus.Available);
    }

    private IEnumerator ProbeOnline(Uri server, int revision)
    {
        OnlineStatus = ServerStatus.Checking;
        float started = Time.realtimeSinceStartup;
        using var request = UnityWebRequest.Get(new Uri(server, "health").AbsoluteUri);
        request.timeout = 3;
        request.redirectLimit = 0;
        var status = ServerStatus.Unreachable;
        UnityWebRequestAsyncOperation operation = null;
        try { operation = request.SendWebRequest(); }
        catch (InvalidOperationException) { }
        if (operation != null)
        {
            yield return operation;
            if (request.result == UnityWebRequest.Result.Success)
            {
                status = ServerStatus.Incompatible;
                try
                {
                    var health = JsonUtility.FromJson<HealthResponse>(request.downloadHandler.text);
                    if (health?.status == "ok" && health.service == "feral-matchmaker" && health.protocol == OnlineProtocol)
                        status = ServerStatus.Available;
                }
                catch (ArgumentException) { }
            }
        }

        if (probingRevision == revision) probingRevision = -1;
        if (revision != ServerRevision) yield break;
        checkedAt = Time.realtimeSinceStartup;
        responseMilliseconds = (checkedAt - started) * 1000f;
        OnlineStatus = status;
    }

    private bool OnlineReady => OnlineStatus == ServerStatus.Available &&
        Time.realtimeSinceStartup - checkedAt <= HealthCacheSeconds && ServerBase != null;

    private bool ConfigureOnlineTransport(string path, string[] names)
    {
        ConfigureNetworking();
        if (!OnlineReady || nm == null || nm.IsListening || !nm.TryGetComponent(out UnityTransport transport))
            return false;

        Uri route = new(ServerBase, path);
        CancelFindGames();
        transport.UseWebSockets = true;
        transport.UseEncryption = route.Scheme == Uri.UriSchemeHttps;
        if (transport.UseEncryption) transport.SetClientSecrets(route.IdnHost);
        transport.SetConnectionData(route.IdnHost, (ushort)route.Port);
        transport.ConnectionData.WebSocketPath = PartyPath(route.AbsolutePath, names);
        SetLocalParty(names);
        return true;
    }

    internal bool CanConfigureCustomLobby(ulong clientId) =>
        !IsBotWorker(clientId) && (nm.IsHost ? clientId == NetworkManager.ServerClientId : customCreator == clientId);

    [Serializable]
    private sealed class CustomLobbyList
    {
        public CustomLobbyListing[] lobbies;
    }

    internal bool UsesEditorLobbyBrowser
    {
        get
        {
#if UNITY_EDITOR
            return IsLocalEditorSession && virtualPlayer;
#else
            return false;
#endif
        }
    }

    internal IEnumerator BrowseCustomLobbies(Action<CustomLobbyListing[], string> completed)
    {
#if UNITY_EDITOR
        if (IsLocalEditorSession && virtualPlayer)
        {
            var match = FindFirstObjectByType<MatchManager>();
            if (nm != null && nm.IsConnectedClient && match != null && match.CustomAvailable &&
                match.AvailableHumanSlots > 0)
                completed(new[] { new CustomLobbyListing
                {
                    host = match.HostName, mode = (int)match.GameMode, teamSize = match.TeamSize,
                    occupied = match.PlayerCount, capacity = match.RequiredPlayers,
                    availableHumans = match.AvailableHumanSlots
                } }, null);
            else completed(Array.Empty<CustomLobbyListing>(), null);
            yield break;
        }
#endif
        Uri server = ServerBase;
        if (!OnlineReady)
        {
            completed(Array.Empty<CustomLobbyListing>(), ServerUnavailableMessage);
            yield break;
        }
        using var request = UnityWebRequest.Get(new Uri(server, "custom/lobbies").AbsoluteUri);
        request.timeout = 5;
        request.redirectLimit = 0;
        yield return request.SendWebRequest();
        if (request.result != UnityWebRequest.Result.Success)
        {
            completed(Array.Empty<CustomLobbyListing>(), ServerUnavailableMessage);
            yield break;
        }

        try
        {
            var result = JsonUtility.FromJson<CustomLobbyList>(request.downloadHandler.text);
            completed(result?.lobbies ?? Array.Empty<CustomLobbyListing>(), null);
        }
        catch (ArgumentException)
        {
            completed(Array.Empty<CustomLobbyListing>(), "The lobby service returned an invalid list.");
        }
    }

    internal bool ConnectPublicCustomLobby(string lobbyId, string[] names = null)
    {
        if (lobbyId != null && !Guid.TryParse(lobbyId, out _)) return false;
        string path = lobbyId == null ? "custom/host" : "custom/join/" + lobbyId;
        return ConfigureOnlineTransport(path, names) && nm.StartClient();
    }

    private static string PartyPath(string path, string[] names) =>
        names == null || names.Length <= 1 ? path : path + "?party=" + names.Length;

    private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        ulong id = request.ClientNetworkId;
        bool localHost = id == NetworkManager.ServerClientId;
        var match = FindFirstObjectByType<MatchManager>();
        bool acceptsPlayers = match == null || !match.IsSpawned ||
            match.CurrentPhase == MatchManager.MatchPhase.Lobby ||
            match.CurrentPhase == MatchManager.MatchPhase.LobbyCountdown;
        bool worker = !IsOfflineHost && CustomLobbyMode && !string.IsNullOrEmpty(botWorkerToken) &&
            request.Payload != null && System.Text.Encoding.UTF8.GetString(request.Payload) == botWorkerToken;
        var workers = GetConnectedBotWorkers();
        botWorkers.RemoveWhere(workerId => !workers.Contains(workerId));
        string[] party = null;
        bool valid = worker || ReadParty(request.Payload, out party);
        int requested = party?.Length ?? 1;
        int reserved = 0;
        int unregistered = 0;
        foreach (var entry in reservations)
        {
            if (entry.Key == id) continue;
            reserved += entry.Value;
            if (match?.HasLobbyMember(entry.Key) != true) unregistered += entry.Value;
        }

        bool roomAvailable;
        if (IsOfflineHost) roomAvailable = localHost;
        else if (worker) roomAvailable = workers.Count < 3;
        else if (!CustomLobbyMode) roomAvailable = requested <= 3 && reserved + requested <= 4;
        else if (match != null && match.CustomGame)
            roomAvailable = match.CustomAvailable && requested <= match.AvailableHumanSlots - unregistered;
        else roomAvailable = localHost || (nm.IsHost
            ? IsLocalEditorHost() && reserved + requested <= MatchRules.MaxSlots
            : !customCreator.HasValue);

        response.Approved = valid && acceptsPlayers && roomAvailable;
        response.CreatePlayerObject = response.Approved && !CustomLobbyMode && party == null;
        response.Pending = false;
        if (!response.Approved)
        {
            response.Reason = !valid ? "Invalid local party." :
                acceptsPlayers ? "The lobby does not have room for your party." : "This game has already started.";
            return;
        }

        if (!worker) reservations[id] = requested;
        if (party != null) approvedParties[id] = party;
        if (CustomLobbyMode && !localHost && !nm.IsHost && !worker && !customCreator.HasValue)
            customCreator = id;
        if (worker) botWorkers.Add(id);
    }

    private bool IsLocalEditorHost()
    {
#if UNITY_EDITOR
        return editorHarnessHosting;
#else
        return false;
#endif
    }

    internal IEnumerator ReleaseIdleEditorHost()
    {
#if UNITY_EDITOR
        if (IsLocalEditorSession && !virtualPlayer && nm != null && nm.IsHost && nm.IsListening &&
            !IsOfflineHost && nm.ConnectedClientsIds.Count <= 1 &&
            FindFirstObjectByType<MatchManager>()?.CustomGame != true)
        {
            nm.Shutdown();
            while (nm.IsListening) yield return null;
            ResetSession();
        }
#endif
        yield break;
    }

    internal IEnumerator StartCustomHost(bool offline, string[] names, Action<bool> completed)
    {
        ConfigureNetworking();
        if (preparingCustomHost || nm == null)
        {
            completed(false);
            yield break;
        }

        preparingCustomHost = true;
#if UNITY_EDITOR
        if (IsLocalEditorSession && nm.IsHost && nm.IsListening)
        {
            var match = FindFirstObjectByType<MatchManager>();
            if (virtualPlayer || match?.CustomGame == true || nm.ConnectedClientsIds.Count > 1)
            {
                preparingCustomHost = false;
                completed(false);
                yield break;
            }
            nm.Shutdown();
            while (nm.IsListening) yield return null;
        }
#endif
        ConfigureNetworking();
        if (nm.IsListening || !nm.TryGetComponent(out UnityTransport transport))
        {
            preparingCustomHost = false;
            completed(false);
            yield break;
        }

        IsOfflineHost = offline;
        CustomLobbyMode = true;
        approvedParties.Clear();
        reservations.Clear();
        SetLocalParty(names);
        transport.UseWebSockets = false;
        transport.UseEncryption = false;
        transport.SetConnectionData(true, "127.0.0.1", offline ? (ushort)0 : port,
            offline ? "127.0.0.1" : "0.0.0.0");
        bool started = nm.StartHost();
        if (started)
        {
            nm.SceneManager.SetClientSynchronizationMode(LoadSceneMode.Additive);
            nm.SceneManager.VerifySceneBeforeLoading = (_, scene, _) => scene != "MainMenu";
            // The NGO host can bypass approval for its own connection.
            if (names.Length > 0) approvedParties[NetworkManager.ServerClientId] = names;
            reservations[NetworkManager.ServerClientId] = Mathf.Max(1, names.Length);
            if (!offline) StartDiscoveryHost();
        }
        else ResetSession();
        preparingCustomHost = false;
        completed(started);
    }

    internal void ResetSession()
    {
        IsOfflineHost = false;
        CustomLobbyMode = false;
        approvedParties.Clear();
        reservations.Clear();
        customCreator = null;
#if UNITY_EDITOR
        editorHarnessHosting = false;
#endif
        if (nm != null) SetLocalParty(null);
    }

    public void HostGame()
    {
        ConfigureNetworking();
        if (nm == null)
        {
            Debug.LogWarning("No NetworkManager is available for LAN hosting.");
            return;
        }

        ResetSession();
        UnityTransport transport = nm.GetComponent<UnityTransport>();
        transport.UseWebSockets = false;
        transport.UseEncryption = false;
        transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
        
        bool started = nm.StartHost();
        if (started)
        {
            StartDiscoveryHost();
        }
        else
        {
            Debug.LogWarning("Could not start LAN host.");
        }
    }

#if UNITY_EDITOR
    internal void OpenLocalPlayMenu()
    {
        var ui = GetComponent<LocalCustomGameUI>();
        if (ui == null) ui = gameObject.AddComponent<LocalCustomGameUI>();
        ui.Open(virtualPlayer);
    }

    private IEnumerator RunLocalEditorSession()
    {
        // Let NGO_Setup finish startup, including SceneLoader's local menu.
        yield return null;
        var sceneLoader = FindFirstObjectByType<SceneLoader>();
        bool wasConnected = false;
        var retry = new WaitForSecondsRealtime(1f);

        while (sceneLoader != null && NetworkManager.Singleton != null)
        {
            var network = NetworkManager.Singleton;
            if (virtualPlayer && !network.IsListening && wasConnected)
            {
                wasConnected = false;
                sceneLoader.ReturnToMenu();
            }
            wasConnected |= network.IsConnectedClient;

            if (!network.IsListening && !sceneLoader.ReturningToMenu && !preparingCustomHost && !IsOfflineHost &&
                GetComponent<LocalCustomGameUI>()?.IsOpen != true)
            {
                if (virtualPlayer) JoinGame("127.0.0.1");
                else if (HostLocalTest())
                {
                    network.SceneManager.SetClientSynchronizationMode(LoadSceneMode.Additive);
                    network.SceneManager.VerifySceneBeforeLoading = (_, scene, _) => scene != "MainMenu";
                }
            }

            yield return retry;
        }
    }

    private bool HostLocalTest()
    {
        ConfigureNetworking();
        if (nm == null || nm.IsListening) return false;
        var transport = nm.GetComponent<UnityTransport>();
        if (transport == null) return false;
        transport.UseWebSockets = false;
        transport.UseEncryption = false;
        transport.SetConnectionData("127.0.0.1", port, "127.0.0.1");
        ResetSession();
        CustomLobbyMode = true;
        editorHarnessHosting = true;
        if (nm.StartHost()) return true;
        ResetSession();
        return false;
    }
#endif

    public bool JoinGame(string ipAddress)
    {
        return JoinGame(ipAddress, port);
    }

    public bool JoinOnline() => JoinOnline(null);

    internal bool JoinOnline(string[] names) => ConfigureOnlineTransport("", names) && nm.StartClient();

    public bool JoinGame(string ipAddress, ushort gamePort) => JoinGame(ipAddress, gamePort, null);

    internal bool JoinGame(string ipAddress, ushort gamePort, string[] names)
    {
        if (Application.platform == RuntimePlatform.WebGLPlayer)
        {
            Debug.LogWarning("LAN games are not available in Web builds.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(ipAddress) || gamePort == 0)
        {
            Debug.LogWarning("Enter a host address and a valid port.");
            return false;
        }

        ConfigureNetworking();
        if (nm == null || nm.IsListening)
        {
            Debug.LogWarning("Cannot join while networking is unavailable or already running.");
            return false;
        }

        UnityTransport transport = nm.GetComponent<UnityTransport>();
        if (transport == null)
        {
            Debug.LogWarning("No UnityTransport is available for LAN joining.");
            return false;
        }

        CancelFindGames();
        transport.UseWebSockets = false;
        transport.UseEncryption = false;
        transport.SetConnectionData(ipAddress.Trim(), gamePort);
        transport.ConnectionData.WebSocketPath = "/";
        SetLocalParty(names);
        bool started = nm.StartClient();
        if (!started)
            Debug.LogWarning("Could not start LAN client.");
        return started;
    }

    public void FindGames(Action<List<LANGameInfo>> onComplete)
    {
        CancelFindGames();
        searchRoutine = StartCoroutine(SearchForGames(onComplete));
    }

    public void CancelFindGames()
    {
        if (searchRoutine != null)
            StopCoroutine(searchRoutine);
        searchRoutine = null;
#if !UNITY_WEBGL || UNITY_EDITOR
        discoveryClient?.Close();
        discoveryClient = null;
#endif
    }

    private void StartDiscoveryHost()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        discoveryHost?.Close();
        discoveryHost = null;
        try
        {
            discoveryHost = new UdpClient(discoveryPort);
        }
        catch (SocketException exception)
        {
            Debug.LogWarning($"Could not start LAN discovery: {exception.Message}");
        }
#endif
    }

    private void Update()
    {
#if !UNITY_WEBGL || UNITY_EDITOR
        if (discoveryHost == null)
            return;

        if (nm == null || !nm.IsHost || !nm.IsListening)
        {
            discoveryHost.Close();
            discoveryHost = null;
            return;
        }

        try
        {
            for (int i = 0; i < 64 && discoveryHost.Available > 0; i++)
            {
                IPEndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                byte[] request = discoveryHost.Receive(ref sender);
                if (Encoding.UTF8.GetString(request) != discoveryRequest)
                    continue;

                var match = FindFirstObjectByType<MatchManager>();
                if (IsOfflineHost || (CustomLobbyMode && match?.CustomAvailable != true)) continue;
                DiscoveryResponse response = new DiscoveryResponse
                {
                    protocol = discoveryResponse,
                    port = port,
                    title = match?.CustomGame == true ? match.HostName : "Feral Fighters",
                    playerCount = match?.PlayerCount ?? nm.ConnectedClients.Count,
                    capacity = match?.RequiredPlayers ?? 4,
                    availableHumans = match?.CustomGame == true ? match.AvailableHumanSlots :
                        Mathf.Max(0, 4 - (match?.PlayerCount ?? 0)),
                    mode = (int)(match?.GameMode ?? MatchGameMode.FreeForAll),
                    teamSize = match?.TeamSize ?? 2
                };
                byte[] message = Encoding.UTF8.GetBytes(JsonUtility.ToJson(response));
                discoveryHost.Send(message, message.Length, sender);
            }
        }
        catch (SocketException exception)
        {
            Debug.LogWarning($"LAN discovery host stopped: {exception.Message}");
            discoveryHost.Close();
            discoveryHost = null;
        }
#endif
    }

    private IEnumerator SearchForGames(Action<List<LANGameInfo>> onComplete)
    {
        List<LANGameInfo> games = new List<LANGameInfo>();
        yield return null;
#if !UNITY_WEBGL || UNITY_EDITOR
        try
        {
            discoveryClient = new UdpClient(0);
            discoveryClient.EnableBroadcast = true;
            byte[] request = Encoding.UTF8.GetBytes(discoveryRequest);
            discoveryClient.Send(request, request.Length, new IPEndPoint(IPAddress.Broadcast, discoveryPort));
        }
        catch (SocketException exception)
        {
            Debug.LogWarning($"Could not search for LAN games: {exception.Message}");
            discoveryClient?.Close();
            discoveryClient = null;
        }

        float endTime = Time.realtimeSinceStartup + Mathf.Max(0f, discoveryDuration);
        while (discoveryClient != null && Time.realtimeSinceStartup < endTime)
        {
            try
            {
                for (int i = 0; i < 64 && discoveryClient.Available > 0; i++)
                {
                    IPEndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                    byte[] message = discoveryClient.Receive(ref sender);
                    DiscoveryResponse response = JsonUtility.FromJson<DiscoveryResponse>(Encoding.UTF8.GetString(message));
                    if (response == null || response.protocol != discoveryResponse || response.port == 0)
                        continue;

                    string address = sender.Address.ToString();
                    if (games.Exists(game => game.ipAddress == address && game.port == response.port))
                        continue;

                    games.Add(new LANGameInfo
                    {
                        ipAddress = address,
                        port = response.port,
                        title = response.title,
                        playerCount = response.playerCount,
                        capacity = response.capacity,
                        availableHumans = response.availableHumans,
                        mode = response.mode,
                        teamSize = response.teamSize
                    });
                }
            }
            catch (SocketException exception)
            {
                Debug.LogWarning($"LAN search stopped: {exception.Message}");
                discoveryClient.Close();
                discoveryClient = null;
            }
            catch (ArgumentException)
            {
                // Ignore malformed discovery responses.
            }
            yield return null;
        }

        discoveryClient?.Close();
        discoveryClient = null;
#else
        Debug.LogWarning("LAN discovery is not available in Web builds.");
        yield return null;
#endif
        searchRoutine = null;
        onComplete?.Invoke(games);
    }

    private void OnDestroy()
    {
        CancelFindGames();
#if !UNITY_WEBGL || UNITY_EDITOR
        discoveryHost?.Close();
        discoveryHost = null;
#endif
    }
}
