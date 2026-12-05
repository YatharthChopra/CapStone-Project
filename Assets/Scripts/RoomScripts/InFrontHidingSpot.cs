using System.Collections.Generic;
using UnityEngine;

// Put this on a hiding spot (like the Floor 3 flower pot) where Nin should be seen hiding IN FRONT of the object:
// she stays solid instead of going see-through. The object still needs the "CrouchingSpot" tag and a trigger
// collider, which is what actually hides her. Enemies that walk past are drawn behind it (their sorting order is
// lower than the object's, and Nin's is higher).
[RequireComponent(typeof(Collider2D))]
public class InFrontHidingSpot : MonoBehaviour
{
    // Every spot like this in the room
    private static readonly List<InFrontHidingSpot> spots = new List<InFrontHidingSpot>();

    private Collider2D area;

    private void Awake()
    {
        area = GetComponent<Collider2D>();
    }

    private void OnEnable()
    {
        spots.Add(this);
    }

    private void OnDisable()
    {
        spots.Remove(this);
    }

    // Is this body touching one of these spots?
    public static bool IsTouching(Collider2D body)
    {
        if (body == null) return false;

        foreach (InFrontHidingSpot spot in spots)
        {
            if (spot.area.Distance(body).isOverlapped) return true;
        }
        return false;
    }
}
