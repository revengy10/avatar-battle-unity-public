using System.IO;
using UnityEngine;

/// The user's face, grafted onto a fighter's head.
///
/// This is the paper-doll seam: the BODY is authored once per archetype and
/// rigged by hand, and the only thing generated per user is a face that gets
/// dropped into a slot on the head bone. That split is what makes the whole
/// approach work -- animation is authored against a skeleton that never
/// changes, so every user gets the same quality of movement no matter what
/// their photo produced.
///
/// Put this on a child of the head bone (or of the head sprite, for a rig that
/// has no bones yet). Its own transform is where the face lands, so position
/// and rotate the GameObject, not the sprite.
///
/// The image arrives as a FILE PATH, not as bytes. flutter_embed_unity can
/// only carry strings, and a 768x768 PNG as base64 is well over a megabyte of
/// string across the platform channel every time a fight starts. Flutter
/// writes the PNG into the app's own container and sends the path; on iOS both
/// halves live in the same sandbox, so the path is simply readable here.
[RequireComponent(typeof(SpriteRenderer))]
public class FaceSlot : MonoBehaviour
{
    [Tooltip("How tall the face should be in world units, whatever resolution the generator produced.")]
    public float targetHeight = 1.0f;

    [Tooltip("Draw order relative to the body. Must be above the head sprite.")]
    public int sortingOrder = 10;

    [Tooltip("Ask Flutter for the face as soon as the scene starts. Turn off if something else drives the timing.")]
    public bool requestOnStart = true;

    SpriteRenderer sprite;
    Texture2D loaded;

    void Awake()
    {
        sprite = GetComponent<SpriteRenderer>();
        sprite.sortingOrder = sortingOrder;
        // Nothing to show until a face arrives; an empty renderer is invisible
        // rather than a magenta placeholder.
        sprite.sprite = null;
    }

    void Start()
    {
        // Unity asks, rather than Flutter pushing on a timer.
        //
        // There is no reliable "Unity is ready" signal on the Flutter side: the
        // view is created asynchronously and the scene loads whenever it loads.
        // Reversing the direction removes the race entirely -- by the time this
        // Start runs, this object certainly exists to receive the answer.
        if (requestOnStart) Announce();
    }

    /// Tell Flutter this slot is alive and wants a face.
    ///
    /// Public because Start only ever runs ONCE. The Unity player survives the
    /// Flutter page being popped and pushed again, so on every fight after the
    /// first there is no Start to announce anything -- Flutter would sit
    /// waiting for a signal that already happened, and the previous fighter's
    /// face would stay on screen. Flutter pings `hello` on the way in and this
    /// answers it.
    public void Announce() => SendToFlutter.Send("hero:ready");

    /// Load a PNG or JPEG from an absolute path on disk.
    public void LoadFace(string path)
    {
        if (string.IsNullOrEmpty(path)) return;

        if (!File.Exists(path))
        {
            Debug.LogWarning("FaceSlot: no file at " + path);
            return;
        }

        var bytes = File.ReadAllBytes(path);

        // The 2x2 is a placeholder; LoadImage replaces the texture's size and
        // format with whatever the file actually contains.
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!texture.LoadImage(bytes))
        {
            Debug.LogWarning("FaceSlot: could not decode " + path);
            Destroy(texture);
            return;
        }
        texture.filterMode = FilterMode.Bilinear;
        texture.wrapMode = TextureWrapMode.Clamp;

        // Pivot at the centre: the slot's transform decides where the face sits,
        // so the sprite only has to be centred on itself.
        var created = Sprite.Create(
            texture,
            new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f),
            100f
        );

        sprite.sprite = created;

        // Scale to a fixed world height rather than trusting the generator to
        // return a consistent resolution -- it does not, and a face that
        // changes size per user would be worse than no face at all.
        float spriteHeight = created.bounds.size.y;
        if (spriteHeight > 0f)
        {
            float s = targetHeight / spriteHeight;
            transform.localScale = new Vector3(s, s, 1f);
        }

        // Each fight replaces the face; without this the old textures stay
        // resident for the life of the process.
        if (loaded != null) Destroy(loaded);
        loaded = texture;
    }

    public void Clear()
    {
        sprite.sprite = null;
        if (loaded != null)
        {
            Destroy(loaded);
            loaded = null;
        }
    }

    void OnDestroy()
    {
        if (loaded != null) Destroy(loaded);
    }
}
