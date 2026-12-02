using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Map desainer di scene "Game" berjalan di sumbu X negatif. Skrip ini
// menyatukan seluruh sistem gameplay & visual saat runtime tanpa mengubah scene rekan:
// - Visual cyberpunk URP (NeonAtmosphereRig + NeonEnvironmentEnricher + Gapura)
// - Parallax 3D multi-layer (Midground, Background, FarSkyline)
// - Tiling segmen jalan tanpa batas
// - Random obstacle spawner (3 varian hazard neon 3D: Laser Gate, Cyber Barricade, Plasma Pylon)
// - Random coin spawner (Straight, Zigzag, Arc, DoubleLane)
// - 3 item booster (Speed biru, Tembus/Phase abu-abu, Magnet hijau) + BoosterHUD
[AddComponentMenu("Neon Rush/Integration/Game Scene Adapter")]
public class NeonGameSceneAdapter : MonoBehaviour
{
    private const string SceneName = "Game";
    private const string LegacySceneName = "GameNeonCity";
    private const string EnvironmentName = "Environment";
    private const string CoinMarkerName = "coin";
    private const string CoinVisualPrefix = "Coin_Gold_Lightning";
    private const string FloorName = "FloorCollider";
    private const string TilesName = "Tiles";

    private const float CoinHeight = 1.6f;
    private const float CoinCollectRadius = 5f;
    private const float CoinSpacing = 5.5f;
    private const float CoinArcHeight = 2.4f;
    private const float PlayerJumpForce = 10f;

    private const float FloorLength = 20000f;
    private const float FloorWidth = 90f;
    private const float FloorThickness = 0.4f;
    private const float FloorCenterY = 0.3f;

    private const string HazardName = "NeonHazard";
    private const float HazardFirstDistance = 74f;
    private const float HazardMinGap = 45f;
    private const float HazardMaxGap = 76f;
    private const float HazardHeight = 2.6f;
    private const float HazardLength = 4f;
    private const float HazardDepth = 8f;
    private const float LaneDistance = 12f;

    // Hazard dekorasi milik desainer (barrier, mobil, laser) hanya diaktifkan
    // kalau masih masuk akal untuk dilompati. Rintangan yang lebih tinggi dari
    // ini tidak bisa dilewati dengan lompat standar sehingga dibiarkan sebagai
    // hiasan kota agar run tetap bisa diselesaikan.
    private const float MaxJumpableHazardHeight = 4.5f;
    private const float MaxDecorativeHazardWidth = 30f;
    private const float FloorTopY = FloorCenterY + FloorThickness * 0.5f;

    private const float BoosterHeight = 2.1f;
    private const float BoosterScale = 2.2f;
    private const float BoosterCollectRadius = 5.5f;
    private const float BoosterFirstMinDistance = 70f;
    private const float BoosterFirstMaxDistance = 130f;
    private const float BoosterAheadDistance = 380f;
    private const float BoosterMinGap = 165f;
    private const float BoosterMaxGap = 270f;
    private const float BoosterSpawnChance = 0.65f;
    private const float RoadCorridorHalfWidth = 18f;
    private const float MinDecorativeHazardDepthX = 0.9f;

    private const int SegmentCopies = 2;
    private const float SegmentBehindBuffer = 40f;

    private sealed class Segment
    {
        public Transform root;
        public float minX;
        public float maxX;
    }

    private static bool bootstrapped;

    private readonly List<Segment> segments = new List<Segment>();
    private float segmentLength;
    private int rearIndex;
    private int frontIndex;
    private Transform followPlayer;
    private bool tiling;
    private GameObject coinTemplate;
    private GameObject[] hazardTemplates;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (bootstrapped) return;
        bootstrapped = true;

        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid() || !scene.isLoaded) return;
        if (scene.name != SceneName) return;
        if (FindAnyObjectByType<NeonGameSceneAdapter>() != null) return;

        GameObject host = new GameObject("NeonGameSceneAdapter");
        // Kalau scene Game dimuat additif dari scene lain, GameObject baru
        // otomatis masuk ke scene aktif. Pindahkan ke scene Game agar tidak
        // ikut hancur saat scene lama dibuang.
        SceneManager.MoveGameObjectToScene(host, scene);
        host.AddComponent<NeonGameSceneAdapter>();
    }

    private void Awake()
    {
        // Dijalankan segera saat scene Game termuat, sebelum alur lama sempat
        // mengubah kamera/lantai (urutan Start bisa lebih lambat).
        TakeOver();
        DisableLegacySpawners(gameObject.scene);
    }

    private void Start()
    {
        Scene scene = gameObject.scene;

        GameObject environment = FindSceneObject(scene, EnvironmentName);
        if (environment == null)
        {
            Debug.LogWarning("[NeonGameSceneAdapter] Root 'Environment' tidak ditemukan di scene " + SceneName + ".", this);
            return;
        }

        EnsureFloor(scene);
        RunProgress.SetAxis(0);

        followPlayer = ResolvePlayer();
        Vector3 spawnPoint = followPlayer != null ? followPlayer.position : Vector3.zero;

        if (followPlayer != null)
        {
            NeonRunnerCamera.Install(followPlayer);
            TunePlayer(followPlayer);
            PlayerBoosterController.EnsureOnPlayer(followPlayer);

            // Pasang efek suara kejadian pemain tanpa mengubah skrip milik P1.
            if (followPlayer.GetComponent<NeonPlayerSfx>() == null)
                followPlayer.gameObject.AddComponent<NeonPlayerSfx>();

            // SFX geser menunggu status slide dari skrip P1 (tanpa membuat mekanik slide).
            if (followPlayer.GetComponent<NeonSlideSfx>() == null)
                followPlayer.gameObject.AddComponent<NeonSlideSfx>();

            Debug.Log("[NeonGameSceneAdapter] Player awal " + spawnPoint + ", rotasi " + followPlayer.eulerAngles +
                      ". Kamera chase & booster controller dipasang.", this);
        }

        int obstacleLayer = ResolveObstacleLayer();
        LayerMask obstacleMask = obstacleLayer >= 0 ? (1 << obstacleLayer) : 0;

        DisableDecorativeHazardsAndProps(scene, environment.transform, obstacleLayer);

        float roadMinX;
        float roadMaxX;
        if (!MeasureRoadX(environment.transform, out roadMinX, out roadMaxX))
        {
            roadMinX = spawnPoint.x - 220f;
            roadMaxX = spawnPoint.x + 380f;
        }

        // Pasang atmosfer URP (Bloom, Fog, Tonemapping) dan perkuat visual kota neon + Gapura + kilau koin.
        NeonAtmosphereRig.Install(scene);
        BuildNeonRoadAssets(environment.transform, spawnPoint, roadMinX, roadMaxX);

        // Pasang Parallax 3D setelah NeonEnvironmentEnricher dan sebelum BeginTiling,
        // supaya gedung midground/background beserta aksen neonnya bergerak dengan kecepatan berbeda.
        if (followPlayer != null)
            NeonParallaxController.Install(environment.transform, followPlayer, roadMinX, roadMaxX);

        PrepareStaticCoinsAndTemplate(environment.transform);
        SetupRandomObstacleSpawner(scene, obstacleLayer);
        Physics.SyncTransforms();
        SetupRandomCoinSpawner(scene, obstacleMask);
        SetupBoosterSpawner(scene, obstacleMask);
        InstallBoosterHud(scene);

        BeginTiling(environment.transform);
    }

    // Collider pemain di scene desainer sangat tinggi (mengikuti model karakter
    // yang di-scale 3x). Akibatnya lompatan standar (jumpForce 8) tidak pernah
    // cukup untuk melewati rintangan. Nilai lompat dinaikkan di sini supaya
    // karakter benar-benar bisa melompati hazard tanpa mengubah scene.
    private static void TunePlayer(Transform player)
    {
        if (player == null) return;

        PlayerJump jump = player.GetComponent<PlayerJump>();
        if (jump != null)
        {
            jump.JumpForce = PlayerJumpForce;
        }

        // Lebar jalur map desainer adalah 12 m (marka & barrier ada di
        // z = -12, 0, +12). PlayerMovement masih membawa nilai 3 m dari
        // prototipe lama, sehingga pemain tidak pernah bisa pindah ke jalur
        // kiri/kanan dan hazard di sana selalu terlewat (tembus).
        PlayerMovement movement = player.GetComponent<PlayerMovement>();
        if (movement != null)
        {
            movement.SetLaneDistance(LaneDistance);
        }

        Rigidbody body = player.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.constraints |= RigidbodyConstraints.FreezeRotation;
        }

        AlignColliderToFloor(player);
    }

    // Collider pemain menjulur ke bawah permukaan jalan: dasar collider ada di
    // y = 0, sedangkan permukaan jalan (dan telapak kaki karakter) di y = 0.5.
    // Karena collider selalu terbenam, fisika mendorong pemain ke atas terus
    // menerus dan karakter terlihat melompat-lompat sendiri saat berlari.
    // Di sini collider digeser naik sampai dasarnya pas menempel di jalan.
    private static void AlignColliderToFloor(Transform player)
    {
        Collider collider = player.GetComponent<Collider>();
        if (collider == null) return;

        Physics.SyncTransforms();

        float floorTop = FloorCenterY + FloorThickness * 0.5f;
        float penetration = floorTop - collider.bounds.min.y;
        if (penetration <= 0.001f) return;

        if (collider is BoxCollider box)
            box.center += Vector3.up * penetration;
        else if (collider is CapsuleCollider capsule)
            capsule.center += Vector3.up * penetration;
        else if (collider is SphereCollider sphere)
            sphere.center += Vector3.up * penetration;

        Physics.SyncTransforms();
    }

    private static void DisableDecorativeHazardsAndProps(Scene scene, Transform environment, int obstacleLayer)
    {
        // 1. Matikan gerak/fisika dan collider padat pada mobil/barrier dekorasi
        //    agar mobil tetap di tempat (tidak jatuh menembus lantai) dan tidak
        //    menahan pemain secara fisik. Untuk barrier/mobil di jalur jalan yang
        //    belum dipasangi Hazard di scene, pasang Hazard otomatis agar tidak tembus
        //    ketika booster Tembus sedang tidak aktif.
        if (environment != null)
        {
            Transform[] children = environment.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                Transform child = children[i];
                if (child == null || child == environment) continue;
                string name = child.name;
                if (name.StartsWith("Plane", System.StringComparison.OrdinalIgnoreCase)) continue;
                if (name.StartsWith("Street_4Lane", System.StringComparison.OrdinalIgnoreCase)) continue;

                bool isRoadObstacle =
                    name.StartsWith("Barrier-", System.StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Scifi_WidthLaser", System.StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Tempra", System.StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("GranFury", System.StringComparison.OrdinalIgnoreCase);

                if (isRoadObstacle ||
                    name.StartsWith("hydrant", System.StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("StreetLight", System.StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Tree", System.StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Lane_Marking", System.StringComparison.OrdinalIgnoreCase))
                {
                    MonoBehaviour[] scripts = child.GetComponentsInChildren<MonoBehaviour>(true);
                    for (int s = 0; s < scripts.Length; s++)
                    {
                        if (scripts[s] != null && scripts[s].GetType().Name == "TrafficCar")
                            scripts[s].enabled = false;
                    }

                    Rigidbody[] bodies = child.GetComponentsInChildren<Rigidbody>(true);
                    for (int r = 0; r < bodies.Length; r++)
                    {
                        if (bodies[r] == null) continue;
                        bodies[r].linearVelocity = Vector3.zero;
                        bodies[r].angularVelocity = Vector3.zero;
                        bodies[r].useGravity = false;
                        bodies[r].isKinematic = true;
                    }

                    Collider[] cols = child.GetComponentsInChildren<Collider>(true);
                    for (int c = 0; c < cols.Length; c++)
                    {
                        if (cols[c] != null) cols[c].enabled = false;
                    }

                    if (isRoadObstacle &&
                        child.parent == environment &&
                        Mathf.Abs(child.position.z) <= RoadCorridorHalfWidth &&
                        child.GetComponentInChildren<Hazard>(true) == null)
                    {
                        child.gameObject.AddComponent<Hazard>();
                    }
                }
            }
        }

        // 2. Hidupkan kembali hazard jalan (barrier/mobil/laser) dengan satu trigger box
        //    seukuran visualnya. Sebelumnya hanya sebagian barrier di scene yang punya
        //    komponen Hazard sehingga sisanya selalu tembus walau booster sudah habis.
        PrepareDecorativeHazards(scene, obstacleLayer);
    }

    // Hazard dekorasi memakai collider asli yang kecil/kasar (bahkan ada yang
    // solid), jadi tidak bisa diandalkan. Di sini setiap hazard diberi satu
    // BoxCollider trigger di root yang mengikuti bounds renderer-nya, sehingga
    // tabrakan terjadi tepat saat pemain menyentuh rintangan yang terlihat.
    private static void PrepareDecorativeHazards(Scene scene, int obstacleLayer)
    {
        Hazard[] hazards = FindObjectsByType<Hazard>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int activated = 0;
        int scenery = 0;

        for (int i = 0; i < hazards.Length; i++)
        {
            Hazard hazard = hazards[i];
            if (hazard == null) continue;
            if (hazard.gameObject.scene != scene) continue;
            if (hazard.gameObject.name.StartsWith(HazardName, System.StringComparison.Ordinal)) continue;

            if (PrepareDecorativeHazard(hazard, obstacleLayer)) activated++;
            else scenery++;
        }

        Physics.SyncTransforms();

        if (activated > 0 || scenery > 0)
            Debug.Log("[NeonGameSceneAdapter] " + activated + " hazard dekorasi diaktifkan (trigger sesuai ukuran visual), " +
                      scenery + " dekorasi dibiarkan sebagai hiasan.", null);
    }

    private static bool PrepareDecorativeHazard(Hazard hazard, int obstacleLayer)
    {
        Transform root = hazard.transform;
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null) colliders[i].enabled = false;
        }

        if (!TryGetVisualBounds(root, out Bounds bounds))
        {
            hazard.enabled = false;
            return false;
        }

        float heightAboveFloor = bounds.max.y - FloorTopY;
        float widest = Mathf.Max(bounds.size.x, bounds.size.z);

        // Terlalu tinggi untuk dilompati (atau terlalu besar) = hiasan kota,
        // bukan rintangan. Ini mencegah game over yang tidak bisa dihindari.
        if (heightAboveFloor < 0.3f || heightAboveFloor > MaxJumpableHazardHeight || widest > MaxDecorativeHazardWidth)
        {
            hazard.enabled = false;
            return false;
        }

        if (obstacleLayer >= 0) root.gameObject.layer = obstacleLayer;

        BoxCollider box = root.GetComponent<BoxCollider>();
        if (box == null) box = root.gameObject.AddComponent<BoxCollider>();

        box.enabled = true;
        box.isTrigger = true;
        box.center = root.InverseTransformPoint(bounds.center);

        Vector3 worldSize = bounds.size;
        worldSize.x = Mathf.Max(worldSize.x, MinDecorativeHazardDepthX);
        Vector3 localSize = root.InverseTransformVector(worldSize);
        box.size = new Vector3(Mathf.Abs(localSize.x), Mathf.Abs(localSize.y), Mathf.Abs(localSize.z));

        hazard.enabled = true;
        return true;
    }

    private static bool TryGetVisualBounds(Transform root, out Bounds bounds)
    {
        bounds = new Bounds(root.position, Vector3.zero);
        bool found = false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled) continue;
            if (!renderer.gameObject.activeInHierarchy) continue;

            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return found;
    }

    private static void TakeOver()
    {
        NeonCityGameplay[] legacyDrivers = FindObjectsByType<NeonCityGameplay>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < legacyDrivers.Length; i++)
        {
            if (legacyDrivers[i] != null) Destroy(legacyDrivers[i].gameObject);
        }

        NeonCityCameraRig[] legacyRigs = FindObjectsByType<NeonCityCameraRig>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < legacyRigs.Length; i++)
        {
            if (legacyRigs[i] != null) legacyRigs[i].enabled = false;
        }

        Scene game = SceneManager.GetSceneByName(SceneName);
        Scene legacyScene = SceneManager.GetSceneByName(LegacySceneName);

        if (legacyScene.IsValid() && legacyScene.isLoaded)
        {
            if (SceneManager.GetActiveScene() == legacyScene && game.IsValid() && game.isLoaded)
                SceneManager.SetActiveScene(game);

            SceneManager.UnloadSceneAsync(legacyScene);
        }

        if (!game.IsValid() || !game.isLoaded) return;

        UIManager[] managers = FindObjectsByType<UIManager>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < managers.Length; i++)
        {
            if (managers[i] != null) managers[i].SetGameScene(SceneName);
        }

        GameObject[] roots = game.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null) continue;
            if (roots[i].name == "Main Camera" || roots[i].name == "Directional Light")
                roots[i].SetActive(true);
        }
    }

    private static void WatchCameraRoot()
    {
        if (Time.unscaledTime > 5f) return;

        Scene game = SceneManager.GetSceneByName(SceneName);
        if (!game.IsValid() || !game.isLoaded) return;

        GameObject[] roots = game.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] != null && roots[i].name == "Main Camera" && !roots[i].activeSelf)
                roots[i].SetActive(true);
        }
    }

    private static Transform ResolvePlayer()
    {
        if (GameManager.Instance != null && GameManager.Instance.Player != null)
            return GameManager.Instance.Player;

        GameObject found = GameObject.FindGameObjectWithTag("Player");
        return found != null ? found.transform : null;
    }

    private static GameObject FindSceneObject(Scene scene, string name)
    {
        if (!scene.IsValid() || !scene.isLoaded) return null;

        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null) continue;
            if (roots[i].name == name) return roots[i];

            Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < children.Length; j++)
            {
                if (children[j] != null && children[j].name == name) return children[j].gameObject;
            }
        }

        return null;
    }

    private void LateUpdate()
    {
        WatchCameraRoot();
        if (!tiling || followPlayer == null || segments.Count < 2) return;

        float behind = followPlayer.position.x + SegmentBehindBuffer;
        int guard = 0;

        while (segments[rearIndex].minX > behind && guard++ < segments.Count)
        {
            Segment rear = segments[rearIndex];
            Segment front = segments[frontIndex];

            if (rear.root == null || front.root == null)
            {
                tiling = false;
                return;
            }

            rear.root.position = front.root.position + Vector3.left * segmentLength;
            rear.minX = front.minX - segmentLength;
            rear.maxX = front.maxX - segmentLength;

            frontIndex = rearIndex;
            rearIndex = (rearIndex + 1) % segments.Count;
        }
    }

    private static void DisableLegacySpawners(Scene scene)
    {
        TileSpawner[] tileSpawners = FindObjectsByType<TileSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < tileSpawners.Length; i++)
        {
            if (tileSpawners[i] != null && tileSpawners[i].gameObject.scene == scene) tileSpawners[i].enabled = false;
        }

        // Dinonaktifkan sementara sebelum Start(), lalu diaktifkan kembali lewat ConfigureRuntime(-X).
        CoinSpawner[] coinSpawners = FindObjectsByType<CoinSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < coinSpawners.Length; i++)
        {
            if (coinSpawners[i] != null && coinSpawners[i].gameObject.scene == scene) coinSpawners[i].enabled = false;
        }

        ObstacleSpawner[] obstacleSpawners = FindObjectsByType<ObstacleSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < obstacleSpawners.Length; i++)
        {
            if (obstacleSpawners[i] != null && obstacleSpawners[i].gameObject.scene == scene) obstacleSpawners[i].enabled = false;
        }

        GameObject tiles = FindSceneObject(scene, TilesName);
        if (tiles != null) tiles.SetActive(false);
    }

    private static void EnsureFloor(Scene scene)
    {
        GameObject floor = FindSceneObject(scene, FloorName);
        if (floor != null)
        {
            BoxCollider box = floor.GetComponent<BoxCollider>();
            if (box != null)
            {
                box.center = Vector3.zero;
                box.size = new Vector3(FloorLength, FloorThickness, FloorWidth);
                floor.transform.rotation = Quaternion.identity;
                floor.transform.localScale = Vector3.one;
                floor.transform.position = new Vector3(0f, FloorCenterY, 0f);
                return;
            }
        }

        GameObject created = new GameObject(FloorName);
        if (scene.IsValid() && scene.isLoaded) SceneManager.MoveGameObjectToScene(created, scene);
        created.transform.position = new Vector3(0f, FloorCenterY, 0f);
        BoxCollider createdBox = created.AddComponent<BoxCollider>();
        createdBox.size = new Vector3(FloorLength, FloorThickness, FloorWidth);
    }

    // Ambil visual koin bawaan map desainer sebagai template untuk CoinSpawner acak,
    // lalu nonaktifkan koin statis bawaan agar spawn koin sepenuhnya dinamis & acak.
    private void PrepareStaticCoinsAndTemplate(Transform environment)
    {
        Transform sampleCoin = null;
        Transform[] children = environment.GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < children.Length; i++)
        {
            Transform candidate = children[i];
            if (candidate == null) continue;

            if (sampleCoin == null && IsCoinVisualRoot(candidate, environment))
                sampleCoin = candidate;

            if (candidate.name.StartsWith(CoinVisualPrefix, System.StringComparison.Ordinal) ||
                candidate.name == CoinMarkerName ||
                candidate.name.StartsWith(CoinMarkerName + " ("))
            {
                candidate.gameObject.SetActive(false);
            }
        }

        if (sampleCoin != null)
        {
            coinTemplate = Instantiate(sampleCoin.gameObject, transform);
            coinTemplate.name = "RuntimeCoinTemplate";
            coinTemplate.transform.localPosition = Vector3.zero;
            coinTemplate.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            coinTemplate.transform.localScale = sampleCoin.lossyScale;

            Collider[] oldCols = coinTemplate.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < oldCols.Length; i++)
            {
                if (oldCols[i] == null) continue;
                oldCols[i].enabled = false;
                DestroyImmediate(oldCols[i]);
            }

            CoinWork legacyCoin = coinTemplate.GetComponent<CoinWork>();
            if (legacyCoin != null) DestroyImmediate(legacyCoin);

            NeonCoinPickup pickup = coinTemplate.GetComponent<NeonCoinPickup>();
            if (pickup == null) pickup = coinTemplate.AddComponent<NeonCoinPickup>();
            pickup.Configure(CoinCollectRadius);
            pickup.ConfigurePoseReset(false);

            coinTemplate.SetActive(false);
        }
        else
        {
            coinTemplate = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            coinTemplate.name = "RuntimeCoinTemplate";
            coinTemplate.transform.SetParent(transform, false);
            coinTemplate.transform.localScale = Vector3.one * 1.4f;

            Collider col = coinTemplate.GetComponent<Collider>();
            if (col != null)
            {
                col.enabled = false;
                DestroyImmediate(col);
            }

            Renderer rend = coinTemplate.GetComponent<Renderer>();
            if (rend != null) rend.material.color = new Color(1f, 0.82f, 0.25f);

            NeonCoinPickup pickup = coinTemplate.AddComponent<NeonCoinPickup>();
            pickup.Configure(CoinCollectRadius);
            pickup.ConfigurePoseReset(false);
            coinTemplate.SetActive(false);
        }
    }

    private static bool IsCoinVisualRoot(Transform candidate, Transform environment)
    {
        if (candidate == null) return false;
        if (!candidate.name.StartsWith(CoinVisualPrefix, System.StringComparison.Ordinal)) return false;
        if (candidate.GetComponentInChildren<Renderer>(true) == null) return false;

        Transform parent = candidate.parent;
        while (parent != null && parent != environment)
        {
            if (parent.name.StartsWith(CoinVisualPrefix, System.StringComparison.Ordinal)) return false;
            parent = parent.parent;
        }

        return true;
    }

    private void SetupRandomCoinSpawner(Scene scene, LayerMask obstacleMask)
    {
        if (followPlayer == null || coinTemplate == null) return;

        CoinSpawner spawner = FindSpawnerInScene<CoinSpawner>(scene);
        if (spawner == null)
        {
            GameObject systems = GetOrCreateSystemsObject(scene);
            spawner = systems.AddComponent<CoinSpawner>();
        }

        spawner.ConfigureRuntime(
            followPlayer,
            coinTemplate,
            CoinSpawner.SpawnAxis.NegativeX,
            LaneDistance,
            CoinHeight,
            CoinSpacing,
            CoinArcHeight,
            24f,
            190f,
            14f,
            28f,
            25f,
            obstacleMask,
            2.5f);
    }

    private void SetupRandomObstacleSpawner(Scene scene, int obstacleLayer)
    {
        if (followPlayer == null) return;

        EnsureHazardTemplates(obstacleLayer);

        ObstacleSpawner spawner = FindSpawnerInScene<ObstacleSpawner>(scene);
        if (spawner == null)
        {
            GameObject systems = GetOrCreateSystemsObject(scene);
            spawner = systems.AddComponent<ObstacleSpawner>();
        }

        spawner.ConfigureRuntime(
            followPlayer,
            hazardTemplates,
            ObstacleSpawner.SpawnAxis.NegativeX,
            LaneDistance,
            2,
            HazardFirstDistance,
            210f,
            HazardMinGap,
            HazardMaxGap,
            25f);
    }

    private void SetupBoosterSpawner(Scene scene, LayerMask obstacleMask)
    {
        if (followPlayer == null) return;

        BoosterSpawner spawner = FindSpawnerInScene<BoosterSpawner>(scene);
        if (spawner == null)
        {
            GameObject systems = GetOrCreateSystemsObject(scene);
            spawner = systems.AddComponent<BoosterSpawner>();
        }

        spawner.ConfigureRuntime(
            followPlayer,
            BoosterSpawner.SpawnAxis.NegativeX,
            LaneDistance,
            BoosterHeight,
            BoosterScale,
            BoosterCollectRadius,
            BoosterFirstMinDistance,
            BoosterFirstMaxDistance,
            BoosterAheadDistance,
            BoosterMinGap,
            BoosterMaxGap,
            BoosterSpawnChance,
            25f,
            obstacleMask,
            false);
    }

    private static void InstallBoosterHud(Scene scene)
    {
        GameObject hudPanel = FindSceneObject(scene, "HUDPanel");
        if (hudPanel == null) hudPanel = FindSceneObject(scene, "Canvas");
        if (hudPanel != null) BoosterHUD.Install(hudPanel.transform);
    }

    // Membuat 3 template rintangan neon 3D (Laser Gate, Cyber Barricade, Plasma Pylon)
    // untuk di-spawn acak oleh ObstacleSpawner (menggantikan kotak ungu polos).
    private void EnsureHazardTemplates(int obstacleLayer)
    {
        if (hazardTemplates != null && hazardTemplates.Length == 3 && hazardTemplates[0] != null) return;

        Material darkMetalMat = NeonVfxFactory.CreateLitMaterial(
            new Color(0.08f, 0.10f, 0.16f), 0.78f, 0.65f,
            new Color(0.05f, 0.18f, 0.30f), 0.25f);
        Material trimSteelMat = NeonVfxFactory.CreateLitMaterial(
            new Color(0.18f, 0.22f, 0.30f), 0.85f, 0.75f,
            Color.black, 0f);
        Material laserMat = NeonVfxFactory.CreateEmissiveUnlitMaterial(
            new Color(1f, 0.12f, 0.48f), 2.8f);
        Material fieldMat = NeonVfxFactory.CreateEmissiveUnlitMaterial(
            new Color(1f, 0.10f, 0.45f), 1.3f, true, 0.28f);
        Material warnAmberMat = NeonVfxFactory.CreateEmissiveUnlitMaterial(
            new Color(1f, 0.46f, 0.08f), 2.5f);
        Material cyanAccentMat = NeonVfxFactory.CreateEmissiveUnlitMaterial(
            new Color(0.12f, 0.96f, 1f), 2.2f);
        Material plasmaVioletMat = NeonVfxFactory.CreateEmissiveUnlitMaterial(
            new Color(0.92f, 0.18f, 1f), 2.8f);

        float centerY = FloorCenterY + FloorThickness * 0.5f + HazardHeight * 0.5f;

        hazardTemplates = new GameObject[3];
        for (int variant = 0; variant < 3; variant++)
        {
            GameObject template = new GameObject(HazardName + "_Template_" + variant);
            template.transform.SetParent(transform, false);
            template.transform.position = new Vector3(0f, centerY, 0f);
            template.transform.rotation = Quaternion.identity;
            if (obstacleLayer >= 0) template.layer = obstacleLayer;

            BoxCollider box = template.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(HazardLength, HazardHeight, HazardDepth);
            box.center = Vector3.zero;

            switch (variant)
            {
                case 0:
                    BuildLaserGateVisual(template.transform, darkMetalMat, trimSteelMat, laserMat, fieldMat, cyanAccentMat);
                    break;
                case 1:
                    BuildCyberBarricadeVisual(template.transform, darkMetalMat, trimSteelMat, warnAmberMat, laserMat);
                    break;
                default:
                    BuildPlasmaPylonVisual(template.transform, darkMetalMat, trimSteelMat, plasmaVioletMat, cyanAccentMat);
                    break;
            }

            template.AddComponent<Hazard>();
            template.SetActive(false);
            hazardTemplates[variant] = template;
        }
    }

    private static void BuildLaserGateVisual(Transform root, Material darkMetal, Material trimSteel, Material laserMat, Material fieldMat, Material cyanMat)
    {
        float halfH = HazardHeight * 0.5f;
        float halfW = HazardDepth * 0.5f - 0.35f;

        for (int side = -1; side <= 1; side += 2)
        {
            float z = side * halfW;
            CreateCleanPrimitive(PrimitiveType.Cube, "Base", root,
                new Vector3(0f, -halfH + 0.22f, z), Vector3.zero, new Vector3(1.5f, 0.44f, 1.15f), darkMetal);
            CreateCleanPrimitive(PrimitiveType.Cube, "Pylon", root,
                new Vector3(0f, 0.05f, z), Vector3.zero, new Vector3(0.85f, HazardHeight - 0.1f, 0.72f), darkMetal);
            CreateCleanPrimitive(PrimitiveType.Cube, "Collar", root,
                new Vector3(0f, -0.35f, z), Vector3.zero, new Vector3(1.02f, 0.28f, 0.88f), trimSteel);
            CreateCleanPrimitive(PrimitiveType.Cube, "CapGlow", root,
                new Vector3(0f, halfH + 0.04f, z), Vector3.zero, new Vector3(0.62f, 0.18f, 0.54f), cyanMat);
        }

        float beamSpan = halfW * 2f - 0.4f;
        Renderer[] pulseList = new Renderer[3];
        float[] beamYs = { -0.72f, 0.0f, 0.72f };

        for (int b = 0; b < 3; b++)
        {
            GameObject beam = CreateCleanPrimitive(PrimitiveType.Cylinder, "LaserBeam_" + b, root,
                new Vector3(0f, beamYs[b], 0f), new Vector3(90f, 0f, 0f),
                new Vector3(0.22f, beamSpan * 0.5f, 0.22f), laserMat);
            pulseList[b] = beam.GetComponent<Renderer>();
        }

        CreateCleanPrimitive(PrimitiveType.Cube, "HoloField", root,
            Vector3.zero, Vector3.zero, new Vector3(0.08f, HazardHeight - 0.55f, beamSpan), fieldMat);

        NeonHazardVisualFX fx = root.gameObject.AddComponent<NeonHazardVisualFX>();
        fx.pulseRenderers = pulseList;
        fx.pulseBaseColor = new Color(1f, 0.12f, 0.48f);
        fx.pulseMinIntensity = 1.9f;
        fx.pulseMaxIntensity = 3.5f;
        fx.pulseSpeed = 7.5f;
    }

    private static void BuildCyberBarricadeVisual(Transform root, Material darkMetal, Material trimSteel, Material amberMat, Material magentaMat)
    {
        float halfH = HazardHeight * 0.5f;
        float fullW = HazardDepth - 0.2f;

        CreateCleanPrimitive(PrimitiveType.Cube, "BarricadeBase", root,
            new Vector3(0f, -halfH + 0.45f, 0f), Vector3.zero, new Vector3(2.2f, 0.9f, fullW), darkMetal);
        CreateCleanPrimitive(PrimitiveType.Cube, "BarricadeShield", root,
            new Vector3(0f, 0.15f, 0f), new Vector3(0f, 0f, -12f), new Vector3(0.95f, HazardHeight * 0.78f, fullW - 0.25f), darkMetal);

        for (int s = -1; s <= 1; s++)
        {
            CreateCleanPrimitive(PrimitiveType.Cube, "Rib_" + s, root,
                new Vector3(0.35f, 0.05f, s * (fullW * 0.36f)), new Vector3(0f, 0f, -12f),
                new Vector3(0.55f, HazardHeight * 0.82f, 0.36f), trimSteel);
        }

        CreateCleanPrimitive(PrimitiveType.Cube, "WarnStripUpper", root,
            new Vector3(0.52f, 0.55f, 0f), Vector3.zero, new Vector3(0.18f, 0.26f, fullW - 0.5f), amberMat);
        CreateCleanPrimitive(PrimitiveType.Cube, "WarnStripLower", root,
            new Vector3(0.75f, -0.35f, 0f), Vector3.zero, new Vector3(0.18f, 0.22f, fullW - 0.5f), magentaMat);

        Renderer[] beacons = new Renderer[2];
        for (int i = 0; i < 2; i++)
        {
            float z = (i == 0 ? -1f : 1f) * (fullW * 0.34f);
            GameObject beacon = CreateCleanPrimitive(PrimitiveType.Cylinder, "Beacon_" + i, root,
                new Vector3(0f, halfH + 0.14f, z), Vector3.zero, new Vector3(0.45f, 0.22f, 0.45f), amberMat);
            beacons[i] = beacon.GetComponent<Renderer>();
        }

        NeonHazardVisualFX fx = root.gameObject.AddComponent<NeonHazardVisualFX>();
        fx.pulseRenderers = beacons;
        fx.pulseBaseColor = new Color(1f, 0.42f, 0.06f);
        fx.pulseMinIntensity = 1.2f;
        fx.pulseMaxIntensity = 3.6f;
        fx.pulseSpeed = 9f;
    }

    private static void BuildPlasmaPylonVisual(Transform root, Material darkMetal, Material trimSteel, Material plasmaMat, Material cyanMat)
    {
        float halfH = HazardHeight * 0.5f;
        float fullW = HazardDepth - 0.3f;

        CreateCleanPrimitive(PrimitiveType.Cube, "Deck", root,
            new Vector3(0f, -halfH + 0.30f, 0f), Vector3.zero, new Vector3(2.4f, 0.6f, fullW), darkMetal);
        CreateCleanPrimitive(PrimitiveType.Cube, "DeckTrim", root,
            new Vector3(0f, -halfH + 0.62f, 0f), Vector3.zero, new Vector3(2.5f, 0.12f, fullW - 0.3f), cyanMat);

        for (int side = -1; side <= 1; side += 2)
        {
            float z = side * (fullW * 0.42f);
            CreateCleanPrimitive(PrimitiveType.Cube, "SideProng", root,
                new Vector3(0f, -0.15f, z), new Vector3(side * 14f, 0f, 0f), new Vector3(0.95f, 1.85f, 0.55f), trimSteel);
        }

        GameObject corePivot = new GameObject("PlasmaCorePivot");
        corePivot.transform.SetParent(root, false);
        corePivot.transform.localPosition = new Vector3(0f, 0.35f, 0f);

        GameObject core = CreateCleanPrimitive(PrimitiveType.Cube, "PlasmaCore", corePivot.transform,
            Vector3.zero, new Vector3(45f, 45f, 45f), new Vector3(1.15f, 1.15f, 1.15f), plasmaMat);

        GameObject arcL = CreateCleanPrimitive(PrimitiveType.Cube, "PlasmaArcL", root,
            new Vector3(0f, 0.35f, -fullW * 0.22f), Vector3.zero, new Vector3(0.24f, 0.24f, fullW * 0.36f), plasmaMat);
        GameObject arcR = CreateCleanPrimitive(PrimitiveType.Cube, "PlasmaArcR", root,
            new Vector3(0f, 0.35f, fullW * 0.22f), Vector3.zero, new Vector3(0.24f, 0.24f, fullW * 0.36f), plasmaMat);

        NeonHazardVisualFX fx = root.gameObject.AddComponent<NeonHazardVisualFX>();
        fx.spinner = corePivot.transform;
        fx.spinSpeed = 140f;
        fx.hoverTarget = corePivot.transform;
        fx.hoverAmplitude = 0.16f;
        fx.hoverSpeed = 3.8f;
        fx.pulseRenderers = new[] { core.GetComponent<Renderer>(), arcL.GetComponent<Renderer>(), arcR.GetComponent<Renderer>() };
        fx.pulseBaseColor = new Color(0.92f, 0.18f, 1f);
        fx.pulseMinIntensity = 1.8f;
        fx.pulseMaxIntensity = 3.4f;
        fx.pulseSpeed = 6.5f;
    }

    private void BuildNeonRoadAssets(Transform environment, Vector3 spawnPoint, float minX, float maxX)
    {
        float floorTop = FloorCenterY + FloorThickness * 0.5f;
        NeonEnvironmentEnricher.Build(environment, spawnPoint, floorTop, minX, maxX);
    }

    private static GameObject CreateCleanPrimitive(
        PrimitiveType type,
        string name,
        Transform parent,
        Vector3 localPos,
        Vector3 localEuler,
        Vector3 localScale,
        Material material)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localEulerAngles = localEuler;
        go.transform.localScale = localScale;

        Collider col = go.GetComponent<Collider>();
        if (col != null)
        {
            // Hapus langsung (bukan Destroy yang ditunda ke akhir frame) karena template
            // di-Instantiate pada frame Start() yang sama; kalau ditunda, clone
            // mewarisi collider solid yang menghalangi pemain saat booster Tembus aktif.
            col.enabled = false;
            DestroyImmediate(col);
        }

        Renderer renderer = go.GetComponent<Renderer>();
        if (renderer != null && material != null)
        {
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        return go;
    }

    private static int ResolveObstacleLayer()
    {
        int layer = LayerMask.NameToLayer("Obstacle");
        return layer >= 0 ? layer : 0;
    }

    private static T FindSpawnerInScene<T>(Scene scene) where T : Component
    {
        T[] found = FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] != null && found[i].gameObject.scene == scene)
                return found[i];
        }
        return null;
    }

    private static GameObject GetOrCreateSystemsObject(Scene scene)
    {
        GameObject existing = FindSceneObject(scene, "GameSystems");
        if (existing != null) return existing;

        GameObject systems = new GameObject("GameSystems");
        if (scene.IsValid() && scene.isLoaded)
            SceneManager.MoveGameObjectToScene(systems, scene);
        return systems;
    }

    // Map desainer hanya sepanjang ~580 m, jadi salinan environment disambung
    // di depan (-X) dan didaur ulang saat sudah lewat kamera.
    private void BeginTiling(Transform environment)
    {
        if (followPlayer == null)
        {
            Debug.LogWarning("[NeonGameSceneAdapter] Player tidak ditemukan, map tidak diulang.", this);
            return;
        }

        float minX;
        float maxX;
        if (!MeasureRoadX(environment, out minX, out maxX)) return;

        float length = maxX - minX;
        if (length < 20f) return;

        segmentLength = length;
        segments.Add(new Segment { root = environment, minX = minX, maxX = maxX });

        for (int i = 1; i <= SegmentCopies; i++)
        {
            GameObject copy = Instantiate(environment.gameObject);
            copy.name = environment.name + " Segment " + i;
            copy.transform.position = environment.position + Vector3.left * (length * i);

            segments.Add(new Segment
            {
                root = copy.transform,
                minX = minX - length * i,
                maxX = maxX - length * i
            });
        }

        rearIndex = 0;
        frontIndex = segments.Count - 1;
        tiling = true;
    }

    private static bool MeasureRoadX(Transform root, out float minX, out float maxX)
    {
        minX = float.PositiveInfinity;
        maxX = float.NegativeInfinity;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer renderer = renderers[i];
            if (renderer == null || !renderer.enabled) continue;
            if (!renderer.gameObject.activeInHierarchy) continue;

            Bounds bounds = renderer.bounds;
            if (bounds.size.x < 0.01f) continue;
            if (!IsRoadPiece(renderer.transform, root)) continue;

            minX = Mathf.Min(minX, bounds.min.x);
            maxX = Mathf.Max(maxX, bounds.max.x);
        }

        if (float.IsInfinity(minX) || float.IsInfinity(maxX) || maxX <= minX)
        {
            minX = float.PositiveInfinity;
            maxX = float.NegativeInfinity;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || !renderer.enabled) continue;
                if (!renderer.gameObject.activeInHierarchy) continue;
                if (renderer.bounds.size.x < 0.01f) continue;

                minX = Mathf.Min(minX, renderer.bounds.min.x);
                maxX = Mathf.Max(maxX, renderer.bounds.max.x);
            }
        }

        return !float.IsInfinity(minX) && !float.IsInfinity(maxX) && maxX > minX;
    }

    private static bool IsRoadPiece(Transform transform, Transform root)
    {
        Transform current = transform;
        for (int depth = 0; current != null && depth < 12; depth++)
        {
            string name = current.name;
            if (name.IndexOf("4Lane", System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (name.StartsWith("Lane_Marking")) return true;
            if (current == root) break;
            current = current.parent;
        }

        return false;
    }
}
