using System.Collections.Generic;
using UnityEngine;

// The Glaring Eyes enemy
//   Idle       -> stays in place, looking left, pausing, then looking right, pausing, over and over
//                 (the left and right spots are worked out from the nearby boxes)
//   Distracted -> turned toward a noise ("??"), goes back to Idle after 5 seconds
//   Staring    -> it has spotted the player ("!!") and stays fixed on them wherever they go, until they hide.
//                 It can't attack, but the longer the player is in view the more the detection meter fills.
//                 A full meter means game over.
// The eyes only react to sound (not light) and never move. They only turn their gaze.
public class GlaringEyes : EnemyBase
{
    public enum State { Idle, Distracted, Staring }

    [SerializeField] private State state = State.Idle;

    

    // The audio manager reads this to decide when to play the tense music
    public State CurrentState { get { return state; } }

    [Header("Looking")]
    [SerializeField] private float boxSearchRadius = 25f;   // how far to look for boxes to watch
    // Used only if there are no boxes nearby to look at:
    [SerializeField] private bool restFacesRight = false;
    [SerializeField] private Vector2 restLookDirection = Vector2.zero;

    [Header("Timers")]
    [SerializeField] private float distractedTime = 5f;     // how long it looks toward a noise

    [Header("Staring")]
    // How much the meter goes up each second on top of Alice's normal detection.
    // The meter is 100, so 15 means about 7 seconds by itself.
    [SerializeField] private float stareDetectionPerSecond = 15f;
    // After the player hides it keeps staring at the spot this long before it calms down
    [SerializeField] private float loseSightTime = 1.5f;


    [SerializeField] private bool IsNpc = false; // this is for the npc characters in the tutorial. who are derivative of the glaring eyes

    private const float GiveUpDistance = 20f;      // it also gives up if the player gets this far away

    private const float MinGazeSeparation = 60f;   // the two looks are always at least this many degrees apart
    private const float PauseAtSideTime = 2f;      // how long it watches one side before looking to the other
    private const float CentreHoldTime = 0.5f;     // how long it looks down the middle first, before going left
    private const float SweepTime = 0.4f;          // seconds to get from one side all the way to the other
    private const float ConeTurnSpeed = 720f;      // how fast the cone can turn (degrees per second)
    private const bool ConeShown = true;           // false hides the red cone (the eye still sees the same area)

    // Where the eye is looking while it searches: 0 = left, 0.5 = middle, 1 = right.
    // The animator picks the picture from this, and the cone is pointed from it, so the two always match.
    public float LookPosition { get; private set; }

    // A closed eye is blind and deaf. GlaringEyeAnimator opens and closes it (it stays open if there is no animator).
    private bool eyeOpen = true;

    private float stateTimer;
    private float lostSightTimer;               // Staring: how long the player has been out of view
    private Vector2 lastSeenPlayerPosition;      // Staring: where it last saw the player

    private float leftLookAngle;       // the cone's angle when the eye looks left (degrees)
    private float sweepAngle;          // how far the cone turns to get from the left look to the right look
    private float lookTarget;          // the side it is heading to: 0 = left, 1 = right
    private float pauseTimer;          // time left before it moves again

    protected override bool ShowsConePicture { get { return ConeShown; } }

    protected override void Start()
    {
        // The eyes turn smoothly (this goes before base.Start so the first look is set up properly)
        turnSpeedDegrees = ConeTurnSpeed;

        base.Start();
        SetConeActive(true);

        // The drawings (loaded from Resources, so the prefab doesn't need changing)
        if (GetComponent<GlaringEyeAnimator>() == null && !IsNpc) gameObject.AddComponent<GlaringEyeAnimator>();

        WorkOutGazeDirections();
        ChangeState(State.Idle);
    }

    // Works out the two directions the eyes look between
    private void WorkOutGazeDirections()
    {
        Vector2 first;
        Vector2 second;
        if (!TryFindGapDirections(out first, out second))
        {
            // No boxes nearby, so fall back to the direction set in the Inspector
            first = (restLookDirection != Vector2.zero) ? restLookDirection : (restFacesRight ? Vector2.right : Vector2.left);
            second = new Vector2(-first.x, first.y);   // flip left/right, keep the same up/down
        }

        // If both looks point almost the same way (for example the gap between the boxes is straight above the eye),
        // the eye would seem stuck. Fan them out so it sweeps to one side and then the other.
        if (Vector2.Angle(first, second) < MinGazeSeparation)
        {
            Vector2 middle = first.normalized + second.normalized;
            if (middle.sqrMagnitude < 0.01f) middle = first;
            middle.Normalize();

            first = Quaternion.Euler(0f, 0f, MinGazeSeparation / 2f) * middle;
            second = Quaternion.Euler(0f, 0f, -MinGazeSeparation / 2f) * middle;
        }

        // Whichever direction points further left is the "left" look
        Vector2 left = (first.x <= second.x ? first : second).normalized;
        Vector2 right = (first.x <= second.x ? second : first).normalized;

        leftLookAngle = Mathf.Atan2(left.y, left.x) * Mathf.Rad2Deg;
        float rightLookAngle = Mathf.Atan2(right.y, right.x) * Mathf.Rad2Deg;
        sweepAngle = Mathf.DeltaAngle(leftLookAngle, rightLookAngle);

        // The middle picture looks downward, so the cone should pass underneath on its way across, not over the
        // top (this matters when the two looks are nearly flat). Looks that are up high are left alone.
        float halfWay = (leftLookAngle + sweepAngle / 2f) * Mathf.Deg2Rad;
        bool eitherUpHigh = left.y > 0.3f || right.y > 0.3f;
        if (Mathf.Sin(halfWay) > 0.1f && !eitherUpHigh) sweepAngle -= Mathf.Sign(sweepAngle) * 360f;
    }

    // Finds the two gaps between boxes that are closest to this eye, and gives back the direction to each.
    // The eye switches between watching one gap and the other, so the player can cross a gap while the eye is
    // looking at the other one. (Looking right at a box would be pointless, Nin is hidden behind it.)
    // With only one gap (or one box) the second direction is the same one mirrored to the other side.
    private bool TryFindGapDirections(out Vector2 nearestGap, out Vector2 secondGap)
    {
        nearestGap = Vector2.zero;
        secondGap = Vector2.zero;
        Vector2 eyePosition = transform.position;

        // All the boxes close to this eye, from left to right
        List<Vector2> boxes = new List<Vector2>();
        foreach (GameObject box in GameObject.FindGameObjectsWithTag("CrouchingSpot"))
        {
            Vector2 boxPosition = box.transform.position;
            if (Vector2.Distance(eyePosition, boxPosition) <= boxSearchRadius) boxes.Add(boxPosition);
        }

        if (boxes.Count == 0) return false;
        boxes.Sort((a, b) => a.x.CompareTo(b.x));

        // The middle of each space between two boxes that are next to each other
        List<Vector2> gaps = new List<Vector2>();
        for (int i = 0; i < boxes.Count - 1; i++)
        {
            gaps.Add((boxes[i] + boxes[i + 1]) / 2f);
        }

        // Only one box: just look at it
        if (gaps.Count == 0) gaps.Add(boxes[0]);

        // The two gaps closest to the eye
        gaps.Sort((a, b) => Vector2.Distance(eyePosition, a).CompareTo(Vector2.Distance(eyePosition, b)));

        nearestGap = gaps[0] - eyePosition;
        if (gaps.Count >= 2) secondGap = gaps[1] - eyePosition;
        else secondGap = new Vector2(-nearestGap.x, nearestGap.y);

        return nearestGap.sqrMagnitude > 0.01f;
    }

    // Starts the search again: look down the middle for a moment, then head left
    private void StartSearching()
    {
        LookPosition = 0.5f;
        lookTarget = 0f;
        pauseTimer = CentreHoldTime;
        PointConeWithEye();
    }

    // Points the cone the same way the eye is looking
    private void PointConeWithEye()
    {
        float angle = (leftLookAngle + sweepAngle * LookPosition) * Mathf.Deg2Rad;
        LookInDirection(new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)));
    }

    // Called by the animator when the eye finishes opening or starts closing.
    // While closed, the cone is switched off so the eye sees nothing.
    public void SetEyeOpen(bool open)
    {
        if (open == eyeOpen) return;

        eyeOpen = open;
        SetConeActive(open);
        if (open) StartSearching();   // it always opens looking down the middle
    }

    protected override void HearNoise(Vector2 position)
    {
        // A closed eye can't hear
        if (!eyeOpen) return;

        // Already staring at the player, so it ignores noises
        if (state == State.Staring) return;

        LookAt(position);
        ChangeState(State.Distracted);   // (this restarts the 5 seconds if it was already distracted)
    }

    private void Update()
    {
        if (player == null) return;
        if (PlayerIsDead) return;   // Nin has been caught, nothing more to do
        if (!eyeOpen) return;       // closed eye, nothing to do

        stateTimer += Time.deltaTime;

        switch (state)
        {
            case State.Idle:
                if (CanSeePlayer()) ChangeState(State.Staring);
                else
                {
                    SearchLeftAndRight();
                }
                break;

            case State.Distracted:
                if (CanSeePlayer()) ChangeState(State.Staring);
                else if (stateTimer >= distractedTime) ChangeState(State.Idle);
                break;

            case State.Staring:
                UpdateStaring();
                break;
        }
    }

    // While idle: move across to one side, pause there, then move across to the other
    private void SearchLeftAndRight()
    {
        if (pauseTimer > 0f)
        {
            pauseTimer -= Time.deltaTime;
            return;
        }

        LookPosition = Mathf.MoveTowards(LookPosition, lookTarget, Time.deltaTime / SweepTime);
        PointConeWithEye();

        if (LookPosition == lookTarget)
        {
            pauseTimer = PauseAtSideTime;
            lookTarget = 1f - lookTarget;   // next time, go to the other side
        }
    }

    private void UpdateStaring()
    {
        float distance = Vector2.Distance(transform.position, player.transform.position);

        if (PlayerIsHidden || distance > GiveUpDistance)
        {
            // The player hid (or got far away). Keep staring at the spot where they were for a moment,
            // and only calm down if they stay gone.
            lostSightTimer += Time.deltaTime;
            LookAt(lastSeenPlayerPosition);
            if (lostSightTimer >= loseSightTime) ChangeState(State.Idle);
            return;
        }

        // Stay fixed on them wherever they go
        lostSightTimer = 0f;
        lastSeenPlayerPosition = player.transform.position;
        LookAt(lastSeenPlayerPosition);

        // The meter only fills while they are really in view (inside the cone with no wall in the way)
        if (!CanSeePlayer()) return;

        // Keep filling the meter while the player is being stared at
        if (playerHiding != null)
        {
            playerHiding.AddDetection(stareDetectionPerSecond * Time.deltaTime);
        }

        if (DetectionMeterFull())
        {
            GameFlow.PlayerDied();
        }
    }

    private void ChangeState(State newState)
    {
        state = newState;
        stateTimer = 0f;
        SetStateLabel(newState.ToString());

        switch (newState)
        {
            case State.Idle:
                ClearSignal();
                StartSearching();   // go back to watching
                break;
            case State.Distracted:
                ShowQuestion();
                break;
            case State.Staring:
                lostSightTimer = 0f;
                lastSeenPlayerPosition = player.transform.position;   // it just spotted them
                ShowAlert();
                break;
        }
    }

    // Puts the eyes back to how they started
    public void ResetEnemy()
    {
        ChangeState(State.Idle);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, hearingRadius);
    }
}
