using UnityEngine;

[RequireComponent(typeof(Collider))]
public class Coin : MonoBehaviour
{
    [SerializeField] private int value = 1;
    [SerializeField] private float rotateSpeed = 120f;
    [SerializeField] private float bobHeight = 0.12f;
    [SerializeField] private float bobSpeed = 2.5f;

    private Vector3 basePosition;
    private bool baseCaptured;
    private bool magnetized;

    private void OnEnable()
    {
        basePosition = transform.position;
        baseCaptured = true;
        magnetized = false;
    }

    private void Update()
    {
        transform.Rotate(0f, rotateSpeed * Time.deltaTime, 0f, Space.World);

        if (TryMagnetPull()) return;

        if (!baseCaptured) return;
        float bob = Mathf.Sin(Time.time * bobSpeed) * bobHeight;
        transform.position = new Vector3(basePosition.x, basePosition.y + bob, basePosition.z);
    }

    private bool TryMagnetPull()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || !gm.IsPlaying) return false;

        PlayerBoosterController booster = PlayerBoosterController.ActiveInstance;
        if (booster == null || !booster.IsMagnetActive) return false;

        Transform player = gm.Player;
        if (player == null) return false;

        Vector3 target = player.position + Vector3.up * 1.1f;
        float radius = booster.MagnetRadius;
        float sqrDist = (target - transform.position).sqrMagnitude;

        if (!magnetized && sqrDist > radius * radius) return false;

        magnetized = true;
        float speed = Mathf.Max(booster.MagnetPullSpeed, gm.Speed * 2.8f);
        transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
        basePosition = transform.position;

        if ((target - transform.position).sqrMagnitude <= 1.8f)
            Collect();

        return true;
    }

    private void OnTriggerEnter(Collider other)
    {
        Debug.Log("Koin tersentuh oleh: " + other.name);

        if (other == null || !IsPlayer(other))
        {
            Debug.Log("Objek bukan Player");
            return;
        }

        Debug.Log("Player terdeteksi!");
        Collect();
    }

    private static bool IsPlayer(Collider other)
    {
        GameManager gameManager = GameManager.Instance;
        Transform player = gameManager != null ? gameManager.Player : null;

        if (player != null)
            return other.transform == player || other.transform.IsChildOf(player);

        return other.CompareTag("Player");
    }

    public void Collect()
    {
        if (GameManager.Instance == null || !GameManager.Instance.IsPlaying) return;

        GameManager.Instance.CollectCoin(value);
        AudioManager.PlaySfx(SfxId.Coin);

        if (PoolManager.Instance != null) PoolManager.Despawn(gameObject);
        else gameObject.SetActive(false);
    }
}
