using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;

public class HidingScript : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    public bool NearHidingPlace;
    public bool NearCrouchPlace;
    private int crouchSpotsTouching;   // (just added) how many crouch boxes Nin is touching right now
    private GameObject HidingPlace = null;
    [SerializeField] public bool hiding = false;
    [SerializeField] private bool crouching = false;
    [SerializeField] private bool crouchHiding = false;


    public bool InView = false;
    [SerializeField] private List<GameObject> EnemiesList = new List<GameObject>();
    [SerializeField] private float detection = 0;
    [SerializeField] private float maxDetection = 100;
    public float detectionScaling = 1;
    //private PlayerMovement movementScript = this.movementScript;

    // Added so the enemy scripts can read the detection meter (they can't see private variables)
    public float Detection { get { return detection; } }
    public float MaxDetection { get { return maxDetection; } }

    private StaticEnclose StaticScript;

    // Added so an enemy can push the meter up by itself (Glaring Eyes use this to fill it faster)
    public void AddDetection(float amount)
    {
        detection = Mathf.Min(detection + amount, maxDetection);
        StaticScript.inputScale(detection, maxDetection);
    }

    private Color defaultColor;
    //private bool
    void Start()
    {
        defaultColor = this.GetComponentInChildren<SpriteRenderer>().color;
        crouching = this.GetComponent<PlayerMovement>().IsCrouching;
        StaticScript = FindAnyObjectByType<StaticEnclose>();
    }

    // Update is called once per frame
    void Update()
    {
        if (NearHidingPlace)
        {
            // this checks if they are near a hiding place
            // (changed: Up only goes IN to an alcove, and Down comes OUT, so she doesn't crouch inside it)
            if (!hiding)
            {
                // (while she is crouched, Up stands her up first, so it doesn't also hide her)
                if (GameControls.HidePressed && !GetComponent<PlayerMovement>().IsCrouching)
                {
                    GetComponent<PlayerMovement>().StandUpForAlcove();
                    Hide();
                }
            }
            else if (!crouchHiding && GameControls.LeaveAlcovePressed)
            {
                Unhide();
                GameControls.UseDownPress();   // this Down press must not also make her crouch
            }

        }
        
        if (NearCrouchPlace)
        {
            // this checks if their near something they can crouch behind
            crouching = this.GetComponent<PlayerMovement>().IsCrouching; // this checks if they are crouching, can be more optomized.
            if (crouchHiding && !crouching)
            {
                Unhide();
                crouchHiding = false;
            }
            else if (!crouchHiding && crouching)
            {
                crouchHiding = true;
                Hide();
            }
            
        }

        //detectioncode
        
        if (hiding)
        {
            if (detection > 0)
            {
                AdjustDetection(-2 * detectionScaling * Time.deltaTime);
            }
        }
        else if(InView == true)
        {
            bool seenByAnyone = false;   // (added) stays false if every enemy is behind a wall
            foreach(GameObject enemyObject in EnemiesList)
            {
                // (added) an enemy behind a wall can't see us, so it doesn't fill the meter
                if (!LineOfSight.CanSeeBody(enemyObject.transform.position, GetComponent<Collider2D>())) continue;
                seenByAnyone = true;

                AdjustDetection((1 / (Vector3.Distance(enemyObject.transform.position, transform.position))) * Time.deltaTime * detectionScaling);
                //Debug.Log((1/(Vector3.Distance(enemyObject.transform.position, transform.position))) * detectionScaling);
            }

            // (added) if nobody can actually see us, the meter goes down like it does out of view
            if (!seenByAnyone && detection > 0)
            {
                AdjustDetection(-1 * Time.deltaTime * detectionScaling);
            }
        }
        else
        {
            if (detection > 0)
            {
                AdjustDetection(-1 * Time.deltaTime*detectionScaling);
            }
        }
    }

    private void AdjustDetection(float Adjustment)
    {
        detection += Adjustment;
        StaticScript.inputScale(detection, maxDetection);
    }
    void Hide()
    {
        if (!crouchHiding)
        {
            this.GetComponent<PlayerAnimator>().EnterAlcove(true);
            this.GetComponent<PlayerMovement>().InAlcove = true;
        }
        this.GetComponentInChildren<SpriteRenderer>().color = Color.ghostWhite;
        hiding = true;
    }
    void Unhide()
    {
        if (!crouchHiding)
        {
            this.GetComponent<PlayerAnimator>().EnterAlcove(false);
            this.GetComponent<PlayerMovement>().InAlcove = false;
        }
        this.GetComponentInChildren<SpriteRenderer>().color = defaultColor;
        hiding = false;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if(collision.tag == "HidingSpot")
        {
            NearHidingPlace = true; //when near an alcove this saves that alcove and registers the player as near it.
            HidingPlace = collision.gameObject;
        }

        if(collision.tag == "CrouchingSpot")
        {
            crouchSpotsTouching++;   // (just added) boxes can touch each other, so we count them instead of using one on/off flag
            NearCrouchPlace = true;
        }

        if(collision.tag == "EnemyView")
        {
            // (added) Wandering Shadows don't use the detection meter any more (they just attack up close),
            // so only the Glaring Eyes' cones fill it
            if (collision.GetComponentInParent<WanderingShadow>() != null) return;

            InView = true;
            EnemiesList.Add(collision.GetComponentInParent<Transform>().gameObject);
        }
        
    }

    private void OnTriggerExit2D(Collider2D collision)
    {
        if (collision == null) return;   // (added) when a scene unloads the thing we were touching is already gone

        if (collision.tag == "HidingSpot")
        {
            NearHidingPlace = false;
            HidingPlace = null;
            if (hiding && !crouchHiding)
            {
                Unhide();
            }
        }

        if (collision.tag == "CrouchingSpot")
        {
            // (added) walking from one box into the box next to it: still inside a box, so stay hidden
            crouchSpotsTouching = Mathf.Max(0, crouchSpotsTouching - 1);
            if (crouchSpotsTouching == 0)
            {
                NearCrouchPlace = false;
                HidingPlace = null;
                if (crouchHiding)
                {
                    crouchHiding = false;
                    Unhide();
                }
            }
        }
        if (collision.tag == "EnemyView")
        {
            if (EnemiesList.Contains(collision.GetComponentInParent<Transform>().gameObject))
            {
                EnemiesList.Remove(collision.GetComponentInParent<Transform>().gameObject);
            }
            
            if (EnemiesList.Count == 0)
            {
                InView = false;
            }
        }
    }

}
