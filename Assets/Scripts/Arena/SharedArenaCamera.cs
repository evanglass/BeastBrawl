using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Each game instance frames its locally observed fighters independently.</summary>
[RequireComponent(typeof(Camera))]
[DefaultExecutionOrder(-50)]
public class SharedArenaCamera : MonoBehaviour
{
    [SerializeField, Min(0.01f)] private float positionSmoothTime = 0.16f;
    [SerializeField, Min(0.01f)] private float zoomSmoothTime = 0.2f;
    [SerializeField, Min(0.1f)] private float minimumSize = 6f;
    [SerializeField, Min(0f)] private float horizontalPadding = 2f;
    [SerializeField, Min(0f)] private float verticalPadding = 2f;

    public enum CameraMode { Legacy, Clustered }

    [Header("Clustered mode")]
    [SerializeField] private CameraMode mode;
    [SerializeField, Min(.1f)] private float mergeDistance = 8f;
    [SerializeField, Min(.1f)] private float splitDistance = 11f;
    [SerializeField, Min(.1f)] private float mergeSize = 9f;
    [SerializeField, Min(.1f)] private float pairMinimumSize = 7.5f;
    [SerializeField, Min(.1f)] private float splitSize = 11f;
    [SerializeField, Min(.1f)] private float finalTwoMaximumSize = 24f;
    [SerializeField, Min(.1f)] private float maximumTrackingSpeed = 30f;

    private static SharedArenaCamera active;
    public static Camera ActiveCamera => active != null && active.isActiveAndEnabled &&
        active.arenaCamera.isActiveAndEnabled ? active.arenaCamera : null;

    public CameraMode Mode
    {
        get => mode;
        set => mode = value;
    }

    private readonly ArenaCameraClusters clusters = new();
    private readonly List<ArenaCameraClusters.Fighter> samples = new(8);
    private readonly List<ulong> visibleMembers = new(8);
    private MatchManager match;
    private CameraMode previousMode;
    private Bounds arenaBounds;
    private Scene arenaScene;
    private bool hasArenaBounds;

    private Camera arenaCamera;
    private Vector3 positionVelocity;
    private float zoomVelocity;
    private bool trackingFighters;

    private void Awake()
    {
        arenaCamera = GetComponent<Camera>();
        // Avoid Unity's bright default blue when an arena has not rendered behind the camera.
        arenaCamera.backgroundColor = new Color(.035f, .055f, .075f, 1f);
        previousMode = mode;
    }

    private void OnEnable()
    {
        active = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
        for (int i = 0; i < SceneManager.sceneCount; i++)
            OnSceneLoaded(SceneManager.GetSceneAt(i), LoadSceneMode.Additive);
    }

    private void OnDisable()
    {
        if (active == this) active = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        ResetClusters();
    }

    private void OnSceneUnloaded(Scene scene)
    {
        if (scene != arenaScene) return;
        arenaScene = default;
        hasArenaBounds = false;
        ResetClusters();
    }

    private void ResetClusters()
    {
        clusters.Reset();
        visibleMembers.Clear();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.isLoaded || scene == arenaScene || System.Array.IndexOf(SceneLoader.CustomArenas, scene.name) < 0) return;
        // Arena cameras are for authoring. The persistent gameplay camera owns the view and listener.
        var listener = arenaCamera.GetComponent<AudioListener>();
        foreach (var root in scene.GetRootGameObjects())
        {
            foreach (var camera in root.GetComponentsInChildren<Camera>(true))
                if (camera != arenaCamera) camera.enabled = false;
            foreach (var other in root.GetComponentsInChildren<AudioListener>(true))
                if (other != listener) other.enabled = false;
        }
        arenaScene = scene;
        ResetClusters();
        bool found = false;
        Bounds bounds = default;
        foreach (var collider in FindObjectsByType<Collider2D>(FindObjectsSortMode.None))
        {
            if (collider.gameObject.scene != scene || !collider.CompareTag("Level Geometry") || collider.isTrigger) continue;
            if (!found) { bounds = collider.bounds; found = true; }
            else bounds.Encapsulate(collider.bounds);
        }
        hasArenaBounds = found;
        arenaBounds = bounds;
        if (!found) return;

        // Start each arena in view before smoothing any fighter movement.
        transform.position = new Vector3(bounds.center.x, bounds.center.y, transform.position.z);
        arenaCamera.orthographicSize = Mathf.Max(minimumSize,
            bounds.extents.y + verticalPadding,
            (bounds.extents.x + horizontalPadding) / Mathf.Max(arenaCamera.aspect, .01f));
        positionVelocity = Vector3.zero;
        zoomVelocity = 0f;
        trackingFighters = false;
    }

    private void LateUpdate()
    {
        if (previousMode != mode)
        {
            previousMode = mode;
            ResetClusters();
            if (mode == CameraMode.Legacy)
            {
                positionVelocity = Vector3.zero;
                zoomVelocity = 0f;
            }
        }

        if (match == null) match = FindFirstObjectByType<MatchManager>();
        var network = NetworkManager.Singleton;
        bool networkMatch = match != null && match.IsSpawned;
        if (!arenaScene.isLoaded && (mode == CameraMode.Clustered || networkMatch)) return;

        if (mode == CameraMode.Clustered)
        {
            // Hold the arena overview until the round begins placing fighters.
            if (!networkMatch || match.CurrentPhase >= MatchManager.MatchPhase.RoundCountdown)
                TrackCluster(network);
            return;
        }

        if (networkMatch && match.CurrentPhase == MatchManager.MatchPhase.Overview &&
            network != null && network.ServerTime.Time < match.PhaseDeadline) return;
        TrackLegacy();
    }

    // Original shared framing, still used by the Legacy mode.
    private void TrackLegacy()
    {
        var fighters = FindObjectsByType<PlayerNetworkBridge>(FindObjectsSortMode.None);
        Vector2 center = Vector2.zero;
        int count = 0;
        foreach (var fighter in fighters)
        {
            if (!fighter.IsSpawned || fighter.Eliminated) continue;
            center += (Vector2)fighter.transform.position;
            count++;
        }
        if (count == 0) return;

        center /= count;
        Vector3 target = new Vector3(center.x, center.y, transform.position.z);
        transform.position = trackingFighters
            ? Vector3.SmoothDamp(transform.position, target, ref positionVelocity, positionSmoothTime)
            : target;

        // Frame the furthest fighter from the current smoothed camera center, so
        // position smoothing cannot temporarily move a fighter out of view.
        float requiredSize = minimumSize;
        float aspect = Mathf.Max(arenaCamera.aspect, 0.01f);
        foreach (var fighter in fighters)
        {
            if (!fighter.IsSpawned || fighter.Eliminated) continue;
            Bounds bounds = FighterBounds(fighter);
            float xExtent = Mathf.Max(Mathf.Abs(bounds.min.x - transform.position.x), Mathf.Abs(bounds.max.x - transform.position.x));
            float yExtent = Mathf.Max(Mathf.Abs(bounds.min.y - transform.position.y), Mathf.Abs(bounds.max.y - transform.position.y));
            requiredSize = Mathf.Max(requiredSize, (xExtent + horizontalPadding) / aspect, yExtent + verticalPadding);
        }

        float smoothedSize = trackingFighters
            ? Mathf.SmoothDamp(arenaCamera.orthographicSize, requiredSize, ref zoomVelocity, zoomSmoothTime)
            : requiredSize;
        // Expand immediately when needed; ease in when there is spare room.
        arenaCamera.orthographicSize = Mathf.Max(requiredSize, smoothedSize);
        trackingFighters = true;
    }

    private void TrackCluster(NetworkManager network)
    {
        if (network == null || !network.IsClient) return;
        samples.Clear();
        int local = -1;
        var playerObject = network.LocalClient?.PlayerObject;
        foreach (var fighter in PlayerNetworkBridge.All)
        {
            if (fighter == null || !fighter.IsSpawned || fighter.Eliminated) continue;
            if (fighter.NetworkObject == playerObject && !fighter.IsBotControlled) local = samples.Count;
            samples.Add(new ArenaCameraClusters.Fighter(fighter.NetworkObjectId, FighterBounds(fighter)));
        }
        if (samples.Count == 0)
        {
            if (clusters.FighterCount != 0) ResetClusters();
            if (trackingFighters) TrackOverview();
            return;
        }

        if (!trackingFighters && hasArenaBounds)
        {
            // The phase can arrive before the spawn positions reach a client.
            Bounds spawnArea = arenaBounds;
            spawnArea.Expand(2f * minimumSize);
            foreach (var sample in samples)
                if (!spawnArea.Contains(sample.Bounds.center)) return;
        }

        ulong? localId = local >= 0 ? samples[local].Id : null;
        float aspect = Mathf.Max(arenaCamera.aspect, .01f);
        Vector2 padding = new(horizontalPadding, verticalPadding);
        float normalMaximum = Mathf.Max(minimumSize, splitSize, mergeSize);
        samples.Sort((a, b) => a.Id.CompareTo(b.Id));
        clusters.Update(samples, mergeDistance, Mathf.Max(mergeDistance, splitDistance));

        var group = localId.HasValue ? clusters.FindGroup(localId.Value) : clusters.SpectatorGroup();
        if (group == null) return;
        Bounds framing = ArenaCameraClusters.GetBounds(group, samples);
        float incomingSize = SizeAt(framing, transform.position, aspect);
        bool openingView = trackingFighters && incomingSize > arenaCamera.orthographicSize;
        Bounds? visible = PrepareFraming(group, framing, aspect, openingView);
        bool finalTwo = samples.Count == 2;
        float minimum = group.Members.Count == 2 ? Mathf.Max(minimumSize, pairMinimumSize) : minimumSize;
        float maximum = Mathf.Max(minimum, finalTwo ? finalTwoMaximumSize : normalMaximum, normalMaximum);
        // A distant shared view may need more room than the normal engagement zoom allows.
        float required = ArenaCameraClusters.SizeFor(framing, aspect, padding);
        float fightersOnly = ArenaCameraClusters.SizeFor(framing, aspect, Vector2.zero) + .15f;
        float targetSize = Mathf.Max(Mathf.Clamp(required, minimum, maximum), fightersOnly);
        Vector2 target = framing.center;
        if (hasArenaBounds && !finalTwo)
            target = KeepVisible(ConstrainView(target, arenaBounds, targetSize, aspect), framing, targetSize, aspect);
        // Open toward the incoming group from the current view while the center pans over.
        if (openingView)
            targetSize = Mathf.Max(targetSize, incomingSize + .15f);
        MoveClusterCamera(target, targetSize, visible);
    }

    private Bounds? PrepareFraming(ArenaCameraClusters.Group group, Bounds target, float aspect, bool openingView)
    {
        if (!openingView)
        {
            visibleMembers.Clear();
            visibleMembers.AddRange(group.Members);
            return target;
        }

        // Keep the rendered portion of the current group in frame as the rest comes into view.
        // Fighters from an old group don't keep pulling the camera away from its new group.
        Vector3 center = transform.position;
        float halfHeight = arenaCamera.orthographicSize;
        float halfWidth = halfHeight * aspect;
        Bounds? visible = null;
        for (int i = visibleMembers.Count - 1; i >= 0; i--)
            if (!group.Members.Contains(visibleMembers[i])) visibleMembers.RemoveAt(i);

        foreach (ulong id in group.Members)
        {
            Bounds bounds = samples[ArenaCameraClusters.Find(samples, id)].Bounds;
            if (!visibleMembers.Contains(id))
            {
                if (bounds.max.x < center.x - halfWidth || bounds.min.x > center.x + halfWidth ||
                    bounds.max.y < center.y - halfHeight || bounds.min.y > center.y + halfHeight)
                    continue;
                visibleMembers.Add(id);
            }
            Bounds combined = visible ?? bounds;
            combined.Encapsulate(bounds);
            visible = combined;
        }
        return visible;
    }

    private static Bounds FighterBounds(PlayerNetworkBridge fighter)
    {
        var collider = fighter.GetComponent<Collider2D>();
        Bounds bounds = collider != null && collider.enabled
            ? collider.bounds : new Bounds(fighter.transform.position, Vector3.zero);
        if (fighter.TryGetComponent(out SpriteRenderer sprite) && sprite.enabled && sprite.sprite != null)
            bounds.Encapsulate(sprite.bounds);
        return bounds;
    }

    private void TrackOverview()
    {
        if (!hasArenaBounds) return;
        float aspect = Mathf.Max(arenaCamera.aspect, .01f);
        float size = ArenaCameraClusters.SizeFor(arenaBounds, aspect, new Vector2(horizontalPadding, verticalPadding));
        MoveClusterCamera(arenaBounds.center, Mathf.Max(minimumSize, size));
    }

    private void MoveClusterCamera(Vector2 target, float targetSize, Bounds? framing = null)
    {
        Vector3 current = transform.position;
        Vector3 destination = new(target.x, target.y, current.z);
        float size = arenaCamera.orthographicSize;
        float dt = Time.unscaledDeltaTime;
        if (dt > 0f)
        {
            float speed = Mathf.Max(.1f, maximumTrackingSpeed);
            Vector3 next = Vector3.SmoothDamp(current, destination, ref positionVelocity, positionSmoothTime, speed, dt);
            transform.position = Vector3.MoveTowards(current, next, speed * dt);
            size = Mathf.SmoothDamp(size, targetSize, ref zoomVelocity, zoomSmoothTime, Mathf.Infinity, dt);
        }

        if (framing.HasValue)
        {
            // Catch a fighter already in view if their movement uses up the framing padding.
            float aspect = Mathf.Max(arenaCamera.aspect, .01f);
            float visibleSize = SizeAt(framing.Value, transform.position, aspect);
            if (size < visibleSize)
            {
                size = visibleSize;
                zoomVelocity = Mathf.Max(0f, zoomVelocity);
            }
        }
        arenaCamera.orthographicSize = size;
        trackingFighters = true;
    }

    private static float SizeAt(Bounds fighters, Vector3 center, float aspect)
    {
        Vector3 offset = fighters.center - center;
        return Mathf.Max((fighters.extents.x + Mathf.Abs(offset.x)) / aspect,
            fighters.extents.y + Mathf.Abs(offset.y));
    }

    private static Vector2 ConstrainView(Vector2 center, Bounds stage, float size, float aspect)
    {
        float x = Mathf.Min(stage.extents.x, size * aspect);
        float y = Mathf.Min(stage.extents.y, size);
        return new Vector2(Mathf.Clamp(center.x, stage.min.x + x, stage.max.x - x),
            Mathf.Clamp(center.y, stage.min.y + y, stage.max.y - y));
    }

    private static Vector2 KeepVisible(Vector2 center, Bounds focus, float size, float aspect)
    {
        const float margin = .35f;
        float x = Mathf.Max(focus.extents.x, size * aspect - margin);
        float y = Mathf.Max(focus.extents.y, size - margin);
        return new Vector2(Mathf.Clamp(center.x, focus.max.x - x, focus.min.x + x),
            Mathf.Clamp(center.y, focus.max.y - y, focus.min.y + y));
    }
}
