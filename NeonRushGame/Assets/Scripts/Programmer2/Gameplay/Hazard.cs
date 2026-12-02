using System.Collections.Generic;
using UnityEngine;

public class Hazard : MonoBehaviour
{
    [Tooltip("Matikan jika collision karakter ditangani sendiri oleh PlayerController.")]
    [SerializeField] private bool endGameOnTouch = true;

    [Tooltip("Jarak aman di atas rintangan. Pemain yang sudah melompat melewati puncak rintangan tidak dianggap menabrak.")]
    [SerializeField] private float jumpClearance = 0.25f;

    private Collider hazardCollider;
    private Collider HazardCollider => hazardCollider != null ? hazardCollider : (hazardCollider = GetComponent<Collider>());

    private readonly HashSet<Collider> phasedColliders = new HashSet<Collider>();
    private Animator playerAnimator;
    private bool isProcessingHit;

    private void OnEnable()
    {
        isProcessingHit = false;
        playerAnimator = null;
        phasedColliders.Clear();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other == null || !IsPlayer(other)) return;

        if (IsPhaseActiveFor(other))
        {
            phasedColliders.Add(other);
            return;
        }

        TryHit(other);
    }

    private void OnTriggerStay(Collider other)
    {
        if (other == null || !IsPlayer(other)) return;

        if (IsPhaseActiveFor(other))
        {
            phasedColliders.Add(other);
            return;
        }

        // Jika pemain masuk ke rintangan saat booster Tembus aktif lalu durasinya habis
        // di tengah jalan, biarkan pemain keluar dengan aman dari rintangan ini.
        if (phasedColliders.Contains(other)) return;

        TryHit(other);
    }

    private void OnTriggerExit(Collider other)
    {
        if (other != null) phasedColliders.Remove(other);
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryHit(collision.collider);
    }

    private static bool IsPhaseActiveFor(Collider other)
    {
        PlayerBoosterController booster = null;
        if (GameManager.Instance != null && GameManager.Instance.Player != null)
        {
            booster = GameManager.Instance.Player.GetComponentInParent<PlayerBoosterController>();
        }
        if (booster == null && other != null)
        {
            booster = other.GetComponentInParent<PlayerBoosterController>();
        }
        if (booster == null) booster = PlayerBoosterController.ActiveInstance;
        return booster != null && booster.IsPhaseActive;
    }

    private void TryHit(Collider other)
    {
        if (other == null || !IsPlayer(other)) return;

        if (GameManager.Instance == null || !GameManager.Instance.IsPlaying) return;

        // Booster Tembus (Abu-abu): pemain menembus rintangan tanpa terkena tabrakan.
        if (IsPhaseActiveFor(other))
        {
            phasedColliders.Add(other);
            return;
        }

        Debug.Log("HAZARD TERDETEKSI: " + other.name);

        // Abaikan tabrakan jika pemain berhasil melompati rintangan.
        if (WasJumpedOver(other)) return;

        // Mencegah tabrakan diproses berulang kali.
        if (isProcessingHit) return;

        isProcessingHit = true;

        // Putar suara tabrakan.
        AudioManager.PlaySfx(SfxId.Crash);

        // Ambil Animator dari child Player.
        playerAnimator = other.GetComponentInChildren<Animator>();

        PlayerMovement movement = other.GetComponentInParent<PlayerMovement>();

        if (movement != null)
        {
            movement.StopMovement();
        }

        // Jalankan animasi Falling (termasuk jika menabrak saat melompat).
        if (playerAnimator != null)
        {
            playerAnimator.SetTrigger("Hit");
            if (playerAnimator.GetCurrentAnimatorStateInfo(0).IsName("Jump") &&
                playerAnimator.HasState(0, Animator.StringToHash("Falling")))
            {
                playerAnimator.CrossFadeInFixedTime("Falling", 0.08f, 0);
            }
        }

        // Game Over akan dipanggil setelah animasi selesai (dengan batas waktu aman).
        StartCoroutine(EndGameAfterFalling());
    }

    private System.Collections.IEnumerator EndGameAfterFalling()
    {
        if (playerAnimator != null)
        {
            float elapsed = 0f;
            const float maxWait = 1.5f;

            while (elapsed < maxWait)
            {
                AnimatorStateInfo info = playerAnimator.GetCurrentAnimatorStateInfo(0);
                if (info.IsName("Falling") && info.normalizedTime >= 0.95f) break;
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        if (endGameOnTouch && GameManager.Instance != null)
        {
            GameManager.Instance.EndGame();
        }
    }

    private bool WasJumpedOver(Collider other)
    {
        Collider own = HazardCollider;
        if (own == null) return false;

        float playerBottom = other.bounds.min.y;
        float hazardTop = own.bounds.max.y;

        return playerBottom >= hazardTop - jumpClearance;
    }

    private static bool IsPlayer(Collider other)
    {
        GameManager gameManager = GameManager.Instance;
        Transform player = gameManager != null ? gameManager.Player : null;

        if (player != null)
            return other.transform == player || other.transform.IsChildOf(player);

        return other.CompareTag("Player");
    }
}
