using System;
using System.Collections.Generic;
using UnityEngine;

public class ObstacleSpawner : MonoBehaviour
{
    public enum SpawnAxis
    {
        PositiveZ,
        NegativeX
    }

    [Serializable]
    public class ObstacleType
    {
        public GameObject prefab;
        [Min(0f)] public float weight = 1f;
    }

    [Header("Referensi")]
    [SerializeField] private Transform player;
    [SerializeField] private ObstacleType[] obstacleTypes = new ObstacleType[0];

    [Header("Arah & Jalur")]
    [SerializeField] private SpawnAxis spawnAxis = SpawnAxis.PositiveZ;
    [SerializeField] private float laneWidth = 3f;
    [Range(1, 2)] [SerializeField] private int maxBlockedLanes = 2;

    [Header("Jarak Spawn")]
    [SerializeField] private float firstObstacleDistance = 35f;
    [SerializeField] private float spawnAheadDistance = 70f;
    [SerializeField] private float minGap = 16f;
    [SerializeField] private float maxGap = 30f;
    [SerializeField] private float despawnBehindDistance = 20f;

    private readonly List<GameObject> activeObstacles = new List<GameObject>();
    private readonly int[] laneBuffer = { 0, 1, 2 };
    private float nextSpawnCoord;
    private bool initialized;
    private bool configuredAtRuntime;

    public void ConfigureRuntime(
        Transform targetPlayer,
        GameObject[] prefabs,
        SpawnAxis axis,
        float laneDistance,
        int maxBlocked,
        float firstDistance,
        float aheadDistance,
        float minSpacing,
        float maxSpacing,
        float behindDistance)
    {
        player = targetPlayer;
        spawnAxis = axis;
        laneWidth = laneDistance;
        maxBlockedLanes = Mathf.Clamp(maxBlocked, 1, 2);
        firstObstacleDistance = firstDistance;
        spawnAheadDistance = aheadDistance;
        minGap = minSpacing;
        maxGap = maxSpacing;
        despawnBehindDistance = behindDistance;

        if (prefabs != null && prefabs.Length > 0)
        {
            obstacleTypes = new ObstacleType[prefabs.Length];
            for (int i = 0; i < prefabs.Length; i++)
                obstacleTypes[i] = new ObstacleType { prefab = prefabs[i], weight = 1f };
        }

        configuredAtRuntime = true;
        enabled = true;

        ClearActiveObstacles();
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
            Debug.LogError("[ObstacleSpawner] Player belum di-assign.", this);
            enabled = false;
            return;
        }
        if (obstacleTypes == null || obstacleTypes.Length == 0)
        {
            Debug.LogError("[ObstacleSpawner] Daftar prefab rintangan masih kosong.", this);
            enabled = false;
            return;
        }

        nextSpawnCoord = GetForwardCoord(player.position) + GetDirectionSign() * firstObstacleDistance;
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

    private void FillAhead()
    {
        float dir = GetDirectionSign();
        float limit = GetForwardCoord(player.position) + dir * spawnAheadDistance;
        int guard = 0;
        bool spawnedAny = false;

        while (((dir > 0f && nextSpawnCoord <= limit) || (dir < 0f && nextSpawnCoord >= limit)) && guard++ < 100)
        {
            SpawnGroup(nextSpawnCoord);
            nextSpawnCoord += dir * UnityEngine.Random.Range(minGap, maxGap);
            spawnedAny = true;
        }

        if (spawnedAny) Physics.SyncTransforms();
    }

    private void SpawnGroup(float coord)
    {
        int blocked = UnityEngine.Random.Range(1, maxBlockedLanes + 1);

        laneBuffer[0] = 0;
        laneBuffer[1] = 1;
        laneBuffer[2] = 2;
        Shuffle(laneBuffer);

        for (int i = 0; i < blocked; i++)
        {
            GameObject prefab = PickPrefab();
            if (prefab == null) continue;

            float lateral = (laneBuffer[i] - 1) * laneWidth;
            Vector3 basePos = prefab.transform.position;
            Vector3 spawnPos = spawnAxis == SpawnAxis.NegativeX
                ? new Vector3(coord, basePos.y, lateral)
                : new Vector3(lateral, basePos.y, coord);

            GameObject obstacle = PoolManager.Spawn(
                prefab,
                spawnPos,
                prefab.transform.rotation,
                transform);

            if (obstacle != null) activeObstacles.Add(obstacle);
        }
    }

    private GameObject PickPrefab()
    {
        float total = 0f;
        for (int i = 0; i < obstacleTypes.Length; i++)
            total += Mathf.Max(0f, obstacleTypes[i].weight);

        if (total <= 0f) return obstacleTypes[0].prefab;

        float roll = UnityEngine.Random.Range(0f, total);
        float sum = 0f;

        for (int i = 0; i < obstacleTypes.Length; i++)
        {
            sum += Mathf.Max(0f, obstacleTypes[i].weight);
            if (roll <= sum) return obstacleTypes[i].prefab;
        }

        return obstacleTypes[obstacleTypes.Length - 1].prefab;
    }

    private void RecycleBehind()
    {
        float playerCoord = GetForwardCoord(player.position);
        float dir = GetDirectionSign();

        for (int i = activeObstacles.Count - 1; i >= 0; i--)
        {
            GameObject go = activeObstacles[i];

            if (go == null || !go.activeInHierarchy)
            {
                activeObstacles.RemoveAt(i);
                continue;
            }

            float objCoord = GetForwardCoord(go.transform.position);
            bool isBehind = dir > 0f
                ? objCoord < playerCoord - despawnBehindDistance
                : objCoord > playerCoord + despawnBehindDistance;

            if (isBehind)
            {
                PoolManager.Despawn(go);
                activeObstacles.RemoveAt(i);
            }
        }
    }

    private void ClearActiveObstacles()
    {
        for (int i = activeObstacles.Count - 1; i >= 0; i--)
        {
            if (activeObstacles[i] != null) PoolManager.Despawn(activeObstacles[i]);
        }
        activeObstacles.Clear();
    }

    private static void Shuffle(int[] values)
    {
        for (int i = values.Length - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            int temp = values[i];
            values[i] = values[j];
            values[j] = temp;
        }
    }
}
