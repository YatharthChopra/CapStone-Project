using UnityEngine;
using UnityEngine.SceneManagement;

// Teaches the player the basic controls with little tags (drawn by HintTag, the same look as the door one):
//   Walk    -> "< >  Walk" over Nin when she first wakes up. Goes away as soon as she has walked a few steps.
//   Flashlight -> "X  Turn the flashlight off", in the bedroom once she has walked. Goes away once she switches it off.
//   Take    -> "C  Take it", at the sink in the apartment kitchen. Taking it switches throwing on (until then she
//              can't throw). If she leaves the apartment without it, throwing switches on anyway (see PlayerThrow).
//   Then, once she can throw, in the apartment (not the bedroom), one after the other, each going away once she has
//   done it:
//   Throw   -> "Z  Throw (short, just in front of you)"
//   Far     -> "S / R2  Switch to the far throw"
//   Cancel  -> "Esc / L1  Cancel a throw while you hold it"
//   Aim     -> "L2  Hold while you hold the throw to change its arc" (controller only)
// Anyone who skipped them in the apartment gets the throw lessons again in the Floor 3 hall, before the first Shadow.
//   Hide    -> "^  Hide in the alcove" over an alcove when she walks up to one. Goes away when she hides.
//   Crouch  -> "v  Crouch to hide behind it" over a crouch box when she walks up to one. Goes away when she crouches.
// Each one only shows until she has done the thing once, and then never again for the rest of the run
// (GameManager remembers; going back to the main menu starts a new run). Only one tag shows at a time, and none
// while the door tag is showing, the game is paused, or Nin is dead.
// This makes itself when the game starts, so no scene or prefab has to be changed.
public class ControlHints : MonoBehaviour
{
    private const string WalkName = "walk";
    private const string ThrowName = "throw";
    private const string HideName = "hide";
    private const string CrouchName = "crouch";
    private const string FlashlightName = "flashlight";
    private const string FarName = "far";
    private const string CancelName = "cancel";
    private const string AimName = "aim";
    private const string FlashLightNameOn = "flashlightOn";
    private const string LightSwitchOff = "lightswitch";
    private const string ProgressName = "exitApt";

    private const int WalkIndex = 0;
    private const int ThrowIndex = 1;
    private const int HideIndex = 2;
    private const int CrouchIndex = 3;
    private const int FlashlightIndex = 4;
    private const int FarIndex = 5;
    private const int CancelIndex = 6;
    private const int AimIndex = 7;
    private const int TakeIndex = 8;
    
    private const int FlashlightOnIndex = 9;
    private const int LightSwitchIndex = 10;
    private const int ProgressIndex = 11;

    private const int HintCount = 12;

    private const string TutorialScenePrefix = "Tut_";

    private const string ApartmentScenePrefix = "Apt_";   // Nin's apartment rooms
    private const string BedroomScene = "Apt_Bedroom";     // only teaches walking and the flashlight
    // Nin takes the throwable here (at the sink). Taking it switches throwing on and starts the throw lessons.
    private const string KitchenScene = "Apt_Kitchen";
    private const string TakeSpotName = "Counter + Sink (3)";   // the sink, which the "Take it" tag floats over
    private const float TakeFallbackX = 4.7f;                   // (in case the sink is not found)
    private const float TakeShowDistance = 2.5f;                // how close to the sink the tag appears
    private const float TakeHeight = 3.4f;                      // how high above the floor the tag floats
    // The Floor 3 hall just outside the apartment has the first Wandering Shadow. A player who rushed through the
    // apartment has to learn the throw here, before they reach it.
    private const string HallScene = "Tut_Floor3_Hall";
    private const float LessonShowLimit = 20f;             // each lesson tag stays up at most this long in total
    private const float HallLessonShowLimit = 45f;         // ...and in the hall it gets longer, because the Shadow is there
    private const float WalkShowDelay = 0.8f;             // seconds after the room loads before the walk tag appears
    private const float WalkDistance = 3f;                // she has "learned to walk" after moving this far...
    private const float WalkInputTime = 1.5f;             // ...or after holding a direction for this long
    private const float ThrowShowDelay = 2.5f;            // seconds into a room before the throw lessons start
    private const float SpotShowDistance = 2.5f;          // how close to an alcove / crouch box before its tag appears
    private const float SpotShowHeight = 4f;
    private const float FadeSpeed = 4f;                   // alpha per second
    private const float HeightAboveHead = 0.7f;           // world units above Nin's head
    private const float HeightAboveSpot = 0.5f;           // world units above an alcove / box

    private float[] alpha = new float[HintCount];
    private bool[] wanted = new bool[HintCount];
    private Vector3[] anchor = new Vector3[HintCount];    // where each tag points (world position)

    private PlayerMovement nin;
    private float findNinTimer;
    private float sceneTime;           // seconds since this room loaded
    private float walkStartX;
    private bool walkStarted;
    private float walkInputTime;
    private float[] lessonTime = new float[HintCount];   // how long each lesson tag has been up in total

    private GameObject[] alcoves = new GameObject[0];
    private GameObject[] crouchBoxes = new GameObject[0];
    private float refreshSpotsTimer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (FindAnyObjectByType<ControlHints>() != null) return;

        GameObject holder = new GameObject("ControlHints");
        holder.AddComponent<ControlHints>();
        DontDestroyOnLoad(holder);
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    // A new room: start the room timers again, and forget the old room's things
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        nin = null;
        sceneTime = 0f;
        walkStarted = false;
        refreshSpotsTimer = 0f;
        alcoves = new GameObject[0];
        crouchBoxes = new GameObject[0];
        for (int i = 0; i < HintCount; i++) alpha[i] = 0f;

        // Back at the main menu: a new run is coming, so every lesson gets its full time again
        if (scene.name == GameFlow.MainMenuScene) lessonTime = new float[HintCount];

        // checks if this is the Tutorial livingroom scene
        if (scene.name == "Tut_Apt_LivingRoom") anchor[LightSwitchIndex] = FindAnyObjectByType<LightSwitch>().transform.position + Vector3.up;
    }

    private void Update()
    {
        HintTag.UpdateDevice();

        for (int i = 0; i < HintCount; i++) wanted[i] = false;

        GameManager manager = GameManager.Instance;
        if (manager != null && FindNin())
        {
            sceneTime += Time.unscaledDeltaTime;
            RefreshSpots();
            CheckHints(manager);
        }

        // Fade each tag in or out
        for (int i = 0; i < HintCount; i++)
        {
            alpha[i] = Mathf.MoveTowards(alpha[i], wanted[i] ? 1f : 0f, FadeSpeed * Time.unscaledDeltaTime);
        }
    }

    // Finds Nin (not every frame, in the menus there is no Nin to find)
    private bool FindNin()
    {
        if (nin == null)
        {
            findNinTimer -= Time.unscaledDeltaTime;
            if (findNinTimer > 0f) return false;

            findNinTimer = 0.5f;
            nin = GameManager.Player;
        }
        return nin != null;
    }

    // Alcoves and crouch boxes are looked up now and then (they don't move)
    private void RefreshSpots()
    {
        refreshSpotsTimer -= Time.unscaledDeltaTime;
        if (refreshSpotsTimer > 0f) return;

        refreshSpotsTimer = 1f;
        alcoves = GameObject.FindGameObjectsWithTag("HidingSpot");
        crouchBoxes = GameObject.FindGameObjectsWithTag("CrouchingSpot");
    }

    private void CheckHints(GameManager manager)
    {
        string sceneName = SceneManager.GetActiveScene().name;

        // Learning things: these count even while no tag is showing
        if (PlayerThrow.Unlocked && GameControls.ThrowPressed) manager.MarkHintDone(ThrowName);

        HidingScript hiding = GameManager.PlayerHiding;
        if (hiding != null && hiding.NearHidingPlace && GameControls.HidePressed) manager.MarkHintDone(HideName);

        bool nearCrouchBox = NearestSpot(crouchBoxes, out _);
        if (nearCrouchBox && GameManager.Player.IsCrouching) manager.MarkHintDone(CrouchName);

        // Once the flashlight has been switched off the flashlight tag is not needed any more
        
        if (!nin.GetComponent<FlashlightScript>().flashlightOn && sceneName == "Tut_Apt_LivingRoom" && manager.IsHintDone(LightSwitchOff)) manager.MarkHintDone(FlashlightName);

        // She has learned to switch the throw, to cancel one, and to change its arc
        if (PlayerThrow.FarThrow) manager.MarkHintDone(FarName);
        if (PlayerThrow.HasCancelled) manager.MarkHintDone(CancelName);
        if (PlayerThrow.HasAimed) manager.MarkHintDone(AimName);

        // No tags while paused, while Nin is dead, or while the door tag is up
        PlayerAnimator animator = GameManager.PlayerAnimator;
        bool dead = animator != null && animator.IsDead;
        if (GameManager.IsPaused || dead ) return;

        //if (DoorHint.IsShowing) return;

        Collider2D ninCollider = GameManager.PlayerCollider;
        if (ninCollider == null) return;
        Vector3 aboveNin = new Vector3(ninCollider.bounds.center.x, ninCollider.bounds.max.y + HeightAboveHead, 0f);

        bool inTutorial = sceneName.StartsWith(TutorialScenePrefix);

        if (!inTutorial) return;

        // In the apartment kitchen, at the sink: "Take it". This is how Nin gets something to throw.
        if (!PlayerThrow.Unlocked && SceneManager.GetActiveScene().name == KitchenScene)
        {
            Vector3 take = TakeSpot();
            if (Mathf.Abs(nin.transform.position.x - take.x) <= TakeShowDistance)
            {
                wanted[TakeIndex] = true;
                anchor[TakeIndex] = take;

                // Press interact: she reaches out, and when the animation ends throwing is switched on
                if (GameControls.InteractPressed)
                {
                    NinActions.Interact(take, TakeThrowable);
                }
                return;
            }
        }

        // Hide and crouch tags are the most useful, so they come first
        Vector3 spotAnchor;
        bool hidden = hiding != null && hiding.hiding;

        if (!manager.IsHintDone(HideName) && !hidden && NearestSpot(alcoves, out spotAnchor))
        {
            wanted[HideIndex] = true;
            anchor[HideIndex] = spotAnchor;
            return;
        }

        if (!manager.IsHintDone(CrouchName) && !GameManager.Player.IsCrouching && NearestSpot(crouchBoxes, out spotAnchor))
        {
            wanted[CrouchIndex] = true;
            anchor[CrouchIndex] = spotAnchor;
            return;
        }

        
        // Walking, the flashlight and throwing are taught in Nin's apartment, and the throw again in the hall outside
        // (for anyone who skipped it)
        
        
        bool inApartment = sceneName.StartsWith(ApartmentScenePrefix);
        bool inHall = sceneName == HallScene;
        bool OutOfBedroom = sceneName == "Tut_Floor1_Lobby" || sceneName == "Tut_Elevator";
        if (!inApartment && !inHall && !inTutorial) return;

        if (inHall) manager.MarkHintDone(WalkName);   // she has walked by now

        if (!manager.IsHintDone(WalkName))
        {
            if (!walkStarted)
            {
                walkStarted = true;
                walkStartX = nin.transform.position.x;
            }
            if (Mathf.Abs(GameControls.MoveX) > 0.1f) walkInputTime += Time.unscaledDeltaTime;

            bool hasWalked = Mathf.Abs(nin.transform.position.x - walkStartX) >= WalkDistance || walkInputTime >= WalkInputTime;
            if (hasWalked)
            {
                manager.MarkHintDone(WalkName);
            }
            else if (sceneTime >= WalkShowDelay)
            {
                wanted[WalkIndex] = true;
                anchor[WalkIndex] = aboveNin;
            }
            return;
        }

        if (!(manager.IsHintDone(FlashLightNameOn) || sceneName == "Tut_Apt_LivingRoom")) return;


        if (ShowLesson(manager, FlashLightNameOn, FlashlightOnIndex, aboveNin)) return;
        // here is where to put the hints.

        // this is for the lightswitch prompt.
        if (ShowLesson(manager,LightSwitchOff,LightSwitchIndex, anchor[LightSwitchIndex])) return;

        // Next the flashlight: how to switch it off. This is taught first, in the bedroom (and it carries on into the
        // next room if she walks out before she has done it, until it has shown for long enough).
        // (the hall skips this one, so it goes straight to the throw, which is what the Shadow there is about)

        if (!inHall && ShowLesson(manager, FlashlightName, FlashlightIndex, aboveNin)) return;

        if(!inHall && !OutOfBedroom && ShowLesson(manager, ProgressName, ProgressIndex, new Vector3(8,6.8f,0))) return;
        // The bedroom only teaches walking and the flashlight. The throw lessons come after it, in the living room
        // (the room with the doors to everywhere else). They carry on in the other rooms of the apartment, one after
        // the other, and again in the hall outside, so she has been told all of it before she meets the Shadow.
        if (sceneName == BedroomScene) return;
        if (sceneTime < ThrowShowDelay) return;
        //if (!PlayerThrow.Unlocked) return;   // nothing to teach until she has taken the throwable
        if (sceneName.StartsWith("Tut_Apt")) return;

        if (!manager.IsHintDone(CrouchName)) return;

        if (ShowLesson(manager, ThrowName, ThrowIndex, aboveNin)) return;      // 1. the (short) throw
        if (ShowLesson(manager, FarName, FarIndex, aboveNin)) return;          // 2. switching to the far throw
        if (ShowLesson(manager, CancelName, CancelIndex, aboveNin)) return;    // 3. cancelling a throw
        if (HintTag.UsingController) ShowLesson(manager, AimName, AimIndex, aboveNin);   // 4. changing the arc (controller only)
    }

    // Where the "Take it" tag points: above the sink (found by name; if it isn't there, a spot in the kitchen)
    private Vector3 TakeSpot()
    {
        GameObject sink = GameObject.Find(TakeSpotName);
        float x = sink != null ? sink.transform.position.x : TakeFallbackX;

        Collider2D ninCollider = GameManager.PlayerCollider;
        float floorY = ninCollider != null ? ninCollider.bounds.min.y : 0f;
        return new Vector3(x, floorY + TakeHeight, 0f);
    }

    // Runs when her reach-out animation ends
    private void TakeThrowable()
    {
        PlayerThrow.Unlocked = true;
        AudioManager.Play(SoundId.ThrowablePickup);
    }

    // Shows one lesson tag until she has done the thing (or it has been up for long enough). True while it is showing.
    private bool ShowLesson(GameManager manager, string name, int index, Vector3 point)
    {
        float limit = SceneManager.GetActiveScene().name == HallScene ? HallLessonShowLimit : LessonShowLimit;
        
        if (manager.IsHintDone(name) || lessonTime[index] >= limit) return false;

        if (name == "exitApt") { limit = 10f; }
        else { manager.IsHintShowing = true; }

        wanted[index] = true;
        anchor[index] = point;
        lessonTime[index] += Time.unscaledDeltaTime;
        return true;
    }

    // Is there an alcove / box close to Nin? Gives back the spot above the nearest one for the tag to point at.
    private bool NearestSpot(GameObject[] spots, out Vector3 tipPosition)
    {
        tipPosition = Vector3.zero;
        if (nin == null) return false;

        Vector3 ninPosition = nin.transform.position;
        float nearest = float.MaxValue;
        bool found = false;

        foreach (GameObject spot in spots)
        {
            if (spot == null || !spot.activeInHierarchy) continue;

            Collider2D spotCollider = spot.GetComponent<Collider2D>();
            Bounds bounds = spotCollider != null ? spotCollider.bounds : new Bounds(spot.transform.position, Vector3.one);

            float sideways = Mathf.Abs(ninPosition.x - bounds.center.x) - bounds.extents.x;
            float up = Mathf.Abs(ninPosition.y - bounds.center.y);
            if (sideways > SpotShowDistance || up > SpotShowHeight) continue;

            if (sideways < nearest)
            {
                nearest = sideways;
                tipPosition = new Vector3(bounds.center.x, bounds.max.y + HeightAboveSpot, 0f);
                found = true;
            }
        }
        return found;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        // On a controller the tags show its buttons (PlayStation shapes on a PlayStation controller)
        bool pad = HintTag.UsingController;
        bool ps = GameControls.PlayStationPad;
        DrawHint(cam, WalkIndex, new string[] { "<", ">" }, "Walk");
        DrawHint(cam, TakeIndex, new string[] { pad ? (ps ? "ps-triangle" : "Y") : "C" }, "Take it");

        bool inHall = SceneManager.GetActiveScene().name == HallScene;
        DrawHint(cam, ThrowIndex, new string[] { pad ? (ps ? "ps-square" : "X") : "Z" },
            inHall ? "Throw something to distract the Shadow" : "Throw (short, just in front of you)");
        DrawHint(cam, FarIndex, new string[] { pad ? (ps ? "R2" : "RT") : "S" }, "Switch to the far throw (again to switch back)");
        DrawHint(cam, CancelIndex, new string[] { pad ? (ps ? "L1" : "LB") : "Esc" }, "Cancel a throw while you hold it");
        DrawHint(cam, AimIndex, new string[] { ps ? "L2" : "LT" }, "Hold while you hold the throw to change its arc");
        DrawHint(cam, HideIndex, new string[] { "^" }, "Hide in the alcove (down to leave)");
        DrawHint(cam, CrouchIndex, new string[] { "v" }, "Crouch to hide behind it (up to stand)");
        DrawHint(cam, FlashlightIndex, new string[] { pad ? (ps ? "ps-circle" : "B") : "X" }, "Turn the flashlight off");

        DrawHint(cam, FlashlightOnIndex, new string[] { pad ? (ps ? "ps-circle" : "B") : "X" }, "Turn on the flashlight and find the light switch");

        DrawHint(cam, LightSwitchIndex, new string[] { pad ? (ps ? "ps-triangle" : "Y") : "C" }, "Turn On The Lights");

        DrawHint(cam, ProgressIndex, new string[] {">"}, "Head right to leave your appartment");
        
    }

    private void DrawHint(Camera cam, int index, string[] keys, string words)
    {
        if (alpha[index] <= 0.01f) return;

        Vector3 tip = cam.WorldToScreenPoint(anchor[index]);
        if (tip.z < 0f) return;

        HintTag.Draw(new Vector2(tip.x, tip.y), keys, words, alpha[index]);
    }
}
