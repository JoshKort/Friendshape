using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
public class CircleController : NetworkBehaviour
{
    const string PlayerMap = "Player";
    const string MoveActionName = "Move";
    const string JumpActionName = "Jump";
    const string DashActionName = "Dash";
    const string ChargeActionName = "Charge";

    [Header("Input")]
    [SerializeField] private InputActionAsset inputActions;

    [Header("Movement")]
    [SerializeField] private float cruiseSpeed = 10f; //reached quickly
    [SerializeField] private float maxSpeed = 28f; //top speed, only reached by keeping moving
    [SerializeField] private float buildAcceleration = 3.5f; //how fast speed climbs from cruiseSpeed to maxSpeed
    [SerializeField] private float acceleration = 35f;
    [SerializeField] private float deceleration = 12f;
    [SerializeField] private float slopeDeceleration = 3f; //lighter resistance on slopes so the ball can still roll down ramps
    [SerializeField] private float turnAcceleration = 60f;
    [SerializeField] private float airAcceleration = 18f;
    [SerializeField] float stopSpeed = 0.3f; //speed check for velocity haulting
    [Range(0.9f, 1f), SerializeField] private float flatGroundNormalY = 0.98f; //flat/slope normals '1' = perfect flat

    [Header("Jump")]
    [SerializeField] private float minJumpSpeed = 6f; //quick tap
    [SerializeField] private float maxJumpSpeed = 13f; //hold
    [SerializeField] private float coyoteTime = 0.1f; //jump after falling
    [SerializeField] private float jumpBuffer = 0.1f; //jump before landing

    [Header("Charge Jump (hold down)")]
    [SerializeField] private float maxChargeTime = 1f; //seconds to full power
    [SerializeField] private float minChargeTime = 0.15f; //released sooner than this = no jump
    [SerializeField] private float minChargeJumpSpeed = 9f;
    [SerializeField] private float maxChargeJumpSpeed = 19f;
    [SerializeField] private float minChargeSquish = 0.2f; //how flat it looks at the start of the charge
    [SerializeField] private float maxChargeSquish = 0.5f; //and at full charge
    [SerializeField] private float skidDeceleration = 30f; //braking while squished: the faster it was going, the longer it skids

    [Header("Dash (shift)")]
    [SerializeField] private float dashSpeed = 24f; //a dash always reaches at least this
    [SerializeField] private float dashBoost = 12f; //and adds this on top of the speed you already have, so dashes chain up to maxSpeed
    [SerializeField] private float dashDuration = 0.18f; //flies flat at full speed this long, then physics takes over
    [SerializeField] private float dashCooldown = 0.8f;

    [Header("Weight")]
    [SerializeField] private float mass = 5f;
    [SerializeField] private float gravityScale = 2.5f;
    [SerializeField] private float coastAngularDamping = 0.05f; //angular resistance preventing infinite rolling
    [SerializeField] float coastLinearDamping = 0.02f; //linear resistance preventing infinite rolling

    [Header("Collider Material")]
    [SerializeField] private float friction = 1f;
    [Range(0f, 1f), SerializeField] private float bounciness = 0.3f;

    //actions per player for multiplayer
    private InputActionAsset runtimeActions;
    private InputAction moveAction;
    private InputAction jumpAction;
    private InputAction dashAction;
    private InputAction chargeAction;

    private Rigidbody2D rb;
    private CircleCollider2D col;
    private Squish2D squish;

    private float moveInput;
    private bool jumpHeld;
    private bool jumpRising;
    private float jumpPressedTime = -10f;
    private float lastGroundedTime = -10f;
    private Vector2 groundNormal = Vector2.up;

    private bool chargeHeld;
    private float chargeTime;
    private bool isCharging; //local state of the owner

    private int facing = 1; //last direction steered, the dash goes this way
    private float dashPressedTime = -10f;
    private float dashEndTime = -10f;
    private float nextDashTime;
    private float currentDashSpeed; //worked out once when the dash starts
    private bool airDashUsed; //one dash per jump/fall

    [SyncVar] private bool syncCharging; //so other players see the squish
    private float remoteChargeTime;

    //Mirror override for local testing
    bool HasControl => !NetworkClient.active || isLocalPlayer;

    //Check for other later systems (dash art, sounds, camera)
    public Vector2 Velocity => rb != null ? rb.linearVelocity : Vector2.zero;
    public bool IsCharging => HasControl ? isCharging : syncCharging;
    public float Charge01 => Mathf.Clamp01((HasControl ? chargeTime : remoteChargeTime) / maxChargeTime);
    public event System.Action<int> Dashed; //direction: -1 left, 1 right. Raised on every player's screen

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<CircleCollider2D>();
        squish = GetComponent<Squish2D>();

        maxJumpSpeed = Mathf.Max(maxJumpSpeed, minJumpSpeed);

        rb.mass = mass;
        rb.gravityScale = gravityScale;
        rb.linearDamping = coastLinearDamping;
        rb.angularDamping = coastAngularDamping;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous; // fast ball, thin walls
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.sleepMode = RigidbodySleepMode2D.NeverSleep;

        col.sharedMaterial = new PhysicsMaterial2D("CircleMaterial")
        {
            friction = friction,
            bounciness = bounciness
        };
    }

    public override void OnStartClient()
    {
        //only the owner simulates its body, every other copy just follows the NetworkTransform
        if (isOwned) return;

        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
    }

    private void OnEnable()
    {
        if (inputActions == null)
        {
            Debug.LogError("CircleController: no Input Actions asset assigned.", this);
            return;
        }

        runtimeActions = Instantiate(inputActions);
        InputActionMap map = runtimeActions.FindActionMap(PlayerMap, true);
        moveAction = map.FindAction(MoveActionName, true);
        jumpAction = map.FindAction(JumpActionName, true);
        dashAction = map.FindAction(DashActionName, true);
        chargeAction = map.FindAction(ChargeActionName, true);
        map.Enable();
    }

    private void OnDisable()
    {
        if (runtimeActions == null) return;

        runtimeActions.Disable();
        Destroy(runtimeActions);
        runtimeActions = null;
        moveAction = null;
        jumpAction = null;
        dashAction = null;
        chargeAction = null;
    }

    private void Update()
    {
        if (!HasControl)
        {
            ShowRemoteCharge();
            return;
        }

        if (moveAction == null) return;

        ReadInput();
    }

    private void FixedUpdate()
    {
        if (!HasControl) return;

        bool onGround = Time.time - lastGroundedTime <= 0.06f;
        if (onGround) airDashUsed = false;

        Vector2 tangent = onGround ? new Vector2(groundNormal.y, -groundNormal.x) : Vector2.right; //ground check for slope interaction and air force

        if (UpdateCharge(onGround, tangent)) return; //charging: no movement, jumping or dashing

        if (UpdateDash(onGround, tangent)) return; //mid dash: velocity is fully driven

        Move(onGround, tangent);
        UpdateJump();
    }

    // ---------------------------------------------------------------- movement

    private void Move(bool onGround, Vector2 tangent)
    {
        float currentSpeed = Vector2.Dot(rb.linearVelocity, tangent);

        if (Mathf.Abs(moveInput) > 0.01f)
        {
            float speedInInput = currentSpeed * Mathf.Sign(moveInput); //negative while turning around

            //the small margin matters: rolling drag nibbles just under cruise speed every step, which would block the build up
            if (speedInInput < cruiseSpeed * Mathf.Abs(moveInput) - 0.3f)
            {
                //getting going or turning around: quick
                float movementAcceleration = onGround ? acceleration : airAcceleration;
                if (onGround && speedInInput < -stopSpeed) movementAcceleration = turnAcceleration;

                ApplySpeedChange(tangent, currentSpeed, moveInput * cruiseSpeed, movementAcceleration);
            }
            else if (onGround && speedInInput < maxSpeed * Mathf.Abs(moveInput))
            {
                //already rolling: momentum builds slowly toward the top speed
                ApplySpeedChange(tangent, currentSpeed, moveInput * maxSpeed, buildAcceleration);
            }
            //in the air, or above the top speed (ramp launch): leave the momentum alone
        }
        else if (onGround)
        {
            ApplyRollingResistance(tangent);
        }
    }

    private void UpdateJump()
    {
        bool buffered = Time.time - jumpPressedTime <= jumpBuffer;
        bool canJump = Time.time - lastGroundedTime <= coyoteTime;

        if (buffered && canJump)
        {
            Vector2 velocity = rb.linearVelocity;
            velocity.y = jumpHeld ? maxJumpSpeed : minJumpSpeed;
            rb.linearVelocity = velocity;

            jumpRising = jumpHeld;
            jumpPressedTime = -10f;
            lastGroundedTime = -10f;
        }

        if (jumpRising) //release mid jump
        {
            Vector2 velocity = rb.linearVelocity;
            if (!jumpHeld && velocity.y > minJumpSpeed)
            {
                velocity.y = minJumpSpeed;
                rb.linearVelocity = velocity;
            }

            if (!jumpHeld || velocity.y <= 0f) jumpRising = false;
        }
    }

    // ---------------------------------------------------------------- charge jump

    //returns true while the ball is squished down
    private bool UpdateCharge(bool onGround, Vector2 tangent)
    {
        //coyote time here too, so a one frame loss of contact doesn't throw the charge away
        bool footing = Time.time - lastGroundedTime <= coyoteTime;

        if (chargeHeld && footing && Time.time >= dashEndTime)
        {
            if (!isCharging) SetCharging(true);

            chargeTime = Mathf.Min(chargeTime + Time.fixedDeltaTime, maxChargeTime);
            if (squish != null) squish.SetHold(Mathf.Lerp(minChargeSquish, maxChargeSquish, chargeTime / maxChargeTime));

            //skid to a stop and stay put, also on slopes
            float currentSpeed = Vector2.Dot(rb.linearVelocity, tangent);
            ApplySpeedChange(tangent, currentSpeed, 0f, skidDeceleration);
            rb.angularVelocity = 0f;

            jumpPressedTime = -10f;
            dashPressedTime = -10f;
            return true;
        }

        if (!isCharging) return false;

        //released (or the ground disappeared): launch if it was held long enough and the key was let go on the ground
        bool launch = !chargeHeld && chargeTime >= minChargeTime && Time.time - lastGroundedTime <= coyoteTime;
        float power = Mathf.InverseLerp(minChargeTime, maxChargeTime, chargeTime);

        SetCharging(false);

        if (launch)
        {
            Vector2 velocity = rb.linearVelocity;
            velocity.y = Mathf.Lerp(minChargeJumpSpeed, maxChargeJumpSpeed, power);
            rb.linearVelocity = velocity;

            jumpRising = false; //letting go of jump must not cut this one short
            lastGroundedTime = -10f;

            if (isOwned && NetworkClient.active) CmdLaunched(velocity.y);
            return true;
        }

        return false;
    }

    private void SetCharging(bool charging)
    {
        isCharging = charging;
        if (!charging)
        {
            chargeTime = 0f;
            if (squish != null) squish.SetHold(0f);
        }

        if (isOwned && NetworkClient.active) CmdSetCharging(charging);
    }

    //other players' copies: play the same squish from the synced flag
    private void ShowRemoteCharge()
    {
        if (squish == null) return;

        if (syncCharging)
        {
            remoteChargeTime = Mathf.Min(remoteChargeTime + Time.deltaTime, maxChargeTime);
            squish.SetHold(Mathf.Lerp(minChargeSquish, maxChargeSquish, remoteChargeTime / maxChargeTime));
        }
        else if (remoteChargeTime > 0f)
        {
            remoteChargeTime = 0f;
            squish.SetHold(0f);
        }
    }

    [Command]
    private void CmdSetCharging(bool charging) => syncCharging = charging;

    [Command]
    private void CmdLaunched(float speed) => RpcLaunched(speed);

    //the takeoff stretch is detected from velocity, which remote copies don't have
    [ClientRpc(includeOwner = false)]
    private void RpcLaunched(float speed)
    {
        if (squish != null) squish.AddTakeoff(speed);
    }

    // ---------------------------------------------------------------- dash

    //returns true while the dash is driving the velocity
    private bool UpdateDash(bool onGround, Vector2 tangent)
    {
        bool buffered = Time.time - dashPressedTime <= jumpBuffer;
        bool ready = Time.time >= nextDashTime && (onGround || !airDashUsed);

        if (buffered && ready)
        {
            dashPressedTime = -10f;
            dashEndTime = Time.time + dashDuration;
            nextDashTime = Time.time + dashCooldown;
            if (!onGround) airDashUsed = true;

            float carried = Vector2.Dot(rb.linearVelocity, tangent) * facing; //speed already going the dash way
            currentDashSpeed = Mathf.Max(dashSpeed, carried + dashBoost);
            currentDashSpeed = Mathf.Min(currentDashSpeed, Mathf.Max(maxSpeed, carried)); //cap at top speed, but never slow down
            jumpRising = false;

            if (isOwned && NetworkClient.active) CmdDashed(facing);
            Dashed?.Invoke(facing);
        }

        if (Time.time >= dashEndTime) return false;

        //jumping cancels the dash and carries its speed into the air
        if (Time.time - jumpPressedTime <= jumpBuffer && Time.time - lastGroundedTime <= coyoteTime)
        {
            dashEndTime = -10f;
            return false;
        }

        Vector2 velocity = tangent * (facing * currentDashSpeed);
        if (!onGround) velocity.y = 0f; //air dash flies flat
        rb.angularVelocity = -facing * currentDashSpeed / col.radius * Mathf.Rad2Deg; //spin to match, or friction eats part of the burst afterwards
        rb.linearVelocity = velocity;

        return true;
    }

    [Command]
    private void CmdDashed(int direction) => RpcDashed(direction);

    [ClientRpc(includeOwner = false)]
    private void RpcDashed(int direction) => Dashed?.Invoke(direction);

    // ---------------------------------------------------------------- helpers

    private void ApplyRollingResistance(Vector2 tangent)
    {
        float currentSpeed = Vector2.Dot(rb.linearVelocity, tangent);

        bool flatGround = groundNormal.y >= flatGroundNormalY;

        if (flatGround && Mathf.Abs(currentSpeed) < stopSpeed)
        {
            Vector2 velocity = rb.linearVelocity;

            velocity -= tangent * currentSpeed; //force complete stop
            rb.linearVelocity = velocity;

            rb.angularVelocity = 0f;
            return;
        }

        //slopes use the lighter resistance
        float rate = flatGround ? deceleration : slopeDeceleration;
        ApplySpeedChange(tangent, currentSpeed, 0f, rate);
    }

    private void ApplySpeedChange(Vector2 tangent, float currentSpeed, float targetSpeed, float accelerationRate)
    {
        float allowedSpeedChange = accelerationRate * Time.fixedDeltaTime;

        float newSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, allowedSpeedChange);

        float speedChange = newSpeed - currentSpeed;

        if (Mathf.Abs(speedChange) < 0.001f) return;

        float accelerationNeeded = speedChange / Time.fixedDeltaTime;

        rb.AddForce(tangent * accelerationNeeded * rb.mass, ForceMode2D.Force);
    }

    private void OnCollisionEnter2D(Collision2D collision) => CheckGround(collision);
    private void OnCollisionStay2D(Collision2D collision) => CheckGround(collision);

    private void CheckGround(Collision2D collision)
    {
        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector2 colNormal = collision.GetContact(i).normal;
            if (colNormal.y > 0.6f)
            {
                lastGroundedTime = Time.time;
                groundNormal = colNormal;
                return;
            }
        }
    }

    private void ReadInput()
    {
        float x = Mathf.Clamp(moveAction.ReadValue<Vector2>().x, -1f, 1f);
        if (Mathf.Abs(x) < 0.1f) x = 0f;

        moveInput = x;
        if (x != 0f) facing = x > 0f ? 1 : -1;

        jumpHeld = jumpAction.IsPressed();
        if (jumpAction.WasPressedThisFrame()) jumpPressedTime = Time.time;

        chargeHeld = chargeAction.IsPressed();
        if (dashAction.WasPressedThisFrame()) dashPressedTime = Time.time;
    }
}
