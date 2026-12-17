using UnityEngine;

public class HeroTest : MonoBehaviour
{
    Animator animator;
    SpriteRenderer sprite;

    void Start()
    {
        animator = GetComponent<Animator>();
        sprite = GetComponent<SpriteRenderer>();
    }

    void Update()
    {
        float move = 0f;
        if (Input.GetKey(KeyCode.D)) move = 1f;
        if (Input.GetKey(KeyCode.A)) move = -1f;

        animator.SetFloat("speed", Mathf.Abs(move));

        if (move != 0f)
        {
            sprite.flipX = move < 0f;
            transform.Translate(Vector3.right * move * 3f * Time.deltaTime);
        }

        if (Input.GetKeyDown(KeyCode.Space)) animator.SetTrigger("attack");
        if (Input.GetKeyDown(KeyCode.H))     animator.SetTrigger("hit");
        if (Input.GetKeyDown(KeyCode.K))     animator.SetBool("dead", true);
    }
}