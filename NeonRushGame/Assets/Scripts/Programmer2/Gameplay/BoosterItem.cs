using System.Collections.Generic;
using UnityEngine;

public enum BoosterType
{
    Speed,   // Biru: tambah kecepatan
    Phase,   // Abu-abu: tembus rintangan
    Magnet   // Hijau: magnet penarik koin
}

[AddComponentMenu("Neon Rush/Gameplay/Booster Item")]
public class BoosterItem : MonoBehaviour
{
    [SerializeField] private BoosterType boosterType = BoosterType.Speed;
    [SerializeField] private float durationOverride = -1f;
    [SerializeField] private float collectRadius = 5.5f;
    [SerializeField] private float rotateSpeed = 110f;
    [SerializeField] private float bobHeight = 0.25f;
    [SerializeField] private float bobSpeed = 2.8f;

    private static readonly Dictionary<BoosterType, Material> CachedMaterials =
        new Dictionary<BoosterType, Material>();

    private Transform visualRoot;
    private Transform ringA;
    private Transform ringB;
    private float baseY;
    private float bobPhase;
    private bool collected;
    private BoosterType builtType;
    private float builtScale = -1f;

    public BoosterType Type => boosterType;

    public static Color GetColor(BoosterType type)
    {
        switch (type)
        {
            case BoosterType.Speed: return new Color(0.12f, 0.58f, 1f, 1f);     // Biru
            case BoosterType.Phase: return new Color(0.68f, 0.72f, 0.78f, 1f);   // Abu-abu
            case BoosterType.Magnet: return new Color(0.15f, 0.98f, 0.45f, 1f);  // Hijau
            default: return Color.white;
        }
    }

    public static string GetDisplayName(BoosterType type)
    {
        switch (type)
        {
            case BoosterType.Speed: return "CEPAT";
            case BoosterType.Phase: return "TEMBUS";
            case BoosterType.Magnet: return "MAGNET";
            default: return type.ToString().ToUpperInvariant();
        }
    }

    public void Configure(BoosterType type, float visualScale, float pickupRadius, float duration = -1f)
    {
        boosterType = type;
        durationOverride = duration;
        if (pickupRadius > 0f) collectRadius = pickupRadius;
        EnsureVisual(visualScale);
    }

    private void Awake()
    {
        EnsureCollider();
        if (visualRoot == null) EnsureVisual(1f);
    }

    private void OnEnable()
    {
        collected = false;
        baseY = transform.position.y;
        bobPhase = (transform.position.x + transform.position.z) * 0.25f;
    }

    private void Update()
    {
        if (collected) return;

        float dt = Time.deltaTime;
        if (visualRoot != null)
        {
            visualRoot.Rotate(0f, rotateSpeed * dt, 0f, Space.Self);
        }
        if (ringA != null)
        {
            ringA.Rotate(rotateSpeed * 1.4f * dt, rotateSpeed * 0.8f * dt, 0f, Space.Self);
        }
        if (ringB != null)
        {
            ringB.Rotate(-rotateSpeed * 0.9f * dt, rotateSpeed * 1.5f * dt, 0f, Space.Self);
        }

        Vector3 pos = transform.position;
        pos.y = baseY + Mathf.Sin(Time.time * bobSpeed + bobPhase) * bobHeight;
        transform.position = pos;

        GameManager gm = GameManager.Instance;
        if (gm != null && !gm.IsPlaying) return;

        Transform player = ResolvePlayer();
        if (player != null && IsInReach(player))
        {
            Collect(player);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (collected || other == null) return;

        GameManager gm = GameManager.Instance;
        if (gm != null && !gm.IsPlaying) return;

        Transform player = ResolvePlayer();
        bool isPlayer = player != null
            ? (other.transform == player || other.transform.IsChildOf(player))
            : other.CompareTag("Player");

        if (!isPlayer) return;

        Collect(player != null ? player : other.transform);
    }

    private bool IsInReach(Transform player)
    {
        Vector3 delta = player.position - transform.position;
        delta.y *= 0.35f;
        if (delta.sqrMagnitude <= collectRadius * collectRadius) return true;

        Collider playerCollider = player.GetComponent<Collider>();
        if (playerCollider != null)
        {
            if (playerCollider.bounds.SqrDistance(transform.position) <= 2.25f) return true;
        }

        return false;
    }

    private void Collect(Transform player)
    {
        if (collected) return;
        collected = true;

        PlayerBoosterController controller = PlayerBoosterController.EnsureOnPlayer(player);
        if (controller != null)
        {
            controller.Activate(boosterType, durationOverride);
        }

        AudioManager.PlaySfx(SfxId.Coin);

        if (PoolManager.Instance != null && GetComponent<PooledObject>() != null)
            PoolManager.Despawn(gameObject);
        else
            gameObject.SetActive(false);
    }

    private void EnsureCollider()
    {
        Collider col = GetComponent<Collider>();
        if (col == null)
        {
            SphereCollider sphere = gameObject.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius = 1.2f;
        }
        else
        {
            col.isTrigger = true;
        }
    }

    private void EnsureVisual(float scale)
    {
        if (scale <= 0f) scale = 1f;

        if (visualRoot != null && builtType == boosterType && Mathf.Approximately(builtScale, scale))
            return;

        if (visualRoot != null)
        {
            Destroy(visualRoot.gameObject);
            visualRoot = null;
            ringA = null;
            ringB = null;
        }

        builtType = boosterType;
        builtScale = scale;

        GameObject rootObj = new GameObject("Visual");
        rootObj.transform.SetParent(transform, false);
        rootObj.transform.localScale = Vector3.one * scale;
        visualRoot = rootObj.transform;

        Material mat = GetMaterial(boosterType);
        Material accentMat = GetAccentMaterial(boosterType);

        if (boosterType == BoosterType.Speed)
        {
            // Biru: kapsul/kristal miring aerodinamis + dua cincin kecepatan
            GameObject core = CreatePart(PrimitiveType.Capsule, "SpeedCore", visualRoot,
                Vector3.zero, Quaternion.Euler(35f, 0f, 35f), new Vector3(0.55f, 0.7f, 0.55f), mat);
            ringA = CreateRing("SpeedRingA", visualRoot, Vector3.zero, Quaternion.Euler(25f, 0f, -30f), 1.35f, 0.1f, accentMat);
            ringB = CreateRing("SpeedRingB", visualRoot, Vector3.zero, Quaternion.Euler(-35f, 45f, 20f), 1.15f, 0.08f, mat);
            if (core != null) core.transform.localPosition = Vector3.zero;
        }
        else if (boosterType == BoosterType.Phase)
        {
            // Abu-abu: kubus miring tembus pandang + bingkai orbit abu-abu
            CreatePart(PrimitiveType.Cube, "PhaseCore", visualRoot,
                Vector3.zero, Quaternion.Euler(45f, 45f, 0f), new Vector3(0.75f, 0.75f, 0.75f), mat);
            ringA = CreateRing("PhaseRingA", visualRoot, Vector3.zero, Quaternion.Euler(90f, 0f, 0f), 1.4f, 0.09f, accentMat);
            ringB = CreateRing("PhaseRingB", visualRoot, Vector3.zero, Quaternion.Euler(0f, 0f, 45f), 1.2f, 0.08f, mat);
        }
        else
        {
            // Hijau: bola inti energi + cincin medan magnet ganda
            CreatePart(PrimitiveType.Sphere, "MagnetCore", visualRoot,
                Vector3.zero, Quaternion.identity, new Vector3(0.78f, 0.78f, 0.78f), mat);
            ringA = CreateRing("MagnetRingA", visualRoot, Vector3.zero, Quaternion.Euler(20f, 0f, 0f), 1.45f, 0.1f, accentMat);
            ringB = CreateRing("MagnetRingB", visualRoot, Vector3.zero, Quaternion.Euler(-20f, 90f, 0f), 1.45f, 0.1f, mat);
        }
    }

    private static Transform CreateRing(string name, Transform parent, Vector3 localPos, Quaternion localRot,
        float diameter, float thickness, Material material)
    {
        GameObject holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = localPos;
        holder.transform.localRotation = localRot;

        float radius = diameter * 0.5f;
        const int segments = 4;
        float barLength = diameter * 0.88f;

        for (int i = 0; i < segments; i++)
        {
            float angle = i * (360f / segments);
            Quaternion rot = Quaternion.Euler(0f, angle, 0f);
            Vector3 pos = rot * new Vector3(0f, 0f, radius);
            CreatePart(PrimitiveType.Cube, "Seg" + i, holder.transform,
                pos, rot, new Vector3(barLength, thickness, thickness), material);
        }

        return holder.transform;
    }

    private static GameObject CreatePart(PrimitiveType type, string name, Transform parent,
        Vector3 localPos, Quaternion localRot, Vector3 localScale, Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = localRot;
        go.transform.localScale = localScale;

        Collider col = go.GetComponent<Collider>();
        if (col != null)
        {
            col.enabled = false;
            DestroyImmediate(col);
        }

        Renderer rend = go.GetComponent<Renderer>();
        if (rend != null && material != null) rend.sharedMaterial = material;

        return go;
    }

    private static Material GetMaterial(BoosterType type)
    {
        if (CachedMaterials.TryGetValue(type, out Material existing) && existing != null)
            return existing;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Standard");

        Color color = GetColor(type);
        Material mat = new Material(shader);
        mat.name = "Booster_" + type;

        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", type == BoosterType.Phase ? 0.65f : 0.25f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.85f);

        float emissionStrength = type == BoosterType.Phase ? 1.4f : 2.6f;
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * emissionStrength);
        }

        CachedMaterials[type] = mat;
        return mat;
    }

    private static Material GetAccentMaterial(BoosterType type)
    {
        return GetMaterial(type);
    }

    private static Transform ResolvePlayer()
    {
        GameManager gm = GameManager.Instance;
        if (gm != null && gm.Player != null) return gm.Player;

        GameObject found = GameObject.FindGameObjectWithTag("Player");
        return found != null ? found.transform : null;
    }
}
