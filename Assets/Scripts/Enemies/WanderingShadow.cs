using System.Collections.Generic;
using UnityEngine;

// The Wandering Shadow enemy:
//   Idle    -> stands still, goes to Stalk after 5 seconds
//   Stalk   -> walks to one end of its wander zone, then back to Idle. If the player is anywhere in the outer
//              ring while it walks, it goes to Inspect
//   Inspect -> walks to a light, noise or player it noticed ("??"), then goes to Idle (or Alert if the player
//              comes into the inner ring)
//   Alert   -> has seen the player ("!!"). It walks toward them and goes to Attack after a moment, or at once if
//              they are within arm's reach. (It does not use the detection meter, only the eyes do.)
//              If it loses sight of them first, it goes to Hunting
//   Attack  -> chases the player and swings once they are in reach. A swing that has started always catches them
//              (game over). If they get into a hiding spot before it swings, it goes to Hunting. Once Nin has been
//              caught it stops completely.
//   Hunting -> goes to where it last saw the player and paces back and forth around there. If the player is in
//              the inner ring (not hidden) it attacks again. After 5 seconds without seeing them, back to Idle
//
// After a chase that fails (it saw the player but did not catch them), Idle first walks back to the spawn point
// (where the shadow was placed in the scene), and then it patrols its wander zone again.
//
// The two rings are invisible circles around the shadow (they follow Jasmine's state diagram):
//   inner ring = about as far as it can see ("Inner Ring Radius")
//   outer ring = the bigger one, how far it can hear ("Hearing Radius")
// Hidden players and players behind a wall are never noticed by a ring.
//
// On flat levels it only walks left and right. On winding levels (see GameFlow.FreeMovementScenes)
// there is no gravity and it moves in any direction, so it can follow diagonal corridors.
[RequireComponent(typeof(Rigidbody2D))]
public class WanderingShadow : EnemyBase
{
    // (Stunned is only ever set by Stun(), when Nin hits it with a weapon)
    // (new states go on the end, because Unity saves them as numbers)
    public enum State { Idle, Stalk, Inspect, Alert, Attack, Stunned, Hunting }

    [SerializeField] private State state = State.Idle;

    // The sprite animator and the audio manager read these
    public State CurrentState { get { return state; } }
    public bool IsWindingUp { get { return isWindingUp; } }
    public bool IsStunned { get { return state == State.Stunned; } }

    [Header("Speeds")]
    [SerializeField] private float walkSpeed = 2f;
    [SerializeField] private float inspectSpeed = 4f;
    [SerializeField] private float chaseSpeed = 5f;
    [SerializeField] private float alertApproachSpeed = 3f;   // how fast it walks toward the player while Alert

    [Header("Wander zone (the grey box on the paper map)")]
    // The zone is centred on wherever the enemy is placed, and goes this far each way
    [SerializeField] private float wanderHalfWidth = 5f;
    // Flat levels: use a grey zone box's exact left and right edges instead
    [SerializeField] private bool useZoneEdges = false;
    [SerializeField] private float zoneLeftEdge;
    [SerializeField] private float zoneRightEdge;
    // Winding levels: the zone is a slanted box, so we store the two ends of its long side
    [SerializeField] private bool useZoneEnds = false;
    [SerializeField] private Vector2 zoneEndA;
    [SerializeField] private Vector2 zoneEndB;

    [Header("Timers")]
    [SerializeField] private float idleTime = 5f;        // Idle -> Stalk
    // Extra rule (not in the doc): if the player stays behind a wall this long during Attack, the shadow loses
    // them and starts Hunting. (Getting into a hiding spot does that at once.) Set to 0 to turn it off.
    [SerializeField] private float giveUpTime = 2.5f;

    [Header("Hunting")]
    [SerializeField] private float huntTime = 5f;        // out of its sight this long -> back to Idle
    [SerializeField] private float huntSpeed = 3.5f;
    [SerializeField] private float huntRange = 6f;       // how far it paces each side of where it last saw the player

    [Header("Detection")]
    [SerializeField] private float innerRingRadius = 5.5f;   // the inner ring (see the notes at the top)
    [SerializeField] private float lightRadius = 12f;    // how close a light has to be to catch its attention
    // Wandering Shadows don't use the detection meter any more. Seeing Nin makes it Alert, and after this long
    // (or right away if she is within arm's reach) it attacks.
    [SerializeField] private float alertTime = 1f;

    [Header("Attack")]
    [SerializeField] private float attackRange = 1.8f;
    [SerializeField] private float attackWindup = 0.5f;  // warning time before the swing lands

    [Header("Searching")]
    [SerializeField] private float searchTime = 3f;           // how long it looks around after reaching a noise or light
    [SerializeField] private float searchTurnTime = 1f;       // it looks the other way this often while searching
    // Lets a shadow walk past (behind) crouch boxes when it is wandering, investigating a noise or hunting. Without
    // this a shadow stopped at the first box and never reached a noise on the other side, so a throw past a box
    // could not lure it. It still can't CHASE into a box (it is too tall), so hiding in one is still safe.
    [SerializeField] private bool wanderThroughCrouchSpots = true;

    [Header("For special spots (off for normal shadows)")]
    [SerializeField] private bool startsOnCeiling = false;   // upside-down corridors: stand on the ceiling from the start
    // Walk to whichever end of the zone is farther away (a steady back-and-forth) instead of picking one at random
    [SerializeField] private bool walksEndToEnd = false;
    // A chase or an investigation can't take it further than this from its spawn point (0 = no limit). It gives up
    // and walks back. Used where a shadow must never wander into the next section.
    [SerializeField] private float leashDistance = 0f;
    // Copy Nin's gravity zones (walk up a curved wall, across a ceiling). Off, so a shadow stays on its own floor and
    // can't float up a curve into the next section. (Only Floor 4 has gravity zones.)
    [SerializeField] private bool followsGravityZones = false;

    [Header("Look")]
    [SerializeField] private SpriteRenderer bodySprite;  // just used to flash during the attack windup

    // Small numbers we use in a few places, named so it's clear what they are
    private const float ArriveDistance = 0.3f;          // closer than this to a target counts as "arrived"
    private const float FlatZoneTolerance = 0.5f;       // flat levels: how far outside the zone before we walk back in
    private const float WindingZoneTolerance = 1.5f;    // winding levels: same thing
    private const float LightCooldownTime = 3f;         // after checking out a light, ignore lights for this long
    private const float BackOffTime = 3f;               // after being stunned, ignore the player this long
    private const float BlockedPauseTime = 1f;          // a box stopped a chase: don't restart the chase for this long
    private const float AlertLostGrace = 0.3f;          // Alert: out of sight this long counts as lost
    private const float HuntEndPause = 0.5f;            // Hunting: how long it stops before turning round
    private const float TrailStep = 1f;                 // winding levels: how far apart the remembered spots are
    private const float CloseEnoughToHome = 1.5f;       // blocked this near the spawn point still counts as home
    private const float VerticalReach = 2.5f;           // flat levels: how far above or below we can still hit the player
    private const float StuckSpeed = 0.2f;              // moving slower than this while trying to move means we're stuck
    private const float StuckTime = 0.6f;               // stuck for this long means we give up on the walk
    private const float CrouchCheckDistance = 0.9f;     // how far ahead we look for a crouch spot
    private const float CrouchCheckRadius = 0.25f;

    private Rigidbody2D rb;
    private Collider2D bodyCollider;
    private bool freeMovement;     // true in winding levels (no gravity, can move up and down)
    private Vector2 home;          // the spawn point: where it was placed in the scene
    private bool goingHome;        // true after a chase, until it is back at the spawn point
    // Winding levels: the way it has walked from the spawn point, so it can follow it back instead of walking
    // straight at a wall
    private readonly List<Vector2> trail = new List<Vector2>();
    private Vector2 zoneA, zoneB;  // the two ends of the wander zone

    // Timers
    private float stateTimer;      // how long we've been in the current state
    private float lostSightTimer;  // Alert: how long the player has been out of sight
    private float lostTrackTimer;  // Attack: how long the player has been behind a wall
    private float huntTimer;       // Hunting: how long since it last saw the player
    private Vector2 huntSpot;      // Hunting: the place it paces around
    private bool reachedHuntSpot;  // Hunting: false while still walking there
    private int huntSide;          // Hunting: which side of the spot it is walking to (1 or -1)
    private float huntPauseTimer;  // Hunting: time left standing at the end of its pacing
    private float searchTimer;     // Inspect: how long we've been looking around at the spot
    private float searchTurnTimer;
    private bool isSearching;      // Inspect: true once we've reached the spot
    private float lightCooldown;
    private float backOffTimer;
    private float windupTimer;
    private float stuckTimer;
    private float stunTimer;       // Stunned: seconds left
    private Vector2 lastSeenPlayerPosition;   // where it last saw the player (it goes there to search)

    // Targets
    private Vector2 stalkTarget;
    private Vector2 blockedEnd;       // the end of the zone a crouch box stopped it from reaching last time
    private bool hasBlockedEnd;
    private Vector2 inspectTarget;
    private bool heardNoise;
    private Vector2 noisePosition;

    // Movement
    private Vector2 moveDirection; // which way we want to walk this frame (zero = stand still)
    private float currentSpeed;
    private bool isBlocked;        // true if we're hitting a crouch spot or a wall
    private bool crouchBlocked;    // true if specifically a crouch spot is in the way (we're too tall to go in)

    // Alice's gravity flips (see RotationScript). Nin can walk on the ceiling and around curves, so a shadow in one
    // of those zones is pulled toward the same surface. "Surface up" is the direction away from the surface it is
    // standing on: straight up normally, straight down on the ceiling, away from the centre on a curve.
    // It only starts when a shadow touches a GravityFlipSegment, so everywhere else it moves exactly as before.
    private const float SurfacePullSpeed = 4.9f;   // how fast it is pulled onto the surface (the same as Nin's pull)
    private Vector2 surfaceUp = Vector2.up;
    private bool onFlippedGravity;                  // true once it has entered an upside-down or curved zone
    private GravityType gravityType = GravityType.Normal;
    private bool curveInverted;

    // The shadow animator reads these so the picture can be turned to stand on the ceiling
    public Vector2 SurfaceUp { get { return surfaceUp; } }
    public bool UsesFlippedGravity { get { return onFlippedGravity; } }

    // Attacking
    private bool isWindingUp;      // true during the warning before a swing lands
    private Color normalColor;

    protected override void Start()
    {
        base.Start();

        rb = GetComponent<Rigidbody2D>();
        rb.freezeRotation = true;

        // In winding levels the player has no gravity, so the shadows don't either
        freeMovement = GameFlow.IsFreeMovementScene;
        if (freeMovement) rb.gravityScale = 0f;

        // The same as if it had walked into an upside-down gravity zone, so it is pulled up onto the ceiling
        if (freeMovement && startsOnCeiling)
        {
            onFlippedGravity = true;
            gravityType = GravityType.UpsideDown;
            surfaceUp = Vector2.down;
        }

        bodyCollider = GetComponent<Collider2D>();
        IgnoreCollisionsWithPlayerAndOtherShadows();

        home = transform.position;
        SetUpZone();

        if (bodySprite != null) normalColor = bodySprite.color;

        SetFacing(1);
        ChangeState(State.Idle);
    }

    // Shadows shouldn't push the player around, or block each other (the lobby has 8 in one zone)
    private void IgnoreCollisionsWithPlayerAndOtherShadows()
    {
        if (playerCollider != null) Physics2D.IgnoreCollision(bodyCollider, playerCollider);

        foreach (WanderingShadow other in FindObjectsByType<WanderingShadow>(FindObjectsInactive.Exclude))
        {
            if (other != this) Physics2D.IgnoreCollision(bodyCollider, other.GetComponent<Collider2D>());
        }
    }

    // Works out the two ends of the wander zone
    private void SetUpZone()
    {
        if (freeMovement)
        {
            if (useZoneEnds)
            {
                zoneA = zoneEndA;
                zoneB = zoneEndB;
            }
            else
            {
                zoneA = home + Vector2.left * wanderHalfWidth;
                zoneB = home + Vector2.right * wanderHalfWidth;
            }
        }
        else
        {
            float left = useZoneEdges ? zoneLeftEdge : home.x - wanderHalfWidth;
            float right = useZoneEdges ? zoneRightEdge : home.x + wanderHalfWidth;
            zoneA = new Vector2(left, home.y);
            zoneB = new Vector2(right, home.y);
        }
    }

    protected override void HearNoise(Vector2 position)
    {
        // Idle and Stalk shadows get distracted by noise
        if (state == State.Idle || state == State.Stalk)
        {
            heardNoise = true;
            noisePosition = position;
        }
        // One that is already investigating goes to the new noise instead (it's trying to work out what's going on)
        else if (state == State.Inspect)
        {
            inspectTarget = position;
            isSearching = false;
            searchTimer = 0f;
        }
    }

    // ---------------------------------------------------------------- the state machine

    private void Update()
    {
        if (player == null) return;

        // Nin has been caught: stop attacking and just stand there (otherwise it keeps swinging at her while she dies)
        if (PlayerIsDead)
        {
            moveDirection = Vector2.zero;
            if (state != State.Idle) ChangeState(State.Idle);
            return;
        }

        stateTimer += Time.deltaTime;
        moveDirection = Vector2.zero;   // each state sets this again if it wants to walk
        if (lightCooldown > 0f) lightCooldown -= Time.deltaTime;
        if (backOffTimer > 0f) backOffTimer -= Time.deltaTime;

        // (not while walking back, that is when the trail gets used up)
        if (freeMovement && !(state == State.Idle && goingHome)) RememberTrail();

        // Too far from its spawn point while chasing or investigating: give up and walk back
        bool awayFromZone = state == State.Inspect || state == State.Alert || state == State.Attack || state == State.Hunting;
        if (leashDistance > 0f && awayFromZone && !isWindingUp && Vector2.Distance(transform.position, home) > leashDistance)
        {
            backOffTimer = BackOffTime;
            goingHome = true;
            ChangeState(State.Idle);
            return;
        }

        switch (state)
        {
            case State.Idle: UpdateIdle(); break;
            case State.Stalk: UpdateStalk(); break;
            case State.Inspect: UpdateInspect(); break;
            case State.Alert: UpdateAlert(); break;
            case State.Attack: UpdateAttack(); break;
            case State.Stunned: UpdateStunned(); break;
            case State.Hunting: UpdateHunting(); break;
        }
    }

    // Nin hit it with a weapon: it freezes (and can't see) for a few seconds, from any state
    public void Stun(float seconds)
    {
        stunTimer = seconds;
        ChangeState(State.Stunned);
    }

    private void UpdateStunned()
    {
        stunTimer -= Time.deltaTime;
        if (stunTimer > 0f) return;

        // Wakes up. Give Nin a few seconds to get away before it notices her or goes to a light.
        backOffTimer = BackOffTime;
        lightCooldown = BackOffTime;
        ChangeState(State.Idle);
    }

    private void UpdateIdle()
    {
        if (CheckForPlayerOrDistraction()) return;

        // After a chase: back to the spawn point first
        if (goingHome)
        {
            WalkHome();
            stateTimer = 0f;   // the 5 seconds only count once it's back
            return;
        }

        // If it got pulled out of its zone (by an Inspect), walk back in first
        Vector2 nearest = NearestPointOnZone(transform.position);
        float distanceOutside = freeMovement
            ? Vector2.Distance(transform.position, nearest)
            : Mathf.Abs(transform.position.x - nearest.x);
        if (freeMovement && onFlippedGravity)
        {
            // on a ceiling or curve only the distance along the surface counts (see MoveToward)
            Vector2 along = new Vector2(surfaceUp.y, -surfaceUp.x);
            distanceOutside = Mathf.Abs(Vector2.Dot((Vector2)transform.position - nearest, along));
        }
        float tolerance = freeMovement ? WindingZoneTolerance : FlatZoneTolerance;

        if (distanceOutside > tolerance)
        {
            MoveToward(nearest, walkSpeed);
            stateTimer = 0f;   // the 5 seconds only count once it's back home
            return;
        }

        if (stateTimer >= idleTime)
        {
            ChangeState(State.Stalk);
        }
    }

    // Walks back to the spawn point. In winding levels it goes back along the way it came, one spot at a time.
    private void WalkHome()
    {
        // Winding levels: head for the newest remembered spot, dropping the ones it has reached (or can't get to)
        while (trail.Count > 0)
        {
            if (!MoveToward(trail[trail.Count - 1], walkSpeed) && !isBlocked) return;

            trail.RemoveAt(trail.Count - 1);
            isBlocked = false;
            stuckTimer = 0f;
        }

        // Then the spawn point itself
        bool arrived = MoveToward(home, walkSpeed);
        if (!arrived && !isBlocked) return;

        // Safety net: if something stops it far from home, put it there so it can never stay stuck
        if (!arrived && Vector2.Distance(transform.position, home) > CloseEnoughToHome)
        {
            transform.position = home;
            rb.position = home;
        }

        goingHome = false;
        isBlocked = false;
        stuckTimer = 0f;
    }

    // Notes down where it is walking. Coming back to a spot it has already been cuts off the loop in between,
    // so the trail stays the short way home.
    private void RememberTrail()
    {
        Vector2 here = transform.position;

        for (int i = 0; i < trail.Count; i++)
        {
            if (Vector2.Distance(trail[i], here) < TrailStep)
            {
                trail.RemoveRange(i + 1, trail.Count - i - 1);
                return;
            }
        }

        trail.Add(here);
    }

    private void UpdateStalk()
    {
        if (CheckForPlayerOrDistraction()) return;

        // While it walks it also notices a player anywhere in the outer ring, and goes to check
        if (backOffTimer <= 0f && PlayerInRing(hearingRadius))
        {
            inspectTarget = player.transform.position;
            ChangeState(State.Inspect);
            return;
        }

        // Walk to the end of the zone, then go back to Idle
        bool arrived = MoveToward(stalkTarget, walkSpeed);
        if (arrived || isBlocked)
        {
            // A crouch box stopped it before the end: remember that end, so the next walk goes the other way
            // instead of walking into the same box again
            hasBlockedEnd = !arrived;
            blockedEnd = stalkTarget;
            ChangeState(State.Idle);
        }
    }

    private void UpdateInspect()
    {
        // Is the player close by? (checked while walking there too)
        // (Not while we're backing off from a crouch spot, or we'd flip between states over and over)
        if (backOffTimer <= 0f && (CanSeePlayer() || PlayerInRing(innerRingRadius)))
        {
            ChangeState(State.Alert);
            return;
        }

        if (!isSearching)
        {
            bool arrived = MoveToward(inspectTarget, inspectSpeed);
            if (!arrived && !isBlocked) return;
            isSearching = true;   // got to the light / noise, now look around for what caused it
        }

        // Stand still and look left and right for a few seconds before giving up
        searchTimer += Time.deltaTime;
        searchTurnTimer += Time.deltaTime;
        if (searchTurnTimer >= searchTurnTime)
        {
            searchTurnTimer = 0f;
            SetFacing(-facing);
        }

        if (searchTimer >= searchTime)
        {
            lightCooldown = LightCooldownTime;   // don't get pulled back to the same light straight away
            ChangeState(State.Idle);
        }
    }

    private void UpdateAlert()
    {
        LookAt(player.transform.position);

        if (!CanSeePlayer())
        {
            // Lost them (they hid, or ran out of view): start Hunting. The tiny wait is because the cone needs
            // a moment to catch up after the shadow turns round.
            lostSightTimer += Time.deltaTime;
            if (PlayerIsHidden || lostSightTimer >= AlertLostGrace) ChangeState(State.Hunting);
            return;
        }

        lostSightTimer = 0f;
        lastSeenPlayerPosition = player.transform.position;

        // No detection meter for shadows: it attacks after a short moment of seeing Nin, or at once if she is
        // within arm's reach
        Vector2 toPlayer = (Vector2)player.transform.position - (Vector2)transform.position;
        if (IsWithinReach(toPlayer) || stateTimer >= alertTime)
        {
            ChangeState(State.Attack);
            return;
        }

        // Not just standing and staring: it closes in on the player
        MoveToward(player.transform.position, alertApproachSpeed);
    }

    private void UpdateAttack()
    {
        Vector2 toPlayer = (Vector2)player.transform.position - (Vector2)transform.position;

        // Mid swing: the player was in reach when it started, so there is no getting away now (this comes first,
        // so running, hiding or ducking behind a box can't cancel it)
        if (isWindingUp)
        {
            LookAt(player.transform.position);   // the arm follows them
            UpdateSwing();
            return;
        }

        // The player got into a hiding spot: hunt for them
        if (PlayerIsHidden)
        {
            ChangeState(State.Hunting);
            return;
        }

        // A crouch box is in the way and we're too tall to follow: hunt around here instead
        if (crouchBlocked)
        {
            backOffTimer = BlockedPauseTime;
            ChangeState(State.Hunting);
            return;
        }

        LookAt(player.transform.position);

        // Can the shadow actually see the player? (walls block sight)
        bool wallInTheWay = !LineOfSight.CanSeeBody(transform.position, playerCollider);

        if (!wallInTheWay) lastSeenPlayerPosition = player.transform.position;

        // The player stayed behind a wall long enough: stop chasing and hunt for them
        if (HasLostTrackOfPlayer(wallInTheWay))
        {
            ChangeState(State.Hunting);
            return;
        }

        // Close enough to swing (and no wall in the way)? Otherwise keep chasing.
        if (IsWithinReach(toPlayer) && !wallInTheWay)
        {
            StartSwing();
        }
        else
        {
            MoveToward(player.transform.position, chaseSpeed);
        }
    }

    // After losing the player it paces around the last place it saw them. Coming back out too close means
    // another attack; staying out of sight long enough sends the shadow home.
    private void UpdateHunting()
    {
        bool sees = CanSeePlayer();

        if (backOffTimer <= 0f && (sees || PlayerInRing(innerRingRadius)))
        {
            ChangeState(State.Attack);
            return;
        }

        // The count only runs while the player is out of its vision cone (hiding counts as out)
        if (sees) huntTimer = 0f;
        else huntTimer += Time.deltaTime;

        if (huntTimer >= huntTime)
        {
            lightCooldown = LightCooldownTime;
            ChangeState(State.Idle);
            return;
        }

        PaceAroundHuntSpot();
    }

    // Walks to the hunt spot, then back and forth either side of it
    private void PaceAroundHuntSpot()
    {
        // Standing at the end of its pacing for a moment before it turns round
        if (huntPauseTimer > 0f)
        {
            huntPauseTimer -= Time.deltaTime;
            return;
        }

        // "along" is the direction of the floor (or ceiling) it is standing on
        Vector2 along = onFlippedGravity ? new Vector2(surfaceUp.y, -surfaceUp.x) : Vector2.right;
        Vector2 target = reachedHuntSpot ? huntSpot + along * (huntSide * huntRange) : huntSpot;

        bool arrived = MoveToward(target, huntSpeed);
        if (!arrived && !isBlocked) return;

        if (!reachedHuntSpot)
        {
            // Got there: carry on the way it was already facing
            reachedHuntSpot = true;
            huntSide = ((facing > 0) == (along.x >= 0f)) ? 1 : -1;
        }
        else
        {
            huntSide = -huntSide;   // reached one end (or a box or wall): turn round
            huntPauseTimer = HuntEndPause;
        }

        isBlocked = false;
        crouchBlocked = false;
        stuckTimer = 0f;
    }

    // Is the player inside an invisible circle around the shadow? (not hidden, and no wall in the way)
    private bool PlayerInRing(float radius)
    {
        if (player == null || PlayerIsHidden) return false;
        if (Vector2.Distance(transform.position, player.transform.position) > radius) return false;
        return LineOfSight.CanSeeBody(transform.position, playerCollider);
    }

    // The shadow gives up the chase if the player stays out of sight behind a wall long enough
    private bool HasLostTrackOfPlayer(bool wallInTheWay)
    {
        if (wallInTheWay && giveUpTime > 0f)
        {
            lostTrackTimer += Time.deltaTime;
            return lostTrackTimer >= giveUpTime;
        }

        lostTrackTimer = 0f;
        return false;
    }

    private void StartSwing()
    {
        isWindingUp = true;
        windupTimer = attackWindup;
        AudioManager.Play(SoundId.EnemySwing, transform.position);
        if (bodySprite != null) bodySprite.color = Color.white;   // flash as a warning
    }

    // Counts down the windup (the arm coming down), then the swing lands
    private void UpdateSwing()
    {
        windupTimer -= Time.deltaTime;
        if (windupTimer > 0f) return;

        isWindingUp = false;
        if (bodySprite != null) bodySprite.color = normalColor;

        GameFlow.PlayerDied();
    }

    // Is the player close enough to hit?
    private bool IsWithinReach(Vector2 toPlayer)
    {
        if (freeMovement) return toPlayer.magnitude <= attackRange;
        return Mathf.Abs(toPlayer.x) <= attackRange && Mathf.Abs(toPlayer.y) < VerticalReach;
    }

    // Idle and Stalk both check for the same things
    private bool CheckForPlayerOrDistraction()
    {
        if (backOffTimer <= 0f && CanSeePlayer())
        {
            ChangeState(State.Alert);
            return true;
        }

        if (heardNoise)
        {
            heardNoise = false;
            inspectTarget = noisePosition;
            ChangeState(State.Inspect);
            return true;
        }

        Vector2 lightPosition;
        if (lightCooldown <= 0f && FindLightDistraction(lightRadius, out lightPosition))
        {
            inspectTarget = lightPosition;
            ChangeState(State.Inspect);
            return true;
        }

        return false;
    }

    private void ChangeState(State newState)
    {
        State oldState = state;
        state = newState;
        stateTimer = 0f;
        lostSightTimer = 0f;
        lostTrackTimer = 0f;
        stuckTimer = 0f;
        searchTimer = 0f;
        searchTurnTimer = 0f;
        isSearching = false;
        isWindingUp = false;
        heardNoise = false;
        isBlocked = false;
        crouchBlocked = false;
        huntTimer = 0f;
        reachedHuntSpot = false;
        huntPauseTimer = 0f;
        if (newState == State.Hunting) huntSpot = lastSeenPlayerPosition;
        // Going after the player means it has to go back to its spawn point afterwards
        if (newState == State.Alert || newState == State.Attack) goingHome = true;
        if (bodySprite != null) bodySprite.color = normalColor;

        SetStateLabel(newState.ToString());

        // A stunned shadow can't see, so its vision cone goes away until it wakes up
        SetConeActive(newState != State.Stunned);

        // Show the right signal above the head
        switch (newState)
        {
            case State.Stunned:
                ShowStunnedSignal();
                break;
            case State.Idle:
            case State.Stalk:
                ClearSignal();
                break;
            case State.Inspect:
                ShowQuestion();
                break;
            case State.Alert:
                lastSeenPlayerPosition = player.transform.position;   // it was just spotted
                ShowAlert();
                break;
            case State.Attack:
                // Coming from Alert or Hunting it still shows "!!", so the alert sound doesn't play again
                if (oldState != State.Alert && oldState != State.Hunting) ShowAlert();
                break;
            // (Hunting keeps the "!!" that is already showing)
        }

        if (newState == State.Stalk)
        {
            // Pick one end of the wander zone to walk to
            stalkTarget = (Random.value < 0.5f) ? zoneA : zoneB;
            if (hasBlockedEnd && stalkTarget == blockedEnd) stalkTarget = (stalkTarget == zoneA) ? zoneB : zoneA;

            if (walksEndToEnd)
            {
                Vector2 here = transform.position;
                stalkTarget = (Vector2.Distance(here, zoneA) > Vector2.Distance(here, zoneB)) ? zoneA : zoneB;
            }
        }
    }

    // Puts the enemy back to how it started. Nothing calls this yet, it's here for if we ever
    // respawn the player without reloading the scene.
    public void ResetEnemy()
    {
        transform.position = home;
        if (rb != null) rb.linearVelocity = Vector2.zero;
        SetFacing(1);
        goingHome = false;
        trail.Clear();
        ChangeState(State.Idle);
    }

    // ---------------------------------------------------------------- movement

    // Sets up walking toward a spot. Gives back true once we've arrived.
    // On flat levels only the left/right part counts (gravity looks after up/down).
    private bool MoveToward(Vector2 target, float speed)
    {
        Vector2 difference = target - (Vector2)transform.position;
        if (!freeMovement) difference.y = 0f;

        // On a ceiling or curve (Alice's gravity zones) only the way along the surface counts. Otherwise the shadow
        // wants to "walk down" to its zone line, which is under it, and its cone ends up pointing at the floor.
        if (freeMovement && onFlippedGravity)
        {
            Vector2 along = new Vector2(surfaceUp.y, -surfaceUp.x);
            difference = along * Vector2.Dot(difference, along);
        }

        if (difference.magnitude < ArriveDistance) return true;

        moveDirection = difference.normalized;
        currentSpeed = speed;
        LookInDirection(difference);
        return false;
    }

    // The closest point on the line between the two ends of the zone
    private Vector2 NearestPointOnZone(Vector2 point)
    {
        Vector2 line = zoneB - zoneA;
        if (line.sqrMagnitude < 0.0001f) return zoneA;

        float t = Mathf.Clamp01(Vector2.Dot(point - zoneA, line) / line.sqrMagnitude);
        return zoneA + line * t;
    }

    // ---------------------------------------------------------------- Alice's gravity zones

    // Copies what Nin does when she enters a gravity zone (RotationScript.OnTriggerEnter2D)
    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!freeMovement || !followsGravityZones || !other.CompareTag("GravityFlipSegment")) return;

        RotationTrigger zone = other.GetComponent<RotationTrigger>();
        if (zone == null) return;

        gravityType = zone.GravType;
        curveInverted = zone.isInverted;

        switch (zone.GravType)
        {
            case GravityType.Normal:
                onFlippedGravity = false;
                surfaceUp = Vector2.up;
                break;
            case GravityType.UpsideDown:
                onFlippedGravity = true;
                surfaceUp = Vector2.down;
                break;
            default:   // the two curved zones
                onFlippedGravity = true;
                break;
        }
    }

    // In a curved zone "up" points away from (or toward) a centre point, so it changes as the shadow walks round
    private void UpdateSurfaceUpOnCurve()
    {
        if (player == null) return;
        if (gravityType != GravityType.Rotation1 && gravityType != GravityType.Rotation2) return;

        RotationScript nin = player.GetComponent<RotationScript>();
        if (nin == null) return;

        GameObject centre = (gravityType == GravityType.Rotation1) ? nin.rotationPoint : nin.rotationPoint2;
        if (centre == null) return;

        Vector2 toCentre = ((Vector2)centre.transform.position - (Vector2)transform.position).normalized;
        surfaceUp = curveInverted ? toCentre : -toCentre;
    }

    // Movement is done here (not in Update) because it uses physics
    private void FixedUpdate()
    {
        if (rb == null) return;

        isBlocked = false;
        crouchBlocked = false;
        UpdateSurfaceUpOnCurve();
        Vector2 wanted = Vector2.zero;

        if (moveDirection != Vector2.zero)
        {
            // An Idle shadow only moves to walk back into its zone. If a crouch box is in the way it just walks
            // through it, otherwise it stood against the box forever and never got home.
            bool canWalkThroughSpots = state == State.Idle
                || (wanderThroughCrouchSpots && (state == State.Stalk || state == State.Inspect || state == State.Hunting));

            if (!canWalkThroughSpots && CrouchSpotAhead())
            {
                // too tall to follow into a crouch spot
                isBlocked = true;
                crouchBlocked = true;
            }
            else
            {
                wanted = moveDirection * currentSpeed;
            }
        }

        // In a gravity zone (ceiling or curve) it walks along the surface and is pulled onto it
        bool onSurface = freeMovement && onFlippedGravity;
        Vector2 alongSurface = new Vector2(surfaceUp.y, -surfaceUp.x);   // the way "right" points on this surface

        // If we want to move but aren't getting anywhere, we've hit a wall. Give up so we don't freeze there.
        float actualSpeed;
        if (onSurface) actualSpeed = Mathf.Abs(Vector2.Dot(rb.linearVelocity, alongSurface));
        else actualSpeed = freeMovement ? rb.linearVelocity.magnitude : Mathf.Abs(rb.linearVelocity.x);
        if (wanted != Vector2.zero && actualSpeed < StuckSpeed) stuckTimer += Time.fixedDeltaTime;
        else stuckTimer = 0f;
        if (stuckTimer > StuckTime) isBlocked = true;

        // On flat levels gravity handles up/down. In winding levels we set both ourselves.
        if (onSurface) rb.linearVelocity = alongSurface * Vector2.Dot(wanted, alongSurface) - surfaceUp * SurfacePullSpeed;
        else if (freeMovement) rb.linearVelocity = wanted;
        else rb.linearVelocity = new Vector2(wanted.x, rb.linearVelocity.y);
    }

    // Is there a crouch spot just ahead? Shadows are too tall to go into those.
    private bool CrouchSpotAhead()
    {
        Vector2 direction = freeMovement ? moveDirection : new Vector2(Mathf.Sign(moveDirection.x), 0f);
        Vector2 ahead = (Vector2)transform.position + direction * CrouchCheckDistance;

        foreach (Collider2D hit in Physics2D.OverlapCircleAll(ahead, CrouchCheckRadius))
        {
            if (hit.CompareTag("CrouchingSpot")) return true;
        }
        return false;
    }

    // Draws the wander zone, the two rings (red inner, blue outer) and the light circle in the Scene view when the
    // enemy is selected. Players never see these.
    private void OnDrawGizmosSelected()
    {
        Vector2 a = zoneA, b = zoneB;
        if (!Application.isPlaying)
        {
            a = (Vector2)transform.position + Vector2.left * wanderHalfWidth;
            b = (Vector2)transform.position + Vector2.right * wanderHalfWidth;
            if (useZoneEnds) { a = zoneEndA; b = zoneEndB; }
        }

        Gizmos.color = Color.grey;
        Gizmos.DrawLine(a, b);
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, hearingRadius);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, lightRadius);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, innerRingRadius);
    }
}
