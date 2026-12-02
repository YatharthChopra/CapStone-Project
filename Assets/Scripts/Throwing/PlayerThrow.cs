using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// Lets Nin throw things to distract enemies. (She can't until she takes the throwable in the apartment kitchen.)
//   - There are two throws, like the two throws of a Valorant flash. S (R2 on a controller) switches between them.
//       SHORT (the default): a small lob just in front of her. Press Z (X / Square on a controller) to throw it.
//       FAR: a strong throw. Holding Z (X / Square) longer throws it further, and louder.
//   - Hold the button a moment and a line of dots shows where it will land.
//   - She throws the way she faces. On a controller, holding L2 while she holds the throw raises its arc (both throws).
//   - L1 (Esc on the keyboard) cancels a throw that is charging.
//   - The mouse is switched off (see MouseThrowing). Change that to true to bring the mouse throw back.
// There is no ammo. After a throw she has to wait for a short cooldown before she can throw again.
public class PlayerThrow : MonoBehaviour
{
    [Header("What gets thrown")]
    [SerializeField] private ThrownObject throwablePrefab;
    [SerializeField] private float throwCooldown = 3f;   // seconds to wait after a throw before the next one

    [Header("Throw strength")]
    [SerializeField] private float chargeTime = 2f;      // seconds of holding to reach a full-power throw
    [SerializeField] private float minSpeed = 10f;       // speed of the shortest throw
    [SerializeField] private float maxSpeed = 22f;       // speed of a full-power throw
    [SerializeField] private float minAngle = 30f;       // the lowest the arc can go (degrees above flat)
    [SerializeField] private float maxAngle = 65f;       // the highest the arc can go

    [Header("Quick tap (a short lob right in front of Nin)")]
    [SerializeField] private float tapTime = 0.2f;       // let go before this long and it counts as a tap
    [SerializeField] private float tapSpeed = 7f;        // a gentle throw, lands about 2 units away
    [SerializeField] private float tapAngle = 45f;       // arc of the lob (degrees above flat)
    [SerializeField] private float tapNoise = 1f;        // a tap still carries a normal distance (12 units)

    [Header("Noise when it lands")]
    // 1 = a normal noise. Enemies hear a noise from (their hearing radius x loudness) away.
    [SerializeField] private float quietNoise = 1.2f;    // a short throw
    [SerializeField] private float loudNoise = 2f;       // a full-power throw: carries about 24 units

    [Header("Aiming dots")]
    [SerializeField] private Sprite dotSprite;
    [SerializeField] private int dotCount = 16;

    // Small numbers used below, named so it's clear what they are
    private const float HandHeight = 0.6f;           // where the throw starts: this fraction of Nin's height up from her feet (hand height)
    private const float DotSize = 0.18f;             // how big each aiming dot is
    private const float DotTimeGap = 0.08f;          // seconds of flight between one dot and the next
    private const int DotSortingOrder = 20;          // draws on top of everything else
    private const float AimAdjustSpeed = 30f;        // controller: how fast holding L2 raises the arc (degrees per second)

    // Set once Nin has cancelled a throw. The how-to-play tags use it to know she has learned that.
    public static bool HasCancelled = false;
    // Same for changing the arc of a throw
    public static bool HasAimed = false;

    private float cooldownLeft;   // seconds until Nin can throw again (0 = ready)
    // True while a throw is being held (GameControls reads it, so L2 changes the arc instead of dropping the item)
    public static bool Charging { get; private set; }
    private bool charging { get { return Charging; } set { Charging = value; } }
    private const bool MouseThrowing = false;   // the mouse controls are turned off for the game

    // Nin can't throw until she has taken the throwable in the apartment kitchen (see ControlHints). A new game starts
    // locked (the Play button). It is on by default, so any other scene works when started on its own, and it
    // switches itself on when she leaves the apartment without taking it, so nobody is ever left without throws.
    public static bool Unlocked = true;

    // Which throw the button does: false = the short throw (the default), true = the far one.
    // R2 (S on the keyboard) switches it. It is kept between rooms (GameManager.ResetHints puts it back to short).
    public static bool FarThrow = false;
    private const float FarMinPower = 0.5f;   // even a quick press of the far throw goes at least this strong

    private bool aimingWithMouse;   // true if this throw was started with the mouse (otherwise the keys / controller)
    private float keyAimAngle = 45f;   // the arc when throwing with the keys / controller
    private float chargeTimer;
    private float throwableGravityScale = 3f;

    private Collider2D myCollider;
    private SpriteRenderer[] dots;

    private void Awake()
    {
        // The Player prefab now carries this script. The playtest scene also has its own copy added on top,
        // so if there are two, the later one switches itself off (otherwise every throw would happen twice).
        PlayerThrow[] all = GetComponents<PlayerThrow>();
        if (all[0] != this)
        {
            enabled = false;
            Destroy(this);
        }
    }

    private void Start()
    {
        myCollider = GetComponent<Collider2D>();
        charging = false;   // (a new room never starts with a throw held)

        // Out of the apartment without the throwable: she gets it anyway
        if (!Unlocked && !SceneManager.GetActiveScene().name.StartsWith("Apt_")) Unlocked = true;

        // Shout in the Console if something is missing, so throwing never fails quietly
        if (throwablePrefab == null)
        {
            Debug.LogError("PlayerThrow: no Throwable Prefab is set, so throwing is turned off. Drag Assets/Prefabs/Throwable into that slot.");
        }
        if (dotSprite == null)
        {
            Debug.LogWarning("PlayerThrow: no Dot Sprite is set, so the aiming dots will be invisible.");
        }

        // Use the same gravity as the thrown object, so the dots match where it really goes
        if (throwablePrefab != null)
        {
            Rigidbody2D thrownBody = throwablePrefab.GetComponent<Rigidbody2D>();
            if (thrownBody != null) throwableGravityScale = thrownBody.gravityScale;
        }

        // The aiming dots live in the world, not on the player, so they don't flip or move with her
        GameObject dotParent = new GameObject("Aim Dots");
        dots = new SpriteRenderer[dotCount];
        for (int i = 0; i < dotCount; i++)
        {
            GameObject dot = new GameObject("Dot " + i);
            dot.transform.SetParent(dotParent.transform, false);
            dot.transform.localScale = Vector3.one * DotSize;

            SpriteRenderer sr = dot.AddComponent<SpriteRenderer>();
            sr.sprite = dotSprite;
            sr.color = new Color(1f, 1f, 1f, 0.7f);
            sr.sortingOrder = DotSortingOrder;
            sr.enabled = false;
            dots[i] = sr;
        }
    }

    private void Update()
    {
        if (cooldownLeft > 0f) cooldownLeft -= Time.deltaTime;

        if (Time.timeScale == 0f || throwablePrefab == null) return;
        if (!Unlocked) return;   // she hasn't found anything to throw yet

        Mouse mouse = MouseThrowing ? Mouse.current : null;   // (null = the mouse does nothing)

        // R2 (S on the keyboard) switches between the short throw and the far throw
        if (!charging && GameControls.ThrowModePressed)
        {
            FarThrow = !FarThrow;
            AudioManager.Play(SoundId.ButtonClick);
        }

        // Start charging: the throw key / button (Z, or X / Square), or the left mouse button
        if (!charging && cooldownLeft <= 0f)
        {
            if (GameControls.ThrowPressed)
            {
                charging = true;
                chargeTimer = 0f;
                aimingWithMouse = false;
                keyAimAngle = tapAngle;
            }
            else if (mouse != null && Camera.main != null && mouse.leftButton.wasPressedThisFrame)
            {
                charging = true;
                chargeTimer = 0f;
                aimingWithMouse = true;
            }
        }

        if (!charging) return;

        // Esc or L1 cancels the throw and you keep the throwable
        bool cancelPressed = GameControls.ThrowCancelPressed || (mouse != null && mouse.rightButton.wasPressedThisFrame);
        if (cancelPressed)
        {
            charging = false;
            HasCancelled = true;
            HideDots();
            return;
        }

        chargeTimer += Time.deltaTime;

        // On a controller, holding L2 raises the arc while a throw is held (the short and the far throw). At the top it
        // starts again from the bottom, so holding it long enough picks any height.
        float aim = GameControls.ThrowAimAdjust;
        if (aim != 0f) HasAimed = true;
        keyAimAngle += aim * AimAdjustSpeed * Time.deltaTime;
        if (keyAimAngle > maxAngle) keyAimAngle = minAngle;

        // Short throw: always the same small lob right in front of Nin.
        // Far throw: a strong throw even from a tap (at least FarMinPower), and holding longer goes further still.
        Vector2 origin;
        Vector2 velocity;
        float power = 0f;
        if (FarThrow)
        {
            power = Mathf.Max(Mathf.Clamp01(chargeTimer / chargeTime), FarMinPower);
            velocity = GetLaunchVelocity(power, out origin);
        }
        else
        {
            origin = HandPosition();
            velocity = MakeTapVelocity();
        }

        // A quick tap throws straight away, so the aiming dots only show once she has held the button a bit
        if (chargeTimer < tapTime) HideDots();
        else ShowDots(origin, velocity);

        // Let go to throw
        bool released = aimingWithMouse ? (mouse != null && mouse.leftButton.wasReleasedThisFrame) : GameControls.ThrowReleased;
        if (released)
        {
            if (FarThrow) Throw(origin, velocity, Mathf.Lerp(quietNoise, loudNoise, power));
            else Throw(origin, velocity, tapNoise);
            charging = false;
            HideDots();
        }
    }

    // The short throw: always the same small lob in front of Nin (its arc follows the aim, 45 degrees unless L2 changes it)
    private Vector2 MakeTapVelocity()
    {
        float radians = keyAimAngle * Mathf.Deg2Rad;
        return (Forward() * Mathf.Cos(radians) + Up() * Mathf.Sin(radians)) * tapSpeed;
    }

    // The way Nin faces, and her "up", in the world. They turn with her, so a throw on the ceiling or on a curve of
    // Floor 4 goes the way she faces and arcs away from the floor she is standing on (not the bottom of the screen).
    private Vector2 Forward()
    {
        PlayerAnimator animator = GetComponent<PlayerAnimator>();
        float side = (animator == null || animator.FacingRight) ? 1f : -1f;
        return (Vector2)transform.right * side;
    }

    private Vector2 Up()
    {
        return transform.up;
    }

    // Where her hand is: this fraction of her height up from her feet, measured along HER up (so it is right upside down)
    private Vector2 HandPosition()
    {
        BoxCollider2D box = myCollider as BoxCollider2D;
        if (box == null)
        {
            Bounds body = myCollider.bounds;
            return new Vector2(body.center.x, body.min.y + body.size.y * HandHeight);
        }

        Vector2 feet = new Vector2(box.offset.x, box.offset.y - box.size.y / 2f);
        Vector2 hand = feet + new Vector2(0f, box.size.y * HandHeight);
        return transform.TransformPoint(hand);
    }

    // Works out where the throw starts and how fast it leaves, from how long we've charged and where we're aiming.
    // With the keys / controller she throws the way she is facing (the angle comes from R1 / L1, or 45 degrees).
    // With the mouse she throws toward the mouse, as before.
    private Vector2 GetLaunchVelocity(float power, out Vector2 origin)
    {
        // The throw starts at hand height. This is worked out from her collider, so it stays right when she is
        // resized (the art changed her size) or crouches.
        origin = HandPosition();

        float directionX;
        float angle;

        if (aimingWithMouse)
        {
            Camera cam = Camera.main;
            Vector2 mouseScreen = Mouse.current.position.ReadValue();
            Vector3 mouseWorld = cam.ScreenToWorldPoint(new Vector3(mouseScreen.x, mouseScreen.y, Mathf.Abs(cam.transform.position.z)));

            float sideways = mouseWorld.x - origin.x;
            float up = mouseWorld.y - origin.y;

            directionX = sideways >= 0f ? 1f : -1f;                                      // throw left or right
            angle = Mathf.Atan2(up, Mathf.Abs(sideways)) * Mathf.Rad2Deg;                // how steep the mouse is
            angle = Mathf.Clamp(angle, minAngle, maxAngle);
        }
        else
        {
            // Keys / controller: the way she faces, and up from the floor she is standing on
            angle = keyAimAngle;
            float keySpeed = Mathf.Lerp(minSpeed, maxSpeed, power);
            float keyRadians = angle * Mathf.Deg2Rad;
            return (Forward() * Mathf.Cos(keyRadians) + Up() * Mathf.Sin(keyRadians)) * keySpeed;
        }

        float speed = Mathf.Lerp(minSpeed, maxSpeed, power);
        float radians = angle * Mathf.Deg2Rad;
        return new Vector2(directionX * Mathf.Cos(radians), Mathf.Sin(radians)) * speed;
    }

    private void Throw(Vector2 origin, Vector2 velocity, float loudness)
    {
        ThrownObject thrown = Instantiate(throwablePrefab, origin, Quaternion.identity);
        thrown.Launch(velocity, loudness, myCollider, -Up());   // it falls toward the floor Nin stands on
        AudioManager.Play(SoundId.Throw);

        cooldownLeft = throwCooldown;
    }

    // Draws the dotted line showing the path of the throw
    private void ShowDots(Vector2 origin, Vector2 velocity)
    {
        // Falls toward the floor Nin stands on (the same direction the thrown object will fall)
        Vector2 gravity = -Up() * Mathf.Abs(Physics2D.gravity.y) * throwableGravityScale;
        Vector2 previous = origin;
        bool hitSomething = false;

        for (int i = 0; i < dots.Length; i++)
        {
            float t = (i + 1) * DotTimeGap;
            Vector2 point = origin + velocity * t + 0.5f * gravity * t * t;

            // Stop the line where it would hit a wall or the floor
            if (!hitSomething && HitsSolid(previous, point))
            {
                hitSomething = true;
            }

            dots[i].enabled = !hitSomething;
            dots[i].transform.position = new Vector3(point.x, point.y, 0f);
            previous = point;
        }
    }

    private void HideDots()
    {
        foreach (SpriteRenderer dot in dots) dot.enabled = false;
    }

    private bool HitsSolid(Vector2 from, Vector2 to)
    {
        foreach (RaycastHit2D hit in Physics2D.LinecastAll(from, to))
        {
            Collider2D thing = hit.collider;
            if (thing == null || thing.isTrigger) continue;
            if (thing.GetComponentInParent<PlayerMovement>() != null) continue;
            return true;
        }
        return false;
    }

    // Used by the old pickups. With no ammo there is nothing to refill, so a pickup just skips the
    // cooldown. Gives back false (and stays put) if Nin can already throw.
    public bool TryAddThrowable()
    {
        if (cooldownLeft <= 0f) return false;
        cooldownLeft = 0f;
        return true;
    }

    // A simple on-screen counter for testing (bottom-left)
    private void OnGUI()
    {
        if (!Unlocked) return;

        string status = cooldownLeft > 0f ? "Throw: recharging " + cooldownLeft.ToString("0.0") + "s" : "Throw: ready";
        // Show the controller's buttons if that is what the player is using
        bool pad = HintTag.UsingController;
        bool ps = GameControls.PlayStationPad;
        string switchKey = pad ? (ps ? "R2" : "RT") : "S";
        string modeText = FarThrow ? "     FAR throw (" + switchKey + " = short)" : "     SHORT throw (" + switchKey + " = far)";
        GUI.Label(new Rect(10, Screen.height - 32, 520, 25), status + modeText);

        if (charging)
        {
            // (the bar only means something for the far throw, which goes further the longer it is held)
            float power = Mathf.Clamp01(chargeTimer / chargeTime);
            if (FarThrow) GUI.Box(new Rect(10, Screen.height - 52, 200f * power, 12), GUIContent.none);
            string cancelText = pad ? (ps ? "Let go to throw    L1 to cancel    hold L2 to change the arc" : "Let go to throw    LB to cancel    hold LT to change the arc")
                                    : "Let go to throw    Esc to cancel";
            GUI.Label(new Rect(220, Screen.height - 56, 400, 25), cancelText);
        }
    }
}
