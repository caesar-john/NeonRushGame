using System.Collections;
using UnityEngine;

public class CoinWork : MonoBehaviour
{
    // 1. Variabel
    [SerializeField] private int coinValue = 1;
    [SerializeField] private bool collectedCoin = false;
    [SerializeField] private float rotateSpeed = 100f;
    [SerializeField] private float floatUpSpeed = 6f;

    private Animator anim;
    private Collider coinCollider;
    private Vector3 startLocalPosition;
    private bool hasStartPosition;

    // 2. Fungsi bawaan Unity (Start & Update)
    void OnEnable()
    {
        collectedCoin = false;
        if (coinCollider != null) coinCollider.enabled = true;
        if (hasStartPosition) transform.localPosition = startLocalPosition;
    }

    void Start()
    {
        anim = GetComponent<Animator>();
        coinCollider = FindTriggerCollider();
        startLocalPosition = transform.localPosition;
        hasStartPosition = true;
    }

    private Collider FindTriggerCollider()
    {
        Collider[] colliders = GetComponents<Collider>();
        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i].isTrigger) return colliders[i];
        }

        return GetComponent<Collider>();
    }

    void Update()
    {
        transform.Rotate(0, rotateSpeed * Time.deltaTime, 0, Space.World);

        if (collectedCoin)
        {
            transform.Translate(Vector3.up * floatUpSpeed * Time.deltaTime, Space.World);
        }
    }

    // 3. Fungsi Pemicu Tabrakan (Dipanggil Saat Player Menyentuh Koin)
    void OnTriggerEnter(Collider other)
    {
        if (collectedCoin || other == null) return;
        if (!IsPlayer(other)) return;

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

    private void Collect()
    {
        collectedCoin = true;

        if (coinCollider != null) coinCollider.enabled = false;

        if (GameManager.Instance != null && GameManager.Instance.IsPlaying)
            GameManager.Instance.CollectCoin(coinValue);

        AudioManager.PlaySfx(SfxId.Coin);

        if (anim != null)
        {
            anim.Play("Shrink");
        }

        // Memanggil IEnumerator DeleteCoin() di bawahnya
        StartCoroutine(DeleteCoin());
    }

    // 4. Coroutine Jeda Penghapusan Koin
    IEnumerator DeleteCoin()
    {
        yield return new WaitForSeconds(0.5f);
        gameObject.SetActive(false);
    }
}