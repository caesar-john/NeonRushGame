using UnityEngine;

// Koin visual desainer dibuat bisa diambil tanpa mengandalkan trigger fisika.
// Posisi pemain dicek tiap frame, jadi koin tetap terambil walau collider
// pemain/koin berukuran tidak lazim atau trigger tidak sempat berbunyi.
[AddComponentMenu("Neon Rush/Integration/Coin Pickup")]
public class NeonCoinPickup : MonoBehaviour
{
    [SerializeField] private int coinValue = 1;
    [SerializeField] private float collectRadius = 5f;
    [SerializeField] private float boundsReach = 1.5f;
    [SerializeField] private float rotateSpeed = 125f;
    [SerializeField] private float bobAmplitude = 0.22f;
    [SerializeField] private float bobSpeed = 3.2f;
    [SerializeField] private bool resetPoseOnEnable = false;

    private static Transform cachedPlayer;

    private bool collected;
    private bool magnetized;
    private Vector3 startLocalPosition;
    private Quaternion startLocalRotation;
    private bool hasStartPose;
    private float bobPhase;

    public int CoinValue
    {
        get { return coinValue; }
        set { coinValue = value; }
    }

    /// <summary>
    /// Atur jarak ambil koin dari luar script (mis. adapter scene).
    /// </summary>
    public void Configure(float radius, float extraBoundsReach = 1.5f)
    {
        if (radius > 0f) collectRadius = radius;
        if (extraBoundsReach > 0f) boundsReach = extraBoundsReach;
    }

    public void ConfigurePoseReset(bool resetOnEnable)
    {
        resetPoseOnEnable = resetOnEnable;
    }

    private void Awake()
    {
        startLocalPosition = transform.localPosition;
        startLocalRotation = transform.localRotation;
        hasStartPose = true;
        bobPhase = (transform.position.x + transform.position.z) * 0.25f;
    }

    private void OnEnable()
    {
        collected = false;
        magnetized = false;
        if (resetPoseOnEnable && hasStartPose)
        {
            transform.localPosition = startLocalPosition;
            transform.localRotation = startLocalRotation;
        }
        else
        {
            startLocalPosition = transform.localPosition;
            hasStartPose = true;
        }
        bobPhase = (transform.position.x + transform.position.z) * 0.25f;
    }

    private void Update()
    {
        if (collected) return;

        transform.Rotate(0f, rotateSpeed * Time.deltaTime, 0f, Space.World);

        GameManager gm = GameManager.Instance;
        if (gm != null && !gm.IsPlaying) return;

        Transform player = ResolvePlayer();
        if (player == null) return;

        PullTowardMagnet(player, gm);

        if (!magnetized && hasStartPose && bobAmplitude > 0.001f)
        {
            Vector3 p = startLocalPosition;
            p.y += Mathf.Sin(Time.time * bobSpeed + bobPhase) * bobAmplitude;
            transform.localPosition = p;
        }

        if (IsInReach(player))
            Collect();
    }

    private void PullTowardMagnet(Transform player, GameManager gm)
    {
        PlayerBoosterController booster = PlayerBoosterController.ActiveInstance;
        if (booster == null) booster = player.GetComponent<PlayerBoosterController>();
        if (booster == null || !booster.IsMagnetActive) return;

        Vector3 target = player.position + Vector3.up * 1.3f;
        float radius = booster.MagnetRadius;
        float sqrDist = (target - transform.position).sqrMagnitude;

        if (!magnetized && sqrDist > radius * radius) return;

        magnetized = true;
        float pullSpeed = Mathf.Max(booster.MagnetPullSpeed, gm != null ? gm.Speed * 2.8f : 55f);
        transform.position = Vector3.MoveTowards(transform.position, target, pullSpeed * Time.deltaTime);
    }

    // Koin harus tetap terambil walau posisi Y pemain dan koin berbeda
    // (mis. koin digantung lebih tinggi atau pemain sedang melompat),
    // jadi jarak dihitung dengan sumbu Y yang ditekan.
    private bool IsInReach(Transform player)
    {
        Vector3 delta = player.position - transform.position;
        delta.y *= 0.35f;
        if (delta.sqrMagnitude <= collectRadius * collectRadius) return true;

        Collider playerCollider = player.GetComponent<Collider>();
        if (playerCollider != null)
        {
            float sqrDistance = playerCollider.bounds.SqrDistance(transform.position);
            if (sqrDistance <= boundsReach * boundsReach) return true;
        }

        return false;
    }

    private void Collect()
    {
        collected = true;

        if (GameManager.Instance != null)
            GameManager.Instance.CollectCoin(coinValue);
        else
            Debug.LogWarning("[NeonCoinPickup] GameManager tidak ditemukan, koin tidak dihitung.", this);

        AudioManager.PlaySfx(SfxId.Coin);
        NeonVfxFactory.SpawnCoinPickupBurst(transform.position);

        if (PoolManager.Instance != null && GetComponent<PooledObject>() != null)
            PoolManager.Despawn(gameObject);
        else
            gameObject.SetActive(false);
    }

    private static Transform ResolvePlayer()
    {
        GameManager manager = GameManager.Instance;
        if (manager != null && manager.Player != null)
        {
            cachedPlayer = manager.Player;
            return cachedPlayer;
        }

        if (cachedPlayer != null) return cachedPlayer;

        GameObject found = GameObject.FindGameObjectWithTag("Player");
        if (found != null) cachedPlayer = found.transform;

        return cachedPlayer;
    }
}
