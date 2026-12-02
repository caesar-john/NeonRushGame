using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// Mengelola efek parallax 3D multi-layer untuk map desainer (arah lari -X).
// Bangunan midground dan background dipisahkan dari segmen jalan sebelum
// Environment digandakan, lalu ditambah siluet neon skyline di kejauhan agar
// kedalaman visual terasa jelas saat berlari.
[DefaultExecutionOrder(500)]
[AddComponentMenu("Neon Rush/Integration/Neon Parallax Controller")]
public class NeonParallaxController : MonoBehaviour
{
    private const float MidgroundMinZ = 25.5f;
    private const float MidgroundMaxZ = 46f;
    private const float MidgroundFollowFactor = 0.25f;
    private const float BackgroundFollowFactor = 0.52f;
    private const float SkylineFollowFactor = 0.78f;
    private const float BehindBuffer = 55f;
    private const int CopiesPerLayer = 3;

    private sealed class LayerSegment
    {
        public Transform root;
        public float minX;
        public float maxX;
    }

    private sealed class ParallaxLayer
    {
        public string name;
        public float followFactor;
        public float segmentLength;
        public readonly List<LayerSegment> segments = new List<LayerSegment>();
        public int rearIndex;
        public int frontIndex;
    }

    private readonly List<ParallaxLayer> layers = new List<ParallaxLayer>();
    private Transform player;
    private float lastPlayerX;
    private bool initialized;

    public int LayerCount => layers.Count;

    public float GetLayerFollowFactor(int index)
    {
        if (index < 0 || index >= layers.Count) return 0f;
        return layers[index].followFactor;
    }

    public float GetLayerWorldX(int index)
    {
        if (index < 0 || index >= layers.Count || layers[index].segments.Count == 0) return 0f;
        return layers[index].segments[0].root.position.x;
    }

    public static NeonParallaxController Install(
        Transform environment,
        Transform followPlayer,
        float roadMinX,
        float roadMaxX)
    {
        if (environment == null || followPlayer == null) return null;

        Scene scene = environment.gameObject.scene;
        NeonParallaxController existing = FindFirstObjectByType<NeonParallaxController>();
        if (existing != null && existing.gameObject.scene == scene)
            return existing;

        GameObject host = new GameObject("NeonParallaxSystem");
        if (scene.IsValid() && scene.isLoaded)
            SceneManager.MoveGameObjectToScene(host, scene);

        NeonParallaxController controller = host.AddComponent<NeonParallaxController>();
        controller.Initialize(environment, followPlayer, roadMinX, roadMaxX);
        return controller;
    }

    private void Initialize(Transform environment, Transform followPlayer, float roadMinX, float roadMaxX)
    {
        player = followPlayer;
        lastPlayerX = player.position.x;

        float segmentLength = Mathf.Max(300f, roadMaxX - roadMinX);

        GameObject midContainer = new GameObject("Layer_Midground");
        midContainer.transform.SetParent(transform, false);
        midContainer.transform.position = Vector3.zero;

        GameObject bgContainer = new GameObject("Layer_Background");
        bgContainer.transform.SetParent(transform, false);
        bgContainer.transform.position = Vector3.zero;

        int midCount = 0;
        int bgCount = 0;
        Dictionary<Transform, Transform> movedContainers = new Dictionary<Transform, Transform>();

        for (int i = environment.childCount - 1; i >= 0; i--)
        {
            Transform child = environment.GetChild(i);
            if (child == null || !IsParallaxBuildingCandidate(child)) continue;

            float absZ = Mathf.Abs(child.position.z);
            if (absZ < MidgroundMinZ) continue;

            DisableColliders(child.gameObject);

            if (absZ <= MidgroundMaxZ)
            {
                child.SetParent(midContainer.transform, true);
                movedContainers[child] = midContainer.transform;
                midCount++;
            }
            else
            {
                child.SetParent(bgContainer.transform, true);
                movedContainers[child] = bgContainer.transform;
                bgCount++;
            }
        }

        // Pindahkan juga aksen neon gedung dari NeonEnvironmentEnricher agar ikut bergerak bersama gedungnya.
        if (movedContainers.Count > 0)
        {
            NeonParallaxAccentLink[] accentLinks = environment.GetComponentsInChildren<NeonParallaxAccentLink>(true);
            for (int i = 0; i < accentLinks.Length; i++)
            {
                NeonParallaxAccentLink link = accentLinks[i];
                if (link == null || link.source == null) continue;
                if (movedContainers.TryGetValue(link.source, out Transform targetContainer))
                {
                    link.transform.SetParent(targetContainer, true);
                }
            }
        }

        if (midCount > 0)
            BuildTiledLayer("Midground", midContainer.transform, MidgroundFollowFactor, roadMinX, roadMaxX, segmentLength);
        else
            Destroy(midContainer);

        if (bgCount > 0)
            BuildTiledLayer("Background", bgContainer.transform, BackgroundFollowFactor, roadMinX, roadMaxX, segmentLength);
        else
            Destroy(bgContainer);

        BuildFarSkylineLayer(roadMinX, roadMaxX, segmentLength);
        AdjustAtmosphereForDepth();

        initialized = layers.Count > 0;
        Debug.Log("[NeonParallaxController] Aktif dengan " + layers.Count + " layer parallax (mid=" +
                  midCount + ", bg=" + bgCount + ", skyline=procedural).", this);
    }

    private void LateUpdate()
    {
        if (!initialized || player == null) return;

        float currentX = player.position.x;
        float deltaX = currentX - lastPlayerX;
        lastPlayerX = currentX;

        for (int l = 0; l < layers.Count; l++)
        {
            ParallaxLayer layer = layers[l];
            if (layer.segments.Count < 2) continue;

            float shift = deltaX * layer.followFactor;
            if (Mathf.Abs(shift) > 0.00001f)
            {
                for (int s = 0; s < layer.segments.Count; s++)
                {
                    LayerSegment seg = layer.segments[s];
                    if (seg.root == null) continue;
                    seg.root.position += new Vector3(shift, 0f, 0f);
                    seg.minX += shift;
                    seg.maxX += shift;
                }
            }

            float behindThreshold = currentX + BehindBuffer;
            int guard = 0;

            while (layer.segments[layer.rearIndex].minX > behindThreshold && guard++ < layer.segments.Count)
            {
                LayerSegment rear = layer.segments[layer.rearIndex];
                LayerSegment front = layer.segments[layer.frontIndex];
                if (rear.root == null || front.root == null) break;

                float jump = front.minX - rear.maxX;
                rear.root.position += new Vector3(jump, 0f, 0f);
                rear.minX = front.minX - layer.segmentLength;
                rear.maxX = front.minX;

                layer.frontIndex = layer.rearIndex;
                layer.rearIndex = (layer.rearIndex + 1) % layer.segments.Count;
            }
        }
    }

    private void BuildTiledLayer(
        string layerName,
        Transform baseRoot,
        float followFactor,
        float minX,
        float maxX,
        float length)
    {
        ParallaxLayer layer = new ParallaxLayer
        {
            name = layerName,
            followFactor = followFactor,
            segmentLength = length
        };

        layer.segments.Add(new LayerSegment
        {
            root = baseRoot,
            minX = minX,
            maxX = maxX
        });

        for (int i = 1; i < CopiesPerLayer; i++)
        {
            GameObject copy = Instantiate(baseRoot.gameObject, transform);
            copy.name = baseRoot.name + "_Copy_" + i;
            copy.transform.position = baseRoot.position + Vector3.left * (length * i);

            layer.segments.Add(new LayerSegment
            {
                root = copy.transform,
                minX = minX - length * i,
                maxX = maxX - length * i
            });
        }

        layer.rearIndex = 0;
        layer.frontIndex = layer.segments.Count - 1;
        layers.Add(layer);
    }

    private void BuildFarSkylineLayer(float roadMinX, float roadMaxX, float length)
    {
        GameObject skylineRoot = new GameObject("Layer_FarSkyline");
        skylineRoot.transform.SetParent(transform, false);
        skylineRoot.transform.position = Vector3.zero;

        Material bodyMat = MakeSkylineMaterial("Parallax_TowerBody", new Color(0.03f, 0.045f, 0.09f), Color.black, 0f);
        Material cyanMat = MakeSkylineMaterial("Parallax_TowerCyan", new Color(0.05f, 0.4f, 0.55f), new Color(0.08f, 0.9f, 1f), 2.2f);
        Material magentaMat = MakeSkylineMaterial("Parallax_TowerMagenta", new Color(0.4f, 0.05f, 0.45f), new Color(1f, 0.18f, 0.85f), 2.2f);

        System.Random rng = new System.Random(2095);
        float step = 36f;

        for (float x = roadMinX + 18f; x < roadMaxX - 18f; x += step)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float z = side * (92f + (float)rng.NextDouble() * 28f);
                float width = 14f + (float)rng.NextDouble() * 14f;
                float depth = 14f + (float)rng.NextDouble() * 14f;
                float height = 38f + (float)rng.NextDouble() * 68f;

                GameObject tower = GameObject.CreatePrimitive(PrimitiveType.Cube);
                tower.name = "SkylineTower";
                tower.transform.SetParent(skylineRoot.transform, false);
                tower.transform.position = new Vector3(x, height * 0.5f - 2f, z);
                tower.transform.localScale = new Vector3(width, height, depth);

                Collider col = tower.GetComponent<Collider>();
                if (col != null)
                {
                    col.enabled = false;
                    DestroyImmediate(col);
                }

                Renderer rend = tower.GetComponent<Renderer>();
                if (rend != null && bodyMat != null)
                {
                    rend.sharedMaterial = bodyMat;
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                Material accent = rng.NextDouble() < 0.55 ? cyanMat : magentaMat;
                GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
                strip.name = "SkylineNeonStrip";
                strip.transform.SetParent(tower.transform, false);
                strip.transform.localPosition = new Vector3(0f, 0.485f, side > 0 ? -0.51f : 0.51f);
                strip.transform.localScale = new Vector3(0.85f, 0.025f, 0.04f);

                Collider stripCol = strip.GetComponent<Collider>();
                if (stripCol != null)
                {
                    stripCol.enabled = false;
                    DestroyImmediate(stripCol);
                }

                Renderer stripRend = strip.GetComponent<Renderer>();
                if (stripRend != null && accent != null)
                {
                    stripRend.sharedMaterial = accent;
                    stripRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        BuildTiledLayer("FarSkyline", skylineRoot.transform, SkylineFollowFactor, roadMinX, roadMaxX, length);
    }

    private static bool IsParallaxBuildingCandidate(Transform child)
    {
        string name = child.name;

        if (name.StartsWith("__NeonEnvironmentAssets", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Neon_Cyber_Gapura", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Marka", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Street_4Lane", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Lane_Marking", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Plane", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("coin", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Coin_Gold_Lightning", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("NeonHazard", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Barrier-", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Scifi_WidthLaser", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Tempra", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("GranFury", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("StreetLight", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("hydrant", System.StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Tree", System.StringComparison.OrdinalIgnoreCase)) return false;

        return child.GetComponentInChildren<Renderer>(true) != null;
    }

    private static void DisableColliders(GameObject root)
    {
        Collider[] cols = root.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < cols.Length; i++)
            cols[i].enabled = false;
    }

    private static void AdjustAtmosphereForDepth()
    {
        if (RenderSettings.fog && RenderSettings.fogMode == FogMode.Linear && RenderSettings.fogEndDistance < 320f)
        {
            RenderSettings.fogStartDistance = Mathf.Max(RenderSettings.fogStartDistance, 65f);
            RenderSettings.fogEndDistance = 340f;
        }

        Camera cam = Camera.main;
        if (cam != null && cam.farClipPlane < 500f)
            cam.farClipPlane = 500f;
    }

    private static Material MakeSkylineMaterial(string name, Color color, Color emission, float emissionStrength)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) return null;

        Material mat = new Material(shader);
        mat.name = name;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);

        if (emissionStrength > 0f && mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emission * emissionStrength);
        }

        return mat;
    }
}
