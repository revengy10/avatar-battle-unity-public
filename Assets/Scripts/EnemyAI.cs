using UnityEngine;

/// The opponent's body: it decides where to stand and when to swing.
///
/// The split with Flutter is deliberate. Anything that needs a per-frame loop
/// -- walking, measuring distance, facing the player -- lives here, because
/// crossing the platform channel every frame would be both slow and
/// frame-rate dependent. Anything that needs the fight's numbers -- how much
/// damage a swing does, whether it was blocked, who won -- stays in Dart.
///
/// So this script never applies damage. When it decides to attack it plays the
/// clip and sends "enemy:attack" to Flutter, and Flutter answers with "hit" or
/// "dead" once the rules have spoken.
[RequireComponent(typeof(Animator))]
public class EnemyAI : MonoBehaviour
{
    [Tooltip("The hero's Transform. Drag the hero GameObject here.")]
    public Transform target;

    [Tooltip("World units per second while closing or backing off.")]
    public float speed = 2.2f;

    [Tooltip("Distance at which either fighter can land a blow. Flutter gates the player's Attack button on this same number. Keep it comfortably larger than stopDistance -- the gap between the two IS the fight's spacing.")]
    public float attackRange = 2.6f;

    [Tooltip("Closest the two fighters' centres may come. Must match HeroMovement.stopDistance; roughly one body width.")]
    public float stopDistance = 1.5f;

    [Tooltip("How far the PLAYER can reach. Used only to tell Flutter whether the attack button should light up -- this fighter swings at its own attackRange. Flutter sets both from the roster, so a scythe outranges a dagger.")]
    public float opponentRange = 2.6f;

    [Tooltip("Extra reach used only when Flutter explicitly enables the optional range lesson.")]
    public float tutorialRangePadding = 0.7f;

    [Tooltip("Seconds this fighter is rooted after its own swing: no guard, no backing off, no second swing. This window is what the player earns by waiting an attack out.")]
    public float attackRecoverySeconds = 0.35f;

    [Tooltip("Chance that a swing is followed by a second one, the same two-hit chain the player has. Raise it to make the enemy pushier; the cost it pays is the doubled recovery below.")]
    [Range(0f, 1f)]
    public float chainChance = 0.3f;

    [Tooltip("Seconds between the two halves of the enemy's chain. Short enough to read as one combo rather than two attacks.")]
    public float chainDelaySeconds = 0.32f;

    [Tooltip("How much longer the recovery is after a chained swing. The player's chain costs nearly double the opening; this is the same trade, and it is what keeps blocking the first blow and punishing the second a real answer.")]
    public float chainRecoveryMultiplier = 2f;

    [Tooltip("Extra seconds added to the gap before the NEXT swing after a chain. Without it the chain is a raw damage increase: two blows land inside one cooldown, so a 30% chain rate is roughly 40% more damage a second and the fight quietly gets harder than it was before combos existed. This makes the chain a change of RHYTHM instead -- hit twice, then stay quiet -- which is what the player can read and answer.")]
    public float chainCooldownExtraSeconds = 1.6f;

    [Header("Difficulty, driven by the level from Dart")]

    [Tooltip("Seconds between swings at level 1 and at level 10. The gap is what a beginner needs to see an attack coming and decide what to do about it.")]
    public float cooldownEasy = 1.55f;
    public float cooldownHard = 0.80f;

    [Tooltip("Wind-up at level 1 and at level 10. This is the reaction window, and shortening it is the single change that makes a late-ladder opponent feel dangerous rather than merely fat.")]
    public float windupEasy = 0.78f;
    public float windupHard = 0.50f;

    [Tooltip("How readily it covers, at level 1 and level 10.")]
    public float guardChanceEasy = 0.12f;
    public float guardChanceHard = 0.42f;

    [Tooltip("How often it chains a second swing, at level 1 and level 10.")]
    public float chainChanceEasy = 0.08f;
    public float chainChanceHard = 0.46f;

    [Tooltip("How far a landed blow shoves this fighter back, in world units.")]
    public float knockbackDistance = 0.45f;

    [Tooltip("Seconds the shove takes to play out.")]
    public float knockbackSeconds = 0.18f;

    [Tooltip("Seconds between the enemy's swings.")]
    public float attackCooldown = 1.05f;

    [Tooltip("Seconds of visible wind-up before the swing actually happens. This is the player's reaction window -- shorten it to make the fight harder.")]
    public float windupSeconds = 0.48f;

    [Tooltip("Optional: a child object shown while winding up, e.g. a '!' sprite above the head. Leave empty to rely on the colour flash alone.")]
    public GameObject warningMarker;

    [Tooltip("Colour the sprite flashes during the wind-up.")]
    public Color windupTint = new Color(1f, 0.82f, 0.12f);

    [Tooltip("Final part of the wind-up: red means the hit is about to land.")]
    public Color dangerTint = new Color(1f, 0.08f, 0.08f);

    [Tooltip("Seconds before impact when the warning changes from yellow to red.")]
    public float dangerWindowSeconds = 0.34f;

    [Tooltip("Wind-up for a heavy (critical) swing. Longer than the normal one on purpose: the extra time IS the chance to block or parry it.")]
    public float heavyWindupSeconds = 0.8f;

    [Tooltip("Colour the sprite flashes while winding up a heavy swing. Should read as clearly different from windupTint.")]
    public Color heavyTint = new Color(1f, 0.15f, 0.15f);

    [Tooltip("Purple makes a banked special unmistakable before impact.")]
    public Color specialTint = new Color(0.62f, 0.22f, 1f);

    [Tooltip("Final flash of a special wind-up.")]
    public Color specialDangerTint = new Color(1f, 0.18f, 0.72f);

    [Tooltip("Chance, each time a swing comes off cooldown, that the enemy raises its guard instead of closing in.")]
    [Range(0f, 1f)]
    public float guardChance = 0.28f;

    [Tooltip("How long one raised guard is held, in seconds.")]
    public float guardSeconds = 0.75f;

    [Tooltip("Seconds after a guard drops before the enemy may raise it again.")]
    public float guardCooldown = 2.2f;

    [Tooltip("Colour the sprite takes while guarding, on top of whatever guard pose the sheet has. Every sheet gets it: seven of the nine hold a single frame, and three of those borrow it from Attack1, so the pose alone does not read as defending.")]
    public Color guardTint = new Color(0.72f, 0.84f, 1f);

    [Tooltip("Below this fraction of HP the enemy starts backing off after each swing.")]
    public float retreatBelowHp = 0.35f;

    [Tooltip("How long one retreat lasts, in seconds.")]
    public float retreatDuration = 1.0f;

    [Header("Corner pressure")]

    [Tooltip("Distance from either wall that counts as the player's corner.")]
    public float cornerMargin = 1.0f;

    [Tooltip("How long the enemy yields ground after finishing an attack against a cornered player.")]
    public float cornerResetDuration = 0.8f;

    public float minX = -9f;
    public float maxX = 9f;

    [Tooltip("Which way the artwork faces before any flip. -1 if the sheet faces left.")]
    public float facing = 1f;

    Animator animator;
    SpriteRenderer sprite;

    float cooldown;
    float stagger;
    float retreating;
    float windup;
    float guarding;
    float guardCd;
    float recovery;
    float chainDelay;
    bool chainPending;
    int pendingAttackImpact;
    float pendingImpactFallback;
    float knockbackVelocity;
    float knockbackTimer;
    FighterAudio sfx;
    bool hasGuardingParam;
    bool heavy;
    bool special;
    bool pendingSpecialEffect;
    float hpFraction = 1f;
    bool dead;
    bool frozen;
    string bossMode = "none";
    float aggression;
    float bossRecoveryScale = 1f;
    bool retreatAfterAttack;
    bool entering;
    bool tutorialAttackQueued;
    bool tutorialRangeActive;
    bool windupDangerSent;

    // Hit-stop. Deliberately NOT `frozen`: standing down clears the guard,
    // cancels a wind-up and ends the recovery window, which is right when the
    // fight is over and catastrophic for a 60ms freeze frame -- every landed
    // blow would cancel the swing the enemy had already committed to. This one
    // only stops the clock.
    bool paused;
    bool guardActive;
    Color baseTint = Color.white;

    // Range is reported to Flutter on the edges only. A message per frame
    // would flood the channel to say the same thing 60 times a second.
    bool lastInRange;
    bool reportedOnce;

    Vector3 startPosition;

    void Awake()
    {
        animator = GetComponent<Animator>();
        sprite = GetComponent<SpriteRenderer>();
        startPosition = transform.position;
        if (sprite != null) baseTint = sprite.color;
        if (warningMarker != null) warningMarker.SetActive(false);

        // Not every sheet has a guard pose -- the three CC0 packs added for
        // the new fighters have none, and their defend clip borrows a frame
        // from Attack1. Checked once so SetBool cannot log a warning every
        // frame; the colour is applied alongside the pose either way.
        foreach (var p in animator.parameters)
        {
            if (p.name == "guarding") hasGuardingParam = true;
        }
    }

    /// Show or hide the tell, and keep Flutter's screen-edge warning in step.
    ///
    /// Both halves of the warning are driven from one place on purpose: a
    /// cancelled wind-up that left the red edge burning would train the player
    /// to distrust the tell, which is worse than having no tell at all.
    void SetWindup(bool on)
    {
        if (on)
        {
            windupDangerSent = false;
        }
        else
        {
            if (windupDangerSent) SendToFlutter.Send("enemy:windup:danger:0");
            windupDangerSent = false;
            heavy = false;
            special = false;
        }
        if (warningMarker != null) warningMarker.SetActive(on);
        if (sprite != null) sprite.color = on ? CurrentWindupTint(false) : baseTint;
        SendToFlutter.Send(on ? "enemy:windup:1" : "enemy:windup:0");
    }

    public void QueueTutorialAttack()
    {
        if (dead) return;
        frozen = false;
        tutorialAttackQueued = true;
        chainPending = false;
        ClearGuard();
    }

    public void SetTutorialRange(bool on)
    {
        tutorialRangeActive = on;
        reportedOnce = false;
    }

    /// Raise or drop the guard, and keep Flutter's rules in step.
    ///
    /// Unity decides WHEN the enemy blocks because blocking is a positioning
    /// decision and positions live here; Dart decides what a block is WORTH,
    /// because that is arithmetic. Same split as the swing.
    void SetGuard(bool on)
    {
        // The countdown may already have crossed zero; it is not the pose state.
        if (on == guardActive) return;
        guardActive = on;
        guarding = on ? guardSeconds : 0f;
        // Pose AND tint. Same reason as HeroCommands: the fallback branch
        // never ran, and the poses underneath it are too thin to read on
        // their own.
        if (hasGuardingParam) animator.SetBool("guarding", on);
        if (sprite != null) sprite.color = on ? guardTint : baseTint;
        SendToFlutter.Send(on ? "enemy:guard:1" : "enemy:guard:0");
    }

    /// Turn the wind-up already in progress into a heavy one.
    ///
    /// The decision is Flutter's, not this script's, because "is this swing a
    /// critical" is a rules question and the rules live in Dart. The order is
    /// therefore: this script starts a normal wind-up and announces it,
    /// Flutter rolls, and if it came up heavy it sends "heavy:1" back a frame
    /// later. The wind-up is stretched to heavyWindupSeconds at that point,
    /// which is what buys the player time to answer a blow that is about to
    /// hurt.
    ///
    /// Stretching rather than restarting: a restart would let a heavy roll
    /// reset the tell the player is already reading.
    public void SetHeavy(bool on)
    {
        heavy = on;
        if (on && windup > 0f) windup = Mathf.Max(windup, heavyWindupSeconds);
        if (windup > 0f && sprite != null)
        {
            sprite.color = CurrentWindupTint(windupDangerSent);
        }
    }

    public void SetSpecial(bool on)
    {
        special = on;
        if (windup > 0f && sprite != null)
            sprite.color = CurrentWindupTint(windupDangerSent);
    }

    Color CurrentWindupTint(bool danger)
    {
        if (special) return danger ? specialDangerTint : specialTint;
        if (heavy) return danger ? dangerTint : heavyTint;
        return danger ? dangerTint : windupTint;
    }

    /// Flutter pushes the enemy's HP fraction after every blow, so the AI can
    /// turn cautious without knowing anything else about the rules.
    public void SetHpFraction(float f) => hpFraction = Mathf.Clamp01(f);

    bool TargetIsCornered()
    {
        if (target == null) return false;
        return target.position.x <= minX + cornerMargin
            || target.position.x >= maxX - cornerMargin;
    }

    void QueueCornerReset(float recoveryWindow)
    {
        if (!TargetIsCornered()) return;
        // retreating counts down during recovery, so include that rooted time.
        retreating = Mathf.Max(retreating, recoveryWindow + cornerResetDuration);
    }

    void ReportPlayerRange(float distance)
    {
        float reportedRange = opponentRange + (tutorialRangeActive ? tutorialRangePadding : 0f);
        bool playerCanReach = distance <= reportedRange;
        if (reportedOnce && playerCanReach == lastInRange) return;
        lastInRange = playerCanReach;
        reportedOnce = true;
        SendToFlutter.Send(playerCanReach ? "range:in" : "range:out");
    }

    /// Where on the ladder this opponent sits: 0 at level 1, 1 at level 10.
    ///
    /// Stats alone would make a level-10 enemy a level-1 enemy with a longer
    /// health bar -- the same slow swings, the same generous tell, just more
    /// of them to get through. What makes a late rung feel late is that it
    /// swings sooner, telegraphs for less time, covers more and chains more,
    /// and every one of those lives on this side.
    public void SetAggression(float t)
    {
        aggression = Mathf.Clamp01(t);
        ApplyCombatProfile();
    }

    public void SetBossMode(string mode)
    {
        bossMode = string.IsNullOrEmpty(mode) ? "none" : mode;
        ApplyCombatProfile();
    }

    string archetype = "knight";
    public void SetArchetype(string key) { archetype = key; ApplyCombatProfile(); }

    void ApplyCombatProfile()
    {
        attackCooldown = Mathf.Lerp(cooldownEasy, cooldownHard, aggression);
        windupSeconds = Mathf.Lerp(windupEasy, windupHard, aggression);
        guardChance = Mathf.Lerp(guardChanceEasy, guardChanceHard, aggression);
        chainChance = Mathf.Lerp(chainChanceEasy, chainChanceHard, aggression);
        bossRecoveryScale = 1f;
        retreatAfterAttack = false;

        switch (bossMode)
        {
            case "evil_wizard":
                // A patient zoner: gives a readable tell, then creates space
                // instead of walking into a permanent corner trap.
                attackCooldown *= 1.08f;
                windupSeconds *= 1.12f;
                guardChance = Mathf.Clamp01(guardChance + .16f);
                chainChance *= .45f;
                retreatAfterAttack = true;
                break;
            case "bringer_of_death":
                // Bursts aggressively, but every burst buys the player a
                // noticeably longer punish window.
                attackCooldown *= .86f;
                chainChance = Mathf.Clamp01(chainChance + .30f);
                bossRecoveryScale = 1.55f;
                break;
            case "fire_worm":
                // Phase two is applied when each attack starts, so the flame
                // rhythm changes exactly as the health bar crosses halfway.
                guardChance = 0f;
                chainChance = Mathf.Clamp01(chainChance + .12f);
                bossRecoveryScale = 1.2f;
                break;
        }
        // Different tactical identities retain a readable reaction window.
        if (bossMode == "none")
        {
            switch (archetype)
            {
                case "martial_hero": case "adventurer":
                    attackCooldown *= .94f;
                    chainChance = Mathf.Min(.55f, chainChance + .12f);
                    bossRecoveryScale = 1.15f;
                    break;
                case "samurai": case "knight": case "warrior":
                    guardChance = Mathf.Min(.58f, guardChance + .12f);
                    attackCooldown *= 1.12f;
                    chainChance *= .7f;
                    break;
                case "huntress": case "evil_wizard":
                    retreatAfterAttack = true;
                    attackCooldown *= 1.1f;
                    windupSeconds *= 1.08f;
                    break;
                case "medieval_king": case "bringer_of_death":
                    windupSeconds *= 1.18f;
                    bossRecoveryScale = 1.3f;
                    break;
            }
        }
        // The heavy swing keeps a readable tell whatever the level: it is the
        // one blow the player is explicitly asked to answer, and taking that
        // away turns a telegraph into a coin toss.
        heavyWindupSeconds = Mathf.Max(windupSeconds * 1.6f, 0.62f);
    }

    /// Shove this fighter away from the player, because a blow that moves
    /// nothing does not read as a blow. Mirror of HeroMovement.Knockback.
    public void Knockback(float strength = 1f)
    {
        if (target == null || knockbackSeconds <= 0f) return;
        float away = transform.position.x >= target.position.x ? 1f : -1f;
        knockbackVelocity = away * knockbackDistance * Mathf.Clamp(strength, .25f, 2.2f) / knockbackSeconds;
        knockbackTimer = knockbackSeconds;
    }

    /// Freeze briefly after being hit, so a staggered enemy cannot walk or
    /// swing through its own hit reaction.
    public void Stagger(float seconds)
    {
        stagger = Mathf.Max(stagger, seconds);
        animator.SetFloat("speed", 0f);

        // Being hit breaks the chain, exactly as it does for the player. A
        // follow-up that lands out of a stagger is not a combo, it is the
        // enemy ignoring the fact that it was interrupted.
        chainPending = false;

        // Being hit mid-wind-up cancels the swing -- but only EARLY in it.
        //
        // Cancelling at any point made mashing attack unbeatable: a swing
        // every 520ms against a 400ms wind-up meant the enemy could never
        // finish one. Past the halfway mark the attack is committed and goes
        // through anyway, so interrupting is a read rather than a reflex, and
        // hitting late means trading blows instead of stopping one.
        // A finisher, ability or parry genuinely interrupts even a committed
        // windup; the rules already awarded this longer stun to the player.
        if (seconds >= .38f)
        {
            CancelPendingImpact();
            SetGuard(false);
        }
        if (windup > 0f && (seconds >= .38f || windup > windupSeconds * 0.5f))
        {
            windup = 0f;
            SetWindup(false);
        }
    }

    /// Stand down without dying -- used when the fight is already decided, so
    /// the winner does not keep swinging at a corpse.
    public void Freeze()
    {
        frozen = true;
        CancelPendingImpact();
        recovery = 0f;
        chainPending = false;
        // Knockback is left running: a shove already in flight when the fight
        // ends should finish rather than snap to a stop. Hit-stop no longer
        // comes through here at all -- see Pause.
        ClearGuard();
        if (windup > 0f)
        {
            windup = 0f;
            SetWindup(false);
        }
        if (!entering) animator.SetFloat("speed", 0f);
    }

    /// Back into the fight. Position and health are left alone -- only the
    /// standing-down is undone.
    public void Unfreeze() => frozen = false;

    /// Hit-stop: hold every timer where it is for a few frames. Nothing is
    /// cleared, so the swing, the guard and the recovery window all resume
    /// exactly where they were.
    public void Pause(bool on) => paused = on;

    public void Kill()
    {
        dead = true;
        CancelPendingImpact();
        chainPending = false;
        ClearGuard();
        if (windup > 0f)
        {
            windup = 0f;
            SetWindup(false);
        }
        animator.SetFloat("speed", 0f);
        animator.SetBool("dead", true);
    }

    /// Drop the guard from the outside: death, reset, freeze.
    void ClearGuard()
    {
        SetGuard(false);
        guardCd = 0f;
    }

    public void ResetState()
    {
        dead = false;
        frozen = false;
        paused = false;
        cooldown = 0f;
        stagger = 0f;
        retreating = 0f;
        recovery = 0f;
        chainPending = false;
        chainDelay = 0f;
        CancelPendingImpact();
        knockbackVelocity = 0f;
        knockbackTimer = 0f;
        hpFraction = 1f;
        ClearGuard();
        if (windup > 0f) SetWindup(false);
        windup = 0f;
        reportedOnce = false;
        entering = false;
        tutorialAttackQueued = false;
        transform.position = startPosition;
        animator.SetBool("dead", false);
        animator.SetFloat("speed", 0f);
    }

    public void BeginEntrance(string side)
    {
        entering = true;
        var p = startPosition;
        p.x += side == "left" ? -2.8f : 2.8f;
        transform.position = p;
        animator.SetFloat("speed", .5f);
    }

    void Update()
    {
        if (target == null) return;

        // Face the player BEFORE anything can return early. This used to sit
        // forty lines down, below the frozen check -- and the intro card holds
        // the enemy frozen from the first frame, so it spawned looking away
        // and only turned round once the fight started. Turning to face
        // someone is not an action; it costs nothing to do while standing
        // down, dead or held in a freeze frame.
        if (sprite != null)
        {
            float toPlayer = target.position.x - transform.position.x;
            if (toPlayer != 0f) sprite.flipX = Mathf.Sign(toPlayer) * facing < 0f;
        }

        if (entering)
        {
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

        // Keep the HUD's range state current while the intro holds the enemy
        // still, so the attack button is correct on the first playable frame.
        if (frozen && !dead)
        {
            ReportPlayerRange(Mathf.Abs(target.position.x - transform.position.x));
        }

        if (dead || frozen || paused) return;

        cooldown -= Time.deltaTime;
        stagger -= Time.deltaTime;
        retreating -= Time.deltaTime;
        // Recovery is earned AFTER contact, not consumed during the swing.
        if (pendingAttackImpact == 0) recovery -= Time.deltaTime;

        // Applied before the distance is measured, so everything below this
        // line reads the position the shove actually left the fighter in.
        if (knockbackTimer > 0f)
        {
            knockbackTimer -= Time.deltaTime;
            var kp = transform.position;
            kp.x = Mathf.Clamp(kp.x + knockbackVelocity * Time.deltaTime, minX, maxX);
            float kgap = kp.x - target.position.x;
            if (Mathf.Abs(kgap) < stopDistance)
            {
                kp.x = target.position.x + (kgap >= 0f ? 1f : -1f) * stopDistance;
            }
            transform.position = kp;
            if (knockbackTimer <= 0f) knockbackVelocity = 0f;
        }

        float toTarget = target.position.x - transform.position.x;
        float distance = Mathf.Abs(toTarget);
        float towards = Mathf.Sign(toTarget);

        // Two different questions, and they stopped having the same answer
        // once every fighter got its own reach: this one swings at its own
        // attackRange, while the button Flutter lights up is about whether the
        // PLAYER's weapon reaches here.
        bool inRange = distance <= attackRange;
        ReportPlayerRange(distance);

        // Fire Worm's attack sheet spends most of the clip drawing the flame
        // before it reaches the opponent. Hold the rules message until the
        // authored impact event; the fallback prevents a malformed clip from
        // leaving the AI stuck forever.
        if (pendingAttackImpact != 0)
        {
            animator.SetFloat("speed", 0f);
            pendingImpactFallback -= Time.deltaTime;
            if (pendingImpactFallback <= 0f)
            {
                CancelPendingImpact();
                chainPending = false;
                recovery = Mathf.Max(recovery, .48f);
            }
            return;
        }

        guardCd -= Time.deltaTime;

        // Holding a guard: rooted, and it runs down on its own. Dropped early
        // by anything that takes the enemy out of a defensive posture.
        if (guarding > 0f)
        {
            guarding -= Time.deltaTime;
            if (guarding <= 0f || stagger > 0f || !inRange)
            {
                // SetGuard reads `guarding` to decide whether anything is
                // changing, so it has to be called BEFORE the timer is
                // cleared -- zeroing first made it decide nothing had
                // changed and Flutter never heard the guard drop.
                SetGuard(false);
                guardCd = guardCooldown;
            }
            else
            {
                animator.SetFloat("speed", 0f);
                return;
            }
        }

        // A committed wind-up outranks the stagger: the swing has to land or
        // the player is never punished for attacking into it.
        if (stagger > 0f && windup <= 0f)
        {
            animator.SetFloat("speed", 0f);
            return;
        }

        // Winding up: rooted, telegraphing, committed. The swing lands when
        // the timer runs out whether or not the player is still in range --
        // stepping out of a committed attack is a legitimate way to beat it.
        if (windup > 0f)
        {
            animator.SetFloat("speed", 0f);
            bool danger = windup <= dangerWindowSeconds;
            if (danger && !windupDangerSent)
            {
                windupDangerSent = true;
                SendToFlutter.Send("enemy:windup:danger:1");
            }
            if (sprite != null)
            {
                float pulseSpeed = danger ? 28f : 15f;
                float pulse = 0.72f + Mathf.Sin(Time.time * pulseSpeed) * 0.28f;
                sprite.color = Color.Lerp(
                    baseTint,
                    CurrentWindupTint(danger),
                    pulse
                );
            }
            windup -= Time.deltaTime;
            if (windup <= 0f)
            {
                pendingSpecialEffect = special;
                SetWindup(false);
                if (sfx == null) sfx = GetComponent<FighterAudio>();
                if (sfx != null) sfx.Play("swing_light");
                animator.SetTrigger("attack");
                // Flutter decides what this costs the player, if anything --
                // including nothing. The swing is committed from the moment
                // the wind-up ends, so the player may have stepped out of it;
                // measuring HERE, against this fighter's own weapon, is what
                // finally makes backing away from a telegraphed blow work.
                BeginAttackImpact(1);
                // Committed. The swing is thrown and this fighter is stuck in
                // it: rooted, and barred from covering behind a guard. Without
                // this the enemy could swing and block in the same breath, and
                // there was no moment in the fight where attacking it was
                // safe -- so waiting for an opening was never rewarded.
                recovery = Mathf.Max(attackRecoverySeconds, .62f);
                recovery *= bossRecoveryScale;
                guardCd = Mathf.Max(guardCd, attackRecoverySeconds);
                QueueCornerReset(recovery);

                // Roll for a follow-up now rather than when the delay runs
                // out, so the decision is made once per swing. Only while the
                // player is still close enough to be worth swinging at: a
                // chain thrown at empty air is the AI hitting nothing twice.
                chainPending = distance <= attackRange && Random.value < chainChance;
                chainDelay = Mathf.Max(chainDelaySeconds, .46f);

                if (retreatAfterAttack || hpFraction <= retreatBelowHp)
                    retreating = retreatDuration;
            }
            return;
        }

        // The follow-up, thrown from inside the recovery -- which is the
        // point of a chain, and why this sits above the return below rather
        // than after it.
        if (chainPending)
        {
            chainDelay -= Time.deltaTime;
            if (chainDelay <= 0f)
            {
                chainPending = false;
                animator.SetFloat("speed", 0f);
                if (sfx == null) sfx = GetComponent<FighterAudio>();
                if (sfx != null) sfx.Play("swing_heavy");
                animator.SetTrigger("attack2");
                BeginAttackImpact(2);

                // The same trade the player's chain makes: more damage now,
                // paid for with an opening the player can punish.
                recovery = Mathf.Max(.90f, attackRecoverySeconds * chainRecoveryMultiplier * bossRecoveryScale);
                guardCd = Mathf.Max(guardCd, recovery);
                QueueCornerReset(recovery);

                // And the fight's pace is held where it was. Two blows landed
                // inside one cooldown, so without this the enemy simply deals
                // more damage per second the moment chaining is switched on.
                // Pushing the next swing back turns the extra blow into a
                // burst followed by a longer quiet, which is a thing the
                // player can learn to punish rather than a difficulty rise.
                cooldown += chainCooldownExtraSeconds;
                return;
            }
        }

        // The recovery window. Rooted and open -- see where it is set.
        if (recovery > 0f)
        {
            animator.SetFloat("speed", 0f);
            return;
        }

        float move = 0f;
        if (retreating > 0f)
        {
            move = -towards;
        }
        else if (distance > attackRange * 0.9f)
        {
            // Stop a little inside the range rather than exactly on it, or the
            // enemy jitters in and out across the boundary.
            move = towards;
        }
        else if (distance < stopDistance)
        {
            // Too close to swing properly. Backing out is also what stops the
            // two sprites ending up on top of each other when the player
            // walks in: the hero is clamped from its side, this is the other.
            move = -towards;
        }

        // Walk, don't sprint. The enemy closes the distance at a readable pace
        // so the player has time to see it coming; 0.5 sits under the run
        // threshold in the controller, so the walk clip is what plays.
        animator.SetFloat("speed", move != 0f ? 0.5f : 0f);

        // Footfalls, on the same terms as the hero's. Every path above this
        // line returns, so a fighter that is guarding, staggered, winding up
        // or recovering is silent -- which is correct, none of them are
        // walking.
        if (sfx == null) sfx = GetComponent<FighterAudio>();
        if (sfx != null) sfx.Stride(move != 0f);

        if (move != 0f)
        {
            var p = transform.position;
            p.x = Mathf.Clamp(p.x + move * speed * Time.deltaTime, minX, maxX);

            // Never close past the body distance, whatever the move was.
            float gap = p.x - target.position.x;
            if (Mathf.Abs(gap) < stopDistance)
            {
                p.x = target.position.x + (gap >= 0f ? 1f : -1f) * stopDistance;
            }
            transform.position = p;
        }

        if (tutorialAttackQueued && inRange)
        {
            tutorialAttackQueued = false;
            heavy = false;
            cooldown = attackCooldown + 0.9f;
            windup = Mathf.Max(windupSeconds, 0.9f);
            animator.SetFloat("speed", 0f);
            SetWindup(true);
            return;
        }

        // Between swings, sometimes cover instead of closing. Rolled at the
        // same moment the attack is rolled, so the enemy is never both
        // blocking and winding up, and the guard costs it a swing -- which is
        // what keeps it from turtling the fight to a standstill.
        if (retreating <= 0f && inRange && cooldown <= 0f && guardCd <= 0f
            && Random.value < guardChance)
        {
            cooldown = guardSeconds * 0.5f;
            animator.SetFloat("speed", 0f);
            SetGuard(true);
            return;
        }

        if (retreating <= 0f && inRange && cooldown <= 0f)
        {
            // The cooldown starts at the wind-up, not at the swing, so raising
            // windupSeconds slows the enemy down rather than silently adding
            // to the gap between blows.
            bool firePhaseTwo = bossMode == "fire_worm" && hpFraction <= .5f;
            float phasePace = firePhaseTwo ? .72f : 1f;
            cooldown = attackCooldown * phasePace + windupSeconds;
            windup = firePhaseTwo ? Mathf.Max(.30f, windupSeconds * .82f) : windupSeconds;
            animator.SetFloat("speed", 0f);
            SetWindup(true);
        }
    }

    void BeginAttackImpact(int attackNumber)
    {
        pendingAttackImpact = attackNumber;
        pendingImpactFallback = 1.25f;
    }

    public void CommitAnimationImpact(int attackNumber)
    {
        if (pendingAttackImpact != attackNumber || dead || frozen) return;
        pendingAttackImpact = 0;
        pendingImpactFallback = 0f;
        SendAttackImpact(attackNumber);
    }

    void SendAttackImpact(int attackNumber)
    {
        if (target == null) return;
        bool inReach = Mathf.Abs(target.position.x - transform.position.x) <= attackRange;
        if (pendingSpecialEffect && attackNumber == 1)
        {
            ArenaPresentation.Ability(transform, target,
                GetComponent<FighterSwitcher>()?.CurrentKey ?? "knight", true);
            pendingSpecialEffect = false;
        }
        string attack = attackNumber == 2 ? "enemy:attack2" : "enemy:attack";
        SendToFlutter.Send(inReach ? attack : attack + ":far");
    }

    void CancelPendingImpact()
    {
        pendingSpecialEffect = false;
        pendingAttackImpact = 0;
        pendingImpactFallback = 0f;
    }
}
