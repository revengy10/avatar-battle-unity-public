using UnityEngine;

// Motion is sampled from the painting so it follows the backdrop through every pan.
public sealed class ArenaBackdropMotion : MonoBehaviour
{
    Material livingMaterial, originalMaterial;
    SpriteRenderer painting;
    float elapsed;

    public static ArenaBackdropMotion Create(Transform backdrop)
    {
        var motion = backdrop.gameObject.AddComponent<ArenaBackdropMotion>();
        motion.painting = backdrop.GetComponent<SpriteRenderer>();
        var shader = Resources.Load<Shader>("Presentation/LivingBackdrop");
        if (shader != null && motion.painting != null)
        {
            motion.originalMaterial = motion.painting.sharedMaterial;
            motion.livingMaterial = new Material(shader);
            motion.painting.sharedMaterial = motion.livingMaterial;
        }
        return motion;
    }

    public void SetTheme(string theme)
    {
        if (livingMaterial != null)
            livingMaterial.SetFloat("_Theme", theme == "emberValley" ? 2 : theme == "cursedForest" ? 1 : 0);
    }

    void Update()
    {
        if (livingMaterial == null || CombatPreferences.ReducedMotion) return;
        elapsed += Mathf.Min(Time.deltaTime, .05f);
        livingMaterial.SetFloat("_MotionTime", elapsed);
    }

    void OnDestroy()
    {
        if (painting != null && painting.sharedMaterial == livingMaterial) painting.sharedMaterial = originalMaterial;
        if (livingMaterial != null) Destroy(livingMaterial);
    }
}
