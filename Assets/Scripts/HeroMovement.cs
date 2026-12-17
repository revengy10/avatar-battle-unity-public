using UnityEngine;

/// The player's body: horizontal walking and the jump arc.
///
/// Flutter cannot drive a per-frame position: every sendToUnity call crosses
/// the platform channel, so a message per frame would both flood the channel
/// and tie movement speed to how fast messages happen to arrive. Instead
/// Flutter sends only what changed -- "walk:0.7", "stop", "jump" -- and this
/// script integrates it in Update, so distance covered depends on
/// Time.deltaTime and nothing else.
///
/// The jump is owned here for the same reason, and that is why the airborne
/// state is REPORTED BACK rather than assumed by Flutter: only this side knows
/// when the feet actually land, and the dodge rule hangs on that instant.
public class HeroMovement : MonoBehaviour
{
    [Tooltip("World units per second at full stick.")]
    public float speed = 3f;

    [Tooltip("Horizontal limits in world units; the fighter cannot walk past them.")]
    public float minX = -9f;
    public float maxX = 9f;

    [Tooltip("Upward speed at take-off, world units per second.")]
    public float jumpVelocity = 7f;

    [Tooltip("Downward acceleration, world units per second squared. Higher feels snappier and shortens the dodge window.")]
    public float gravity = 22f;

    [Tooltip("Which way the artwork faces before any flip. Set to -1 if the sheet faces left.")]
    public float facing = 1f;

    [Tooltip("The opponent's Transform. Left empty, the object named 'enemy' is used. Needed so the two fighters cannot walk through each other.")]
    public Transform opponent;

    [Tooltip("Closest the two fighters' centres may come, in world units. Set it to roughly one body width: the figures are about 1.4 units wide at the scene's 4x sprite scale.")]
    public float stopDistance = 1.5f;

    [Tooltip("How far a landed blow shoves this fighter back, in world units. Small on purpose: the shove is there to make a hit read as an impact, not to reposition the fight.")]
    public float knockbackDistance = 0.45f;

    [Tooltip("Seconds the shove takes to play out. Roughly the length of the take-hit clip, so the fighter is moving for exactly as long as it is reeling.")]
    public float knockbackSeconds = 0.18f;

    [Header("Corner escape")]

    [Tooltip("How close to either arena wall the hero must be to turn a forward jump into a corner escape.")]
    public float cornerEscapeMargin = 1.75f;

    [Tooltip("The rival must be this close beyond the body gap before a corner escape can start.")]
    public float cornerEscapeEnemyRange = 1.5f;

    [Tooltip("Horizontal world units per second while vaulting over the rival.")]
    public float cornerEscapeSpeed = 9.5f;

    [Tooltip("Height above the floor at which the two fighters may cross sides.")]
    public float crossOverHeight = 0.45f;

    Animator animator;
    SpriteRenderer sprite;
    FighterAudio sfx;

    // -1..1. Set by HeroCommands, read every frame.
    float direction;

    float verticalVelocity;
    bool airborne;
    bool cornerEscaping;
    float cornerEscapeTargetX;
    bool entering;
    public bool IsEntering => entering;

    // World units per second, applied for knockbackTimer seconds. Held apart
    // from `direction` so being shoved does not overwrite where the thumb is
    // pushing -- a player holding forward keeps walking the moment it ends.
    float knockbackVelocity;
    float knockbackTimer;

    // Hit-stop. Holds the jump arc and the shove where they are for a few
    // frames so both fighters stop on the same frame -- without it the hero
    // kept sliding through a freeze the enemy was honouring.
    bool paused;
    bool hasAirborneParam;

    // Where the fighter stood when the scene loaded: the ground line for the
    // jump, and the mark a rematch returns to. Reading it beats hard-coding a
    // coordinate the scene might change.
    Vector3 startPosition;

    /// Stop the fighter walking into the opponent.
    ///
    /// Without this there is nothing between the two bodies at all: the
    /// player could walk clean through the enemy, and since the attack
    /// button only lit up inside attackRange, the natural way to play was to
    /// bury yourself in the other sprite and swing from inside it. A fight
    /// where the correct distance is "overlapping" does not read as a fight.
    ///
    /// A clamp rather than a physics collider: both fighters are driven by
    /// transform writes, so a Rigidbody2D would be fighting the movement code
    /// for ownership of the position every frame.
    float ClampAgainstOpponent(float x)
    {
        if (opponent == null) return x;

        // Grounded fighters keep their lanes. A deliberate corner escape may
        // cross only after the hero is visibly above the rival, so the sprites
        // never walk through one another on the floor.
        if (cornerEscaping && airborne
            && transform.position.y - startPosition.y >= crossOverHeight)
        {
            return x;
        }

        float gap = x - opponent.position.x;
        if (Mathf.Abs(gap) >= stopDistance) return x;

        // Push out on the side the fighter is already on. Sign(0) is 0, which
        // would pin an exactly-overlapping pair at the same spot, so a tie
        // resolves to the left.
        float side = gap >= 0f ? 1f : -1f;
        return opponent.position.x + side * stopDistance;
    }

#if UNITY_EDITOR
    [Tooltip("Editor only: drive this fighter with A/D, W and Space so the scene can be tested without Flutter. Ignored in a build.")]
    public bool editorKeyboardControl = true;

    // Remembers whether a key was down last frame, so releasing one sends a
    // single stop rather than re-issuing it every frame.
    bool keyWasHeld;
#endif

    void Awake()
    {
        // Awake, not Start: Flutter can send a command before Start has run.
        animator = GetComponent<Animator>();
        sprite = GetComponent<SpriteRenderer>();
        startPosition = transform.position;

        // Found by name rather than required in the Inspector, so the scene
        // needs no new wiring step -- one was forgotten once already and cost
        // an afternoon.
        if (opponent == null)
        {
            var other = GameObject.Find("enemy");
            if (other != null && other != gameObject) opponent = other.transform;
        }

        // The sprite sheet may not have a jump state wired up yet. Checking
        // once here keeps SetBool from logging a warning every frame if the
        // parameter is missing.
        foreach (var p in animator.parameters)
        {
            if (p.name == "airborne") hasAirborneParam = true;
        }
    }

    /// Called from HeroCommands. dir: -1 full left, 1 full right, 0 stop.
    public void SetDirection(float dir)
    {
        direction = Mathf.Clamp(dir, -1f, 1f);
        animator.SetFloat("speed", Mathf.Abs(direction));
        if (direction != 0f && sprite != null) sprite.flipX = direction * facing < 0f;
    }

    /// Stop dead -- used when a hit or death animation takes over.
    public void Halt() => SetDirection(0f);

    /// Hit-stop: hold the body still for a few frames without losing the jump
    /// arc, the shove, or where the thumb is pushing.
    public void Pause(bool on) => paused = on;

    /// Shove the fighter away from its opponent, because a blow that moves
    /// nothing does not read as a blow.
    ///
    /// Direction is taken from which side of the opponent this fighter is
    /// standing on rather than from the attacker's facing: the attacker is the
    /// other object and asking it would couple the two scripts for a value
    /// that is already here.
    ///
    /// No-op without an opponent, which is also what keeps a rematch reset
    /// from launching a fighter off its mark.
    public void Knockback(float strength = 1f)
    {
        if (opponent == null || knockbackSeconds <= 0f) return;
        float away = transform.position.x >= opponent.position.x ? 1f : -1f;
        knockbackVelocity = away * knockbackDistance * Mathf.Clamp(strength, .25f, 2.2f) / knockbackSeconds;
        knockbackTimer = knockbackSeconds;
    }

    /// Leave the ground. Ignored if already in the air: no double jumps, or
    /// the dodge could be held indefinitely.
    public void Jump()
    {
        if (airborne) return;

        cornerEscaping = false;
        if (opponent != null)
        {
            float toOpponent = opponent.position.x - transform.position.x;
            float towardOpponent = Mathf.Sign(toOpponent);
            bool nearWall = transform.position.x <= minX + cornerEscapeMargin
                || transform.position.x >= maxX - cornerEscapeMargin;
            bool rivalIsPressing = Mathf.Abs(toOpponent)
                <= stopDistance + cornerEscapeEnemyRange;

            // A vertical dodge is enough here. Requiring horizontal input at
            // the exact threshold frame made diagonal flicks unreliable: the
            // hidden joystick often reported X=0 just before it reported jump.
            if (nearWall && rivalIsPressing)
            {
                cornerEscaping = true;
                cornerEscapeTargetX = Mathf.Clamp(
                    opponent.position.x + towardOpponent * stopDistance,
                    minX,
                    maxX
                );
                SendToFlutter.Send("hero:cornerescape");
            }
        }
        verticalVelocity = jumpVelocity;
        SetAirborne(true);
    }

    public void BeginEntrance(string side)
    {
        entering = true;
        var selectedFighter = GetComponent<FighterSwitcher>();
        if (selectedFighter != null) selectedFighter.RefreshFacing();
        var p = startPosition;
        p.x += side == "right" ? 2.8f : -2.8f;
        transform.position = p;
        FaceOpponent();
        animator.SetFloat("speed", .5f);
    }

    /// Short authored displacement used by character abilities. Flutter owns
    /// damage; Unity owns where the move is drawn, so dashes stay here.
    public void AbilityMove(float distance, bool crossOpponent = false)
    {
        if (opponent == null) return;

        var p = transform.position;
        float toward = opponent.position.x >= p.x ? 1f : -1f;
        if (crossOpponent)
        {
            p.x = opponent.position.x + toward * stopDistance;
        }
        else
        {
            p.x += toward * distance;
            p.x = ClampAgainstOpponent(p.x);
        }
        p.x = Mathf.Clamp(p.x, minX, maxX);
        transform.position = p;
        FaceOpponent();
    }

    /// Face the rival using the orientation of the currently selected sprite
    /// sheet. Most sheets are drawn looking right; Reaper is drawn looking
    /// left, so forcing flipX to false during reset turns that fighter away.
    void FaceOpponent()
    {
        if (sprite == null) return;

        float towards = 1f;
        if (opponent != null)
        {
            float gap = opponent.position.x - transform.position.x;
            if (gap != 0f) towards = Mathf.Sign(gap);
        }
        sprite.flipX = towards * facing < 0f;
    }

    /// Rematch: back to the starting mark, on the ground, standing still.
    public void ResetState()
    {
        Halt();
        paused = false;
        verticalVelocity = 0f;
        knockbackVelocity = 0f;
        knockbackTimer = 0f;
        cornerEscaping = false;
        entering = false;
        cornerEscapeTargetX = startPosition.x;
        transform.position = startPosition;
        if (airborne) SetAirborne(false);
        FaceOpponent();
    }

    void SetAirborne(bool value)
    {
        if (airborne == value) return;
        airborne = value;
        if (hasAirborneParam) animator.SetBool("airborne", value);
        // Flutter's dodge rule reads this, so it is an edge event, not a poll.
        SendToFlutter.Send(value ? "hero:air:1" : "hero:air:0");
    }

    void Update()
    {
#if UNITY_EDITOR
        // Editor-only keyboard driver, so the scene can be play-tested without
        // Flutter attached. This replaces the old HeroTest script, which wrote
        // transform.position itself and fought whichever mover ran second.
        if (editorKeyboardControl)
        {
            float key = 0f;
            if (Input.GetKey(KeyCode.D)) key = 1f;
            if (Input.GetKey(KeyCode.A)) key = -1f;
            if (key != 0f || keyWasHeld) SetDirection(key);
            keyWasHeld = key != 0f;

            if (Input.GetKeyDown(KeyCode.W)) Jump();
            if (Input.GetKeyDown(KeyCode.Space)) animator.SetTrigger("attack");
            if (Input.GetKeyDown(KeyCode.H)) animator.SetTrigger("hit");
        }
#endif

        if (paused) return;

        if (entering)
        {
            // A fighter swap and an entrance can arrive in adjacent platform
            // messages. Re-apply the sheet-aware facing throughout the walk
            // so Reaper cannot display its left-facing source frames backwards.
            FaceOpponent();
            var entrance = transform.position;
            entrance.x = Mathf.MoveTowards(entrance.x, startPosition.x, speed * .8f * Time.deltaTime);
            transform.position = entrance;
            if (Mathf.Abs(entrance.x - startPosition.x) <= .01f)
            {
                entering = false;
                animator.SetFloat("speed", 0f);
            }
            return;
        }

        var p = transform.position;

        if (airborne)
        {
            verticalVelocity -= gravity * Time.deltaTime;
            p.y += verticalVelocity * Time.deltaTime;

            if (p.y <= startPosition.y)
            {
                p.y = startPosition.y;
                verticalVelocity = 0f;
                cornerEscaping = false;
                cornerEscapeTargetX = p.x;
                SetAirborne(false);
            }
        }

        // Air control is deliberately full-strength: the jump is a dodge, and
        // being frozen horizontally mid-dodge feels like a punishment for
        // reacting correctly.
        if (cornerEscaping)
        {
            p.x = Mathf.MoveTowards(
                p.x,
                cornerEscapeTargetX,
                cornerEscapeSpeed * Time.deltaTime
            );
            p.x = ClampAgainstOpponent(p.x);
        }
        else if (direction != 0f)
        {
            p.x = Mathf.Clamp(p.x + direction * speed * Time.deltaTime, minX, maxX);
            p.x = ClampAgainstOpponent(p.x);
        }

        // The shove is added on top of walking rather than replacing it, so a
        // player who was advancing when they got hit loses ground and then
        // carries on -- which is the whole point of a knockback.
        if (knockbackTimer > 0f)
        {
            knockbackTimer -= Time.deltaTime;
            p.x = Mathf.Clamp(p.x + knockbackVelocity * Time.deltaTime, minX, maxX);
            p.x = ClampAgainstOpponent(p.x);
            if (knockbackTimer <= 0f) knockbackVelocity = 0f;
        }

        // Footfalls. Not while airborne -- the feet are not on anything --
        // and not while paused, because a hit-stop that keeps walking is the
        // one place the freeze would be audible.
        if (sfx == null) sfx = GetComponent<FighterAudio>();
        if (sfx != null) sfx.Stride(direction != 0f && !airborne);

        transform.position = p;
    }
}
