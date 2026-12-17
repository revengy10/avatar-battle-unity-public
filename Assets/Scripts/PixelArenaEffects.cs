using UnityEngine;

/// Cosmetic only: no damage, collisions, fighter transforms or animation state.
public sealed class PixelArenaEffects : MonoBehaviour
{
    const int PoolSize = 24;
    readonly PixelEffectPlayer[] pool = new PixelEffectPlayer[PoolSize];
    PixelEffectCatalog catalog, imported;
    Transform hero, enemy;
    float floor, lastHeroX, dustCooldown;
    int next;
    PixelEffectPlayer heroGuard, enemyGuard;

    public static PixelArenaEffects Create(Transform parent, Transform player,
        Transform rival, float ground, string chapter)
    {
        var catalog = Resources.Load<PixelEffectCatalog>("Presentation/PixelFX/Catalog");
        if (catalog == null) return null; // Existing presentation is the fallback.
        var root = new GameObject("Pixel combat and arena assets");
        root.transform.SetParent(parent, false);
        var layer = root.AddComponent<PixelArenaEffects>();
        layer.catalog = catalog;
        layer.imported = Resources.Load<PixelEffectCatalog>("Presentation/BattleEffects");
        layer.hero = player;
        layer.enemy = rival;
        layer.floor = ground;
        layer.lastHeroX = player.position.x;
        for (int i = 0; i < PoolSize; i++) layer.pool[i] = layer.NewPlayer("Pooled pixel effect");
        layer.heroGuard = layer.NewPlayer("Player guard");
        layer.enemyGuard = layer.NewPlayer("Enemy guard");
        return layer;
    }

    PixelEffectPlayer NewPlayer(string label)
    {
        if (catalog.playerPrefab != null)
        {
            var instance = Instantiate(catalog.playerPrefab, transform);
            instance.name = label;
            return instance.GetComponent<PixelEffectPlayer>();
        }
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.enabled = false;
        var player = go.AddComponent<PixelEffectPlayer>();
        player.playOnEnable = false;
        return player;
    }

    bool Emit(string key, Vector3 origin, float direction = 1f, float scale = 1f,
        Vector3? destination = null)
    {
        var clip = imported?.Find(key) ?? catalog.Find(key);
        if (clip == null) return false;
        // Prefer an idle slot; only recycle oldest when the bounded pool is full.
        for (int i = 0; i < PoolSize; i++)
        {
            int index = (next + i) % PoolSize;
            if (pool[index].Playing) continue;
            next = index;
            break;
        }
        pool[next].Play(clip, origin, direction, scale, 16, null, destination);
        next = (next + 1) % PoolSize;
        return true;
    }

    public bool Ability(Transform fighter, Transform target, string key, bool impact)
    {
        if (fighter == null || !impact) return false;
        // Reaping becomes visible on confirmed contact through SoulReturn.
        if (key == "bringer_of_death") return true;
        string clipKey = "special_" + key;

        float direction = target != null && target.position.x < fighter.position.x ? -1f : 1f;
        if (imported?.Find(clipKey) != null)
        {
            var origin = fighter.position;
            if (key == "knight")
                origin += new Vector3(direction * .94f, .80f, 0);
            else if (key == "warrior")
                origin.x += direction * .76f;
            if (key == "evil_wizard")
            {
                var release = origin + new Vector3(direction * .72f, .9f, 0);
                // The ranged trace in ArenaPresentation shows the complete
                // path; the fireball travels through the last part of it.
                var end = target != null ? target.position + Vector3.up * .85f :
                    release + Vector3.right * (direction * 2.4f);
                var start = release;
                return Emit(clipKey, start, direction, 1, end);
            }
            return Emit(clipKey, origin, direction);
        }
        if (catalog.Find(clipKey) == null) return false;

        // Attach the authored weapon trail to the fighter. A whiff never
        // paints a hit on the rival; contact feedback waits for Flutter.
        // Follow the weapon through the release instead of stamping a stationary
        // flash. Short, tight trails keep a multi-hit fighter legible.
        Vector2 stroke;
        float scale;
        switch (key)
        {
            case "bringer_of_death": stroke = new Vector2(.88f, -.72f); scale = 1.85f; break;
            case "medieval_king": stroke = new Vector2(.45f, -.90f); scale = 1.72f; break;
            case "samurai": stroke = new Vector2(1.04f, .28f); scale = 1.56f; break;
            case "fantasy_warrior": stroke = new Vector2(.76f, .54f); scale = 1.50f; break;
            case "martial_hero": stroke = new Vector2(.48f, .15f); scale = 1.20f; break;
            case "warrior": stroke = new Vector2(.64f, .06f); scale = 1.52f; break;
            case "adventurer": stroke = new Vector2(.78f, -.20f); scale = 1.32f; break;
            case "knight": stroke = new Vector2(.68f, -.44f); scale = 1.64f; break;
            case "huntress": stroke = new Vector2(1.12f, .08f); scale = 1.24f; break;
            default: stroke = new Vector2(.80f, .32f); scale = 1.52f; break;
        }
        var travel = new Vector3(direction * stroke.x, stroke.y, 0);
        var center = fighter.position + new Vector3(direction * .91f, .94f, 0);
        Emit(clipKey, center - travel * .5f, direction, scale, center + travel * .5f);
        Emit("dust", new Vector3(fighter.position.x, floor + .08f, 0), direction, .55f);
        return true;
    }

    // Root is the fighter's ground anchor. Keep the cue on the opponent-facing
    // side and separate a raised guard from a confirmed impact.
    public void RaiseGuard(Transform fighter) => UpdateGuard(fighter, fighter == hero ? heroGuard : enemyGuard);

    void UpdateGuard(Transform fighter, PixelEffectPlayer effect)
    {
        if (fighter == null || effect == null) return;
        var animator = fighter.GetComponent<Animator>();
        bool guarding = animator != null && animator.GetBool("guarding");
        var clip = imported?.Find("guard_full");
        if (!guarding || clip == null)
        {
            effect.Stop();
            return;
        }
        if (!effect.Playing)
            effect.Play(clip, fighter.position, 1, 1.15f, 16,
                new Color(.64f, .81f, .94f, .36f));
        var rival = fighter == hero ? enemy : hero;
        float direction = rival != null && rival.position.x < fighter.position.x ? -1 : 1;
        effect.transform.localScale = new Vector3(.23f, 1.12f, 1);
        effect.transform.position = fighter.position + Vector3.right * direction * .75f;
    }

    public bool Impact(Transform victim, bool heavy, bool blocked)
    {
        if (victim == null) return false;
        var attacker = victim == hero ? enemy : hero;
        float direction = attacker != null && attacker.position.x < victim.position.x ? -1f : 1f;
        if (blocked)
        {
            string style = victim.GetComponent<FighterSwitcher>()?.CurrentKey;
            if ((style == "knight" || style == "warrior") && TryShield(victim, direction))
                return true;
        }
        return Emit(blocked ? "block" : heavy ? "hit_heavy" : "hit_light",
            victim.position + new Vector3(direction * .3f, .8f, 0), direction, heavy ? 1.12f : .97f);
    }

    bool TryShield(Transform fighter, float direction) =>
        Emit("block_shield", fighter.position + new Vector3(direction * .36f, .68f, 0), direction);

    public bool Parry(Transform fighter)
    {
        if (fighter == null) return false;
        var other = fighter == hero ? enemy : hero;
        float direction = other != null && other.position.x < fighter.position.x ? -1f : 1f;
        return Emit("parry", fighter.position + new Vector3(direction * .48f, .94f, 0), direction, .85f);
    }

    public bool SoulReturn(Transform victim)
    {
        var receiver = victim == hero ? enemy : hero;
        if (victim == null || receiver == null) return false;
        float direction = victim.position.x < receiver.position.x ? -1 : 1;
        bool emitted = Emit("soul_return", receiver.position, direction);
        // Upstream travel spans 104 source pixels. Match the actual separation.
        if (emitted)
        {
            var effect = pool[(next + PoolSize - 1) % PoolSize];
            float span = Mathf.Abs(victim.position.x - receiver.position.x);
            effect.transform.localScale = new Vector3(Mathf.Max(.25f, span / 3.25f), 1, 1);
        }
        return emitted;
    }

    public bool HasImportedAbility(string style) => imported?.Find("special_" + style) != null;

    public void SetTheme(string value)
    {
        // The painted arena already carries its own atmosphere. Repeating
        // procedural leaves, fog and banners floated over it like stickers.
    }

    void Update()
    {
        if (catalog == null) return;
        UpdateGuard(hero, heroGuard);
        UpdateGuard(enemy, enemyGuard);
        float dt = Time.deltaTime;
        dustCooldown -= dt;
        if (hero != null)
        {
            float displacement = hero.position.x - lastHeroX;
            if (dt > 0f && Mathf.Abs(displacement) > .015f && Mathf.Abs(hero.position.y - floor) < .18f && dustCooldown <= 0f)
            {
                Emit("dust", new Vector3(hero.position.x, floor + .08f, 0), displacement > 0 ? -1 : 1, .45f);
                dustCooldown = .32f;
            }
            lastHeroX = hero.position.x;
        }
    }
}
