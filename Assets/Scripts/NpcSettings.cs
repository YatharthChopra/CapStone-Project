using Unity.VisualScripting;
using UnityEngine;

public class NpcSettings : MonoBehaviour
{
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    public bool isNpc2 = false;
    public bool isNpc3 = false;
    private Rigidbody2D rigidbody;
    public SpriteRenderer spriteRenderer;
    public Animator animator;
    void Start()
    {
        this.GetComponentInChildren<Animator>().SetBool("isNpc2", isNpc2);
        
        this.GetComponentInChildren<Animator>().SetBool("isNpc3", isNpc3);
        if (isNpc3)
        {
            rigidbody = this.GetComponent<Rigidbody2D>();
        }
    }

    // Update is called once per frame
    void Update()
    {
        if (isNpc3)
        {
            float velX = rigidbody.linearVelocityX;
            if (velX > 0)
            {
                spriteRenderer.flipX = false;
            }
            else if (velX < 0)
            {
                spriteRenderer.flipX = true;
            }

            if (Mathf.Abs(velX) > 0)
            {
                animator.SetBool("isWalking", true);
            }
            else
            {
                animator.SetBool("isWalking", false);
                
            }
        }
        
        
        
    }
}
