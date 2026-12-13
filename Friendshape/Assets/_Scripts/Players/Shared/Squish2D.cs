using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class Squish2D : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform squishPivot; //rotation child
    [SerializeField] private Transform rollArt; //the visuals, child of the pivot
    [SerializeField] private CircleCollider2D circleCollider;

    [Header("Spring")]
    [SerializeField] private float stiffness = 220f; //how quick it snaps, higher more snappy
    [Range(0.05f, 1.5f), SerializeField] private float dampingRatio = 0.25f; //jiggly
    [SerializeField] private float maxCompression = 0.4f;
    [SerializeField] private float maxStretch = 0.25f;

    [Header("Impact")]
    [SerializeField] private float impactThreshold = 3f; //minimum impact for squish
    [SerializeField] private float kickStrength = 0.05f; //squash per unit of speed over the threshold
    [SerializeField] private float retriggerCooldown = 0.05f;
    [SerializeField] private float volumeFactor = 0.75f; //sideways buldge 0.5-1 keeps volume

    [Header("Collider")]
    [Range(0f, 1f), SerializeField] private float colliderShrink = 0.5f; //circle and box only

    [Header("Roll Visuals")]
    [SerializeField] private bool applyRoll = true; //fake roll from speed, for bodies whose rotation is frozen or too slippy
    [SerializeField] private float rollRadius = 0.5f;
    [SerializeField] private bool matchBodyRotation = false; //visuals copy the real body rotation (tumbling triangle, upright square)

    [Header("Surface Anchor")]
    [SerializeField] private bool anchorToSurface = true; //squash toward the contact so the body doesn't float off the ground
    [SerializeField] private float anchorExtent = 0.5f; //roughly half the body size along the impact normal

    [Header("Takeoff")]
    [SerializeField] private bool detectTakeoff = true; //stretch on a sudden upward speed gain (jumps)
    [SerializeField] private float takeoffThreshold = 2.5f;
    [SerializeField] private float takeoffKick = 0.03f; //stretch per unit of upward speed gained

    private Rigidbody2D rb;
    private BoxCollider2D boxCollider;
    private float compression; // 0 = unchanged, + = squashed, - = stretched
    private float compressionVelocity;
    private float heldCompression; //the spring rests here instead of 0 while something is holding the body squashed (charge jump)
    private bool shrinkPaused; //from a hold until the spring is back to normal
    private CapsuleCollider2D heldCollider; //flat stand-in for the circle while it is held squashed
    private Vector2 squishNormal = Vector2.up;
    private Vector2 preStepVelocity;
    private float nextImpactTime;
    private float lastCollisionTime = -10f;
    private float rollAngle;
    private float lastX; //for rolling by distance moved, which also works on remote copies whose body has no velocity

    private float baseRadius;
    private Vector2 baseBoxSize;
    private Vector2 baseBoxOffset;
    private float appliedShrink;

    public float Compression => compression;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        lastX = transform.position.x;

        if (circleCollider == null) circleCollider = GetComponent<CircleCollider2D>();
        if (circleCollider != null) baseRadius = circleCollider.radius;

        boxCollider = GetComponent<BoxCollider2D>();
        if (boxCollider != null)
        {
            baseBoxSize = boxCollider.size;
            baseBoxOffset = boxCollider.offset;
        }

        if (squishPivot != null && rollArt == null && squishPivot.childCount > 0) rollArt = squishPivot.GetChild(0);
    }

    private void FixedUpdate()
    {
        Vector2 velocity = rb.linearVelocity;

        if (detectTakeoff && Time.time - lastCollisionTime > 0.08f)
        {
            float gained = velocity.y - preStepVelocity.y;
            if (gained > takeoffThreshold) AddTakeoff(gained);
        }

        preStepVelocity = velocity; //get velocity before collision

        ApplyHeldCollider();
        ApplyColliderShrink();
    }

    private void Update()
    {
        StepSpring();
    }

    private void LateUpdate()
    {
        ApplyVisual();
    }

    private void StepSpring()
    {
        if (heldCompression == 0f && Mathf.Abs(compression) < 0.0001f && Mathf.Abs(compressionVelocity) < 0.0001f)
        {
            compression = 0f;
            compressionVelocity = 0f;
            return;
        }

        float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
        float damping = 2f * dampingRatio * Mathf.Sqrt(stiffness);

        float accel = -stiffness * (compression - heldCompression) - damping * compressionVelocity;
        compressionVelocity += accel * dt;
        compression += compressionVelocity * dt;

        float limit = Mathf.Max(maxCompression, heldCompression);
        if (compression > limit)
        {
            compression = limit;
            if (compressionVelocity > 0f) compressionVelocity = 0f;
        }
        else if (compression < -maxStretch)
        {
            compression = -maxStretch;
            if (compressionVelocity < 0f) compressionVelocity = 0f;
        }
    }

    private void ApplyVisual()
    {
        //remote players are kinematic and synced by position, so their velocity is zero: measure the roll from how far the body actually moved
        float movedX = Mathf.Clamp(transform.position.x - lastX, -2f, 2f);
        lastX = transform.position.x;

        if (squishPivot == null) return;

        float angle = Mathf.Atan2(squishNormal.y, squishNormal.x) * Mathf.Rad2Deg;
        squishPivot.rotation = Quaternion.Euler(0f, 0f, angle);
        squishPivot.localScale = new Vector3(1f - compression, 1f + compression * volumeFactor, 1f);

        //the surface is on the -normal side, so shifting the center by -normal * extent * compression keeps that edge in place
        Vector2 shift = anchorToSurface ? -squishNormal * (anchorExtent * compression) : Vector2.zero;
        squishPivot.localPosition = transform.InverseTransformVector(shift);

        if (rollArt == null) return;

        if (matchBodyRotation)
        {
            rollArt.rotation = Quaternion.Euler(0f, 0f, transform.eulerAngles.z);
        }
        else
        {
            if (applyRoll && heldCompression == 0f) rollAngle -= movedX / rollRadius * Mathf.Rad2Deg; // Dist travelled / radius = angle rolled (only horizontal). Held down = skidding, not rolling
            rollArt.rotation = Quaternion.Euler(0f, 0f, rollAngle);
        }
    }

    //a circle collider can't be flattened, so a capsule takes its place while the body is held down
    private void UseHeldCollider(bool use)
    {
        if (circleCollider == null) return;

        if (heldCollider == null)
        {
            if (!use) return;
            heldCollider = gameObject.AddComponent<CapsuleCollider2D>();
            heldCollider.direction = CapsuleDirection2D.Horizontal;
        }

        if (use)
        {
            //the capsule turns with the body, so level the body first (a circle looks the same either way, the art rolls separately)
            rb.rotation = 0f;
            transform.rotation = Quaternion.identity;
            circleCollider.radius = baseRadius;
            appliedShrink = 0f;
            heldCollider.sharedMaterial = circleCollider.sharedMaterial;
        }

        rb.freezeRotation = use;
        heldCollider.enabled = use;
        circleCollider.enabled = !use;
        if (use) ApplyHeldCollider();
    }

    //same width and height as the squashed sprite, with the bottom edge staying where the circle's was
    private void ApplyHeldCollider()
    {
        if (heldCollider == null || !heldCollider.enabled) return;

        float squash = Mathf.Clamp(compression, 0f, 0.6f);
        float diameter = baseRadius * 2f;

        heldCollider.size = new Vector2(diameter * (1f + squash * volumeFactor), diameter * (1f - squash));
        heldCollider.offset = circleCollider.offset + Vector2.down * (baseRadius * squash);
    }

    //shrink only, along the impact normal, never grows
    private void ApplyColliderShrink()
    {
        if (colliderShrink <= 0f) return;

        //no shrink while held down: the body would sink and then pop when released
        if (heldCompression == 0f && compression <= 0f) shrinkPaused = false;
        float shrink = shrinkPaused ? 0f : colliderShrink * Mathf.Clamp01(compression);
        if (Mathf.Abs(shrink - appliedShrink) < 0.0005f) return;
        appliedShrink = shrink;

        if (circleCollider != null)
        {
            circleCollider.radius = baseRadius * (1f - shrink);
        }
        else if (boxCollider != null)
        {
            Vector2 local = transform.InverseTransformDirection(squishNormal);
            bool useX = Mathf.Abs(local.x) > Mathf.Abs(local.y);

            Vector2 size = baseBoxSize;
            Vector2 offset = baseBoxOffset;

            if (useX)
            {
                float delta = baseBoxSize.x * shrink;
                size.x -= delta;
                offset.x -= Mathf.Sign(local.x) * delta * 0.5f; //keep the contact edge where it was
            }
            else
            {
                float delta = baseBoxSize.y * shrink;
                size.y -= delta;
                offset.y -= Mathf.Sign(local.y) * delta * 0.5f;
            }

            boxCollider.size = size;
            boxCollider.offset = offset;
        }
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        lastCollisionTime = Time.time;

        if (Time.time < nextImpactTime) return;

        //Covers multicorner contact
        float bestSpeed = 0f;
        Vector2 bestNormal = squishNormal;
        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector2 colNormal = collision.GetContact(i).normal;
            float speedIntoSurface = Mathf.Abs(Vector2.Dot(preStepVelocity, colNormal));
            if (speedIntoSurface > bestSpeed)
            {
                bestSpeed = speedIntoSurface;
                bestNormal = colNormal;
            }
        }

        if (bestSpeed < impactThreshold) return;

        AddImpact(bestNormal, bestSpeed);
        nextImpactTime = Time.time + retriggerCooldown;
    }


    //Public: Calls an impact
    public void AddImpact(Vector2 normal, float speed)
    {
        float excess = Mathf.Max(0f, speed - impactThreshold);
        squishNormal = normal.normalized;

        compressionVelocity += excess * kickStrength * Mathf.Sqrt(stiffness);
    }

    //Public: hold the body squashed against the ground by this amount (0 = let go, it springs back by itself)
    public void SetHold(float amount)
    {
        float previous = heldCompression;
        heldCompression = Mathf.Clamp(amount, 0f, 0.6f);
        if (previous == 0f && heldCompression > 0f) UseHeldCollider(true);
        else if (previous > 0f && heldCompression == 0f) UseHeldCollider(false);

        if (heldCompression > 0f)
        {
            squishNormal = Vector2.up;
            shrinkPaused = true;
        }
    }

    //Public: stretches along up, speed is the upward speed gained
    public void AddTakeoff(float speed)
    {
        squishNormal = Vector2.up;

        compressionVelocity -= speed * takeoffKick * Mathf.Sqrt(stiffness);
    }
}
