using UnityEngine;

// Gives the Glaring Eyes their drawings. The pictures are loaded from Assets/Resources/GlaringEye, so nothing has
// to be set up in the prefab (GlaringEyes adds this script to itself).
//   Nerves      -> always drawn around the eye. Their colour pulse runs normally, and races while Nin is spotted
//                  (like blood pressure going up), then settles back down.
//   Asleep      -> a closed eye while the player is far away
//   Activating  -> the eye opens (looking down the middle) when the player comes within the sense distance,
//                  and closes again when they leave
//   Idle        -> the "searching" pictures: the pupil goes left, pauses, goes right, pauses (GlaringEyes decides
//                  where it is looking, so the pupil and the vision cone always move together)
//   Distracted  -> the searching picture that looks toward the noise
//   Staring     -> the "alert" pictures, with the pupil fixed on Nin as she moves
//   Squinting   -> on the way into (and out of) Staring the lids narrow, using the opening pictures backwards
public class GlaringEyeAnimator : MonoBehaviour
{
    private const string Folder = "GlaringEye/";
    private const int ActivatingFrameCount = 10;
    private const int SearchingFrameCount = 5;            // from looking left (1) to looking right (5)
    private const int AlertFrameCount = 5;
    private const int VeinsFrameCount = 8;

    private const float SpriteScale = 5.5f;               // the pictures are 64 pixels, so they are scaled up
    private const float SenseDistance = 10f;              // the eye wakes up when the player is closer than this
    private const float ActivatingFramesPerSecond = 10f;
    private const float SquintTime = 0.3f;                // seconds to narrow into the alert look (and to relax again)
    private const int SquintFirstFrame = 9;               // opening picture the squint starts on (nearly wide open)
    private const int SquintLastFrame = 4;                // ...and the one it narrows to, just before the alert look

    // The nerves' pulse, in pictures per second
    private const float CalmPulseSpeed = 8f;
    private const float SpottedPulseSpeed = 20f;
    private const float PulseSpeedUpRate = 40f;           // how quickly the pulse speeds up when Nin is spotted...
    private const float PulseSlowDownRate = 8f;           // ...and how gently it calms down afterwards

    private GlaringEyes eyes;
    private SpriteRenderer eyeRenderer;
    private SpriteRenderer veinsRenderer;                 // the nerves, drawn just behind the eye
    private Transform visual;

    private Sprite[] activating;
    private Sprite[] searching;
    private Sprite[] alert;
    private Sprite[] veins;

    private float openTime;                               // seconds into the opening animation (0 = closed)
    private float squint;                                 // 0 = relaxed, 1 = fully into the alert look
    private float pulseSpeed = CalmPulseSpeed;
    private float pulsePosition;                          // which nerve picture we are up to

    private void Awake()
    {
        eyes = GetComponent<GlaringEyes>();

        visual = transform.Find("Visual");
        if (visual == null) { enabled = false; return; }
        eyeRenderer = visual.GetComponent<SpriteRenderer>();
        if (eyeRenderer == null) { enabled = false; return; }

        activating = LoadFrames("Glaring_Eye_Activating", ActivatingFrameCount);
        searching = LoadFrames("Glaring_Eye_Searching", SearchingFrameCount);
        alert = LoadFrames("Glaring_Eye_Alert", AlertFrameCount);
        veins = LoadFrames("Glaring_Eye_Veins", VeinsFrameCount);

        if (activating[0] == null || searching[0] == null || alert[0] == null || veins[0] == null)
        {
            // The pictures are missing, so leave the old placeholder as it was
            enabled = false;
            return;
        }

        // Replace the blue placeholder box
        eyeRenderer.color = Color.white;
        eyeRenderer.flipX = false;
        eyeRenderer.sprite = activating[0];
        visual.localScale = new Vector3(SpriteScale, SpriteScale, 1f);

        CreateVeinsRenderer();
    }

    private Sprite[] LoadFrames(string pictureName, int count)
    {
        Sprite[] frames = new Sprite[count];
        for (int i = 0; i < count; i++)
        {
            frames[i] = Resources.Load<Sprite>(Folder + pictureName + (i + 1));
        }
        return frames;
    }

    // The nerves are a second picture around the outside of the eye (made in code, so the prefab doesn't change)
    private void CreateVeinsRenderer()
    {
        GameObject veinsObject = new GameObject("Veins");
        veinsObject.transform.SetParent(visual, false);

        veinsRenderer = veinsObject.AddComponent<SpriteRenderer>();
        veinsRenderer.sortingLayerID = eyeRenderer.sortingLayerID;
        veinsRenderer.sortingOrder = eyeRenderer.sortingOrder - 1;
        veinsRenderer.sprite = veins[0];
    }

    private void LateUpdate()
    {
        PulseNerves();

        // Open the eye while the player is near, close it when they are gone
        float openDuration = ActivatingFrameCount / ActivatingFramesPerSecond;
        openTime = Mathf.MoveTowards(openTime, PlayerIsNear() ? openDuration : 0f, Time.deltaTime);
        eyes.SetEyeOpen(openTime >= openDuration);   // the eye only sees while fully open

        if (openTime < openDuration)
        {
            ShowOpening();
            return;
        }

        bool staring = eyes.CurrentState == GlaringEyes.State.Staring;
        squint = Mathf.MoveTowards(squint, staring ? 1f : 0f, Time.deltaTime / SquintTime);

        // Part way between relaxed and alert: show the lids narrowing (or relaxing)
        if (squint > 0f && squint < 1f)
        {
            ShowSquint();
            return;
        }

        if (staring)
        {
            ShowFrame(alert, PositionTowardGaze());   // the pupil stays on Nin
            return;
        }

        if (eyes.CurrentState == GlaringEyes.State.Distracted) ShowFrame(searching, PositionTowardGaze());
        else ShowFrame(searching, eyes.LookPosition);
    }

    // True when the eye should be awake: the player is close, or the eye is already reacting to something
    private bool PlayerIsNear()
    {
        if (eyes.CurrentState != GlaringEyes.State.Idle) return true;

        PlayerMovement player = GameManager.Player;
        if (player == null) return false;

        return Vector2.Distance(transform.position, player.transform.position) <= SenseDistance;
    }

    // Keeps the nerves pulsing, faster while Nin is spotted
    private void PulseNerves()
    {
        bool spotted = eyes.CurrentState == GlaringEyes.State.Staring;
        float wantedSpeed = spotted ? SpottedPulseSpeed : CalmPulseSpeed;
        float changeRate = spotted ? PulseSpeedUpRate : PulseSlowDownRate;
        pulseSpeed = Mathf.MoveTowards(pulseSpeed, wantedSpeed, changeRate * Time.deltaTime);

        pulsePosition = Mathf.Repeat(pulsePosition + pulseSpeed * Time.deltaTime, VeinsFrameCount);
        veinsRenderer.sprite = veins[Mathf.Min((int)pulsePosition, VeinsFrameCount - 1)];
    }

    // Plays the opening frames (frame 1 is the closed eye). Closing plays the same frames backwards.
    private void ShowOpening()
    {
        int frame = Mathf.Min((int)(openTime * ActivatingFramesPerSecond), ActivatingFrameCount - 1);
        eyeRenderer.sprite = activating[frame];
    }

    // The opening picture for this moment of the squint: the further into it, the narrower the lids
    private void ShowSquint()
    {
        // The list starts counting at 0, so picture number 9 is at position 8
        int frame = Mathf.RoundToInt(Mathf.Lerp(SquintFirstFrame, SquintLastFrame, squint)) - 1;
        eyeRenderer.sprite = activating[frame];
    }

    // Shows the picture (searching or alert) for a look position: 0 = left, 0.5 = middle, 1 = right.
    // Both sets of pictures go from the pupil on the left (1) to the pupil on the right (5).
    private void ShowFrame(Sprite[] frames, float position)
    {
        int frame = Mathf.RoundToInt(Mathf.Clamp01(position) * (frames.Length - 1));

        // If an eye is ever turned upside down in a scene, its left and right swap over
        if (visual.TransformDirection(Vector3.right).x < 0f) frame = frames.Length - 1 - frame;

        eyeRenderer.sprite = frames[frame];
    }

    // Turns the way the cone is pointing into a look position (pointing left = 0, right = 1)
    private float PositionTowardGaze()
    {
        return (Mathf.Cos(eyes.GazeAngle * Mathf.Deg2Rad) + 1f) / 2f;
    }
}
