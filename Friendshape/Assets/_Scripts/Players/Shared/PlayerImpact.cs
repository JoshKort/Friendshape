using UnityEngine;

//Anything a hit can throw across the level. Controllers implement this.
public interface ILaunchable
{
    void Launch(Vector2 velocity);
}

//Lets the Circle launch other players by running into them. Added automatically by the three controllers.
//
//Every player only simulates its own body on its own computer, and other players are kinematic copies there. So nothing is sent over the network:
//the player who GETS hit notices a fast player touching them (the copy's speed is measured from how it moves) and launches itself.
//The player who DID the hitting slows down on their own computer, as if the hit took some of their momentum.
public class PlayerImpact : MonoBehaviour
{
    [Header("Launching others (only used by players with power > 0)")]
    public float launchPower; //0 = can't launch anyone, 1 = full strength (the Circle)

    [Header("Being launched")]
    [SerializeField] private float minHitSpeed = 14f; //slower hits just bump
    [SerializeField] private float transfer = 0.9f; //how much of the hitter's speed the victim leaves with
    [Range(0f, 60f), SerializeField] private float launchAngle = 28f; //degrees above flat, so the victim flies in an arc
    [SerializeField] private float cooldown = 0.6f;

    [Header("Hitting")]
    [Range(0f, 1f), SerializeField] private float hitterKeeps = 0.45f; //share of the hitter's speed left after a launch

    private Rigidbody2D rb;
    private ILaunchable launchable;
    private Vector2 lastPosition;
    private Vector2 measured; //velocity worked out from movement, works for kinematic network copies too
    private Vector2 velocityAtStepStart; //velocity before the physics step that caused a collision
    private float nextLaunchTime;

    public Vector2 Velocity => measured;

    public static PlayerImpact EnsureOn(GameObject player, float power)
    {
        PlayerImpact impact = player.GetComponent<PlayerImpact>();
        if (impact == null) impact = player.AddComponent<PlayerImpact>();

        impact.launchPower = power;
        return impact;
    }

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        launchable = GetComponent<ILaunchable>();
        lastPosition = Position();
    }

    private Vector2 Position() => rb.bodyType == RigidbodyType2D.Dynamic ? rb.position : (Vector2)transform.position;

    private void FixedUpdate()
    {
        velocityAtStepStart = rb.linearVelocity;

        Vector2 position = Position();
        Vector2 now = (position - lastPosition) / Time.fixedDeltaTime;
        lastPosition = position;

        float blend = 1f - Mathf.Exp(-Time.fixedDeltaTime / 0.08f); //network copies move in frame sized jumps, so smooth it
        measured = rb.bodyType == RigidbodyType2D.Dynamic ? rb.linearVelocity : Vector2.Lerp(measured, now, blend);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        Rigidbody2D otherBody = collision.rigidbody;
        PlayerImpact other = otherBody != null ? otherBody.GetComponent<PlayerImpact>() : null;
        if (other == null || other == this || rb.bodyType != RigidbodyType2D.Dynamic) return;

        //we hit someone fast: lose part of the momentum on this computer
        if (launchPower > 0f && Mathf.Abs(velocityAtStepStart.x) > minHitSpeed && Time.time >= nextLaunchTime)
        {
            Vector2 velocity = rb.linearVelocity;
            velocity.x = velocityAtStepStart.x * hitterKeeps;
            rb.linearVelocity = velocity;
        }

        //someone fast hit us: get launched
        if (other.launchPower > 0f && launchable != null && Time.time >= nextLaunchTime)
        {
            float away = Mathf.Sign(transform.position.x - other.transform.position.x);
            float closing = (other.measured.x - velocityAtStepStart.x) * away; //how fast it was coming at us
            if (closing < minHitSpeed) return;

            float speed = closing * transfer * other.launchPower;
            Vector2 direction = new Vector2(away, Mathf.Tan(launchAngle * Mathf.Deg2Rad)).normalized;
            launchable.Launch(direction * speed);
            nextLaunchTime = Time.time + cooldown;
        }
    }
}
