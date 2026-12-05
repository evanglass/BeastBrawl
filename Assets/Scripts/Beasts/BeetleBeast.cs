using System.Collections.Generic;
using UnityEngine;

public class BeetleBeast : Beast
{
    // These are the three transformation frames and two dash frames at 8 fps.
    private const float TransformAnimationDuration = 3f / 8f;
    internal const float DashAnimationDuration = 2f / 8f;

    private readonly HashSet<PlayerPunch> hitFighters = new();
    private PlayerMove movement;
    private PlayerPunch punch;
    private PlayerState state;
    private PlayerVisual visual;
    private Rigidbody2D body;

    private float transformReadyTime;
    private float dashRemaining;
    private float dashSpeed;
    private float launchSpeed;
    private int dashFacing;
    private bool launchPending;
    private bool needsLanding;
    private bool leftFloor;

    public override bool HandlesAttack => true;
    public override float MoveSpeedMultiplier => Mathf.Max(0f, GameGlobals.Instance.beetleMoveSpeedMultiplier);
    public override float PunchKnockbackMultiplier => Mathf.Max(0f, GameGlobals.Instance.beetleAttackKnockbackMultiplier);
    internal int DashFacing => dashRemaining > 0f ? dashFacing : 0;

    private void Awake()
    {
        movement = GetComponent<PlayerMove>();
        punch = GetComponent<PlayerPunch>();
        state = GetComponent<PlayerState>();
        visual = GetComponent<PlayerVisual>();
        body = GetComponent<Rigidbody2D>();
    }

    public override void OnBeastStart(GameObject player)
    {
        transformReadyTime = Time.fixedTime + TransformAnimationDuration;
    }

    public override void OnBeastEnd(GameObject player)
    {
        StopDash();
        needsLanding = false;
        leftFloor = false;
    }

    public override void TickBeast(float deltaTime)
    {
        if (!state.IsConscious || state.Eliminated)
            StopDash();
    }

    public override void RequestAttack()
    {
        if (needsLanding || dashRemaining > 0f || Time.fixedTime < transformReadyTime)
            return;

        var globals = GameGlobals.Instance;
        dashFacing = movement.Facing;
        dashSpeed = Mathf.Max(0f, globals.beetleSpecialDashSpeed) * dashFacing;
        dashRemaining = Mathf.Max(Time.fixedDeltaTime, globals.beetleSpecialDashDuration);

        // Jump height scales with launch speed squared.
        launchSpeed = globals.jumpForce / body.mass * Mathf.Sqrt(Mathf.Max(0f, globals.beetleSpecialJumpHeight));
        launchPending = true;
        needsLanding = true;
        leftFloor = false;
        hitFighters.Clear();
    }

    // Step the dash using the same floor check and Rigidbody2D as regular movement.
    internal bool StepDash(bool onFloor, out float speed, out float launch)
    {
        speed = 0f;
        launch = 0f;

        if (needsLanding)
        {
            if (!onFloor)
                leftFloor = true;
            else if (!launchPending && leftFloor)
                needsLanding = false;
        }

        if (dashRemaining <= 0f)
            return false;

        if (launchPending)
        {
            launchPending = false;
            launch = launchSpeed;
            visual.PlayBeetleDashRpc(dashRemaining);
        }

        speed = dashSpeed;
        punch.ResolvePunch(dashFacing, hitFighters);
        dashRemaining -= Time.fixedDeltaTime;
        return true;
    }

    private void StopDash()
    {
        dashRemaining = 0f;
        launchPending = false;
        hitFighters.Clear();
    }
}
