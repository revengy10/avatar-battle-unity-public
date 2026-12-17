using System.Globalization;
using System.Collections;
using UnityEngine;

/// The single entry point Flutter talks to, on both fighters.
///
/// flutter_embed_unity addresses a GameObject by name and a method by name, so
/// the GameObject name ("hero" / "enemy"), this class and the method name
/// ("Command") are the whole contract -- rename any of them and the messages
/// silently go nowhere.
///
/// Both fighters run this same script. Which components are present decides
/// what a message does: the hero has HeroMovement and is walked by the player,
/// the enemy has EnemyAI and walks itself. Everything is fetched optionally so
/// neither one needs a variant of this file.
public class HeroCommands : MonoBehaviour
{
    [Tooltip("Colour the fighter takes while the guard is held.")]
    public Color guardTint = new Color(0.72f, 0.84f, 1f);

    Animator animator;
    HeroMovement movement;
    EnemyAI ai;
    FaceSlot face;
    FighterSwitcher switcher;
    FighterAudio sfx;
    SpriteRenderer sprite;
    Color baseTint = Color.white;

    // Not every sprite sheet has a guard pose. Checked once so SetBool cannot
    // log a warning every time the player raises their shield on a character
    // whose controller has no such state.
    bool hasGuardingParam;
    bool hasVictoryParam;
    int playerPendingAttack;
    bool playerAttack2Queued;
    float playerImpactFallback;
    string activeAbility;
    Coroutine victoryRoutine;
    Coroutine specialHitStopRoutine;
    bool finisherPending;
    bool finisherStepped;
    bool presentationHeld;
    float attackPlaybackSpeed = 1f;
    float abilityElapsed;
    float abilityPreparation;
    float abilityTravel;
    float abilityTravelApplied;
    bool abilityReleased;
    bool authoredSpecial;
    string abilityToken;
    int abilityBeat;
    AbilityProfile abilityProfile;

    void Awake()
    {
        // Awake, not Start: Flutter can send a message before Start has run on
        // every object, and a null animator would swallow it.
        animator = GetComponent<Animator>();
        movement = GetComponent<HeroMovement>();
        if (movement != null) ArenaPresentation.Ensure();
        ai = GetComponent<EnemyAI>();
        // The face slot is a CHILD (it rides the head), so this looks down the
        // hierarchy rather than on this object.
        face = GetComponentInChildren<FaceSlot>(true);
        switcher = GetComponent<FighterSwitcher>();
        // Added rather than required: both fighters get sound without the
        // scene having to carry a component slot that can come back empty.
        sfx = GetComponent<FighterAudio>();
        if (sfx == null) sfx = gameObject.AddComponent<FighterAudio>();
        // One arena tone for the scene, hung on the player's fighter because
        // that is the object there is exactly one of. Same test as the
        // `hero:ready` announcement below.
        if (movement != null && GetComponent<ArenaAmbience>() == null)
        {
            gameObject.AddComponent<ArenaAmbience>();
        }
        sprite = GetComponent<SpriteRenderer>();
        if (sprite != null) baseTint = sprite.color;

        foreach (var p in animator.parameters)
        {
            if (p.name == "guarding") hasGuardingParam = true;
            if (p.name == "victory") hasVictoryParam = true;
        }
    }

    void Start()
    {
        // Announce to Flutter that the scene is live, so it can reset the
        // fight for a new match.
        //
        // Only the player-controlled fighter announces: HeroCommands runs on
        // both, and two `hero:ready` messages would make Flutter reset twice.
        // HeroMovement is what distinguishes them -- the enemy walks itself.
        if (movement != null) { SendToFlutter.Send("combat:protocol:2"); SendToFlutter.Send("hero:ready"); }
    }

    void Update()
    {
        if (movement == null || playerPendingAttack == 0 || presentationHeld) return;
        playerImpactFallback -= Time.deltaTime;
        if (!string.IsNullOrEmpty(activeAbility)) UpdateAbilityMotion(Time.deltaTime);
        if (finisherPending && !finisherStepped && playerImpactFallback < 1.1f)
        {
            finisherStepped = true;
            movement.AbilityMove(.45f);
        }
        if (playerImpactFallback <= 0f)
        {
            // Missing contact events must never invent delayed damage.
            CancelPlayerAttack();
        }
    }

    void StartPlayerAttack(int attackNumber)
    {
        movement.Halt();
        activeAbility = null;
        finisherPending = false;
        attackPlaybackSpeed = 1f;
        animator.speed = presentationHeld ? 0f : attackPlaybackSpeed;
        playerPendingAttack = attackNumber;
        playerImpactFallback = 1.25f;
        sfx.Play(attackNumber == 2 ? "swing_heavy" : "swing_light");
        animator.SetTrigger(attackNumber == 2 ? "attack2" : "attack");
    }

    void CommitPlayerImpact(int attackNumber)
    {
        if (movement == null || playerPendingAttack != attackNumber) return;
        SendToFlutter.Send(attackNumber == 2 ? "hero:impact2" : "hero:impact");
        finisherPending = false;
        attackPlaybackSpeed = 1f;
        animator.speed = presentationHeld ? 0f : attackPlaybackSpeed;
        playerPendingAttack = 0;
        playerImpactFallback = 0f;
        if (attackNumber == 1 && playerAttack2Queued)
        {
            playerAttack2Queued = false;
            StartPlayerAttack(2);
        }
    }

    void StartPlayerAbility(string key)
    {
        movement.Halt();
        StopSpecialHitStop();
        activeAbility = key;
        abilityProfile = AbilityProfiles.Find(key);
        authoredSpecial = abilityProfile != null && animator.HasState(0, Animator.StringToHash("special"));
        abilityBeat = 0;
        finisherPending = false;
        playerAttack2Queued = false;
        playerPendingAttack = 1;
        playerImpactFallback = 1.55f;
        abilityElapsed = 0f;
        abilityReleased = false;
        abilityTravelApplied = 0f;
        abilityTravel = key == "adventurer" ? 2f : key == "warrior" ? .75f
            : key == "knight" ? .65f : key == "martial_hero" ? .55f
            : key == "bringer_of_death" ? .45f : key == "medieval_king" ? .35f : 0f;
        abilityPreparation = key == "medieval_king" || key == "bringer_of_death" ? .22f
            : key == "evil_wizard" ? .26f : key == "samurai" ? .18f : .13f;

        if (key == "knight" || key == "warrior")
        {
            if (sprite != null) sprite.color = guardTint;
        }

        if (authoredSpecial)
        {
            abilityPreparation = abilityProfile.preparation;
            abilityTravel = abilityProfile.travel;
            playerImpactFallback = abilityProfile.preparation + abilityProfile.recovery + .8f;
            foreach (float duration in abilityProfile.durations) playerImpactFallback += duration;
        }
        ArenaPresentation.Ability(transform, movement.opponent, key, false);
        // Hold the authored preparation pose, then accelerate into the strike.
        // Direct state entry also prevents an old attack trigger consuming it.
        animator.ResetTrigger("attack");
        animator.ResetTrigger("attack2");
        animator.Play(authoredSpecial ? "special" : "attack2", 0, 0f);
        attackPlaybackSpeed = authoredSpecial ? 1f : 0f;
        animator.speed = presentationHeld ? 0f : attackPlaybackSpeed;
    }

    void UpdateAbilityMotion(float dt)
    {
        float previous = abilityElapsed;
        abilityElapsed += dt;
        if (activeAbility == "adventurer" && previous < abilityPreparation)
        {
            float retreat = Mathf.Min(abilityElapsed, abilityPreparation) - previous;
            movement.AbilityMove(-1.1f * retreat / abilityPreparation);
        }
        if (abilityElapsed < abilityPreparation) return;
        if (!abilityReleased)
        {
            abilityReleased = true;
            attackPlaybackSpeed = authoredSpecial ? 1f : activeAbility == "bringer_of_death" ? 1.1f
                : activeAbility == "medieval_king" ? 1.2f
                : activeAbility == "samurai" || activeAbility == "martial_hero" ? 1.5f : 1.3f;
            animator.speed = attackPlaybackSpeed;
            sfx.Play("swing_heavy");
        }
        float fraction = Mathf.SmoothStep(0f, 1f,
            Mathf.Clamp01((abilityElapsed - abilityPreparation) / .14f));
        float travel = abilityTravel * fraction;
        movement.AbilityMove(travel - abilityTravelApplied);
        abilityTravelApplied = travel;
    }

    void CommitPlayerAbilityImpact()
    {
        if (movement == null || playerPendingAttack == 0 || string.IsNullOrEmpty(activeAbility)) return;

        var positionBeforeAbility = transform.position;
        switch (activeAbility)
        {
            case "fantasy_warrior": movement.AbilityMove(0f, true); break;
            case "samurai": movement.AbilityMove(0f, true); break;
        }

        ArenaPresentation.AbilityDash(transform, positionBeforeAbility, activeAbility);
        if (hasGuardingParam) animator.SetBool("guarding", false);
        if (sprite != null) sprite.color = baseTint;
        ArenaPresentation.Ability(transform, movement.opponent, activeAbility, true);
        SendToFlutter.Send("hero:impact");
        // Hit-stop is requested by Flutter only after a confirmed contact.
        // A whiff must complete its recovery instead of freezing like a hit.
        attackPlaybackSpeed = 1f;
        animator.speed = presentationHeld ? 0f : 1f;
        activeAbility = null;
        playerPendingAttack = 0;
        playerImpactFallback = 0f;
    }

    void CancelPlayerAttack()
    {
        if (movement == null || (playerPendingAttack == 0 && !playerAttack2Queued)) return;
        playerPendingAttack = 0;
        playerAttack2Queued = false;
        finisherPending = false;
        attackPlaybackSpeed = 1f;
        playerImpactFallback = 0f;
        activeAbility = null;
        abilityToken = null;
        if (animator != null) animator.speed = presentationHeld ? 0f : 1f;
        if (hasGuardingParam) animator.SetBool("guarding", false);
        if (sprite != null) sprite.color = baseTint;
        SendToFlutter.Send("hero:cancel");
    }

    // Flutter'dan gelen tek parametreli cagri. Isim birebir eslesmeli.
    public void Command(string message)
    {
        // Parameterised commands arrive as "verb:value" ("walk:-1", "hp:0.42",
        // "face:/var/mobile/.../face.png"); everything else is a bare verb.
        //
        // Split on the FIRST colon only. A file path can contain colons, and
        // splitting on all of them would truncate it silently -- the kind of
        // bug that shows up as "the face just does not appear".
        int sep = message.IndexOf(':');
        string verb = sep < 0 ? message : message.Substring(0, sep);
        string argument = sep < 0 ? "" : message.Substring(sep + 1);

        float value = 0f;
        if (argument.Length > 0)
        {
            float.TryParse(argument, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        switch (verb)
        {
            case "presentation":
                CombatPreferences.Apply(argument);
                break;
            case "archetype":
                if (ai != null) ai.SetArchetype(argument);
                break;
            case "attack":
                // Stop first: swinging while sliding sideways reads as a bug,
                // and the attack clip has no root motion to carry the fighter.
                if (movement != null) StartPlayerAttack(1);
                break;

            // The second link of a chain. A separate verb rather than an
            // argument on "attack" because it is a different clip, and the
            // rules in Dart have already decided which one this press earned
            // -- Unity does not get a say and should not have to parse one.
            case "attack2":
                if (movement != null)
                {
                    // Do not let the follow-up transition cancel attack1's
                    // contact event. Buffer it and start it immediately after
                    // the first authored impact frame.
                    if (playerPendingAttack == 1) playerAttack2Queued = true;
                    else StartPlayerAttack(2);
                }
                break;

            case "attack3":
                if (movement != null && playerPendingAttack == 0)
                {
                    // Reuse the authored heavy contact frames, with a distinct
                    // committed finish rather than a fabricated damage timer.
                    StartPlayerAttack(2);
                    finisherPending = true;
                    finisherStepped = false;
                    attackPlaybackSpeed = .9f;
                    animator.speed = presentationHeld ? 0f : attackPlaybackSpeed;
                    animator.ResetTrigger("attack2");
                    animator.Play("attack2", 0, 0f);
                }
                break;

            case "ability":
                if (movement != null && !string.IsNullOrEmpty(argument))
                {
                    var parts = argument.Split('|');
                    abilityToken = parts.Length > 1 ? parts[1] : null;
                    StartPlayerAbility(parts[0]);
                }
                break;

            // The fighter raises its own guard clip and holds the final pose.
            case "guard":
                bool up = argument.Length == 0 || value > 0.5f;
                if (movement != null) movement.Halt();
                if (hasGuardingParam) animator.SetBool("guarding", up);
                if (sprite != null) sprite.color = up ? guardTint : baseTint;
                // Only on the way up. A clink every time the thumb lifts
                // would double the sound of every exchange.
                if (up)
                {
                    ArenaPresentation.RaiseGuard(transform);
                    sfx.Play("guard_up", 0.7f);
                }
                break;

            // "hit" or "hit:2" -- Dart sends the 2 for a crit or a special,
            // because it is the side that knows. Unity only has to pick the
            // heavier sample.
            case "hit":
                bool committedSpecial = movement != null && !string.IsNullOrEmpty(activeAbility);
                if (movement != null && !committedSpecial) CancelPlayerAttack();
                ArenaPresentation.Impact(transform, value > 1.5f, false);
                sfx.Play(value > 1.5f ? "hit_heavy" : "hit_light");
                // Damage is resolved in Flutter. Preserve the committed sprite contact events.
                if (committedSpecial) break;
                if (hasGuardingParam) animator.SetBool("guarding", false);
                if (sprite != null) sprite.color = baseTint;
                if (movement != null) movement.Halt();
                if (ai != null) ai.Stagger(0.25f);
                // Shove the fighter back. A hit reaction that plays on the
                // spot reads as the sprite twitching; the same clip with the
                // body moving under it reads as being struck.
                // Flurry setup contacts hold the victim near the next strike.
                float push = value < 1f ? .25f : value >= 3f ? 1.8f : value > 1.5f ? 1.25f : .7f;
                if (movement != null) movement.Knockback(push);
                if (ai != null) ai.Knockback(push);
                animator.SetTrigger("hit");
                break;

            case "stagger":
                // Flutter owns the duration; keep the visible AI opening identical.
                if (ai != null) ai.Stagger(Mathf.Clamp(value, 0f, 1.5f));
                break;

            case "finisherfx":
                ArenaPresentation.ComboFinish(transform, movement != null ? movement.opponent : null);
                break;

            // A blow the guard absorbed. Sound only: the fighter plays no
            // reaction, because holding the block IS the reaction.
            case "block":
                if (hasGuardingParam && animator.GetBool("guarding"))
                    animator.Play("guard", 0, .18f);
                ArenaPresentation.Impact(transform, false, true);
                sfx.Play("block");
                break;

            case "parry":
                ArenaPresentation.GuardFeedback(transform, false);
                sfx.Play("block");
                break;

            case "soulreturn":
                ArenaPresentation.SoulReturn(transform);
                break;

            case "specialfx":
                ArenaPresentation.SpecialContact(transform, argument);
                StartSpecialHitStop();
                break;

            // The guard emptying. Its own sound rather than a louder hit --
            // this is the worst thing that can happen to the player and it
            // should not be mistakable for an ordinary blow.
            case "guardbreak":
                ArenaPresentation.GuardFeedback(transform, true);
                sfx.Play("guard_break");
                break;

            case "dead":
                StopVictory();
                if (movement != null) CancelPlayerAttack();
                ArenaPresentation.Impact(transform, true, false);
                // Two layers, because the killing blow gets no "hit" of its
                // own -- Dart returns early on a death so the reaction clip
                // does not fight the death clip. Without the impact under it
                // the most important blow of the match is the only silent one.
                sfx.Play("hit_heavy");
                sfx.Play("death");
                if (movement != null) movement.Halt();
                if (ai != null) ai.Kill();
                else animator.SetBool("dead", true);
                break;

            case "walk":
                if (movement != null) movement.SetDirection(argument.Length > 0 ? value : 1f);
                else animator.SetFloat("speed", 1f);
                break;

            case "stop":
                if (movement != null) movement.Halt();
                else animator.SetFloat("speed", 0f);
                break;

            // The jump arc lives in HeroMovement, which reports back when the
            // feet land -- Flutter's dodge rule hangs on that instant.
            case "jump":
                if (movement != null)
                {
                    movement.Jump();
                    sfx.Play("jump", 0.72f);
                }
                break;

            // Flutter owns the numbers, so the AI is told its own health
            // rather than tracking it. 0..1.
            // Hold everything still: while the intro card is up, and once the
            // fight is decided so the winner does not swing at a corpse.
            // "freeze:0" releases it.
            case "freeze":
                bool hold = argument.Length == 0 || value > 0.5f;
                if (hold)
                {
                    if (movement != null) CancelPlayerAttack();
                    if (movement != null) movement.Halt();
                    if (ai != null) ai.Freeze();
                }
                else if (ai != null)
                {
                    ai.Unfreeze();
                }
                break;

            // Hit-stop. Separate from "freeze" on purpose: freezing means
            // standing down -- it drops the guard, cancels a wind-up and ends
            // the recovery window -- which is right at the end of a fight and
            // wrong for the few frames after a blow lands. This one only stops
            // the clock, so everything resumes where it was.
            case "hold":
                bool held = argument.Length == 0 || value > 0.5f;
                presentationHeld = held;
                animator.speed = held || specialHitStopRoutine != null ? 0f : attackPlaybackSpeed;
                if (movement != null) movement.Pause(held);
                if (ai != null) ai.Pause(held);
                break;

            // "heavy:1" turns the wind-up already running into a heavy one.
            //
            // Flutter sends this a frame after "enemy:windup:1", because it
            // is the one that knows whether the swing rolled critical. See
            // EnemyAI.SetHeavy for why it stretches the wind-up instead of
            // starting a new one.
            case "heavy":
                if (ai != null) ai.SetHeavy(argument.Length == 0 || value > 0.5f);
                break;

            case "special":
                if (ai != null) ai.SetSpecial(argument.Length == 0 || value > 0.5f);
                break;

            case "tutorialattack":
                if (ai != null) ai.QueueTutorialAttack();
                break;

            case "tutorialrange":
                if (ai != null) ai.SetTutorialRange(argument.Length == 0 || value > 0.5f);
                break;

            // The user's generated face, as an absolute path on disk. Flutter
            // writes the PNG into the app container and sends only the path --
            // the platform channel carries strings, and base64 of a 768px PNG
            // would be over a megabyte of string per fight.
            case "face":
                if (face == null) break;
                // An empty path means "take the old face off" -- used when a
                // new fight starts and the next face has not arrived yet.
                if (argument.Length == 0) face.Clear();
                else face.LoadFace(argument);
                break;

            // Which character this fighter is drawn as. Sent at the start of
            // every match, because the player picks their fighter in Flutter
            // and the Unity scene is reused between matches.
            case "fighter":
                if (switcher != null) switcher.Use(argument);
                break;

            // Flutter asking whether anyone is home.
            //
            // Start fires exactly once, and the Unity player outlives the
            // Flutter page -- so on every fight after the first there is no
            // Start to announce anything and Flutter would wait forever. It
            // pings instead, and this answers.
            case "hello":
                if (movement != null) SendToFlutter.Send("combat:protocol:2");
                if (movement != null) { SendToFlutter.Send("combat:protocol:2"); SendToFlutter.Send("hero:ready"); }
                break;

            case "hp":
                if (ai != null) ai.SetHpFraction(value);
                break;

            // How far this fighter's weapon reaches, and how far its
            // opponent's does. Both come from the roster in Dart, so the two
            // halves cannot drift: a scythe genuinely outranges a dagger
            // instead of every fighter swinging at the same 2.6 units.
            //
            // Only the enemy carries these -- it is the object that measures
            // the gap and reports it, so it needs both numbers. The hero's
            // attack button is gated by that report.
            case "reach":
                if (ai != null && value > 0f) ai.attackRange = value;
                break;

            case "foereach":
                if (ai != null && value > 0f) ai.opponentRange = value;
                break;

            // Where on the 1..10 ladder this opponent sits, as 0..1. Sent
            // once per match alongside the reach values.
            case "aggr":
                if (ai != null) ai.SetAggression(value);
                break;

            // Chapter presentation is owned by Unity. Flutter sends the
            // stable enum name once per match; unknown names safely use the
            // Moon Temple palette.
            case "arena":
                ArenaPresentation.SetTheme(argument);
                ArenaAmbience.SetTheme(argument);
                break;

            case "music":
                if (argument == "stop") ArenaAmbience.StopMusic();
                break;

            case "entrance":
                if (movement != null) movement.BeginEntrance(argument);
                if (ai != null) ai.BeginEntrance(argument);
                break;

            case "cinematic":
                ArenaPresentation.Cinematic(argument);
                break;

            // Prefer an authored celebration when a future controller ships
            // one. Existing packs fall back to their strongest pose so every
            // fighter still acknowledges the win without controller errors.
            case "victory":
                if (movement != null) movement.Halt();
                if (ai != null) ai.Freeze();
                StopVictory();
                string winnerStyle = switcher != null ? switcher.CurrentKey : null;
                if (!string.IsNullOrEmpty(winnerStyle))
                    victoryRoutine = StartCoroutine(PlayVictory(winnerStyle));
                else
                    animator.SetTrigger(hasVictoryParam ? "victory" : "attack2");
                break;

            // Bosses use the same controllers as their playable versions,
            // but not the same decision rhythm. "none" restores the normal
            // ladder profile for standard and elite encounters.
            case "boss":
                if (ai != null) ai.SetBossMode(argument);
                ArenaAmbience.SetBoss(argument);
                break;

            // Rematch: put the fighter back where it started, alive.
            case "reset":
                presentationHeld = false;
                attackPlaybackSpeed = 1f;
                finisherPending = false;
                StopVictory();
                if (hasGuardingParam) animator.SetBool("guarding", false);
                if (sprite != null) sprite.color = baseTint;
                CancelPlayerAttack();
                animator.SetBool("dead", false);
                animator.SetFloat("speed", 0f);
                if (movement != null) movement.ResetState();
                if (ai != null) ai.ResetState();
                break;
        }
    }

    void StopVictory()
    {
        StopSpecialHitStop();
        if (victoryRoutine != null)
        {
            StopCoroutine(victoryRoutine);
            victoryRoutine = null;
        }
        if (animator != null) animator.speed = presentationHeld ? 0f : 1f;
        if (hasGuardingParam) animator.SetBool("guarding", false);
        if (sprite != null) sprite.color = baseTint;
    }

    void StartSpecialHitStop()
    {
        StopSpecialHitStop();
        if (animator != null)
            specialHitStopRoutine = StartCoroutine(SpecialHitStop());
    }

    void StopSpecialHitStop()
    {
        if (specialHitStopRoutine != null)
        {
            StopCoroutine(specialHitStopRoutine);
            specialHitStopRoutine = null;
        }
        attackPlaybackSpeed = 1f;
        if (animator != null) animator.speed = presentationHeld ? 0f : 1f;
    }

    IEnumerator SpecialHitStop()
    {
        animator.speed = 0f;
        yield return new WaitForSecondsRealtime(.075f);
        attackPlaybackSpeed = 1f;
        animator.speed = presentationHeld ? 0f : 1f;
        specialHitStopRoutine = null;
    }

    // Reuse the fighter's authored attack frames as a victory performance.
    // No combat impact is sent to Flutter: the killing hit has already been
    // resolved before this routine starts.
    IEnumerator PlayVictory(string style)
    {
        var rival = movement != null ? movement.opponent : ai != null ? ai.target : null;
        ArenaPresentation.Victory(transform, rival, style, 0);

        if (style == "bringer_of_death")
        {
            if (sprite != null) sprite.color = new Color(.92f, .73f, 1f, 1f);
            yield return new WaitForSecondsRealtime(.16f);
            animator.Play("attack2", 0, 0f);
            sfx.Play("swing_heavy", .7f);
            yield return new WaitForSecondsRealtime(.35f);
            ArenaPresentation.Victory(transform, rival, style, 1);
            yield return new WaitForSecondsRealtime(.43f);
            animator.Play("idle", 0, 0f);
            if (sprite != null) sprite.color = baseTint;
        }
        else if (style == "samurai")
        {
            yield return new WaitForSecondsRealtime(.13f);
            animator.Play("attack2", 0, 0f);
            sfx.Play("swing_heavy", .75f);

            // A fast pass behind the defeated opponent makes the katana's
            // attack frames read as an iai draw, with a pause before the cut.
            if (rival != null)
            {
                var from = transform.position;
                var direction = Mathf.Sign(rival.position.x - from.x);
                var to = from;
                to.x = Mathf.Clamp(rival.position.x + direction * .9f, -7f, 7f);
                float elapsed = 0f;
                while (elapsed < .12f)
                {
                    elapsed += Time.unscaledDeltaTime;
                    transform.position = Vector3.Lerp(from, to, Mathf.Clamp01(elapsed / .12f));
                    yield return null;
                }
                transform.position = to;
                if (switcher != null) switcher.RefreshFacing();
            }

            ArenaPresentation.Victory(transform, rival, style, 1);
            yield return new WaitForSecondsRealtime(.43f);
            animator.Play("idle", 0, 0f);
            ArenaPresentation.Victory(transform, rival, style, 2);
        }
        else
        {
            bool shieldPose = style == "knight" || style == "warrior";
            bool flurry = style == "martial_hero";

            if (shieldPose)
            {
                if (hasGuardingParam) animator.SetBool("guarding", true);
                if (sprite != null) sprite.color = guardTint;
            }

            yield return new WaitForSecondsRealtime(.12f);
            if (hasGuardingParam) animator.SetBool("guarding", false);
            animator.Play("attack2", 0, 0f);
            sfx.Play("swing_heavy", .72f);

            // The two evasive fighters finish with the same short displacement
            // that makes their special readable. Everyone else stays planted,
            // so a victory never pushes the winner off the arena.
            if (movement != null)
            {
                if (style == "fantasy_warrior") movement.AbilityMove(.55f, true);
                else if (style == "adventurer") movement.AbilityMove(.85f);
            }

            yield return new WaitForSecondsRealtime(.30f);
            ArenaPresentation.Victory(transform, rival, style, 1);

            if (flurry)
            {
                animator.Play("attack", 0, 0f);
                sfx.Play("swing_light", .62f);
                yield return new WaitForSecondsRealtime(.24f);
            }
            else
            {
                yield return new WaitForSecondsRealtime(.28f);
            }

            animator.Play("idle", 0, 0f);
            if (sprite != null) sprite.color = baseTint;
            ArenaPresentation.Victory(transform, rival, style, 2);
        }
        victoryRoutine = null;
    }

    public void AnimationSpecialImpact(int beat)
    {
        if (!authoredSpecial || movement == null || playerPendingAttack == 0 ||
            string.IsNullOrEmpty(activeAbility) || beat != abilityBeat + 1 ||
            beat > abilityProfile.clips.Length) return;
        abilityBeat = beat;
        var before = transform.position;
        if (beat == 1 && (activeAbility == "fantasy_warrior" || activeAbility == "samurai"))
            movement.AbilityMove(0f, true);
        if (activeAbility == "martial_hero" && beat > 1) movement.AbilityMove(.16f);
        ArenaPresentation.AbilityDash(transform, before, activeAbility);
        ArenaPresentation.Ability(transform, movement.opponent, activeAbility, true);
        if (sprite != null) sprite.color = baseTint;
        sfx.Play(beat == abilityProfile.clips.Length ? "swing_heavy" : "swing_light");
        if (!string.IsNullOrEmpty(abilityToken))
            SendToFlutter.Send("hero:special:" + abilityToken + ":" + beat);
        else if (beat == abilityProfile.clips.Length)
            SendToFlutter.Send("hero:impact");
        if (beat == abilityProfile.clips.Length)
        {
            playerPendingAttack = 0;
            activeAbility = null;
            abilityToken = null;
            playerImpactFallback = 0;
        }
    }

    /// Animation-event bridge used by every attack. Enemy events commit the
    /// AI swing; player events tell Flutter to resolve its queued swing now.
    public void AnimationAttackImpact(int attackNumber)
    {
        if (ai != null) ai.CommitAnimationImpact(attackNumber);
        else if (!string.IsNullOrEmpty(activeAbility))
        {
            if (!authoredSpecial && abilityReleased && attackNumber == 2) CommitPlayerAbilityImpact();
        }
        else CommitPlayerImpact(attackNumber);
    }
}
