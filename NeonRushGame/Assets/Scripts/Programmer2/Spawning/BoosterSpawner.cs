using System.Collections.Generic;
using UnityEngine;

[AddComponentMenu("Neon Rush/Spawning/Booster Spawner")]
public class BoosterSpawner : MonoBehaviour
{
    public enum SpawnAxis
    {
        PositiveZ,
        NegativeX
    }

    [Header("Referensi")]
    [SerializeField] private Transform player;
    [SerializeField] private LayerMask obstacleLayerMask;

    [Header("Arah & Jalur")]
    [SerializeField] private SpawnAxis spawnAxis = SpawnAxis.NegativeX;
    [SerializeField] private float laneWidth = 12f;
    [SerializeField] private float spawnHeight = 2.1f;
    [SerializeField] private float boosterScale = 2.2f;
    [SerializeField] private float collectRadius = 5.5f;

    [Header("Booster Awal")]
    [SerializeField] private bool spawnStarterPack = false;
    [SerializeField] private float startBoosterFirstDistance = 24f;
    [SerializeField] private float startBoosterSpacing = 14f;

    [Header("Spawn Random Jarang")]
    [SerializeField] private float firstRandomMinDistance = 70f;
    [SerializeField] private float firstRandomMaxDistance = 130f;
    [SerializeField] private float spawnAheadDistance = 380f;
    [SerializeField] private float minGap = 165f;
    [SerializeField] private float maxGap = 270f;
    [Range(0.1f, 1f)] [SerializeField] private float spawnChance = 0.65f;
    [SerializeField] private int maxConsecutiveSkips = 1;
    [SerializeField] private float despawnBehindDistance = 25f;
    [SerializeField] private float obstacleCheckRadius = 3f;

    private readonly List<GameObject> activeBoosters = new List<GameObject>();
    private readonly Queue<GameObject> pool = new Queue<GameObject>();
    private float nextSpawnCoord;
    private int consecutiveSkips;
    private bool initialized;
    private bool configuredAtRuntime;

    public void ConfigureRuntime(
        Transform targetPlayer,
        SpawnAxis axis,
        float laneDistance,
        float height,
        float visualScale,
        float pickupRadius,
        float firstMinDistance,
        float firstMaxDistance,
        float aheadDistance,
        float minRandomGap,
        float maxRandomGap,
        float spawnProbability,
        float behindDistance,
        LayerMask obstacleMask,
        bool includeStarterPack = false)
    {
        player = targetPlayer;
        spawnAxis = axis;
        laneWidth = laneDistance;
        spawnHeight = height;
        boosterScale = visualScale;
        collectRadius = pickupRadius;
        firstRandomMinDistance = Mathf.Max(10f, firstMinDistance);
        firstRandomMaxDistance = Mathf.Max(firstRandomMinDistance, firstMaxDistance);
        spawnAheadDistance = aheadDistance;
        minGap = minRandomGap;
        maxGap = Mathf.Max(minGap, maxRandomGap);
        spawnChance = Mathf.Clamp(spawnProbability, 0.1f, 1f);
        despawnBehindDistance = behindDistance;
        obstacleLayerMask = obstacleMask;
        spawnStarterPack = includeStarterPack;
        configuredAtRuntime = true;
        enabled = true;

        ClearAllBoosters();
        InitializeSpawner();
    }

    private void Start()
    {
        if (configuredAtRuntime && initialized) return;
        InitializeSpawner();
    }

    private void InitializeSpawner()
    {
        if (player == null && GameManager.Instance != null) player = GameManager.Instance.Player;
        if (player == null)
        {
            Debug.LogError("[BoosterSpawner] Player belum di-assign.", this);
            enabled = false;
            return;
        }

        float startCoord = GetForwardCoord(player.position);
        float dir = GetDirectionSign();
        consecutiveSkips = 0;

        if (spawnStarterPack)
        {
            SpawnInitialStarterBoosters(startCoord);
            float lastStarterDistance = startBoosterFirstDistance + startBoosterSpacing * 2f;
            nextSpawnCoord = startCoord + dir * (lastStarterDistance + UnityEngine.Random.Range(minGap, maxGap));
        }
        else
        {
            float firstDistance = UnityEngine.Random.Range(firstRandomMinDistance, firstRandomMaxDistance);
            nextSpawnCoord = startCoord + dir * firstDistance;
        }

        initialized = true;
        FillAhead();
    }

    private void Update()
    {
        if (!initialized || player == null) return;

        if (GameManager.Instance != null && !GameManager.Instance.IsPlaying)
        {
            RecycleBehind();
            return;
        }

        FillAhead();
        RecycleBehind();
    }

    private void SpawnInitialStarterBoosters(float startCoord)
    {
        // 3 jenis booster diletakkan dekat start agar langsung terlihat dan bisa dicoba:
        // 1. Speed (Biru), 2. Tembus/Phase (Abu-abu), 3. Magnet (Hijau)
        BoosterType[] starterTypes = { BoosterType.Speed, BoosterType.Phase, BoosterType.Magnet };
        int[] starterLanes = { 0, 1, 2 };
        float dir = GetDirectionSign();

        for (int i = 0; i < starterTypes.Length; i++)
        {
            float distance = startBoosterFirstDistance + i * startBoosterSpacing;
            float coord = startCoord + dir * distance;
            SpawnBoosterAt(coord, starterLanes[i], starterTypes[i]);
        }
    }

    private void FillAhead()
    {
        float dir = GetDirectionSign();
        float limit = GetForwardCoord(player.position) + dir * spawnAheadDistance;
        int guard = 0;

        while (((dir > 0f && nextSpawnCoord <= limit) || (dir < 0f && nextSpawnCoord >= limit)) && guard++ < 50)
        {
            bool forceSpawn = activeBoosters.Count == 0 || consecutiveSkips >= maxConsecutiveSkips;
            if (forceSpawn || UnityEngine.Random.value <= spawnChance)
            {
                SpawnRandomBooster(nextSpawnCoord);
                consecutiveSkips = 0;
            }
            else
            {
                consecutiveSkips++;
            }

            nextSpawnCoord += dir * UnityEngine.Random.Range(minGap, maxGap);
        }
    }

    private void SpawnRandomBooster(float coord)
    {
        BoosterType type = (BoosterType)UnityEngine.Random.Range(0, 3);
        int startLane = UnityEngine.Random.Range(0, 3);

        // Cari jalur yang tidak menumpuk di dalam hazard
        for (int attempt = 0; attempt < 3; attempt++)
        {
            int lane = (startLane + attempt) % 3;
            Vector3 candidate = BuildWorldPosition(coord, lane, spawnHeight);

            if (obstacleLayerMask != 0 &&
                Physics.CheckSphere(candidate, obstacleCheckRadius, obstacleLayerMask, QueryTriggerInteraction.Collide))
            {
                continue;
            }

            SpawnBoosterAt(coord, lane, type);
            return;
        }

        // Fallback jika semua jalur sedang terhalang di koordinat itu: geser sedikit ke depan
        SpawnBoosterAt(coord + GetDirectionSign() * 8f, startLane, type);
    }

    private void SpawnBoosterAt(float forwardCoord, int lane, BoosterType type)
    {
        GameObject go = GetFromPool();
        go.name = "Booster_" + type;
        go.transform.SetParent(transform, false);
        go.transform.position = BuildWorldPosition(forwardCoord, lane, spawnHeight);
        go.transform.rotation = Quaternion.identity;

        BoosterItem item = go.GetComponent<BoosterItem>();
        if (item == null) item = go.AddComponent<BoosterItem>();
        item.Configure(type, boosterScale, collectRadius);

        go.SetActive(true);
        activeBoosters.Add(go);
    }

    private GameObject GetFromPool()
    {
        while (pool.Count > 0)
        {
            GameObject pooled = pool.Dequeue();
            if (pooled != null) return pooled;
        }

        GameObject go = new GameObject("BoosterItem");
        go.SetActive(false);
        go.AddComponent<BoosterItem>();
        return go;
    }

    private void ReturnToPool(GameObject go)
    {
        if (go == null) return;
        go.SetActive(false);
        go.transform.SetParent(transform, false);
        pool.Enqueue(go);
    }

    private void RecycleBehind()
    {
        float playerCoord = GetForwardCoord(player.position);
        float dir = GetDirectionSign();

        for (int i = activeBoosters.Count - 1; i >= 0; i--)
        {
            GameObject go = activeBoosters[i];
            if (go == null)
            {
                activeBoosters.RemoveAt(i);
                continue;
            }

            if (!go.activeInHierarchy)
            {
                activeBoosters.RemoveAt(i);
                ReturnToPool(go);
                continue;
            }

            float objCoord = GetForwardCoord(go.transform.position);
            bool isBehind = dir > 0f
                ? objCoord < playerCoord - despawnBehindDistance
                : objCoord > playerCoord + despawnBehindDistance;

            if (isBehind)
            {
                activeBoosters.RemoveAt(i);
                ReturnToPool(go);
            }
        }
    }

    private void ClearAllBoosters()
    {
        for (int i = activeBoosters.Count - 1; i >= 0; i--)
        {
            ReturnToPool(activeBoosters[i]);
        }
        activeBoosters.Clear();
    }

    private float GetForwardCoord(Vector3 pos)
    {
        return spawnAxis == SpawnAxis.NegativeX ? pos.x : pos.z;
    }

    private float GetDirectionSign()
    {
        return spawnAxis == SpawnAxis.NegativeX ? -1f : 1f;
    }

    private Vector3 BuildWorldPosition(float forwardCoord, int lane, float height)
    {
        float lateral = (lane - 1) * laneWidth;
        if (spawnAxis == SpawnAxis.NegativeX)
            return new Vector3(forwardCoord, height, lateral);

        return new Vector3(lateral, height, forwardCoord);
    }
}
