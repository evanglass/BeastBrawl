#if DEVELOPMENT_BUILD && !UNITY_SERVER && !UNITY_EDITOR && !UNITY_WEBGL
using System;
using System.Collections;
using System.IO;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

internal sealed class BenchmarkNetworkClient : MonoBehaviour
{
    [Serializable]
    private sealed class ClientState
    {
        public string phase = "Starting";
        public string room;
        public string error;
        public int commands;
    }

    private readonly ClientState state = new();
    private string statePath;
    private string nameTag;
    private int fighterIndex;
    private float nextReport;
    private double nextInput;
    private double nextReady;
    private int inputStep;
    private MatchManager match;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Launch()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-feral-benchmark-client");
        if (index < 0) return;
        if (!Application.isBatchMode || index + 3 >= args.Length ||
            !int.TryParse(args[index + 3], out int fighterIndex) || fighterIndex < 0 || fighterIndex >= 16)
        {
            Debug.LogError("Benchmark client requires batch mode, a player name, state path and fighter index.");
            Application.Quit(2);
            return;
        }

        var root = new GameObject("Benchmark network client");
        DontDestroyOnLoad(root);
        var client = root.AddComponent<BenchmarkNetworkClient>();
        client.nameTag = args[index + 1];
        client.statePath = Path.GetFullPath(args[index + 2]);
        client.fighterIndex = fighterIndex;
        client.StartCoroutine(client.Connect());
    }

    private IEnumerator Connect()
    {
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        AudioListener.volume = 0;
        Publish();
        var lan = FindFirstObjectByType<LANController>();
        Uri endpoint = lan?.ServerBase;
        if (endpoint == null || endpoint.Scheme != Uri.UriSchemeHttp ||
            endpoint.Host != "127.0.0.1" || endpoint.AbsolutePath != "/")
        {
            Fail("Benchmark clients require an HTTP loopback endpoint on 127.0.0.1.");
            yield break;
        }

        bool available = false;
        yield return lan.CheckOnlineAvailability(result => available = result);
        if (!available || !lan.SetPlayerName(nameTag) || !lan.JoinOnline())
        {
            Fail("Could not join the local benchmark matchmaker.");
            yield break;
        }

        var network = NetworkManager.Singleton;
        network.OnClientDisconnectCallback += id =>
        {
            if (id == network.LocalClientId || !network.IsConnectedClient)
                Fail(string.IsNullOrWhiteSpace(network.DisconnectReason) ? "Disconnected from the room." : network.DisconnectReason);
        };
    }

    private void Update()
    {
        if (string.IsNullOrEmpty(statePath) || !string.IsNullOrEmpty(state.error)) return;
        var network = NetworkManager.Singleton;
        if (network != null && network.IsConnectedClient)
        {
            if (match == null) match = FindFirstObjectByType<MatchManager>();
            if (match != null && match.IsSpawned)
            {
                state.phase = match.CurrentPhase.ToString();
                var fighter = network.LocalClient?.PlayerObject;
                if (fighter != null && fighter.TryGetComponent(out PlayerInput input) && input.enabled)
                    input.enabled = false;

                double now = Time.realtimeSinceStartupAsDouble;
                if (match.CurrentPhase == MatchManager.MatchPhase.Overview && match.MatchTime >= match.PhaseDeadline && now >= nextReady)
                {
                    nextReady = now + .5;
                    match.SetReadyRpc();
                }
                if (match.CurrentPhase == MatchManager.MatchPhase.Fighting && now >= nextInput &&
                    fighter != null && fighter.TryGetComponent(out PlayerNetworkBridge bridge) && bridge.IsSpawned && bridge.IsOwner)
                {
                    nextInput = Math.Max(nextInput + 1d / 50d, now + 1d / 100d);
                    Drive(bridge);
                }
            }
        }
        if (Time.realtimeSinceStartup >= nextReport) Publish();
    }

    private void Drive(PlayerNetworkBridge fighter)
    {
        float targetDistance = float.MaxValue;
        float direction = 0;
        foreach (var other in PlayerNetworkBridge.All)
        {
            if (other == null || other == fighter || !other.IsSpawned || other.Eliminated) continue;
            float distance = other.transform.position.x - fighter.transform.position.x;
            if (Mathf.Abs(distance) < targetDistance)
            {
                targetDistance = Mathf.Abs(distance);
                direction = Mathf.Sign(distance);
            }
        }

        int step = inputStep++ + fighterIndex * 3;
        // Close distance, then alternate forward pressure and brief retreats.
        float move = targetDistance == float.MaxValue ? 0 :
            targetDistance > 2.2f || step % 36 < 24 ? direction : -direction;
        fighter.SetMoveHorizontalServerRpc(move);
        state.commands++;
        if (step % 4 == 0) { fighter.RequestPunchServerRpc(); state.commands++; }
        if (step % 19 == 0) { fighter.RequestJumpServerRpc(); state.commands++; }
        if (step % 23 == 0) { fighter.RequestBeastServerRpc(); state.commands++; }
    }

    private void Publish()
    {
        nextReport = Time.realtimeSinceStartup + .25f;
        if (match != null && match.IsSpawned && match.PlayerCount == 4)
        {
            var roster = new string[4];
            for (int i = 0; i < roster.Length; i++) roster[i] = match.GetPlayer(i).playerName;
            Array.Sort(roster, StringComparer.Ordinal);
            state.room = string.Join(",", roster);
        }
        string temporary = statePath + ".tmp";
        File.WriteAllText(temporary, JsonUtility.ToJson(state));
        if (File.Exists(statePath)) File.Replace(temporary, statePath, null);
        else File.Move(temporary, statePath);
    }

    private void Fail(string error)
    {
        state.error = error;
        Publish();
        Debug.LogError(error);
        Application.Quit(1);
    }
}
#endif
