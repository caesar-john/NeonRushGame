using System;
using System.Collections.Generic;
using UnityEngine;

public enum CoinPattern
{
    Straight,
    Zigzag,
    Arc,
    DoubleLane
}

public class CoinSpawner : MonoBehaviour
{
    public enum SpawnAxis
    {
        PositiveZ,
        NegativeX
    }

    [Serializable]
    public class PatternSettings
    {
        public CoinPattern pattern = CoinPattern.Straight;
        [Min(0f)] public float weight = 1f;
    }

    [Header("Referensi")]
    [SerializeField] private Transform player;
    [SerializeField] private GameObject coinPrefab;
    [Tooltip("Layer tempat prefab rintangan berada, agar koin tidak menimpa rintangan.")]
    [SerializeField] private LayerMask obstacleLayerMask;

    [Header("Arah & Jalur")]
    [SerializeField] private SpawnAxis spawnAxis = SpawnAxis.PositiveZ;
    [SerializeField] private float laneWidth = 3f;
    [SerializeField] private float coinHeight = 1.1f;

    [Header("Pola")]
    [SerializeField]
    private PatternSettings[] patterns =
    {
        new PatternSettings { pattern = CoinPattern.Straight, weight = 1f },
        new PatternSettings { pattern = CoinPattern.Zigzag, weight = 1f },
        new PatternSettings { pattern = CoinPattern.Arc, weight = 1f },
        new PatternSettings { pattern = CoinPattern.DoubleLane, weight = 0.7f }
    };

    [SerializeField] private int minCoins = 5;
    [SerializeField] private int maxCoins = 8;
    [SerializeField] private float coinSpacing = 2.5f;
    [SerializeField] private float arcHeight = 0.35f;

    [Header("Jarak Spawn")]
    [SerializeField] private float firstPatternDistance = 25f;
    [SerializeField] private float spawnAheadDistance = 60f;
    [SerializeField] private float minPatternGap = 10f;
    [SerializeField] private float maxPatternGap = 18f;
    [SerializeField] private float despawnBehindDistance = 15f;
    [SerializeField] private float obstacleCheckRadius = 0.45f;

    private readonly List<GameObject> activeCoins = new List<GameObject>();
    private float nextPatternCoord;
    private bool initialized;
    private bool configuredAtRuntime;

    public void ConfigureRuntime(
        Transform targetPlayer,
        GameObject prefab,
        SpawnAxis axis,
        float laneDistance,
        float baseHeight,
        float spacing,
        float arcLift,
        float firstDistance,
        float aheadDistance,
        float minGap,
        float maxGap,
        float behindDistance,
        LayerMask obstacleMask,
        float checkRadius)
    {
        player = targetPlayer;
        coinPrefab = prefab;
        spawnAxis = axis;
        laneWidth = laneDistance;
        coinHeight = baseHeight;
        coinSpacing = spacing;
        arcHeight = arcLift;
        firstPatternDistance = firstDistance;
        spawnAheadDistance = aheadDistance;
        minPatternGap = minGap;
        maxPatternGap = maxGap;
        despawnBehindDistance = behindDistance;
        obstacleLayerMask = obstacleMask;
        obstacleCheckRadius = checkRadius;
        patterns = new[]
        {
            new PatternSettings { pattern = CoinPattern.Straight, weight = 1f },
            new PatternSettings { pattern = CoinPattern.Zigzag, weight = 1f },
            new PatternSettings { pattern = CoinPattern.Arc, weight = 1f },
            new PatternSettings { pattern = CoinPattern.DoubleLane, weight = 0.75f }
        };
        configuredAtRuntime = true;
        enabled = true;

        ClearActiveCoins();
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
            Debug.LogError("[CoinSpawner] Player belum di-assign.", this);
            enabled = false;
            return;
        }
        if (coinPrefab == null)
        {
            Debug.LogError("[CoinSpawner] Prefab koin masih kosong.", this);
            enabled = false;
            return;
        }

        nextPatternCoord = GetForwardCoord(player.position) + GetDirectionSign() * firstPatternDistance;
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

    private void FillAhead()
    {
        float dir = GetDirectionSign();
        float limit = GetForwardCoord(player.position) + dir * spawnAheadDistance;
        int guard = 0;

        while (((dir > 0f && nextPatternCoord <= limit) || (dir < 0f && nextPatternCoord >= limit)) && guard++ < 100)
        {
            SpawnPattern(nextPatternCoord);
        }
    }

    private void SpawnPattern(float startCoord)
    {
        float dir = GetDirectionSign();
        CoinPattern pattern = PickPattern();
        int count = UnityEngine.Random.Range(minCoins, maxCoins + 1);
        int lane = UnityEngine.Random.Range(0, 3);
        int secondLane = (lane + UnityEngine.Random.Range(1, 3)) % 3;
        int direction = UnityEngine.Random.value < 0.5f ? -1 : 1;

        for (int i = 0; i < count; i++)
        {
            float coord = startCoord + dir * (i * coinSpacing);
            float y = coinHeight;

            switch (pattern)
            {
                case CoinPattern.Zigzag:
                    if (i > 0 && i % 2 == 0)
                    {
                        if (lane + direction < 0 || lane + direction > 2) direction = -direction;
                        lane += direction;
                    }
                    TrySpawnSingleCoin(coord, lane, y);
                    break;

                case CoinPattern.Arc:
                    float t = count > 1 ? (float)i / (count - 1) : 0f;
                    y = coinHeight + Mathf.Sin(t * Mathf.PI) * arcHeight;
                    TrySpawnSingleCoin(coord, lane, y);
                    break;

                case CoinPattern.DoubleLane:
                    TrySpawnSingleCoin(coord, lane, y);
                    if (i % 2 == 0) TrySpawnSingleCoin(coord, secondLane, y);
                    break;

                default:
                    TrySpawnSingleCoin(coord, lane, y);
                    break;
            }
        }

        float patternLength = (count - 1) * coinSpacing;
        float gap = UnityEngine.Random.Range(minPatternGap, maxPatternGap);
        nextPatternCoord = startCoord + dir * (patternLength + gap);
    }

    private void TrySpawnSingleCoin(float forwardCoord, int lane, float y)
    {
        Vector3 position = BuildWorldPosition(forwardCoord, lane, y);

        if (obstacleLayerMask != 0 &&
            Physics.CheckSphere(position, obstacleCheckRadius, obstacleLayerMask, QueryTriggerInteraction.Collide))
        {
            return;
        }

        Quaternion rot = coinPrefab.transform.rotation;
        GameObject coin = PoolManager.Spawn(coinPrefab, position, rot, transform);
        if (coin != null)
        {
            if (!coin.activeSelf) coin.SetActive(true);
            activeCoins.Add(coin);
        }
    }

    private CoinPattern PickPattern()
    {
        if (patterns == null || patterns.Length == 0) return CoinPattern.Straight;

        float total = 0f;
        for (int i = 0; i < patterns.Length; i++)
            total += Mathf.Max(0f, patterns[i].weight);

        if (total <= 0f) return patterns[0].pattern;

        float roll = UnityEngine.Random.Range(0f, total);
        float sum = 0f;

        for (int i = 0; i < patterns.Length; i++)
        {
            sum += Mathf.Max(0f, patterns[i].weight);
            if (roll <= sum) return patterns[i].pattern;
        }

        return patterns[patterns.Length - 1].pattern;
    }

    private void RecycleBehind()
    {
        float playerCoord = GetForwardCoord(player.position);
        float dir = GetDirectionSign();

        for (int i = activeCoins.Count - 1; i >= 0; i--)
        {
            GameObject coin = activeCoins[i];

            if (coin == null || !coin.activeInHierarchy)
            {
                activeCoins.RemoveAt(i);
                continue;
            }

            float coinCoord = GetForwardCoord(coin.transform.position);
            bool isBehind = dir > 0f
                ? coinCoord < playerCoord - despawnBehindDistance
                : coinCoord > playerCoord + despawnBehindDistance;

            if (isBehind)
            {
                PoolManager.Despawn(coin);
                activeCoins.RemoveAt(i);
            }
        }
    }

    private void ClearActiveCoins()
    {
        for (int i = activeCoins.Count - 1; i >= 0; i--)
        {
            if (activeCoins[i] != null) PoolManager.Despawn(activeCoins[i]);
        }
        activeCoins.Clear();
    }
}
