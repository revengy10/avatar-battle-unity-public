using System.Collections.Generic;
using UnityEngine;

/// Cosmetic arena layer. It never writes fighter transforms, animators, health,
/// collisions or timeScale. All transient effects use a bounded reusable pool.
public sealed class ArenaPresentation : MonoBehaviour
{
    static ArenaPresentation instance;
    readonly List<SpriteRenderer> hidden = new List<SpriteRenderer>();
    readonly List<Sprite> ownedSprites = new List<Sprite>();
    readonly List<SpriteRenderer> flames = new List<SpriteRenderer>();
    readonly List<Vector3> flameScales = new List<Vector3>();
    readonly Spark[] sparks = new Spark[64];
    readonly Echo[] echoes = new Echo[12];
    Transform hero, enemy;
    HeroMovement heroMovement;
    SpriteRenderer heroShadow, enemyShadow;
    SpriteRenderer themeWash;
    SpriteRenderer backdropRenderer;
    readonly Dictionary<string, Sprite> chapterBackdrops = new Dictionary<string, Sprite>();
    Camera arenaCamera;
    Sprite tile;
    Sprite circle;
    Texture2D circleTexture;
    float floor;
    float shake;
    float elapsed;
    Vector3 cameraOrigin;
    Vector3 backdropOrigin;
    float cameraSize;
    const float CombatZoom = 1.52f;
    float panVelocity;
    float hitShakeTime;
    float hitShakeStrength;
    SpriteRenderer forestArch;
    float backdropBaseScale;
    Vector3 framingPosition;
    float cinematicTimer;
    float cinematicScale = 1f;
    int nextSpark;
    int nextEcho;
    Transform specialFighter;
    float specialTrailTimer, specialEchoCooldown, specialDirection;
    string theme = "moonTemple";
    PixelArenaEffects pixelEffects;
    ArenaBackdropMotion backdropMotion;

    sealed class Spark
    {
        public SpriteRenderer renderer;
        public Vector3 velocity;
        public float life, duration;
        public Color color;
        public bool ignoreGravity;
    }

    sealed class Echo
    {
        public SpriteRenderer renderer;
        public float life, duration;
        public Vector3 velocity;
        public Color tint;
    }


    public static void Ensure()
    {
        if (instance != null) return;
        instance = FindFirstObjectByType<ArenaPresentation>();
        if (instance != null) return;
        var root = new GameObject("Arena Presentation");
        instance = root.AddComponent<ArenaPresentation>();
    }

    public static void SetTheme(string value)
    {
        Ensure();
        instance.theme = string.IsNullOrEmpty(value) ? "moonTemple" : value;
        instance.ApplyTheme();
    }

    public static void Cinematic(string beat)
    {
        var scene = instance;
        if (scene == null || scene.arenaCamera == null) return;
        switch (beat)
        {
            case "finish":
                scene.cinematicScale = Mathf.Min(scene.cinematicScale, .78f);
                scene.cinematicTimer = Mathf.Max(scene.cinematicTimer, 1.05f);
                scene.shake = Mathf.Max(scene.shake, .20f);
                break;
            case "critical":
                scene.cinematicScale = .90f;
                scene.cinematicTimer = .28f;
                scene.shake = Mathf.Max(scene.shake, .16f);
                break;
            case "boss":
                scene.cinematicScale = .88f;
                scene.cinematicTimer = .62f;
                break;
        }
    }

    void Start()
    {
        arenaCamera = Camera.main;
        var player = GameObject.Find("hero");
        var rival = GameObject.Find("enemy");
        if (arenaCamera == null || player == null || rival == null) return;
        hero = player.transform;
        enemy = rival.transform;
        heroMovement = hero.GetComponent<HeroMovement>();
        floor = hero.position.y;
        cameraOrigin = arenaCamera.transform.localPosition;
        framingPosition = cameraOrigin;
        cameraSize = arenaCamera.orthographicSize;
        arenaCamera.orthographicSize = cameraSize / CombatZoom;
        framingPosition.y = floor + arenaCamera.orthographicSize * .70f;
        arenaCamera.transform.localPosition = framingPosition;
        tile = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f), 1);
        ownedSprites.Add(tile);
        // A shared soft disc gives contact shadows and glow without allocating
        // particles or relying on custom sprite geometry at runtime.
        circleTexture = new Texture2D(32, 32, TextureFormat.RGBA32, false);
        circleTexture.filterMode = FilterMode.Bilinear;
        circleTexture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color[32 * 32];
        for (int y = 0; y < 32; y++)
            for (int x = 0; x < 32; x++)
            {
                float radius = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f;
                pixels[y * 32 + x] = new Color(1, 1, 1, Mathf.Clamp01((1 - radius) * 5));
            }
        circleTexture.SetPixels(pixels);
        circleTexture.Apply(false, true);
        circle = Sprite.Create(circleTexture, new Rect(0, 0, 32, 32), new Vector2(.5f, .5f), 32, 0, SpriteMeshType.FullRect);
        ownedSprites.Add(circle);

        foreach (var name in new[] { "backwall", "ground", "groundline" })
        {
            var original = GameObject.Find(name);
            var renderer = original != null ? original.GetComponent<SpriteRenderer>() : null;
            if (renderer != null && renderer.enabled) { hidden.Add(renderer); renderer.enabled = false; }
        }

        LoadChapterBackdrop("moonTemple", "temple-night");
        LoadChapterBackdrop("cursedForest", "cursed-forest");
        LoadChapterBackdrop("emberValley", "ember-valley");
        if (chapterBackdrops.TryGetValue("moonTemple", out var sprite))
        {
            // The painted walking plane is 68% down the image. Anchor that
            // exact plane to the fighters' existing floor, not the frame edge.
            var stage = Rect("Moonlit temple", 0, floor, 1, 1, Color.white, -8);
            stage.sprite = sprite;
            backdropRenderer = stage;
            float viewHeight = arenaCamera.orthographicSize * 2;
            float height = Mathf.Max(viewHeight * 1.4f, viewHeight * arenaCamera.aspect / sprite.bounds.size.x * sprite.bounds.size.y);
            stage.transform.localScale = Vector3.one * (height / sprite.bounds.size.y);
            backdropBaseScale = stage.transform.localScale.x;
            backdropOrigin = stage.transform.localPosition;
        }
        else
        {
        // World-space stage extends beyond both movement limits and all phone
        // aspect ratios. Horizontal bands make atmospheric depth without lights.
        Rect("Night", 0, 4, 60, 24, Hex(0x101B24), -30);
        Rect("Distant mist", 0, floor + 2.0f, 60, 3.6f, Hex(0x1E303A), -29);
        Rect("Horizon", 0, floor + .45f, 60, 1.5f, Hex(0x29383C), -28);
        Disc("Moon halo", new Vector3(5.7f, floor + 5.3f, 0), new Vector2(2.3f, 2.3f), new Color(.57f, .67f, .67f, .08f), -27);
        Disc("Moon", new Vector3(5.7f, floor + 5.3f, 0), new Vector2(1.25f, 1.25f), Hex(0x8F9F98), -26);

        for (int i = -5; i <= 5; i++)
        {
            float x = i * 3.7f;
            float height = 2.2f + (i % 2 == 0 ? .9f : 0);
            Rect("Distant tower", x, floor + height / 2, 1.2f, height, Hex(0x17252D), -23);
            Rect("Tower cornice", x, floor + height, 1.7f, .13f, Hex(0x121E26), -22);
            Rect("Tower crown", x, floor + height + .14f, 1.4f, .16f, Hex(0x17252D), -22);
            Rect("Window", x, floor + height * .7f, .11f, .38f, Hex(0x6B6250), -21);
        }
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 7.6f;
            Rect("Pillar", x, floor + 2.4f, .6f, 4.8f, Hex(0x0D151B), -16);
            Rect("Pillar edge", x - side * .23f, floor + 2.4f, .05f, 4.8f, Hex(0x47504D), -15);
            Rect("Capital", x, floor + 4.8f, 1.15f, .24f, Hex(0x343E40), -15);
            Rect("Plinth", x, floor + .12f, 1.15f, .24f, Hex(0x343E40), -15);
            var banner = Rect("Hanging banner", x + side * .8f, floor + 3.6f, .65f, 2.2f, Hex(0x4A2D2E), -17);
            banner.transform.rotation = Quaternion.Euler(0, 0, side * -3);
            Rect("Banner seam", x + side * .8f, floor + 3.6f, .035f, 1.8f, Hex(0x93794D), -16);
            float torchX = side * 5.5f;
            Rect("Brazier stand", torchX, floor + .58f, .13f, 1.16f, Hex(0x0D1318), -12);
            Rect("Brazier rim", torchX, floor + 1.12f, .6f, .12f, Hex(0x9B7C48), -11);
            Disc("Fire aura", new Vector3(torchX, floor + 1.4f, 0), new Vector2(1.7f, 1.7f), new Color(.9f, .46f, .15f, .09f), -12);
            var flame = Disc("Flame", new Vector3(torchX, floor + 1.42f, 0), new Vector2(.24f, .53f), Hex(0xDB9E52), -10);
            flames.Add(flame); flameScales.Add(flame.transform.localScale);
        }

        Rect("Platform", 0, floor - 2.5f, 60, 5, Hex(0x182126), -8);
        Rect("Platform bevel", 0, floor - .10f, 60, .20f, Hex(0x414C4B), -7);
        Rect("Platform rim", 0, floor + .005f, 60, .025f, Hex(0x9A906E), -6);
        for (int i = -16; i <= 16; i++)
        {
            var seam = Rect("Stone joint", i * 1.4f, floor - .70f, .018f, 1.2f, Hex(0x0C151A), -6);
            seam.transform.rotation = Quaternion.Euler(0, 0, i * -1.4f);
        }
        Rect("Stone seam", 0, floor - .7f, 60, .018f, Hex(0x0C151A), -6);
        }
        heroShadow = Disc("Hero contact shadow", hero.position, new Vector2(1.15f, .11f), new Color(0, 0, 0, .55f), -1);
        enemyShadow = Disc("Enemy contact shadow", enemy.position, new Vector2(1.15f, .11f), new Color(0, 0, 0, .55f), -1);
        for (int i = 0; i < sparks.Length; i++)
        {
            var renderer = Rect("Impact spark", 0, 0, .04f, .04f, Color.white, 15);
            renderer.enabled = false;
            sparks[i] = new Spark { renderer = renderer };
        }
        for (int i = 0; i < echoes.Length; i++)
        {
            var renderer = Rect("Fighter motion echo", 0, 0, 1, 1, Color.clear, 9);
            renderer.enabled = false;
            echoes[i] = new Echo { renderer = renderer };
        }
        // One restrained colour wash and one soft source are enough to make
        // the same authored arena read as three places without covering the
        // fighters or allocating a second scene.
        themeWash = Rect("Chapter colour grade", 0, floor + 4, 60, 18, Color.clear, -3);
        if (backdropRenderer != null)
            backdropMotion = ArenaBackdropMotion.Create(backdropRenderer.transform);
        pixelEffects = PixelArenaEffects.Create(transform, hero, enemy, floor, theme);
        var arch = Resources.Load<Texture2D>("Presentation/forest-arch");
        if (arch != null) {
            var art = Sprite.Create(arch, new UnityEngine.Rect(0, 0, arch.width, arch.height),
                new Vector2(.5f, 0), arch.width / 4.4f);
            ownedSprites.Add(art);
            forestArch = Rect("Forest shrine", -3.6f, floor + .4f, 1, 1, new Color(.63f,.72f,.68f,1), -8);
            forestArch.sprite = art;
        }
        ApplyTheme();
    }

    void LoadChapterBackdrop(string key, string filename)
    {
        var texture = Resources.Load<Texture2D>("Presentation/" + filename);
        if (texture == null) return;
        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(.5f, .32f), 100);
        chapterBackdrops[key] = sprite;
        ownedSprites.Add(sprite);
    }

    void ApplyTheme()
    {
        if (forestArch != null) forestArch.enabled = theme == "cursedForest";
        if (pixelEffects != null) pixelEffects.SetTheme(theme);
        if (backdropMotion != null) backdropMotion.SetTheme(theme);
        if (themeWash == null) return;
        if (backdropRenderer != null &&
            chapterBackdrops.TryGetValue(theme, out var chapterSprite))
            backdropRenderer.sprite = chapterSprite;

        Color wash;
        switch (theme)
        {
            case "cursedForest":
                wash = new Color(.02f, .16f, .10f, .035f);
                break;
            case "emberValley":
                wash = new Color(.28f, .055f, .015f, .035f);
                break;
            default:
                theme = "moonTemple";
                wash = new Color(.025f, .08f, .22f, .025f);
                break;
        }
        themeWash.color = wash;

    }

    static Color Hex(uint rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);

    SpriteRenderer Rect(string label, float x, float y, float width, float height, Color color, int order)
    {
        var go = new GameObject(label);
        go.transform.SetParent(transform, false);
        go.transform.position = new Vector3(x, y, 0);
        go.transform.localScale = new Vector3(width, height, 1);
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = tile;
        renderer.color = color;
        renderer.sortingOrder = order;
        return renderer;
    }

    SpriteRenderer Disc(string label, Vector3 position, Vector2 scale, Color color, int order)
    {
        var renderer = Rect(label, position.x, position.y, scale.x, scale.y, color, order);
        renderer.sprite = circle;
        return renderer;
    }

    public static void Impact(Transform victim, bool heavy, bool blocked)
    {
        var scene = instance;
        if (scene == null || scene.tile == null || victim == null) return;
        var other = victim == scene.hero ? scene.enemy : scene.hero;
        float direction = other != null && other.position.x < victim.position.x ? -1 : 1;
        var point = victim.position + new Vector3(direction * .32f, .8f, 0);
        bool usedSprite = scene.pixelEffects != null && scene.pixelEffects.Impact(victim, heavy, blocked);
        int count = usedSprite ? 0 : blocked ? 9 : heavy ? 24 : 12;
        for (int i = 0; i < count; i++)
        {
            var s = scene.sparks[scene.nextSpark++ % scene.sparks.Length];
            float angle = i * 2.39996f + scene.elapsed;
            float speed = (heavy ? 3.3f : 2.1f) * (.5f + (i % 4) * .18f);
            s.velocity = new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed + .5f, 0);
            s.duration = blocked ? .22f : .32f + (i % 3) * .06f;
            s.life = s.duration;
            s.ignoreGravity = false;
            s.renderer.sprite = scene.tile;
            s.color = blocked
                ? Hex(0x9ADDE7)
                : scene.theme == "emberValley"
                    ? Hex(0xFF7B35)
                    : scene.theme == "cursedForest"
                        ? Hex(0x79E39A)
                        : Hex(0xA9D7FF);
            s.renderer.transform.position = point;
            s.renderer.transform.localScale = new Vector3(heavy ? .13f : .09f, .025f, 1);
            s.renderer.transform.rotation = Quaternion.Euler(0, 0, angle * Mathf.Rad2Deg);
            s.renderer.color = s.color;
            s.renderer.enabled = true;
        }
        if (!blocked)
        {
            scene.hitShakeTime = .14f;
            scene.hitShakeStrength = heavy ? .055f : .035f;
        }
    }

    /// Weapon motion and contact feedback use bounded sprite pools. The
    /// special keeps the fighter's authored attack frames in the foreground.
    public static void Ability(Transform fighter, Transform target, string key, bool impact)
    {
        var scene = instance;
        if (scene == null || scene.tile == null || fighter == null) return;

        float direction = target != null && target.position.x < fighter.position.x ? -1f : 1f;
        Color accent;
        switch (key)
        {
            case "knight": accent = Hex(0xB9D8E6); break;
            case "martial_hero": accent = Hex(0xF7D283); break;
            case "fantasy_warrior": accent = Hex(0xC4E6E8); break;
            case "medieval_king": accent = Hex(0xF3B16C); break;
            case "evil_wizard": accent = Hex(0xA981D3); break;
            case "warrior": accent = Hex(0x96D2C5); break;
            case "adventurer": accent = Hex(0xBCD995); break;
            case "bringer_of_death": accent = Hex(0xC2A4DA); break;
            case "huntress": accent = Hex(0xB5D7A0); break;
            case "samurai": accent = Hex(0xF1A4AA); break;
            default: accent = Hex(0xF3E5C9); break;
        }

        // The fighter's own attack frames stay visible. A brief silhouette
        // behind them sells the displacement without adding a magic icon.
        bool usesAfterimage = key == "samurai" || key == "fantasy_warrior" || key == "adventurer";
        if (usesAfterimage && impact) scene.CaptureEcho(fighter, direction, .24f);
        if (!impact && usesAfterimage)
        {
            scene.specialFighter = fighter;
            scene.specialDirection = direction;
            scene.specialTrailTimer = .38f;
            scene.specialEchoCooldown = .055f;
        }
        else if (scene.specialFighter == fighter)
        {
            scene.specialTrailTimer = .12f;
        }
        // A missed attack still cuts the air in front of the weapon. The
        // victim-only contact effect is sent later, after Flutter confirms a hit.
        Vector3 center = fighter.position + new Vector3(direction * .72f, .83f, 0);
        if (!impact) return;

        bool heavy = key == "knight" || key == "warrior" || key == "medieval_king";
        bool fast = key == "samurai" || key == "martial_hero" || key == "fantasy_warrior";
        bool authoredMotion = scene.pixelEffects != null &&
            scene.pixelEffects.Ability(fighter, target, key, true);
        if (!authoredMotion && target != null && (key == "huntress" || key == "evil_wizard"))
            scene.EmitRangedTrail(fighter.position + new Vector3(direction * .55f, .9f, 0),
                target.position + Vector3.up * .82f, accent);
        if (!authoredMotion)
        {
            if (key == "huntress")
            {
                scene.EmitThrust(center, direction, accent);
            }
            else if (key == "martial_hero")
            {
                scene.EmitCut(center + Vector3.up * .24f, direction, accent, .83f, .55f, .24f);
                scene.EmitCut(center + Vector3.down * .25f, direction, accent, .83f, -.55f, .24f);
            }
            else if (key == "samurai")
            {
                scene.EmitCut(center, direction, accent, 1.52f, .7f, .32f);
                scene.EmitCut(center + new Vector3(direction * .14f, 0, 0),
                    direction, Color.white, 1.20f, .7f, .19f);
            }
            else
            {
                float radius = key == "bringer_of_death" ? 1.80f : heavy ? 1.48f : 1.22f;
                float tilt = key == "evil_wizard" ? -.35f : key == "bringer_of_death" ? .62f : .20f;
                scene.EmitCut(center, direction, accent, radius, tilt, heavy ? .36f : .28f);
            }
        }
        scene.EmitDebris(center, direction, accent, heavy ? 7 : fast ? 4 : 3);
        // Air swings have no camera impulse. Confirmed contacts own feedback.
    }

    void EmitCut(Vector3 center, float direction, Color accent, float radius,
        float tilt, float duration)
    {
        const int segments = 19;
        for (int i = 0; i < segments; i++)
        {
            float t = i / (segments - 1f);
            float angle = Mathf.Lerp(-1.22f, 1.22f, t) + tilt;
            float x = Mathf.Cos(angle) * radius * direction;
            float y = Mathf.Sin(angle) * radius;
            var spark = sparks[nextSpark++ % sparks.Length];
            spark.renderer.sprite = tile;
            spark.renderer.transform.position = center + new Vector3(x, y, 0);
            spark.renderer.transform.localScale = new Vector3(.26f, i % 4 == 0 ? .08f : .045f, 1);
            spark.renderer.transform.rotation = Quaternion.Euler(0, 0,
                Mathf.Atan2(Mathf.Cos(angle), -Mathf.Sin(angle) * direction) * Mathf.Rad2Deg);
            spark.velocity = new Vector3(direction * .22f, y * .16f, 0);
            spark.duration = duration;
            spark.life = duration;
            spark.ignoreGravity = true;
            spark.color = i % 4 == 0 ? Color.white : accent;
            spark.renderer.color = spark.color;
            spark.renderer.enabled = true;
        }
    }

    void EmitThrust(Vector3 center, float direction, Color accent)
    {
        for (int i = 0; i < 16; i++)
        {
            float t = i / 15f;
            var spark = sparks[nextSpark++ % sparks.Length];
            spark.renderer.sprite = tile;
            spark.renderer.transform.position = center +
                new Vector3(direction * (t - .5f) * 2.15f, (i % 3 - 1) * .085f, 0);
            spark.renderer.transform.localScale = new Vector3(.31f, .025f, 1);
            spark.renderer.transform.rotation = Quaternion.identity;
            spark.velocity = new Vector3(direction * (1.4f + t), 0, 0);
            spark.duration = .25f;
            spark.life = .25f;
            spark.ignoreGravity = true;
            spark.color = i % 4 == 0 ? Color.white : accent;
            spark.renderer.color = spark.color;
            spark.renderer.enabled = true;
        }
    }

    void EmitRangedTrail(Vector3 start, Vector3 end, Color accent)
    {
        Vector3 path = end - start;
        float distance = Mathf.Min(path.magnitude, 8f);
        if (distance < .1f) return;
        Vector3 heading = path.normalized;
        float angle = Mathf.Atan2(heading.y, heading.x) * Mathf.Rad2Deg;
        const int segments = 16;
        for (int i = 0; i < segments; i++)
        {
            float t = (i + .5f) / segments;
            var spark = sparks[nextSpark++ % sparks.Length];
            spark.renderer.sprite = tile;
            spark.renderer.transform.position = start + heading * distance * t;
            spark.renderer.transform.localScale = new Vector3(distance / segments * 1.25f, .035f, 1);
            spark.renderer.transform.rotation = Quaternion.Euler(0, 0, angle);
            spark.velocity = heading * (1.0f + t);
            spark.duration = .18f;
            spark.life = .18f;
            spark.ignoreGravity = true;
            spark.color = i % 4 == 0 ? Color.white : accent;
            spark.renderer.color = spark.color;
            spark.renderer.enabled = true;
        }
    }

    void EmitDebris(Vector3 center, float direction, Color accent, int count)
    {
        for (int i = 0; i < count; i++)
        {
            float spread = (i - (count - 1) * .5f) / count;
            var spark = sparks[nextSpark++ % sparks.Length];
            spark.renderer.sprite = tile;
            spark.renderer.transform.position = center;
            spark.renderer.transform.localScale = new Vector3(.13f + (i % 3) * .04f, .025f, 1);
            spark.renderer.transform.rotation = Quaternion.Euler(0, 0, spread * 90f);
            spark.velocity = new Vector3(direction * (1.3f + i % 4 * .42f),
                spread * 3.3f, 0);
            spark.duration = .28f + (i % 3) * .04f;
            spark.life = spark.duration;
            spark.ignoreGravity = false;
            spark.color = i % 5 == 0 ? Color.white : accent;
            spark.renderer.color = spark.color;
            spark.renderer.enabled = true;
        }
    }

    public static void AbilityDash(Transform fighter, Vector3 from, string style)
    {
        var scene = instance;
        if (scene == null || fighter == null) return;
        var to = fighter.position;
        float distance = Mathf.Abs(to.x - from.x);
        if (distance < .18f) return;
        float direction = Mathf.Sign(to.x - from.x);
        bool blink = style == "fantasy_warrior" || style == "samurai";
        int count = blink ? 2 : Mathf.Clamp(Mathf.CeilToInt(distance * 2.4f), 2, 6);
        for (int i = 0; i < count; i++)
        {
            float t = blink ? i : (i + 1f) / (count + 1f);
            scene.CaptureEcho(fighter, direction, blink ? .24f : .17f,
                Vector3.Lerp(from, to, t));
        }
    }

    void CaptureEcho(Transform fighter, float direction, float duration,
        Vector3? position = null)
    {
        var source = fighter.GetComponent<SpriteRenderer>();
        if (source == null || source.sprite == null) return;
        var echo = echoes[nextEcho++ % echoes.Length];
        echo.renderer.sprite = source.sprite;
        echo.renderer.flipX = source.flipX;
        echo.renderer.sortingLayerID = source.sortingLayerID;
        echo.renderer.sortingOrder = source.sortingOrder - 1;
        echo.renderer.transform.position = position ?? fighter.position;
        echo.renderer.transform.localScale = fighter.lossyScale;
        echo.renderer.transform.rotation = fighter.rotation;
        echo.tint = new Color(source.color.r, source.color.g, source.color.b, .33f);
        echo.renderer.color = echo.tint;
        echo.renderer.enabled = true;
        echo.velocity = new Vector3(-direction * 1.1f, 0, 0);
        echo.duration = duration;
        echo.life = duration;
    }

    public static void RaiseGuard(Transform fighter) => instance?.pixelEffects?.RaiseGuard(fighter);

    public static void GuardFeedback(Transform fighter, bool broken)
    {
        if (!broken && instance?.pixelEffects?.Parry(fighter) == true) return;
        Impact(fighter, broken, !broken);
    }

    public static void ComboFinish(Transform fighter, Transform target)
    {
        var scene = instance;
        if (scene == null || scene.tile == null || fighter == null) return;
        float direction = target != null && target.position.x < fighter.position.x ? -1f : 1f;
        var center = fighter.position + new Vector3(direction * .95f, .9f, 0);
        scene.CaptureEcho(fighter, direction, .22f);
        scene.EmitCut(center, direction, Hex(0xF3E5C9), 1.65f, .65f, .24f);
        scene.EmitDebris(center, direction, Hex(0xD9B978), 8);
        scene.shake = Mathf.Max(scene.shake, .18f);
    }

    public static void SpecialContact(Transform victim, string key)
    {
        var scene = instance;
        if (scene == null || scene.tile == null || victim == null) return;
        var attacker = victim == scene.hero ? scene.enemy : scene.hero;
        float direction = attacker != null && attacker.position.x < victim.position.x ? 1f : -1f;
        var center = victim.position + Vector3.up * .82f;
        var accent = key == "evil_wizard" ? Hex(0xA981D3) : Hex(0xF3E5C9);
        // Imported trails already play from the attacker's contact frame.
        // Preserve a small burst at the confirmed impact, including finishing hits.
        if (scene.pixelEffects?.HasImportedAbility(key) == true)
        {
            scene.EmitDebris(center, direction, accent, 5);
            return;
        }
        switch (key)
        {
            case "martial_hero":
                for (int i = 0; i < 3; i++)
                    scene.EmitCut(center + Vector3.up * ((i - 1) * .28f), direction,
                        accent, .6f + i * .12f, i % 2 == 0 ? .5f : -.5f, .16f + i * .045f);
                break;
            case "huntress":
                scene.EmitThrust(center, direction, accent);
                break;
            case "medieval_king":
                scene.EmitCut(center, direction, accent, 1.45f, 1.4f, .32f);
                break;
            case "bringer_of_death":
                scene.EmitCut(center, direction, Hex(0xC2A4DA), 1.55f, -.65f, .30f);
                break;
            case "samurai":
            case "fantasy_warrior":
                scene.EmitCut(center, direction, accent, 1.65f, .12f, .22f);
                break;
            default:
                scene.EmitCut(center, direction, accent, 1.0f, .35f, .24f);
                break;
        }
        scene.EmitDebris(center, direction, accent, 8);
    }

    public static void SoulReturn(Transform victim)
    {
        var scene = instance;
        if (scene == null || victim == null) return;
        if (scene.pixelEffects?.SoulReturn(victim) == true) return;
        if (scene.circle != null) scene.StartCoroutine(scene.DrawSoulReturn(victim));
    }

    System.Collections.IEnumerator DrawSoulReturn(Transform victim)
    {
        var receiver = victim == hero ? enemy : hero;
        if (receiver == null) yield break;
        Vector3 start = victim.position + Vector3.up * .85f;
        for (int frame = 0; frame < 14 && receiver != null; frame++) {
            float t = frame / 13f;
            Vector3 point = Vector3.Lerp(start, receiver.position + Vector3.up * .85f, t);
            point.y += Mathf.Sin(t * Mathf.PI) * .46f;
            var s = sparks[nextSpark++ % sparks.Length];
            s.renderer.sprite = circle;
            s.renderer.transform.position = point;
            s.renderer.transform.localScale = Vector3.one * Mathf.Lerp(.13f, .075f, t);
            s.velocity = Vector3.up * .12f;
            s.duration = s.life = .16f;
            s.ignoreGravity = true;
            s.renderer.color = s.color = Color.Lerp(Hex(0x9073AE), Hex(0xD8EACB), t);
            s.renderer.enabled = true;
            yield return new WaitForSecondsRealtime(.024f);
        }
    }

    /// Victory choreography uses the same bounded effects as combat. The
    /// falling fighter remains visible; the scene never covers it with a
    /// full-screen overlay or creates objects during a match.
    public static void Victory(Transform fighter, Transform target, string key, int beat)
    {
        var scene = instance;
        if (scene == null || scene.tile == null || fighter == null) return;

        if (key == "bringer_of_death")
        {
            // A wide scythe cut follows the Reaper's authored attack frame.
            Ability(fighter, target, key, beat > 0);
            scene.cinematicScale = .72f;
            scene.cinematicTimer = Mathf.Max(scene.cinematicTimer, 1.55f - beat * .45f);
            if (beat > 0) scene.shake = Mathf.Max(scene.shake, .24f);
            return;
        }

        if (key == "samurai")
        {
            if (beat == 0 || beat == 1)
                Ability(fighter, target, key, beat == 1);

            var center = (target != null ? target.position : fighter.position) + Vector3.up * .82f;
            if (beat == 2)
            {
                // A delayed diagonal cut appears when the Samurai settles
                // back into idle, like the sword being sheathed after the pass.
                for (int i = 0; i < 18; i++)
                {
                    var spark = scene.sparks[scene.nextSpark++ % scene.sparks.Length];
                    float offset = (i - 8.5f) * .12f;
                    spark.renderer.sprite = scene.tile;
                    spark.renderer.transform.position = center + new Vector3(offset, offset * .55f, 0);
                    spark.renderer.transform.localScale = new Vector3(.24f, .045f, 1f);
                    spark.renderer.transform.rotation = Quaternion.Euler(0, 0, 28f);
                    spark.velocity = new Vector3(offset * .9f, offset * .5f, 0);
                    spark.duration = .46f;
                    spark.life = spark.duration;
                    spark.ignoreGravity = true;
                    spark.color = i % 3 == 0 ? Hex(0xFF5D68) : Hex(0xFFF3D4);
                    spark.renderer.color = spark.color;
                    spark.renderer.enabled = true;
                }
                scene.shake = Mathf.Max(scene.shake, .23f);
            }
            scene.cinematicScale = beat == 2 ? .72f : .76f;
            scene.cinematicTimer = Mathf.Max(scene.cinematicTimer, beat == 2 ? .55f : 1.5f);
            return;
        }

        // Other fighters retain their individual cut weight and colour,
        // without overlaying symbols on the arena.
        if (beat == 0 || beat == 1)
            Ability(fighter, target, key, beat == 1);
        else
            Ability(fighter, null, key, false);

        bool heavy = key == "medieval_king" || key == "knight" || key == "warrior";
        bool fast = key == "martial_hero" || key == "fantasy_warrior" ||
                    key == "adventurer" || key == "huntress";
        scene.cinematicScale = heavy ? .78f : fast ? .82f : .80f;
        scene.cinematicTimer = Mathf.Max(scene.cinematicTimer, beat == 2 ? .48f : 1.05f);
        if (beat == 1) scene.shake = Mathf.Max(scene.shake, heavy ? .22f : .16f);
    }

    void LateUpdate()
    {
        if (tile == null) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, .05f);
        elapsed += dt;
        PlaceShadow(heroShadow, hero);
        PlaceShadow(enemyShadow, enemy);
        if (specialTrailTimer > 0f && specialFighter != null)
        {
            specialTrailTimer -= dt;
            specialEchoCooldown -= dt;
            if (specialEchoCooldown <= 0f)
            {
                CaptureEcho(specialFighter, specialDirection, .17f);
                specialEchoCooldown = .055f;
            }
        }
        for (int i = 0; i < flames.Count; i++)
        {
            // Keep the fallback brazier nearly still; the backdrop already
            // paints the scene, so large rhythmic wobble reads as synthetic.
            float flicker = 1f + Mathf.Sin(elapsed * 3.1f + i * 2.7f) * .025f;
            flames[i].transform.localScale = flameScales[i] * flicker;
        }

        foreach (var s in sparks)
        {
            if (s.life <= 0) continue;
            s.life -= dt;
            s.renderer.enabled = s.life > 0;
            s.renderer.transform.position += s.velocity * dt;
            if (!s.ignoreGravity) s.velocity.y -= 5 * dt;
            s.renderer.color = new Color(s.color.r, s.color.g, s.color.b, Mathf.Max(0, s.life / s.duration));
        }
        foreach (var echo in echoes)
        {
            if (echo.life <= 0) continue;
            echo.life -= dt;
            echo.renderer.enabled = echo.life > 0;
            echo.renderer.transform.position += echo.velocity * dt;
            float alpha = Mathf.Max(0f, echo.life / echo.duration);
            echo.renderer.color = new Color(echo.tint.r, echo.tint.g, echo.tint.b, echo.tint.a * alpha);
        }
        if (arenaCamera != null)
        {
            shake = Mathf.Max(0, shake - dt);
            cinematicTimer = Mathf.Max(0, cinematicTimer - dt);
            // The lens stays fixed throughout combat. Only edge travel pans it.
            float size = cameraSize / CombatZoom;
            arenaCamera.orthographicSize = size;
            float targetX = framingPosition.x;
            if (heroMovement != null && heroMovement.IsEntering)
            {
                targetX = cameraOrigin.x;
            }
            else if (hero != null)
            {
                float deadZone = Mathf.Max(.5f, size * arenaCamera.aspect * .60f - .8f);
                float offset = hero.position.x - framingPosition.x;
                if (Mathf.Abs(offset) > deadZone)
                    targetX = hero.position.x - Mathf.Sign(offset) * deadZone;
            }
            framingPosition.x = Mathf.SmoothDamp(framingPosition.x, targetX,
                ref panVelocity, .16f, Mathf.Infinity, dt);
            framingPosition.y = floor + size * .70f;
            hitShakeTime = Mathf.Max(0f, hitShakeTime - dt);
            float hitEnvelope = hitShakeTime / .14f;
            float amplitude = Mathf.Min(.07f,
                hitShakeStrength * hitEnvelope * hitEnvelope + Mathf.Min(shake, .12f) * .12f);
            var vibration = new Vector3(Mathf.Sin(elapsed * 110), Mathf.Cos(elapsed * 93) * .45f, 0);
            arenaCamera.transform.localPosition = framingPosition
                + vibration * (CombatPreferences.ReducedMotion ? 0f : amplitude);
        }
        if (backdropRenderer != null && hero != null && enemy != null)
        {
            // Small depth separation; never drive the camera from this layer.
            var backdropPosition = backdropOrigin;
            backdropPosition.x += (framingPosition.x - cameraOrigin.x) * .85f;
            backdropRenderer.transform.localPosition = backdropPosition;
            if (forestArch != null && forestArch.enabled)
                forestArch.transform.position = new Vector3(-3.6f + (framingPosition.x - cameraOrigin.x) * .34f, floor + .4f, 0);
            // Cover the panning camera even at the arena edges; never expose a seam.
            var spriteSize = backdropRenderer.sprite.bounds.size;
            float halfWidth = arenaCamera.orthographicSize * arenaCamera.aspect;
            float neededWidth = 2f * (Mathf.Abs(framingPosition.x - backdropPosition.x) + halfWidth + .5f);
            float neededHeight = (framingPosition.y + arenaCamera.orthographicSize - floor + .5f) / .68f;
            float coverage = Mathf.Max(backdropBaseScale, Mathf.Max(neededWidth / spriteSize.x, neededHeight / spriteSize.y));
            float currentScale = backdropRenderer.transform.localScale.x;
            backdropRenderer.transform.localScale = Vector3.one * (coverage > currentScale
                ? coverage : Mathf.Lerp(currentScale, coverage, 1 - Mathf.Exp(-dt * 2f)));
        }
    }

    void PlaceShadow(SpriteRenderer shadow, Transform fighter)
    {
        if (fighter == null || shadow == null) return;
        float altitude = Mathf.Max(0, fighter.position.y - floor);
        shadow.transform.position = new Vector3(fighter.position.x, floor + .02f, 0);
        shadow.transform.localScale = new Vector3(1.15f / (1 + altitude * .3f), .11f, 1);
        shadow.color = new Color(0, 0, 0, .55f / (1 + altitude));
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        if (arenaCamera != null) arenaCamera.transform.localPosition = cameraOrigin;
        if (arenaCamera != null && cameraSize > 0) arenaCamera.orthographicSize = cameraSize;
        foreach (var renderer in hidden) if (renderer != null) renderer.enabled = true;
        foreach (var sprite in ownedSprites) if (sprite != null) Destroy(sprite);
        if (circleTexture != null) Destroy(circleTexture);
    }
}
