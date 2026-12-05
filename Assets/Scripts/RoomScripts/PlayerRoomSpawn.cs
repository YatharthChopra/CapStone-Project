using UnityEngine;

// Goes on the Player. When a room loads it moves the player to the door
// (or spawn point) that GameFlow says we came through.
[RequireComponent(typeof(Rigidbody2D))]
public class PlayerRoomSpawn : MonoBehaviour
{
    private void Start()
    {
        string id = GameFlow.NextSpawnId;
        Vector3 position = transform.position;
        bool found = false;

        // Look for a door with that ID first
        foreach (Door door in FindObjectsByType<Door>())
        {
            if (door.DoorId == id)
            {
                position = door.SpawnPosition;
                found = true;
            }
        }

        // If there's no matching door, try the spawn points
        if (!found)
        {
            foreach (SpawnPoint spawn in FindObjectsByType<SpawnPoint>())
            {
                if (spawn.SpawnId == id)
                {
                    position = spawn.transform.position;
                    found = true;
                }
            }
        }

        if (!found) return;   // nothing matched, so the player just stays where it was placed

        Rigidbody2D rb = GetComponent<Rigidbody2D>();
        rb.position = position;
        rb.linearVelocity = Vector2.zero;
        transform.position = position;

        MoveOutOfSolids(rb);
    }

    // If she was placed inside a wall or the floor (a door's spawn spot can be, because her collider is bigger now),
    // the physics would shove her out really hard and she would fly across the room. So she is moved out here,
    // by the smallest amount that gets her clear.
    private void MoveOutOfSolids(Rigidbody2D rb)
    {
        Collider2D body = GetComponent<Collider2D>();
        if (body == null) return;

        // Only things she can really bump into (not triggers, and not the camera's colliders)
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        filter.SetLayerMask(Physics2D.GetLayerCollisionMask(gameObject.layer) & ~LayerMask.GetMask("CameraColliders", "Camera"));

        Vector2 start = rb.position;
        if (!IsInsideSomething(body, filter)) return;

        // Try spots further and further away: up, left, right, and up and sideways.
        // A spot only counts if it is clear AND has ground under it. (Without that, the nearest clear spot can be on
        // the other side of a wall, off the end of the floor, and she would fall out of the world.)
        Vector2[] directions = { Vector2.up, Vector2.left, Vector2.right, new Vector2(-1f, 1f), new Vector2(1f, 1f) };
        bool foundClear = false;
        Vector2 firstClear = start;

        for (float distance = 0.1f; distance <= MaxMoveOut; distance += 0.1f)
        {
            foreach (Vector2 direction in directions)
            {
                Vector2 spot = start + direction * distance;
                rb.position = spot;
                Physics2D.SyncTransforms();

                if (IsInsideSomething(body, filter)) continue;

                if (!foundClear)
                {
                    foundClear = true;
                    firstClear = spot;
                }

                if (HasGroundBelow(body, filter))
                {
                    transform.position = spot;
                    return;
                }
            }
        }

        // No clear spot with ground was found: use the first clear one, or leave her where she was placed
        rb.position = firstClear;
        transform.position = firstClear;
        Physics2D.SyncTransforms();
    }

    private const float MaxMoveOut = 8f;       // never move her further than this
    private const float GroundCheckDistance = 3f;

    // Is there something solid under her feet (within a few units)?
    private bool HasGroundBelow(Collider2D body, ContactFilter2D filter)
    {
        Bounds b = body.bounds;
        Vector2 feet = new Vector2(b.center.x, b.min.y + 0.05f);

        RaycastHit2D[] hits = new RaycastHit2D[6];
        int count = Physics2D.Raycast(feet, Vector2.down, filter, hits, GroundCheckDistance);

        for (int i = 0; i < count; i++)
        {
            if (hits[i].collider == null) continue;
            if (hits[i].collider.GetComponentInParent<PlayerMovement>() != null) continue;
            if (hits[i].collider.GetComponentInParent<EnemyBase>() != null) continue;
            return true;
        }
        return false;
    }

    private bool IsInsideSomething(Collider2D body, ContactFilter2D filter)
    {
        Collider2D[] touching = new Collider2D[8];
        int count = body.Overlap(filter, touching);

        for (int i = 0; i < count; i++)
        {
            // Her own other colliders, and enemies (they ignore her), don't count
            if (touching[i].GetComponentInParent<PlayerMovement>() != null) continue;
            if (touching[i].GetComponentInParent<EnemyBase>() != null) continue;
            return true;
        }
        return false;
    }
}
