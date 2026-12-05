using UnityEngine;
using UnityEngine.InputSystem;

// Basic side-scroller movement for Nin.
// Controls: see GameControls (arrow keys to move, Down or Left Ctrl to crouch). Jumping is turned off (see Allow Jump).
[RequireComponent(typeof(Rigidbody2D))]
[RequireComponent(typeof(BoxCollider2D))]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float walkSpeed = 4f;   // was 5: slower so shadows can actually catch her
    [SerializeField] private float crouchSpeed = 2f;   // slower while crouching so sneaking feels different
    [SerializeField] private float alcoveSpeed = 3f;
    [SerializeField] private float jumpForce = 12f;
    // Jumping is turned off
    // Tick this to bring it back.
    [SerializeField] private bool allowJump = false;

    [Header("Up / Down (W and S)")]
    // W/S are always read (see MoveInput), but the player only moves up/down
    // when this is ticked. Left off for now because it fights with gravity and jumping.
    // We can turn it on later once we know how the level uses it.
    [SerializeField] private bool allowVerticalMove = false;
    [SerializeField] private float verticalSpeed = 3f;

    [Header("Crouch")]
    [Range(0.2f, 1f)]
    [SerializeField] private float crouchHeightMultiplier = 0.5f;  // 0.5 = half height
    // Optional: drag the sprite child in here so it also shrinks when crouching
    [SerializeField] private Transform visual;
    // If the player has a crawl animation, we don't want to squash the picture
    private bool squashVisualWhenCrouching = true;

    [Header("Ground Check")]
    [SerializeField] private float groundCheckDistance = 0.05f;

    // Other scripts (enemy AI, camera, etc.) can read these
    public bool IsCrouching { get; private set; }
    public bool IsGrounded { get; private set; }
    public Vector2 MoveInput { get; private set; }   // x = A/D, y = S/W

    public bool InAlcove = false; // this tracks weather the player is in an alcove

    // PlayerAnimator turns the squashing off, because it plays a crawl animation instead
    public void SetSquashVisualWhenCrouching(bool squash)
    {
        squashVisualWhenCrouching = squash;
    }

    private Rigidbody2D rb;
    private BoxCollider2D box;
    private ContactFilter2D filter;
    private readonly Collider2D[] hits = new Collider2D[8];

    private Vector2 standingSize;
    private Vector2 standingOffset;
    private bool jumpPressed;
    private float originalGravity;

    public bool GravityFlip = false;
    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        box = GetComponent<BoxCollider2D>();
        rb.freezeRotation = true;   // so the player doesn't tip over
        originalGravity = rb.gravityScale;

        // Winding levels (see GameFlow.FreeMovementScenes) turn the up/down movement on by themselves
        if (GameFlow.IsFreeMovementScene) allowVerticalMove = false; // turned to false so gravity sections can function -Alice

        // Remember the standing collider so we can go back to it after crouching
        standingSize = box.size;
        standingOffset = box.offset;

        // Ignore triggers when checking for ground / ceiling
        filter = new ContactFilter2D();
        filter.useTriggers = false;

        // Only count things Nin can really bump into. Alice's camera colliders (the CameraColliders layer, and the Main Camera on the Camera layer) are solid but only stop the camera,
        // so they must not count as a ceiling (they were stopping her from standing up) or as the ground.
        int canHit = Physics2D.GetLayerCollisionMask(gameObject.layer) & ~LayerMask.GetMask("CameraColliders", "Camera");
        filter.SetLayerMask(canHit);
    }

    private void Update()
    {
        // The keys and buttons are all set in GameControls (left / right, and up / down in the winding levels)
        MoveInput = new Vector2(GameControls.MoveX, GameControls.MoveY);

        // Jumping is turned off (see Allow Jump). Space is now "swing the weapon", so it no longer jumps.

        // Down crouches and Up stands up again (the same way Up goes into an alcove and Down comes out of it).
        // Left Ctrl or clicking the left stick switches either way.
        // (In an alcove, Down is for coming out of it, so it doesn't crouch there.)
        if (!InAlcove)
        {
            if (GameControls.CrouchPressed) wantsCrouch = true;
            else if (GameControls.CrouchTogglePressed) wantsCrouch = !wantsCrouch;
            else if (wantsCrouch && GameControls.StandUpPressed)
            {
                wantsCrouch = false;
                GameControls.UseUpPress();   // this Up press must not also send her into an alcove
            }
        }

        HandleCrouch(wantsCrouch);
    }

    private bool wantsCrouch;   // what the player last asked for: crouched (true) or standing (false)

    // Going into an alcove: she stands up first
    public void StandUpForAlcove()
    {
        wantsCrouch = false;
    }

    private void FixedUpdate()
    {
        IsGrounded = CheckGrounded();

        float speed = IsCrouching ? crouchSpeed : InAlcove ? alcoveSpeed : walkSpeed; // if the player is crouching is sets the speed to crouchspeed, otherwise if they are in an alcove it becomes the alcove speed.
        if (GravityFlip)
        {
            Vector2 verticalDir = transform.up;
            Vector2 horizontalDir = transform.right;

            horizontalDir *= MoveInput.x;
            Vector2 GravityDir = verticalDir * -9.81f/2;
            //verticalDir *= -9.8f*Time.deltaTime;
            
            if (allowVerticalMove)
            {
                // Turn gravity off so W/S can move us up and down freely
                rb.gravityScale = 0f;
                verticalDir = verticalDir * MoveInput.y * verticalSpeed;

            }
            else
            {
                //rb.gravityScale = originalGravity;

                // Can only jump on the ground, and not while crouching
                if (jumpPressed && IsGrounded && !IsCrouching)
                {
                    verticalDir = (Vector2)transform.up * jumpForce;
                }
            }

            rb.linearVelocity = horizontalDir * speed+ GravityDir + verticalDir;

        }
        else
        {
            Vector2 velocity = rb.linearVelocity;
            velocity.x = MoveInput.x * speed;
            //float verticalVel = velocity.y;
            //velocity.y = 0;
            if (allowVerticalMove)
            {
                // Turn gravity off so W/S can move us up and down freely
                rb.gravityScale = 0f;
                velocity.y = MoveInput.y * verticalSpeed;
            }
            else
            {
                rb.gravityScale = originalGravity;

                // Can only jump on the ground, and not while crouching
                if (jumpPressed && IsGrounded && !IsCrouching)
                {
                    velocity.y = jumpForce;
                }
            }
            //velocity.y = verticalVel;
            //Debug.Log("vertical" + velocity + "Gravity" + Physics2D.gravity);
            rb.linearVelocity = velocity;
        }

        jumpPressed = false;

    }
    
    private void HandleCrouch(bool ctrlHeld)
    {
        if (ctrlHeld && !IsCrouching)
        {
            SetCrouch(true);
        }
        else if (!ctrlHeld && IsCrouching && CanStandUp())
        {
            // If something is above our head we stay crouched until it's clear
            SetCrouch(false);
        }
    }

    private void SetCrouch(bool crouch)
    {
        IsCrouching = crouch;

        float heightMult = crouch ? crouchHeightMultiplier : 1f;
        float newHeight = standingSize.y * heightMult;

        box.size = new Vector2(standingSize.x, newHeight);

        // Move the offset so the feet stay in the same place (otherwise we'd float or sink)
        float feetY = standingOffset.y - standingSize.y / 2f;
        box.offset = new Vector2(standingOffset.x, feetY + newHeight / 2f);

        if (visual != null && squashVisualWhenCrouching)
        {
            Vector3 s = visual.localScale;
            visual.localScale = new Vector3(s.x, crouch ? Mathf.Abs(s.y) * crouchHeightMultiplier : Mathf.Abs(s.y) / crouchHeightMultiplier, s.z);
            // Keep the sprite's bottom lined up with the collider's bottom
            Vector3 p = visual.localPosition;
            visual.localPosition = new Vector3(p.x, box.offset.y, p.z);
        }
    }

    private bool CheckGrounded()
    {
        // Small box just under the feet
        Bounds b = box.bounds;
        Vector2 center = new Vector2(b.center.x, b.min.y - groundCheckDistance / 2f);
        Vector2 size = new Vector2(b.size.x * 0.9f, groundCheckDistance);
        return OverlapsSomethingElse(center, size);
    }

    private bool CanStandUp()
    {
        // Box covering the extra space we need to stand back up
        Bounds b = box.bounds;
        float extra = standingSize.y - box.size.y;
        /*
        Vector2 center = new Vector2(b.center.x, b.max.y + extra / 2f);
        Vector2 size = new Vector2(b.size.x * 0.9f, extra);
        */
        Vector2 center = transform.position + transform.up;
        Vector2 size = new Vector2(b.size.x * 0.9f, extra);
        bool blocked = OverlapsSomethingElse(center, size);
        return !blocked;
    }

    // True if the box touches any collider that isn't the player
    private bool OverlapsSomethingElse(Vector2 center, Vector2 size)
    {
        int count = Physics2D.OverlapBox(center, size, 0f, filter, hits);
        for (int i = 0; i < count; i++)
        {
            if (hits[i] != box)
            {
                return true;
            }
        }
        return false;
    }


 
}
