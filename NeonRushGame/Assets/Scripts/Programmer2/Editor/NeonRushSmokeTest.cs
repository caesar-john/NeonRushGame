using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Smoke test otomatis untuk map desainer (scene "Game"): memastikan adapter
// memasang kamera chase, parallax 3D, koin acak, hazard 3D neon acak, 3 booster,
// map terus tersambung, lalu pause, game over, dan restart berjalan tanpa error.
public static class NeonRushSmokeTest
{
    private const string ActiveKey = "NeonRush.Smoke.Active";
    private const string StartKey = "NeonRush.Smoke.Start";
    private const string PhaseTimeKey = "NeonRush.Smoke.PhaseTime";
    private const string PhaseKey = "NeonRush.Smoke.Phase";
    private const string FailedKey = "NeonRush.Smoke.Failed";
    private const string FailsKey = "NeonRush.Smoke.Fails";
    private const string CoinsKey = "NeonRush.Smoke.Coins";
    private const string DistKey = "NeonRush.Smoke.Dist";
    private const string SegKey = "NeonRush.Smoke.Segments";
    private const string ExceptionsKey = "NeonRush.Smoke.Exceptions";
    private const string AudioWarningsKey = "NeonRush.Smoke.AudioWarnings";
    private const string MissingScriptKey = "NeonRush.Smoke.MissingScripts";
    private const string BestBeforeKey = "NeonRush.Smoke.BestBefore";
    private const string FinishedKey = "NeonRush.Smoke.Finished";

    private const string ScenePath = "Assets/Scenes/Game.unity";
    private const string SceneName = "Game";
    private const float Timeout = 60f;

    public static void Run()
    {
        SessionState.SetBool(ActiveKey, true);
        SessionState.SetBool(FinishedKey, false);
        SessionState.SetBool(FailedKey, false);
        SessionState.SetString(FailsKey, "");
        SessionState.SetFloat(StartKey, -1f);
        SessionState.SetFloat(PhaseTimeKey, -1f);
        SessionState.SetInt(PhaseKey, 0);
        SessionState.SetInt(CoinsKey, 0);
        SessionState.SetFloat(DistKey, 0f);
        SessionState.SetFloat(SegKey, 0f);
        SessionState.SetString(ExceptionsKey, "");
        SessionState.SetInt(AudioWarningsKey, 0);
        SessionState.SetInt(MissingScriptKey, 0);
        SessionState.SetInt(BestBeforeKey, PlayerPrefs.GetInt("NeonRush_BestScore", 0));

        EditorSceneManager.OpenScene(ScenePath);
        Debug.Log("[SMOKE] Memulai tes di Play Mode...");
        Hook();
        EditorApplication.isPlaying = true;
    }

    [InitializeOnLoadMethod]
    private static void Bootstrap()
    {
        if (SessionState.GetBool(ActiveKey, false)) Hook();
    }

    private static void Hook()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        Application.logMessageReceived -= OnLog;
        Application.logMessageReceived += OnLog;
    }

    private static void OnLog(string message, string stackTrace, LogType type)
    {
        if (message == null) return;
        if (message.StartsWith("[SMOKE]")) return;

        if (type == LogType.Exception)
        {
            SessionState.SetString(ExceptionsKey, SessionState.GetString(ExceptionsKey, "") + message + "\n");
            return;
        }

        if (message.Contains("audio listeners"))
        {
            SessionState.SetInt(AudioWarningsKey, SessionState.GetInt(AudioWarningsKey, 0) + 1);
            return;
        }

        if (message.Contains("referenced script") && message.Contains("is missing"))
        {
            SessionState.SetInt(MissingScriptKey, SessionState.GetInt(MissingScriptKey, 0) + 1);
        }
    }

    private static void Tick()
    {
        if (!SessionState.GetBool(ActiveKey, false)) return;
        if (SessionState.GetBool(FinishedKey, false)) return;
        if (!EditorApplication.isPlaying) return;

        double now = EditorApplication.timeSinceStartup;
        float start = SessionState.GetFloat(StartKey, -1f);
        if (start < 0f)
        {
            start = (float)now;
            SessionState.SetFloat(StartKey, start);
            SessionState.SetFloat(PhaseTimeKey, start);
            Debug.Log("[SMOKE] Play Mode aktif, menunggu countdown selesai...");
        }

        double totalElapsed = now - start;
        if (totalElapsed > Timeout)
        {
            Fail("Timeout: smoke test tidak selesai.");
            Finish();
            return;
        }

        int phase = SessionState.GetInt(PhaseKey, 0);
        // Jangan hitung waktu fase ketika GameCountdown sedang berjalan (Time.timeScale == 0).
        if (GameCountdown.IsCountingDown && phase != 2 && phase != 5 && phase != 6)
        {
            SessionState.SetFloat(PhaseTimeKey, (float)now);
            return;
        }

        double phaseElapsed = now - SessionState.GetFloat(PhaseTimeKey, (float)now);
        GameManager gm = GameManager.Instance;

        if (phase == 0 && phaseElapsed > 1.2)
        {
            CheckStartup(gm);
            CheckBoostersAndParallax(gm);

            if (gm != null && gm.Player != null)
            {
                SessionState.SetInt(CoinsKey, gm.Coins);
                TeleportToNearestCoin(gm.Player);
            }

            AdvancePhase(1, now);
        }
        else if (phase == 1 && phaseElapsed > 0.6)
        {
            if (gm != null)
            {
                int before = SessionState.GetInt(CoinsKey, 0);
                Check(gm.Coins > before, "Koin terambil otomatis saat pemain menyentuh (koin " + before + " -> " + gm.Coins + ")");
            }

            if (gm != null && gm.Player != null)
            {
                PlayerBoosterController booster = PlayerBoosterController.EnsureOnPlayer(gm.Player);
                if (booster != null) booster.Activate(BoosterType.Phase, 2.5f);
                SessionState.SetFloat(DistKey, PrepareNeonHazardPhasePass(gm.Player));
            }
            AdvancePhase(10, now);
        }
        else if (phase == 10 && phaseElapsed > 0.9)
        {
            if (gm != null && gm.Player != null)
            {
                float targetPastX = SessionState.GetFloat(DistKey, 0f);
                Check(gm.State == GameState.Playing, "Booster Tembus melewati NeonHazard tanpa Game Over: " + gm.State);
                Check(gm.Player.position.x < targetPastX, "Pemain tidak nyangkut di NeonHazard saat booster Tembus aktif (x=" + gm.Player.position.x.ToString("0.0") + " < " + targetPastX.ToString("0.0") + ")");

                PlayerBoosterController booster = PlayerBoosterController.EnsureOnPlayer(gm.Player);
                if (booster != null) booster.Activate(BoosterType.Phase, 0.15f);
                TeleportToBarrierOrHazard(gm.Player);
            }
            AdvancePhase(2, now);
        }
        else if (phase == 2 && phaseElapsed > 1.8)
        {
            if (gm != null)
            {
                Check(gm.State == GameState.GameOver, "Hazard memicu Game Over: " + gm.State);
                Check(Mathf.Approximately(Time.timeScale, 0f), "Time.timeScale = 0 setelah menabrak hazard");

                gm.Restart();
            }

            AdvancePhase(3, now);
        }
        else if (phase == 3 && phaseElapsed > 1.0)
        {
            DestroyHazards();

            gm = GameManager.Instance;
            Check(gm != null, "GameManager tersedia setelah restart dari Game Over hazard");
            if (gm != null)
            {
                Check(gm.State == GameState.Playing, "State = Playing setelah restart dari Game Over hazard");

                CheckTiling();

                if (gm.Player != null)
                {
                    SessionState.SetFloat(DistKey, gm.Distance);
                    TeleportPlayer(gm.Player, gm.Player.position + Vector3.left * 2000f);
                }
            }

            AdvancePhase(4, now);
        }
        else if (phase == 4 && phaseElapsed > 0.8)
        {
            CheckSegmentsMoved();

            if (gm != null)
            {
                SessionState.SetFloat(DistKey, gm.Distance);
                gm.Pause();
            }

            AdvancePhase(5, now);
        }
        else if (phase == 5 && phaseElapsed > 0.5)
        {
            if (gm != null)
            {
                Check(gm.State == GameState.Paused, "State = Paused setelah Pause()");
                Check(Mathf.Approximately(Time.timeScale, 0f), "Time.timeScale = 0 saat pause");
                Check(gm.Distance <= SessionState.GetFloat(DistKey, 0f) + 0.5f, "Jarak berhenti selama pause");

                gm.Resume();
                Check(gm.State == GameState.Playing, "State = Playing setelah Resume()");
                gm.EndGame();
            }

            AdvancePhase(6, now);
        }
        else if (phase == 6 && phaseElapsed > 0.5)
        {
            if (gm != null)
            {
                Check(gm.State == GameState.GameOver, "State = GameOver setelah EndGame()");
                Check(gm.ScoreSystem != null, "ScoreManager tersedia");
                if (gm.ScoreSystem != null)
                    Check(gm.ScoreSystem.BestScore >= gm.Score, "Best score tersimpan: " + gm.ScoreSystem.BestScore);
            }

            if (gm != null) gm.Restart();
            AdvancePhase(7, now);
        }
        else if (phase == 7 && phaseElapsed > 1.2)
        {
            GameManager fresh = GameManager.Instance;
            Check(fresh != null, "GameManager tersedia setelah restart final");
            if (fresh != null)
            {
                Check(fresh.State == GameState.Playing, "State = Playing setelah restart final");
                Check(fresh.Coins <= 2, "Koin kembali kecil setelah restart: " + fresh.Coins);
                Check(fresh.Score < 100, "Skor kembali kecil setelah restart: " + fresh.Score);
            }
            Check(Mathf.Approximately(Time.timeScale, 1f), "Time.timeScale = 1 setelah restart final");
            Check(AdapterCount() == 1, "Tepat satu NeonGameSceneAdapter setelah restart: " + AdapterCount());
            Check(PickupCount() > 0, "Koin acak dipasang lagi setelah restart: " + PickupCount());
            Check(HazardCount() > 0, "Hazard neon dipasang lagi setelah restart: " + HazardCount());

            string exceptions = SessionState.GetString(ExceptionsKey, "");
            Check(string.IsNullOrEmpty(exceptions), "Tidak ada exception selama tes" + (string.IsNullOrEmpty(exceptions) ? "" : ": " + exceptions));
            Check(SessionState.GetInt(AudioWarningsKey, 0) == 0, "Tidak ada peringatan '2 audio listeners'");

            int missingScripts = SessionState.GetInt(MissingScriptKey, 0);
            if (missingScripts > 0)
                Debug.LogWarning("[SMOKE][INFO] Ada " + missingScripts + " warning skrip hilang dari aset map desainer (bukan error).");

            Finish();
        }
    }

    private static void AdvancePhase(int nextPhase, double now)
    {
        SessionState.SetInt(PhaseKey, nextPhase);
        SessionState.SetFloat(PhaseTimeKey, (float)now);
    }

    private static void CheckStartup(GameManager gm)
    {
        Check(gm != null, "GameManager.Instance tersedia");
        if (gm != null)
        {
            Check(gm.State == GameState.Playing, "State = Playing saat mulai");
            Check(gm.Player != null, "Player terdeteksi");
            Check(gm.Distance > 3f, "Jarak bertambah: " + gm.Distance);
            Check(gm.Score > 0, "Skor bertambah dari jarak: " + gm.Score);
        }

        Check(AdapterCount() == 1, "NeonGameSceneAdapter aktif: " + AdapterCount());
        Check(SceneManager.GetSceneByName("GameNeonCity").isLoaded == false, "Scene lama GameNeonCity tidak ikut termuat");

        int pickups = PickupCount();
        Check(pickups > 0, "Koin acak terpasang di depan pemain: " + pickups);
        Check(SegmentCount() >= 3, "Map diduplikasi untuk lintasan: " + SegmentCount() + " segmen");
        Check(HazardCount() >= 2, "Hazard neon 3D acak terpasang: " + HazardCount());

        Hazard[] hazards = Object.FindObjectsByType<Hazard>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        bool has3dHazard = false;
        int solidHazardColliders = 0;
        for (int i = 0; i < hazards.Length; i++)
        {
            if (hazards[i] == null) continue;
            if (hazards[i].transform.childCount > 0) has3dHazard = true;

            Collider[] cols = hazards[i].GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++)
            {
                if (cols[c] != null && cols[c].enabled && !cols[c].isTrigger)
                    solidHazardColliders++;
            }
        }
        Check(has3dHazard, "Hazard memakai visual 3D neon (bukan kotak ungu polos)");
        Check(solidHazardColliders == 0, "Tidak ada collider solid (non-trigger) pada hazard aktif: " + solidHazardColliders);

        int solidEnricherColliders = 0;
        GameObject[] roots = SceneManager.GetSceneByName(SceneName).GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null || !roots[i].name.StartsWith("Environment")) continue;
            Transform enriched = roots[i].transform.Find("__NeonEnvironmentAssets");
            if (enriched == null) continue;
            Collider[] cols = enriched.GetComponentsInChildren<Collider>(true);
            for (int c = 0; c < cols.Length; c++)
            {
                if (cols[c] != null && cols[c].enabled) solidEnricherColliders++;
            }
        }
        Check(solidEnricherColliders == 0, "Tidak ada collider tertinggal pada __NeonEnvironmentAssets di semua segmen: " + solidEnricherColliders);

        BoosterItem[] boosters = Object.FindObjectsByType<BoosterItem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        Check(boosters.Length >= 1 && boosters.Length <= 4, "Booster acak terpasang dengan jarak jarang: " + boosters.Length);
        if (boosters.Length >= 2)
        {
            float minBoosterGap = float.PositiveInfinity;
            for (int i = 0; i < boosters.Length; i++)
            {
                for (int j = i + 1; j < boosters.Length; j++)
                {
                    if (boosters[i] == null || boosters[j] == null) continue;
                    float dx = Mathf.Abs(boosters[i].transform.position.x - boosters[j].transform.position.x);
                    if (dx < minBoosterGap) minBoosterGap = dx;
                }
            }
            Check(minBoosterGap >= 140f, "Jarak antar booster tidak menumpuk (min gap=" + minBoosterGap.ToString("0.0") + "m)");
        }

        int unguardedBarriers = 0;
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null || !roots[i].name.StartsWith("Environment")) continue;
            for (int c = 0; c < roots[i].transform.childCount; c++)
            {
                Transform child = roots[i].transform.GetChild(c);
                if (child == null) continue;
                if (!child.name.StartsWith("Barrier-", System.StringComparison.OrdinalIgnoreCase) &&
                    !child.name.StartsWith("Scifi_WidthLaser", System.StringComparison.OrdinalIgnoreCase)) continue;
                Hazard h = child.GetComponent<Hazard>();
                BoxCollider b = child.GetComponent<BoxCollider>();
                if (h == null || !h.enabled || b == null || !b.enabled || !b.isTrigger)
                    unguardedBarriers++;
            }
        }
        Check(unguardedBarriers == 0, "Semua barrier di jalan memiliki Hazard trigger aktif: " + unguardedBarriers);

        BoosterHUD boosterHud = Object.FindFirstObjectByType<BoosterHUD>();
        Check(boosterHud != null, "BoosterHUD terpasang di HUD");

        NeonParallaxController parallax = Object.FindFirstObjectByType<NeonParallaxController>();
        Check(parallax != null && parallax.LayerCount >= 2, "Efek parallax 3D aktif (" + (parallax != null ? parallax.LayerCount : 0) + " layer)");

        TileSpawner[] spawners = Object.FindObjectsByType<TileSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int enabledSpawners = 0;
        for (int i = 0; i < spawners.Length; i++)
            if (spawners[i] != null && spawners[i].enabled) enabledSpawners++;
        Check(enabledSpawners == 0, "TileSpawner lama dimatikan");

        GameObject tiles = GameObject.Find("Tiles");
        Check(tiles == null || !tiles.activeInHierarchy, "Tile lama disembunyikan");

        // Pastikan mobil dekorasi (Tempra/GranFury) tetap terlihat di lintasan, tidak jatuh menembus lantai.
        GameObject tempra = GameObject.Find("Tempra");
        Check(tempra == null || tempra.transform.position.y > -0.5f, "Mobil dekorasi tetap di posisi jalan (tidak jatuh)");

        Check(AudioListenerCount() == 1, "Tepat satu AudioListener aktif: " + AudioListenerCount());
        if (gm != null && gm.Player != null)
            Check(gm.Player.GetComponent<NeonSlideSfx>() != null, "Bridge SFX geser terpasang");
        Check(HasMenuButton("PausePanel"), "Tombol MENU tersedia di PausePanel");
        Check(HasMenuButton("GameOverPanel"), "Tombol MENU tersedia di GameOverPanel");

        NeonRunnerCamera rig = Object.FindFirstObjectByType<NeonRunnerCamera>();
        Check(rig != null, "Kamera chase terpasang");
        if (rig != null && gm != null && gm.Player != null)
        {
            Camera cam = rig.GetComponent<Camera>();
            if (cam != null)
            {
                Vector3 viewport = cam.WorldToViewportPoint(gm.Player.position);
                Check(Mathf.Abs(viewport.x - 0.5f) < 0.12f, "Pemain di tengah layar X: " + viewport.x.ToString("0.00"));
                Check(viewport.z > 5f, "Kamera melihat ke depan pemain: " + viewport.z.ToString("0.0"));
            }
        }
    }

    private static void CheckBoostersAndParallax(GameManager gm)
    {
        if (gm == null || gm.Player == null) return;

        PlayerBoosterController booster = PlayerBoosterController.EnsureOnPlayer(gm.Player);
        Check(booster != null, "PlayerBoosterController tersedia di Player");
        if (booster != null)
        {
            float baseSpeed = gm.BaseSpeed;
            booster.Activate(BoosterType.Speed, 2f);
            Check(booster.IsSpeedActive && gm.Speed > baseSpeed, "Booster Speed menaikkan kecepatan (" + baseSpeed + " -> " + gm.Speed + ")");

            booster.Activate(BoosterType.Phase, 2f);
            Check(booster.IsPhaseActive, "Booster Phase (Tembus) aktif");

            booster.Activate(BoosterType.Magnet, 2f);
            Check(booster.IsMagnetActive, "Booster Magnet aktif");

            booster.ClearAll();
        }
    }

    private static void TeleportPlayer(Transform player, Vector3 worldPos)
    {
        player.position = worldPos;
        Rigidbody rb = player.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.position = worldPos;
            rb.linearVelocity = Vector3.zero;
        }
        Physics.SyncTransforms();
    }

    private static void TeleportToNearestCoin(Transform player)
    {
        NeonCoinPickup[] coins = Object.FindObjectsByType<NeonCoinPickup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        NeonCoinPickup nearest = null;
        float best = float.PositiveInfinity;
        for (int i = 0; i < coins.Length; i++)
        {
            if (coins[i] == null) continue;
            float distance = (coins[i].transform.position - player.position).sqrMagnitude;
            if (distance >= best) continue;
            best = distance;
            nearest = coins[i];
        }

        if (nearest == null) return;
        Vector3 target = nearest.transform.position;
        TeleportPlayer(player, new Vector3(target.x, player.position.y, target.z));
    }

    private static float PrepareNeonHazardPhasePass(Transform player)
    {
        Hazard[] hazards = Object.FindObjectsByType<Hazard>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        Hazard target = null;
        for (int i = 0; i < hazards.Length; i++)
        {
            if (hazards[i] != null && hazards[i].enabled && hazards[i].gameObject.name.StartsWith("NeonHazard"))
            {
                target = hazards[i];
                break;
            }
        }

        if (target == null) return player.position.x - 1f;

        Vector3 hp = target.transform.position;
        hp.z = player.position.z;
        target.transform.position = hp;

        TeleportPlayer(player, new Vector3(hp.x + 4f, player.position.y, player.position.z));
        return hp.x - 2f;
    }

    private static void TeleportToBarrierOrHazard(Transform player)
    {
        Hazard[] hazards = Object.FindObjectsByType<Hazard>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        Hazard target = null;
        for (int i = 0; i < hazards.Length; i++)
        {
            if (hazards[i] == null || !hazards[i].enabled) continue;
            if (hazards[i].gameObject.name.StartsWith("Barrier-03 (5)"))
            {
                target = hazards[i];
                break;
            }
        }
        if (target == null)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i < hazards.Length; i++)
            {
                if (hazards[i] == null || !hazards[i].enabled) continue;
                float distance = (hazards[i].transform.position - player.position).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                target = hazards[i];
            }
        }

        if (target == null) return;

        MonoBehaviour[] behaviours = player.GetComponents<MonoBehaviour>();
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] == null) continue;
            string type = behaviours[i].GetType().Name;
            if (type == "PlayerMovement" || type == "PlayerJump") behaviours[i].enabled = false;
        }

        Collider col = target.GetComponent<Collider>();
        Vector3 hitCenter = (col != null && col.enabled) ? col.bounds.center : target.transform.position;
        TeleportPlayer(player, new Vector3(hitCenter.x, player.position.y, hitCenter.z));
    }

    private static int HazardCount()
    {
        Hazard[] hazards = Object.FindObjectsByType<Hazard>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int count = 0;
        for (int i = 0; i < hazards.Length; i++)
            if (hazards[i] != null) count++;
        return count;
    }

    private static void DestroyHazards()
    {
        Hazard[] hazards = Object.FindObjectsByType<Hazard>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < hazards.Length; i++)
            if (hazards[i] != null) Object.Destroy(hazards[i].gameObject);
    }

    private static void CheckTiling()
    {
        float sum = SegmentPositionSum();
        Check(Mathf.Abs(sum) > 0.01f, "Segmen map punya posisi: " + sum.ToString("0.0"));
        SessionState.SetFloat(SegKey, sum);
    }

    private static void CheckSegmentsMoved()
    {
        float before = SessionState.GetFloat(SegKey, 0f);
        float now = SegmentPositionSum();
        Check(Mathf.Abs(now - before) > 1f, "Map didaur ulang saat pemain maju jauh (" + before.ToString("0.0") + " -> " + now.ToString("0.0") + ")");
    }

    private static bool HasMenuButton(string panelName)
    {
        Scene scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) return false;

        GameObject[] roots = scene.GetRootGameObjects();
        Transform panel = null;
        for (int i = 0; i < roots.Length && panel == null; i++)
        {
            if (roots[i] == null) continue;
            Transform[] children = roots[i].GetComponentsInChildren<Transform>(true);
            for (int j = 0; j < children.Length; j++)
            {
                if (children[j] != null && children[j].name == panelName)
                {
                    panel = children[j];
                    break;
                }
            }
        }

        if (panel == null) return false;

        Button[] buttons = panel.GetComponentsInChildren<Button>(true);
        for (int i = 0; i < buttons.Length; i++)
        {
            if (buttons[i] == null) continue;
            if (buttons[i].name.EndsWith("MenuButton")) return true;

            int calls = buttons[i].onClick.GetPersistentEventCount();
            for (int c = 0; c < calls; c++)
            {
                if (buttons[i].onClick.GetPersistentMethodName(c) == "GoToMainMenu") return true;
            }
        }

        return false;
    }

    private static int AdapterCount()
    {
        NeonGameSceneAdapter[] adapters = Object.FindObjectsByType<NeonGameSceneAdapter>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int count = 0;
        for (int i = 0; i < adapters.Length; i++)
            if (adapters[i] != null) count++;
        return count;
    }

    private static int PickupCount()
    {
        NeonCoinPickup[] pickups = Object.FindObjectsByType<NeonCoinPickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int count = 0;
        for (int i = 0; i < pickups.Length; i++)
            if (pickups[i] != null) count++;
        return count;
    }

    private static int SegmentCount()
    {
        Scene scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) return 0;

        int count = 0;
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
            if (roots[i] != null && roots[i].name.StartsWith("Environment")) count++;
        return count;
    }

    private static float SegmentPositionSum()
    {
        Scene scene = SceneManager.GetSceneByName(SceneName);
        if (!scene.IsValid() || !scene.isLoaded) return 0f;

        float sum = 0f;
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            if (roots[i] == null) continue;
            if (!roots[i].name.StartsWith("Environment")) continue;
            sum += roots[i].transform.position.x;
        }
        return sum;
    }

    private static int AudioListenerCount()
    {
        AudioListener[] listeners = Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        int count = 0;
        for (int i = 0; i < listeners.Length; i++)
        {
            if (listeners[i] == null) continue;
            if (!listeners[i].enabled) continue;
            if (!listeners[i].gameObject.activeInHierarchy) continue;
            count++;
        }
        return count;
    }

    private static void Check(bool condition, string message)
    {
        if (condition)
        {
            Debug.Log("[SMOKE][OK] " + message);
            return;
        }

        SessionState.SetBool(FailedKey, true);
        SessionState.SetString(FailsKey, SessionState.GetString(FailsKey, "") + "- " + message + "\n");
        Debug.LogError("[SMOKE][FAIL] " + message);
    }

    private static void Fail(string message)
    {
        SessionState.SetBool(FailedKey, true);
        SessionState.SetString(FailsKey, SessionState.GetString(FailsKey, "") + "- " + message + "\n");
        Debug.LogError("[SMOKE][FAIL] " + message);
    }

    private static void Finish()
    {
        if (SessionState.GetBool(FinishedKey, false)) return;
        SessionState.SetBool(FinishedKey, true);
        SessionState.SetBool(ActiveKey, false);
        EditorApplication.update -= Tick;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        Application.logMessageReceived -= OnLog;
        Time.timeScale = 1f;
        Debug.Log("[SMOKE] Menutup Play Mode...");
        EditorApplication.isPlaying = false;
    }

    private static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredEditMode) return;
        if (!SessionState.GetBool(FinishedKey, false)) return;

        SessionState.SetBool(FinishedKey, false);
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;

        PlayerPrefs.SetInt("NeonRush_BestScore", SessionState.GetInt(BestBeforeKey, 0));
        PlayerPrefs.Save();

        bool failed = SessionState.GetBool(FailedKey, false);
        if (failed)
        {
            Debug.LogError("SMOKE TEST GAGAL:\n" + SessionState.GetString(FailsKey, ""));
            EditorApplication.delayCall += () => EditorApplication.Exit(1);
            return;
        }

        Debug.Log("SMOKE TEST LULUS: kamera, parallax, koin acak, hazard 3D, 3 booster, tiling, pause, game over, restart.");
        EditorApplication.delayCall += () => EditorApplication.Exit(0);
    }
}
