using System;
using System.Collections.Generic;
using UnityEngine;

[AddComponentMenu("Neon Rush/Gameplay/Player Booster Controller")]
public class PlayerBoosterController : MonoBehaviour
{
    public static PlayerBoosterController ActiveInstance { get; private set; }

    [Header("Booster Biru - Tambah Kecepatan")]
    [SerializeField] private float speedDuration = 6f;
    [SerializeField] private float speedMultiplier = 1.65f;

    [Header("Booster Abu-abu - Tembus Rintangan")]
    [SerializeField] private float phaseDuration = 6f;

    [Header("Booster Hijau - Magnet Coin")]
    [SerializeField] private float magnetDuration = 8f;
    [SerializeField] private float magnetRadius = 28f;
    [SerializeField] private float magnetPullSpeed = 68f;

    private struct MaterialState
    {
        public Material material;
        public Color baseColor;
        public bool hasBaseColor;
        public Color color;
        public bool hasColor;
        public Color emissionColor;
        public bool hasEmission;
        public bool emissionEnabled;
    }

    private readonly List<MaterialState> cachedMaterials = new List<MaterialState>();
    private readonly Dictionary<BoosterType, Transform> auraRings = new Dictionary<BoosterType, Transform>();

    private Transform auraRoot;
    private float speedRemaining;
    private float speedTotal;
    private float phaseRemaining;
    private float phaseTotal;
    private float magnetRemaining;
    private float magnetTotal;
    private bool phaseVisualApplied;
    private bool materialsCached;
    private bool subscribed;

    public bool IsSpeedActive => speedRemaining > 0f;
    public bool IsPhaseActive => phaseRemaining > 0f;
    public bool IsMagnetActive => magnetRemaining > 0f;
    public float SpeedMultiplier => IsSpeedActive ? speedMultiplier : 1f;
    public float MagnetRadius => magnetRadius;
    public float MagnetPullSpeed => magnetPullSpeed;

    public event Action<BoosterType, float> BoosterActivated;
    public event Action<BoosterType> BoosterEnded;

    public static PlayerBoosterController EnsureOnPlayer(Transform player)
    {
        if (player == null) return ActiveInstance;

        PlayerBoosterController existing = player.GetComponent<PlayerBoosterController>();
        if (existing != null) return existing;

        existing = player.GetComponentInParent<PlayerBoosterController>();
        if (existing != null) return existing;

        return player.gameObject.AddComponent<PlayerBoosterController>();
    }

    private void Awake()
    {
        ActiveInstance = this;
        speedTotal = speedDuration;
        phaseTotal = phaseDuration;
        magnetTotal = magnetDuration;
        BuildAuras();
    }

    private void OnEnable()
    {
        ActiveInstance = this;
        Subscribe();
    }

    private void Start()
    {
        Subscribe();
        CacheCharacterMaterials();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void OnDestroy()
    {
        RestorePhaseVisual();
        if (ActiveInstance == this) ActiveInstance = null;
    }

    public void Activate(BoosterType type, float durationOverride = -1f)
    {
        float duration = durationOverride > 0f ? durationOverride : GetDefaultDuration(type);

        switch (type)
        {
            case BoosterType.Speed:
                speedRemaining = duration;
                speedTotal = duration;
                SyncSpeedMultiplier();
                break;

            case BoosterType.Phase:
                phaseRemaining = duration;
                phaseTotal = duration;
                ApplyPhaseVisual(1f);
                break;

            case BoosterType.Magnet:
                magnetRemaining = duration;
                magnetTotal = duration;
                break;
        }

        UpdateAuras(0f);
        BoosterActivated?.Invoke(type, duration);
    }

    public float GetRemainingTime(BoosterType type)
    {
        switch (type)
        {
            case BoosterType.Speed: return Mathf.Max(0f, speedRemaining);
            case BoosterType.Phase: return Mathf.Max(0f, phaseRemaining);
            case BoosterType.Magnet: return Mathf.Max(0f, magnetRemaining);
            default: return 0f;
        }
    }

    public float GetTotalDuration(BoosterType type)
    {
        switch (type)
        {
            case BoosterType.Speed: return Mathf.Max(0.01f, speedTotal);
            case BoosterType.Phase: return Mathf.Max(0.01f, phaseTotal);
            case BoosterType.Magnet: return Mathf.Max(0.01f, magnetTotal);
            default: return 1f;
        }
    }

    public float GetNormalizedRemaining(BoosterType type)
    {
        return Mathf.Clamp01(GetRemainingTime(type) / GetTotalDuration(type));
    }

    public void ClearAll()
    {
        bool wasSpeed = IsSpeedActive;
        bool wasPhase = IsPhaseActive;
        bool wasMagnet = IsMagnetActive;

        speedRemaining = 0f;
        phaseRemaining = 0f;
        magnetRemaining = 0f;

        SyncSpeedMultiplier();
        RestorePhaseVisual();
        UpdateAuras(0f);

        if (wasSpeed) BoosterEnded?.Invoke(BoosterType.Speed);
        if (wasPhase) BoosterEnded?.Invoke(BoosterType.Phase);
        if (wasMagnet) BoosterEnded?.Invoke(BoosterType.Magnet);
    }

    private void Update()
    {
        GameManager gm = GameManager.Instance;
        if (gm != null && !gm.IsPlaying) return;

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        if (speedRemaining > 0f)
        {
            speedRemaining -= dt;
            if (speedRemaining <= 0f)
            {
                speedRemaining = 0f;
                SyncSpeedMultiplier();
                BoosterEnded?.Invoke(BoosterType.Speed);
            }
        }

        if (phaseRemaining > 0f)
        {
            phaseRemaining -= dt;
            if (phaseRemaining <= 0f)
            {
                phaseRemaining = 0f;
                RestorePhaseVisual();
                BoosterEnded?.Invoke(BoosterType.Phase);
            }
            else
            {
                float pulse = phaseRemaining <= 1.5f
                    ? 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.time * 12f))
                    : 1f;
                ApplyPhaseVisual(pulse);
            }
        }

        if (magnetRemaining > 0f)
        {
            magnetRemaining -= dt;
            if (magnetRemaining <= 0f)
            {
                magnetRemaining = 0f;
                BoosterEnded?.Invoke(BoosterType.Magnet);
            }
        }

        UpdateAuras(dt);
    }

    private float GetDefaultDuration(BoosterType type)
    {
        switch (type)
        {
            case BoosterType.Speed: return speedDuration;
            case BoosterType.Phase: return phaseDuration;
            case BoosterType.Magnet: return magnetDuration;
            default: return 6f;
        }
    }

    private void SyncSpeedMultiplier()
    {
        if (GameManager.Instance != null)
        {
            GameManager.Instance.SetSpeedMultiplier(SpeedMultiplier);
        }
    }

    private void Subscribe()
    {
        if (subscribed || GameManager.Instance == null) return;
        GameManager.Instance.RunStarted += OnRunStarted;
        GameManager.Instance.RunEnded += OnRunEnded;
        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed) return;
        if (GameManager.Instance != null)
        {
            GameManager.Instance.RunStarted -= OnRunStarted;
            GameManager.Instance.RunEnded -= OnRunEnded;
        }
        subscribed = false;
    }

    private void OnRunStarted()
    {
        ClearAll();
    }

    private void OnRunEnded()
    {
        ClearAll();
    }

    private void CacheCharacterMaterials()
    {
        if (materialsCached) return;

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer rend = renderers[i];
            if (rend == null) continue;
            if (auraRoot != null && rend.transform.IsChildOf(auraRoot)) continue;

            Material[] mats = rend.materials;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null) continue;

                MaterialState state = new MaterialState
                {
                    material = mat,
                    hasBaseColor = mat.HasProperty("_BaseColor"),
                    hasColor = mat.HasProperty("_Color"),
                    hasEmission = mat.HasProperty("_EmissionColor"),
                    emissionEnabled = mat.IsKeywordEnabled("_EMISSION")
                };

                if (state.hasBaseColor) state.baseColor = mat.GetColor("_BaseColor");
                if (state.hasColor) state.color = mat.GetColor("_Color");
                if (state.hasEmission) state.emissionColor = mat.GetColor("_EmissionColor");

                cachedMaterials.Add(state);
            }
        }

        materialsCached = true;
    }

    private void ApplyPhaseVisual(float strength)
    {
        CacheCharacterMaterials();

        Color grayTint = new Color(0.65f, 0.69f, 0.76f, 1f);
        Color grayEmission = new Color(0.28f, 0.32f, 0.38f, 1f) * strength;

        for (int i = 0; i < cachedMaterials.Count; i++)
        {
            MaterialState state = cachedMaterials[i];
            if (state.material == null) continue;

            if (state.hasBaseColor)
                state.material.SetColor("_BaseColor", Color.Lerp(state.baseColor, grayTint, 0.8f * strength));
            if (state.hasColor)
                state.material.SetColor("_Color", Color.Lerp(state.color, grayTint, 0.8f * strength));
            if (state.hasEmission)
            {
                state.material.EnableKeyword("_EMISSION");
                state.material.SetColor("_EmissionColor", grayEmission);
            }
        }

        phaseVisualApplied = true;
    }

    private void RestorePhaseVisual()
    {
        if (!phaseVisualApplied) return;

        for (int i = 0; i < cachedMaterials.Count; i++)
        {
            MaterialState state = cachedMaterials[i];
            if (state.material == null) continue;

            if (state.hasBaseColor) state.material.SetColor("_BaseColor", state.baseColor);
            if (state.hasColor) state.material.SetColor("_Color", state.color);
            if (state.hasEmission)
            {
                state.material.SetColor("_EmissionColor", state.emissionColor);
                if (!state.emissionEnabled) state.material.DisableKeyword("_EMISSION");
            }
        }

        phaseVisualApplied = false;
    }

    private void BuildAuras()
    {
        if (auraRoot != null) return;

        GameObject root = new GameObject("__BoosterAuras");
        root.transform.SetParent(transform, false);
        root.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        auraRoot = root.transform;

        float ringRadius = EstimateAuraRadius();

        auraRings[BoosterType.Speed] = CreateAuraRing("Aura_Speed", BoosterType.Speed, ringRadius, 0.4f);
        auraRings[BoosterType.Phase] = CreateAuraRing("Aura_Phase", BoosterType.Phase, ringRadius * 1.15f, 1.0f);
        auraRings[BoosterType.Magnet] = CreateAuraRing("Aura_Magnet", BoosterType.Magnet, ringRadius * 1.3f, 0.1f);

        UpdateAuras(0f);
    }

    private float EstimateAuraRadius()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            float extent = Mathf.Max(col.bounds.extents.x, col.bounds.extents.z);
            if (extent > 0.2f) return Mathf.Clamp(extent * 1.8f, 1.2f, 3.2f);
        }

        return 2.0f;
    }

    private Transform CreateAuraRing(string name, BoosterType type, float radius, float heightOffset)
    {
        GameObject ring = new GameObject(name);
        ring.transform.SetParent(auraRoot, false);
        ring.transform.localPosition = new Vector3(0f, heightOffset, 0f);

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Standard");

        Color color = BoosterItem.GetColor(type);
        Material mat = new Material(shader);
        mat.name = name + "_Mat";
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 2f);
        }

        const int bars = 6;
        float barLength = radius * 0.65f;
        for (int i = 0; i < bars; i++)
        {
            float angle = i * (360f / bars);
            Quaternion rot = Quaternion.Euler(0f, angle, 0f);
            Vector3 pos = rot * new Vector3(0f, 0f, radius);

            GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seg.name = "Arc" + i;
            seg.transform.SetParent(ring.transform, false);
            seg.transform.localPosition = pos;
            seg.transform.localRotation = rot;
            seg.transform.localScale = new Vector3(barLength, 0.12f, 0.14f);

            Collider col = seg.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                DestroyImmediate(col);
            }

            Renderer rend = seg.GetComponent<Renderer>();
            if (rend != null) rend.sharedMaterial = mat;
        }

        ring.SetActive(false);
        return ring.transform;
    }

    private void UpdateAuras(float dt)
    {
        SetAuraState(BoosterType.Speed, IsSpeedActive, 180f, dt);
        SetAuraState(BoosterType.Phase, IsPhaseActive, -120f, dt);
        SetAuraState(BoosterType.Magnet, IsMagnetActive, 140f, dt);
    }

    private void SetAuraState(BoosterType type, bool active, float spinSpeed, float dt)
    {
        if (!auraRings.TryGetValue(type, out Transform ring) || ring == null) return;

        if (ring.gameObject.activeSelf != active)
            ring.gameObject.SetActive(active);

        if (active && dt > 0f)
            ring.Rotate(0f, spinSpeed * dt, 0f, Space.Self);
    }
}
