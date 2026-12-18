using Mirror;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
public class SquareController : NetworkBehaviour, ILaunchable
{
    const string PlayerMap = "Player";
    const string MoveActionName = "Move";
    const string JumpActionName = "Jump";

    [Header("Input")]
    [SerializeField] private InputActionAsset inputActions;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 10f;
    [SerializeField] private float acceleration = 120f; //ground: high = starts and stops almost instantly, lower for a softer feel
    [SerializeField] private float airAcceleration = 60f; //air: same idea, applies when releasing input too
    [SerializeField] private float slopeAlignSpeed = 360f; //max deg/sec it turns to match the ground
    [SerializeField] private float slopeAlignStiffness = 10f; //how hard it pulls toward the ground angle, lower = lazier and smoother
    [SerializeField] private float slopeAlignGrace = 0.15f; //keeps the slope angle this long after losing ground contact, so bumps don't flip it upright and back

    [Header("Jump")]
    [SerializeField] private float minJumpSpeed = 6f; //quick tap
    [SerializeField] private float maxJumpSpeed = 13f; //hold
    [SerializeField] private float coyoteTime = 0.1f; //jump after falling
    [SerializeField] private float jumpBuffer = 0.1f; //jump before landing

    [Header("Weight")]
    [SerializeField] private float mass = 5f;
    [SerializeField] private float gravityScale = 2.5f;

    [Header("Collider Material")]
    [SerializeField] private float friction = 0f; //0 to prevent wall clinging
    [Range(0f, 1f), SerializeField] private float bounciness = 0f;

    //actions per player for multiplayer
    private InputActionAsset runtimeActions;
    private InputAction moveAction;
    private InputAction jumpAction;

    private Rigidbody2D rb;
    private BoxCollider2D col;

    private float moveInput;
    private bool jumpHeld;
    private bool jumpRising;
    private float jumpPressedTime = -10f;
    private float lastGroundedTime = -10f;
    private Vector2 groundNormal = Vector2.up;
    private Vector2 jumpNormal = Vector2.up;
    private bool launched; //thrown by the Circle: its normal "stop instantly" control is off until it lands
    private float launchTime;

    //Mirror override for local testing
    bool HasControl => !NetworkClient.active || isLocalPlayer;

    public Vector2 Velocity => rb != null ? rb.linearVelocity : Vector2.zero;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        PlayerImpact.EnsureOn(gameObject, 0f);
        col = GetComponent<BoxCollider2D>();

        maxJumpSpeed = Mathf.Max(maxJumpSpeed, minJumpSpeed);

        rb.mass = mass;
        rb.gravityScale = gravityScale;
        rb.linearDamping = 0f;
        rb.freezeRotation = false; //allows lying flat on slopes
        rb.angularDamping = 0f;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        rb.sleepMode = RigidbodySleepMode2D.NeverSleep; 

        col.sharedMaterial = new PhysicsMaterial2D("SquareMaterial")
        {
            friction = friction,
            bounciness = bounciness
        };
    }

    //hit by the Circle: it keeps its speed in the air, and goes back to normal control when it lands
    public void Launch(Vector2 velocity)
    {
        rb.linearVelocity = velocity;
        launched = true;
        launchTime = Time.time;
        jumpRising = false;
        lastGroundedTime = -10f;
    }

    public override void OnStartClient()
    {
        if (isOwned) return;

        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.linearVelocity = Vector2.zero;
        rb.angularVelocity = 0f;
    }

    private void OnEnable()
    {
        if (inputActions == null)
        {
            Debug.LogError("SquareController: no Input Actions asset assigned.", this);
            return;
        }

        runtimeActions = Instantiate(inputActions);
        InputActionMap map = runtimeActions.FindActionMap(PlayerMap, true);
        moveAction = map.FindAction(MoveActionName, true);
        jumpAction = map.FindAction(JumpActionName, true);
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
    }

    private void Update()
    {
        if (!HasControl || moveAction == null)
        {
            moveInput = 0f;
            jumpHeld = false;
            return;
        }

        ReadInput();
    }

    private void FixedUpdate()
    {
        if (!HasControl) return;

        bool onGround = Time.time - lastGroundedTime <= 0.06f;

        Vector2 tangent = onGround ? new Vector2(groundNormal.y, -groundNormal.x) : Vector2.right;

        bool aligned = Time.time - lastGroundedTime <= slopeAlignGrace;
        float targetAngle = aligned ? Mathf.Atan2(-groundNormal.x, groundNormal.y) * Mathf.Rad2Deg : 0f;
        float angleError = Mathf.DeltaAngle(rb.rotation, targetAngle);
        rb.angularVelocity = Mathf.Clamp(angleError * slopeAlignStiffness, -slopeAlignSpeed, slopeAlignSpeed);

        float currentSpeed = Vector2.Dot(rb.linearVelocity, tangent);
        float targetSpeed = moveInput * moveSpeed;
        if (launched && onGround && Time.time - launchTime > 0.15f) launched = false; //landed, normal control is back
        if (!launched) ApplySpeedChange(tangent, currentSpeed, targetSpeed, onGround ? acceleration : airAcceleration);

        bool buffered = Time.time - jumpPressedTime <= jumpBuffer;
        bool canJump = Time.time - lastGroundedTime <= coyoteTime;

        if (buffered && canJump)
        {
            jumpNormal = groundNormal;
            Vector2 velocity = rb.linearVelocity;
            velocity += jumpNormal * ((jumpHeld ? maxJumpSpeed : minJumpSpeed) - Vector2.Dot(velocity, jumpNormal));
            rb.linearVelocity = velocity;

            jumpRising = jumpHeld;
            jumpPressedTime = -10f;
            lastGroundedTime = -10f;
        }

        if (jumpRising) //release mid jump
        {
            Vector2 velocity = rb.linearVelocity;
            float launchSpeed = Vector2.Dot(velocity, jumpNormal); //speed along the jump direction
            if (!jumpHeld && launchSpeed > minJumpSpeed)
            {
                velocity -= jumpNormal * (launchSpeed - minJumpSpeed);
                rb.linearVelocity = velocity;
                launchSpeed = minJumpSpeed;
            }

            if (!jumpHeld || launchSpeed <= 0f) jumpRising = false;
        }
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
        jumpHeld = jumpAction.IsPressed();
        if (jumpAction.WasPressedThisFrame()) jumpPressedTime = Time.time;
    }
}
