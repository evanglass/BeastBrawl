using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMove : NetworkBehaviour
{
    private PlayerInput playerInput;
    private PlayerNetworkBridge bridge;
    private PlayerBeast playerBeast;
    private Rigidbody2D rb;
    private PlayerState playerState;
    private PlayerVisual visual;
    private bool hasTouchedGround;

    [SerializeField]
    private int jumpsRemain;

    [SerializeField]
    private bool onFloor;

    [SerializeField]
    private bool onWall;

    [SerializeField]
    private Vector2 wallNormal;

    [SerializeField]
    private ContactPoint2D[] contacts = new ContactPoint2D[10];

    public int Facing { get; private set; }
    public bool OnFloor => onFloor;
    public bool OnWall => onWall;
    public int JumpsRemain => jumpsRemain;
    public Vector2 WallNormal => wallNormal;

    public void ResetForRound()
    {
        jumpsRemain = GameGlobals.Instance.maxJumps;
        hasTouchedGround = false;
        onFloor = false;
        onWall = false;
        wallNormal = Vector2.zero;
    }

    private void Awake()
    {
        playerInput = GetComponent<PlayerInput>();
        bridge = GetComponent<PlayerNetworkBridge>();
        rb = GetComponent<Rigidbody2D>();
        playerState = GetComponent<PlayerState>();
        playerBeast = GetComponent<PlayerBeast>();
        visual = GetComponent<PlayerVisual>();
        rb.gravityScale = GameGlobals.Instance.gravityScale;
        Facing = 1;
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        jumpsRemain = GameGlobals.Instance.maxJumps;
        hasTouchedGround = false;
    }

    private void Update()
    {
        if (!IsClient || !IsOwner || !IsSpawned || !playerInput.enabled)
            return;

        float horizontal = playerInput.actions["Move"].ReadValue<Vector2>().x;
        bool jump = playerInput.actions["Jump"].WasPressedThisFrame();

        if (horizontal != 0f)
        {
            Facing = (int)Mathf.Sign(horizontal);
        }

        bridge.SetMoveHorizontalServerRpc(horizontal);
        
        if (jump)
        {
            bridge.RequestJumpServerRpc();
        }
    }

    private void FixedUpdate()
    {
        if (!IsSpawned)
            return;

        var beetle = playerBeast.ActiveBeetle;
        if (beetle != null && beetle.DashFacing != 0)
        {
            Facing = beetle.DashFacing;
        }
        else if ((!IsOwner || (IsServer && bridge.IsBotControlled)) && bridge.MoveHorizontal != 0f)
        {
            Facing = (int)Mathf.Sign(bridge.MoveHorizontal);
        }

        if (!IsServer)
            return;

        if (!bridge.GameplayAllowed)
        {
            bridge.ConsumeJumpRequest();
            rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            return;
        }

        if (playerState.Eliminated)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        bool wasOnFloor = onFloor;
        CheckContacts();
        if (onFloor && !wasOnFloor)
        {
            if (hasTouchedGround)
                visual.PlayEffectRpc(CharacterSfxManager.Effect.Land);
            hasTouchedGround = true;
        }

        bool wantsJump = bridge.ConsumeJumpRequest();

        if (playerBeast.ControlsMovement)
            return;

        if (!playerState.IsConscious)
            return;

        float platformSpeed = riderPlatform != null ? riderPlatform.RiderVelocity.x : 0f;
        float targetSpeed = platformSpeed +
            bridge.MoveHorizontal * GameGlobals.Instance.moveSpeed * playerBeast.GetMoveSpeedMultiplier();

        float newSpeed = Mathf.MoveTowards(
            rb.linearVelocity.x,
            targetSpeed,
            GameGlobals.Instance.acceleration * Time.fixedDeltaTime
        );

        float yVelocity = rb.linearVelocity.y;

        if (onWall && Mathf.Abs(bridge.MoveHorizontal) > 0f && yVelocity < -GameGlobals.Instance.wallSlidingSpeed)
        {
            yVelocity = -GameGlobals.Instance.wallSlidingSpeed;
        }

        // The dash supplies a free launch. Only the regular jump below spends a jump.
        if (beetle != null && beetle.StepDash(onFloor, out float dashSpeed, out float launchSpeed))
        {
            newSpeed = dashSpeed;
            if (launchSpeed > 0f)
                yVelocity = Mathf.Max(yVelocity, launchSpeed);
        }

        rb.linearVelocity = new Vector2(newSpeed, yVelocity);

        if (wantsJump && jumpsRemain > 0)
        {
            float xVelocity = rb.linearVelocity.x;

            if (onWall)
            {
                xVelocity = wallNormal.x * GameGlobals.Instance.wallJumpForce;
            }

            rb.linearVelocity = new Vector2(xVelocity, 0f);
            rb.AddForce(Vector2.up * GameGlobals.Instance.jumpForce, ForceMode2D.Impulse);
            jumpsRemain--;
            visual.PlayEffectRpc(CharacterSfxManager.Effect.Jump);
        }
    }

    private void CheckContact(Vector2 normal)
    {
        float dotVertical = Vector2.Dot(normal, Vector2.up);
        float dotHorizontal = Mathf.Abs(Vector2.Dot(normal, Vector2.right));

        bool hitGround = dotVertical > 0.5f;
        bool hitWall = dotHorizontal > 0.5f;

        if (hitWall)
        {
            wallNormal = normal;
        }

        onFloor |= hitGround;
        onWall |= hitWall;
    }

    private MovingPlatform riderPlatform;

    private void CheckContacts()
    {
        bool alreadyHaveJumps = onFloor || onWall;

        onFloor = false;
        onWall = false;
        riderPlatform = null;

        int contactCount = rb.GetContacts(contacts);

        for (int i = 0; i < contactCount; i++)
        {
            if (contacts[i].collider.gameObject.CompareTag("Level Geometry"))
            {
                CheckContact(contacts[i].normal);
                if (contacts[i].normal.y > 0.5f &&
                    contacts[i].collider.TryGetComponent(out MovingPlatform platform) && platform.CarryRiders)
                    riderPlatform = platform;
            }
        }

        if (!alreadyHaveJumps && (onFloor || onWall))
        {
            jumpsRemain = GameGlobals.Instance.maxJumps;
        }
    }
}
