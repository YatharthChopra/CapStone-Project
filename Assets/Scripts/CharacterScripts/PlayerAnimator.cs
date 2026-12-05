using UnityEngine;

// Tells Nin's Animator what she is doing, so it plays the right animation:
//   Idle, Walk, Jump (in the air), Crawl (crouching and moving), CrouchIdle (crouching still).
// The Animator Controller (Assets/Animation/Nin) decides how the animations blend into each other.
// Goes on the Player, next to PlayerMovement. The "Visual" child holds the SpriteRenderer and the Animator.
public class PlayerAnimator : MonoBehaviour
{
    [Header("The picture and its animator (both on the Visual child)")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Animator animator;

    [Header("Look")]
    // The pictures are only 64 pixels, so they come in tiny. This scales them up so a standing Nin
    // is about as tall as her 2-unit collider. Change it if Nin looks too big or too small.
    [SerializeField] private float spriteScale = 3.6f;
    [SerializeField] private float feetNudgeY = 0f;   // nudge the picture up (+) or down (-) if her feet float or sink
    [SerializeField] private bool spritesFaceRight = true;   // which way the drawings face

    [Header("Hiding")]
    [Range(0f, 1f)] [SerializeField] private float hiddenAlpha = 0.45f;   // how see-through Nin is while hiding

    // Small numbers, named so it's clear what they are
    private const float MovingSpeed = 0.2f;        // slower than this counts as standing still
    private const float AirGraceTime = 0.08f;      // must be off the ground this long to count as "in the air"
    private const float FullJumpSpeed = 12f;       // same as the jump force in PlayerMovement
    private const float FullWalkSpeed = 4f;        // same as the walk speed in PlayerMovement
    private const float FullCrouchSpeed = 2f;      // same as the crouch speed in PlayerMovement
    private const float FacingSpeed = 0.05f;       // moving slower than this doesn't change which way she faces
    private const float FacingDeadZone = 0.2f;     // closer than this to something counts as standing right on it
    private const float CrouchTransitionTime = 0.36f;   // the crouch-down / stand-up animation: 5 pictures at 14 per second

    private const float DeathScreenDelay = 1.6f;   // how long the death animation gets before the Game Over screen

    private const int NoTransition = 0;
    private const int CrouchingDown = 1;
    private const int StandingUp = 2;

    private PlayerMovement movement;
    private Rigidbody2D body;
    private HidingScript hiding;
    private float airTimer;
    private bool facingRight = true;
    private bool wasCrouching;
    private float transitionTimer;   // counts down while the crouch-down or stand-up animation plays
    private int transition;          // 0 = none, 1 = crouching down, 2 = standing up
    private bool dead;               // true once she has been caught
    private float deathTimer;        // counts down while the death animation plays
    private bool gameOverShown;

    public bool inAlcove;
    private float alcoveTimer;
    public int alcoveProgress;

    // The item she carries (PlayerCarry) reads this to know which side to hold it on
    public bool FacingRight { get { return facingRight; } }
    public bool IsDead { get { return dead; } }
    // NinActions draws its one-off animations on this
    public SpriteRenderer Picture { get { return spriteRenderer; } }

    // Turns Nin toward a spot, like the door she is opening. Right on top of it, she keeps facing the way she was.
    public void FaceToward(float targetX)
    {
        float distance = targetX - transform.position.x;
        if (Mathf.Abs(distance) < FacingDeadZone) return;

        facingRight = distance > 0f;
        spriteRenderer.flipX = spritesFaceRight ? !facingRight : facingRight;
    }

    // Called by GameFlow when Nin is caught. She freezes and plays her death animation (the crawling one if she
    // was crouching), and the Game Over screen comes up a moment later.
    public void PlayDeath()
    {
        if (dead) return;
        dead = true;
        deathTimer = DeathScreenDelay;

        movement.enabled = false;   // no more walking
        body.linearVelocity = new Vector2(0f, body.linearVelocity.y);
        spriteRenderer.color = Color.white;

        animator.SetBool("Crouching", movement.IsCrouching);   // picks which death animation plays
        animator.SetBool("Moving", false);
        animator.SetBool("InAir", false);
        animator.SetInteger("Transition", NoTransition);
        animator.SetBool("Dead", true);
    }

    // Waits for the death animation to play, then shows the Game Over screen
    private void UpdateDeath()
    {
        deathTimer -= Time.deltaTime;
        if (deathTimer > 0f || gameOverShown) return;

        gameOverShown = true;
        GameFlow.ShowGameOverScreen();
    }

    private void Awake()
    {
        movement = GetComponent<PlayerMovement>();
        body = GetComponent<Rigidbody2D>();
        hiding = GetComponent<HidingScript>();   // may be missing, that's fine

        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (animator == null) animator = GetComponentInChildren<Animator>();

        // crawl animation, so the movement script shouldn't squash the picture
        movement.SetSquashVisualWhenCrouching(false);

        PlaceThePicture();

        // The one-off animations (waking up, stairs...). Added here so the prefab doesn't need changing.
        if (GetComponent<NinActions>() == null) gameObject.AddComponent<NinActions>();
    }

    // Scales the picture up and stands it on the bottom of the collider.
    // (Every picture has its pivot at Nin's feet, so no lifting is needed.)
    private void PlaceThePicture()
    {
        BoxCollider2D box = GetComponent<BoxCollider2D>();
        float feetY = box.offset.y - box.size.y / 2f;

        Transform picture = spriteRenderer.transform;
        picture.localScale = new Vector3(spriteScale, spriteScale, 1f);
        picture.localPosition = new Vector3(0f, feetY + feetNudgeY, 0f);
    }

    // When Nin starts or stops crouching, plays the one-off crouch-down or stand-up animation first.
    // While it plays, the Animator waits (the "Transition" number stops it switching to walk/idle).
    private void UpdateCrouchTransition(bool crouching)
    {
        if (crouching != wasCrouching)
        {
            transition = crouching ? CrouchingDown : StandingUp;
            transitionTimer = CrouchTransitionTime;
            wasCrouching = crouching;
        }

        if (transition == NoTransition) return;

        transitionTimer -= Time.deltaTime;
        if (transitionTimer <= 0f) transition = NoTransition;
    }

    private void UpdateAlcoveTransition(bool InAlcove)
    {
        if (alcoveTimer <= 0f)
        {
            if (alcoveProgress == 0)
            {
                alcoveTimer = 0.20f;
            }
            else if(alcoveProgress == 2)
            {
                alcoveTimer = 0.30f;
            }

        }
        
        if (alcoveTimer < 0f) return;

        alcoveTimer -= Time.deltaTime;
        if (alcoveTimer <= 0f)
        {
            if (alcoveProgress == 0) alcoveProgress = 1;
            else if (alcoveProgress == 2)
            {
                alcoveProgress = 0;
                inAlcove = false;
                
                animator.SetBool("InAlcove", false);
            }
                    
        }
           
        animator.SetInteger("AlcoveProgress", alcoveProgress);
    }

    public void EnterAlcove(bool enteringAlcove)
    {
        animator.SetBool("InAlcove", enteringAlcove);
        inAlcove = true;
        if (!enteringAlcove)
        {
            alcoveProgress = 2;
        }
    }

    private void LateUpdate()
    {
        if (dead)
        {
            UpdateDeath();
            return;
        }

        Vector2 velocity = body.linearVelocity;
        bool winding = GameFlow.IsFreeMovementScene;   // winding levels have no jumping, and up/down counts as walking

        float speed = winding ? velocity.magnitude : Mathf.Abs(velocity.x);
        bool moving = speed > MovingSpeed;
        bool crouching = movement.IsCrouching;

        // Only count as "in the air" after a moment, so tiny bumps don't flash the jump picture
        if (movement.IsGrounded || winding) airTimer = 0f;
        else airTimer += Time.deltaTime;
        bool inAir = airTimer > AirGraceTime;

        // Walk and crawl play faster the faster Nin moves, so her feet match the ground
        float fullSpeed = crouching ? FullCrouchSpeed : FullWalkSpeed;
        float jumpProgress = Mathf.InverseLerp(FullJumpSpeed, -FullJumpSpeed, velocity.y);   // 0 = going up, 1 = coming down

        UpdateCrouchTransition(crouching);
        if (inAlcove) UpdateAlcoveTransition(inAlcove);


        animator.SetBool("Moving", moving);
        animator.SetInteger("Transition", transition);
        animator.SetBool("Crouching", crouching);
        animator.SetBool("InAir", inAir);
        animator.SetFloat("WalkRate", Mathf.Clamp(speed / fullSpeed, 0.5f, 1.5f));
        animator.SetFloat("JumpProgress", jumpProgress);

        //Checks if player is rotated.
        
        // Face the way we're walking. "Right" is Nin's own right (transform.right), so it is also correct upside down
        // and on the curves of Floor 4, where the world's left and right don't match hers. (changed: this used to
        // look at the world x speed only, which stopped updating on the sideways parts of a curve)
        float alongRight = Vector2.Dot(velocity, transform.right);
        if (Mathf.Abs(alongRight) > FacingSpeed) facingRight = alongRight > 0f;
        spriteRenderer.flipX = spritesFaceRight ? !facingRight : facingRight;

        // See-through while hiding (the hiding script also tints her, but only very slightly)
        bool isHidden = hiding != null && hiding.hiding;
        // ...except at spots where she hides in front of the object (the flower pot): there she stays solid
        bool seeThrough = isHidden && !InFrontHidingSpot.IsTouching(GetComponent<Collider2D>());
        spriteRenderer.color = seeThrough ? new Color(1f, 1f, 1f, hiddenAlpha) : Color.white;
    }
}
