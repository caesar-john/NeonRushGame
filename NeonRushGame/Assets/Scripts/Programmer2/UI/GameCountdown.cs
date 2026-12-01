
using System.Collections;
using TMPro;
using UnityEngine;

public class GameCountdown : MonoBehaviour
{
    [Header("UI Countdown")]
    [SerializeField] private GameObject countdownPanel;
    [SerializeField] private TMP_Text countdownText;

    [Header("Countdown Settings")]
    [SerializeField] private int countdownDuration = 3;

    [Header("Countdown Audio")]
    [SerializeField] private AudioSource countdownAudio;
    [SerializeField] private AudioClip countdownBeep;
    [SerializeField] private AudioClip goSound;

    public static bool IsCountingDown { get; private set; }

    private void Start()
    {
        StartCoroutine(StartCountdown());
    }

    private void OnDestroy()
    {
        IsCountingDown = false;
    }

    private IEnumerator StartCountdown()
    {
        IsCountingDown = true;

        // Menghentikan gameplay sementara
        Time.timeScale = 0f;

        // Menampilkan panel countdown
        if (countdownPanel != null) countdownPanel.SetActive(true);

        // Countdown 3, 2, 1
        for (int i = countdownDuration; i > 0; i--)
        {
            if (countdownText != null) countdownText.text = i.ToString();

            // Memutar suara pada setiap angka
            if (countdownAudio != null && countdownBeep != null)
            {
                countdownAudio.PlayOneShot(countdownBeep);
            }

            // Jeda satu detik sebelum angka berikutnya
            yield return new WaitForSecondsRealtime(1f);
        }

        // Menampilkan GO!
        if (countdownText != null) countdownText.text = "GO!";

        // Memutar suara GO sampai selesai
        if (countdownAudio != null && goSound != null)
        {
            countdownAudio.PlayOneShot(goSound);
            yield return new WaitForSecondsRealtime(goSound.length);
        }
        else
        {
            yield return new WaitForSecondsRealtime(1f);
        }

        // Jika pemain sempat menekan Pause saat countdown, tunggu sampai Resume
        while (GameManager.Instance != null && GameManager.Instance.State == GameState.Paused)
        {
            yield return null;
        }

        // Memulai gameplay kembali bila status masih Playing
        if (GameManager.Instance == null || GameManager.Instance.IsPlaying)
        {
            Time.timeScale = 1f;
        }

        // Menyembunyikan panel countdown
        if (countdownPanel != null) countdownPanel.SetActive(false);
        IsCountingDown = false;
    }
}
