using UnityEngine;

/// Swaps which character this fighter is drawn as, at runtime.
///
/// The state machine is identical for every fighter — same states, same
/// parameter names, same transitions — so only the controller changes. Nothing
/// else in the scene knows or cares which character is on screen.
///
/// Controllers live under Resources/Fighters so they can be found by the key
/// Flutter sends, without a dozen Inspector slots to fill in by hand.
[RequireComponent(typeof(Animator))]
public class FighterSwitcher : MonoBehaviour
{
    /// Keys whose sprite sheets are DRAWN facing left.
    ///
    /// Everything else in the scene assumes a sheet faces right and flips it
    /// when the fighter turns. The reaper's pack is drawn the other way, so
    /// without this it stands with its back to the fight and swings away from
    /// the player.
    ///
    /// It lives here rather than in the Inspector because `facing` is a field
    /// on the GameObject and this component swaps CHARACTERS on that same
    /// object at runtime -- one slot cannot answer for nine fighters.
    static readonly string[] DrawnFacingLeft = { "bringer_of_death" };

    Animator animator;
    SpriteRenderer sprite;
    HeroMovement movement;
    EnemyAI ai;
    FighterAudio sfx;
    string current;

    public bool IsUsing(string key) => current == key;
    public string CurrentKey => current;

    void Awake()
    {
        animator = GetComponent<Animator>();
        sprite = GetComponent<SpriteRenderer>();
        movement = GetComponent<HeroMovement>();
        ai = GetComponent<EnemyAI>();
        sfx = GetComponent<FighterAudio>();
    }

    public void Use(string key)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (key == current)
        {
            // The Unity view survives Flutter route changes. A rematch can
            // therefore select the same fighter after another command has
            // touched flipX/facing. Re-assert it instead of treating the
            // repeated selection as a no-op.
            ApplyFacing(key);
            return;
        }

        var controller = Resources.Load<RuntimeAnimatorController>("Fighters/" + key);
        if (controller == null)
        {
            Debug.LogWarning("FighterSwitcher: no controller for '" + key + "'");
            return;
        }

        animator.runtimeAnimatorController = controller;
        current = key;
        // The sound follows the character, not the object. A scythe and a
        // katana cannot share a swing and still belong to the fighter
        // holding them.
        if (sfx == null) sfx = GetComponent<FighterAudio>();
        if (sfx != null) sfx.SetCharacter(key);
        ApplyFacing(key);
    }

    /// Re-applies the selected sheet's native direction. Entrance calls this
    /// every match so a left-facing Reaper sheet can never inherit another
    /// fighter's right-facing orientation.
    public void RefreshFacing()
    {
        if (!string.IsNullOrEmpty(current)) ApplyFacing(current);
    }

    /// Whoever this fighter is meant to be looking at.
    ///
    /// Each side already knows: the hero's mover found it by name in Awake,
    /// and the enemy's is wired in the scene.
    Transform Opponent
    {
        get
        {
            if (ai != null) return ai.target;
            if (movement != null) return movement.opponent;
            return null;
        }
    }

    /// Tell the movement scripts which way this character's art points, and
    /// turn it to face the other fighter straight away.
    ///
    /// The immediate flip matters: HeroMovement only touches flipX while the
    /// fighter is walking, so a character swapped in and left standing would
    /// wear the previous one's orientation until the first step.
    ///
    /// It has to point at the OPPONENT rather than at a fixed direction. This
    /// used to rest every swapped-in character facing right, which is correct
    /// for the hero standing on the left and backwards for the enemy standing
    /// on the right -- and the intro card holds the enemy frozen from the
    /// first frame, so nothing corrected it. The match opened with the two
    /// fighters back to back.
    void ApplyFacing(string key)
    {
        var facing = 1f;
        foreach (var k in DrawnFacingLeft)
        {
            if (k == key) facing = -1f;
        }

        if (movement != null) movement.facing = facing;
        if (ai != null) ai.facing = facing;
        if (sprite == null) return;

        var towards = 1f;
        var other = Opponent;
        if (other != null)
        {
            float gap = other.position.x - transform.position.x;
            if (gap != 0f) towards = Mathf.Sign(gap);
        }
        sprite.flipX = towards * facing < 0f;
    }
}
