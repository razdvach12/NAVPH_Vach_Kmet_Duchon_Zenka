using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shattered-glass particle effect played over an enemy's UI portrait on death.
/// Slices the portrait sprite into a grid of textured shards that crack in place, burst outward,
/// tumble under gravity, and fade out alongside a burst of glass dust particles.
/// </summary>
public class PortraitShatter : MonoBehaviour
{
    [System.Serializable]
    public class Settings
    {
        public bool enabled = true;
        [Tooltip("Počet úlomkov na dlhšej strane portrétu")]
        [Range(3, 16)] public int piecesAlongLongSide = 7;
        [Tooltip("Ako dlho úlomky praskajú a trasú sa na mieste pred rozletením (sekundy)")]
        public float crackTime = 0.15f;
        [Tooltip("Ako dlho úlomky letia a miznú (sekundy)")]
        public float flyTime = 0.9f;
        [Tooltip("Sila výbuchu (násobok veľkosti portrétu za sekundu)")]
        public float explodeForce = 1.4f;
        [Tooltip("Gravitácia (násobok veľkosti portrétu za sekundu^2)")]
        public float gravity = 3f;
        [Tooltip("Najväčšia rýchlosť otáčania úlomku (stupne za sekundu)")]
        public float maxSpin = 540f;
        [Tooltip("Počet bielych iskričiek skla")]
        public int dustCount = 22;
        public Color dustColor = new Color(0.85f, 0.95f, 1f, 1f);
        [Tooltip("Poradie vykreslenia (musí byť nad Canvasom)")]
        public int sortingOrder = 100;
    }

    // Large sentinel lifetime used solely to index each particle's texture-sheet frame by age.
    private const float FrameLifetime = 1000f;

    private static Material s_material;

    /// <summary>
    /// Spawns and plays the shatter particle effect over the given UI <paramref name="portrait"/>.
    /// </summary>
    public static void Play(Image portrait, Settings settings)
    {
        if (portrait == null || settings == null || !settings.enabled) return;
        Sprite sprite = portrait.sprite;
        if (sprite == null || sprite.texture == null || !portrait.isActiveAndEnabled) return;

        Rect texRect;
        try
        {
            texRect = sprite.textureRect;
        }
        catch
        {
            return; // Tightly packed atlas sprites do not expose textureRect and cannot be sliced.
        }
        if (texRect.width < 2f || texRect.height < 2f) return;

        // Compute the actual drawn rect inside the RectTransform (may be letterboxed when Preserve Aspect is enabled).
        RectTransform rt = portrait.rectTransform;
        Rect local = rt.rect;
        if (portrait.preserveAspect)
        {
            float spriteAspect = texRect.width / texRect.height;
            float rectAspect = local.width / local.height;
            if (spriteAspect > rectAspect)
            {
                float h = local.width / spriteAspect;
                local = new Rect(local.x, local.y + (local.height - h) * 0.5f, local.width, h);
            }
            else
            {
                float w = local.height * spriteAspect;
                local = new Rect(local.x + (local.width - w) * 0.5f, local.y, w, local.height);
            }
        }

        var go = new GameObject("PortraitShatter");
        go.layer = portrait.gameObject.layer;
        var shatter = go.AddComponent<PortraitShatter>();
        shatter.StartCoroutine(shatter.Run(portrait, sprite, texRect, rt, local, settings));
    }

    private static Material GetMaterial()
    {
        if (s_material == null) s_material = new Material(Canvas.GetDefaultCanvasMaterial());
        return s_material;
    }

    private static ParticleSystem CreateSystem(string name, Transform parent, int layer, int maxParticles, int sortingOrder)
    {
        var go = new GameObject(name);
        go.layer = layer;
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.useUnscaledTime = true;
        main.startSpeed = 0f;
        main.maxParticles = maxParticles;

        var emission = ps.emission;
        emission.enabled = false;
        var shape = ps.shape;
        shape.enabled = false;

        var psRenderer = go.GetComponent<ParticleSystemRenderer>();
        psRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        psRenderer.sharedMaterial = GetMaterial();
        psRenderer.sortingOrder = sortingOrder;
        return ps;
    }

    private IEnumerator Run(Image portrait, Sprite sprite, Rect texRect, RectTransform rt, Rect local, Settings s)
    {
        // World-space basis vectors of the rendered portrait quad.
        Vector3 origin = rt.TransformPoint(new Vector3(local.xMin, local.yMin, 0f));
        Vector3 rightVec = rt.TransformVector(new Vector3(local.width, 0f, 0f));
        Vector3 upVec = rt.TransformVector(new Vector3(0f, local.height, 0f));
        float worldW = rightVec.magnitude;
        float worldH = upVec.magnitude;
        Vector3 right = rightVec / Mathf.Max(worldW, 0.0001f);
        Vector3 up = upVec / Mathf.Max(worldH, 0.0001f);
        Vector3 center = origin + rightVec * 0.5f + upVec * 0.5f;
        float size = Mathf.Max(worldW, worldH);
        Color tint = portrait.color;

        // Subdivide into roughly square shards based on the texture aspect ratio.
        int cols, rows;
        float aspect = texRect.width / texRect.height;
        if (aspect >= 1f)
        {
            cols = s.piecesAlongLongSide;
            rows = Mathf.Max(2, Mathf.RoundToInt(s.piecesAlongLongSide / aspect));
        }
        else
        {
            rows = s.piecesAlongLongSide;
            cols = Mathf.Max(2, Mathf.RoundToInt(s.piecesAlongLongSide * aspect));
        }
        int count = cols * rows;

        // Create an individual sub-sprite slice for each shard cell.
        var shardSprites = new Sprite[count];
        float cellTexW = texRect.width / cols;
        float cellTexH = texRect.height / rows;
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < cols; x++)
            {
                var cell = new Rect(texRect.x + x * cellTexW, texRect.y + y * cellTexH, cellTexW, cellTexH);
                shardSprites[y * cols + x] = Sprite.Create(sprite.texture, cell, new Vector2(0.5f, 0.5f),
                    sprite.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            }
        }

        ParticleSystem shards = CreateSystem("Shards", transform, gameObject.layer, count, s.sortingOrder);
        var shardMain = shards.main;
        shardMain.startSize3D = true;

        // Pin each particle to its own sub-sprite by locking its normalized remaining lifetime every frame.
        var sheet = shards.textureSheetAnimation;
        sheet.enabled = true;
        sheet.mode = ParticleSystemAnimationMode.Sprites;
        foreach (Sprite shard in shardSprites) sheet.AddSprite(shard);
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 1f));
        sheet.cycleCount = 1;

        float cellW = worldW / cols;
        float cellH = worldH / rows;
        var home = new Vector3[count];
        var velocity = new Vector3[count];
        var spin = new float[count];
        var remaining = new float[count];

        shards.Play();
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < cols; x++)
            {
                int i = y * cols + x;
                home[i] = origin + right * (cellW * (x + 0.5f)) + up * (cellH * (y + 0.5f));
                remaining[i] = FrameLifetime * (1f - (i + 0.5f) / count);

                // Launch shards radially outward (faster near the edges) with an upward arc before falling.
                Vector3 fromCenter = home[i] - center;
                Vector3 dir = fromCenter.sqrMagnitude > 0.0001f ? fromCenter.normalized : right;
                float dist01 = Mathf.Clamp01(fromCenter.magnitude / (size * 0.5f));
                velocity[i] = (dir * Mathf.Lerp(0.5f, 1f, dist01) + up * 0.6f) * size * s.explodeForce * Random.Range(0.6f, 1.2f);
                spin[i] = Random.Range(-s.maxSpin, s.maxSpin);

                shards.Emit(new ParticleSystem.EmitParams
                {
                    position = home[i],
                    velocity = Vector3.zero,
                    startSize3D = new Vector3(cellW, cellH, 1f),
                    startLifetime = FrameLifetime,
                    startColor = tint,
                    applyShapeToPosition = false
                }, 1);
            }
        }

        var buffer = new ParticleSystem.Particle[count];

        // Phase 1: Cracking — shards separate slightly and jitter in place before bursting.
        for (float e = 0f; e < s.crackTime; e += Time.unscaledDeltaTime)
        {
            float k = e / Mathf.Max(0.0001f, s.crackTime);
            int alive = shards.GetParticles(buffer);
            for (int i = 0; i < alive; i++)
            {
                Vector3 gap = (home[i] - center) * 0.06f * k;
                Vector3 jitter = (right * Random.Range(-1f, 1f) + up * Random.Range(-1f, 1f)) * size * 0.008f;
                buffer[i].position = home[i] + gap + jitter;
                buffer[i].rotation = spin[i] * 0.01f * k;
                buffer[i].remainingLifetime = remaining[i];
            }
            shards.SetParticles(buffer, alive);
            yield return null;
        }

        // Phase 2: Shatter — emit glass dust while shards fly outward, spin, fall, and fade away.
        SpawnDust(center, right, up, worldW, worldH, size, s);

        for (float e = 0f; e < s.flyTime; e += Time.unscaledDeltaTime)
        {
            float p = e / Mathf.Max(0.0001f, s.flyTime);
            float alpha = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1f, p));
            int alive = shards.GetParticles(buffer);
            for (int i = 0; i < alive; i++)
            {
                Vector3 start = home[i] + (home[i] - center) * 0.06f;
                buffer[i].position = start + velocity[i] * e - up * (0.5f * s.gravity * size * e * e);
                buffer[i].rotation = spin[i] * e;
                buffer[i].startSize3D = new Vector3(cellW, cellH, 1f) * Mathf.Lerp(1f, 0.6f, p);
                Color c = tint;
                c.a *= alpha;
                buffer[i].startColor = c;
                buffer[i].remainingLifetime = remaining[i];
            }
            shards.SetParticles(buffer, alive);
            yield return null;
        }

        shards.Clear();
        foreach (Sprite shard in shardSprites) Destroy(shard);

        // Wait for remaining glass dust particles to finish before destroying the effect object.
        yield return new WaitForSecondsRealtime(1f);
        Destroy(gameObject);
    }

    private void SpawnDust(Vector3 center, Vector3 right, Vector3 up, float worldW, float worldH, float size, Settings s)
    {
        if (s.dustCount <= 0) return;

        ParticleSystem dust = CreateSystem("GlassDust", transform, gameObject.layer, s.dustCount, s.sortingOrder + 1);
        var main = dust.main;
        main.gravityModifier = s.gravity * size / Mathf.Max(0.0001f, Physics.gravity.magnitude);

        // Shrink and fade dust sparkles over their lifetime.
        var sizeOverLifetime = dust.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

        var colorOverLifetime = dust.colorOverLifetime;
        colorOverLifetime.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
        colorOverLifetime.color = gradient;

        dust.Play();
        for (int i = 0; i < s.dustCount; i++)
        {
            Vector3 pos = center + right * (Random.Range(-0.5f, 0.5f) * worldW) + up * (Random.Range(-0.5f, 0.5f) * worldH);
            Vector3 dir = (pos - center).sqrMagnitude > 0.0001f ? (pos - center).normalized : up;
            dust.Emit(new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = (dir + up * 0.5f) * size * s.explodeForce * Random.Range(0.8f, 1.8f),
                startSize = size * Random.Range(0.015f, 0.04f),
                startLifetime = Random.Range(0.5f, 1f),
                startColor = s.dustColor,
                rotation = Random.Range(0f, 360f),
                applyShapeToPosition = false
            }, 1);
        }
    }
}
