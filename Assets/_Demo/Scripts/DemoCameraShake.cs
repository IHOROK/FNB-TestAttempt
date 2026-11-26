using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class DemoCameraShake : MonoBehaviour
{
    [SerializeField, Min(0f)] private float explosionAmplitude = 2.4f;
    [SerializeField, Min(0f)] private float explosionFrequency = 2.5f;
    [SerializeField, Min(0.05f)] private float explosionDuration = 0.4f;

    private CinemachineBasicMultiChannelPerlin noise;
    private float baseAmplitude;
    private float baseFrequency;
    private Coroutine activeShake;

    private void Awake()
    {
        CacheNoise();
    }

    public void ShakeForExplosion(float strength = 1f)
    {
        CacheNoise();
        if (noise == null) return;

        if (activeShake != null) StopCoroutine(activeShake);
        noise.AmplitudeGain = baseAmplitude;
        noise.FrequencyGain = baseFrequency;
        activeShake = StartCoroutine(ShakeRoutine(Mathf.Max(0f, strength)));
    }

    private IEnumerator ShakeRoutine(float strength)
    {
        var elapsed = 0f;
        while (elapsed < explosionDuration)
        {
            var fade = 1f - Mathf.Clamp01(elapsed / explosionDuration);
            noise.AmplitudeGain = baseAmplitude + explosionAmplitude * strength * fade;
            noise.FrequencyGain = baseFrequency + explosionFrequency * strength;
            elapsed += Time.deltaTime;
            yield return null;
        }

        noise.AmplitudeGain = baseAmplitude;
        noise.FrequencyGain = baseFrequency;
        activeShake = null;
    }

    private void CacheNoise()
    {
        if (noise != null) return;
        noise = GetComponent<CinemachineBasicMultiChannelPerlin>();
        if (noise == null) return;
        baseAmplitude = noise.AmplitudeGain;
        baseFrequency = noise.FrequencyGain;
    }
}
