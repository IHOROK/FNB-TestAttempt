using UnityEngine;

/// <summary>A single extinguishable fire effect placed on the active demo terrain.</summary>
public sealed class DemoFirePatch : MonoBehaviour
{
    public static event System.Action<DemoFirePatch> FireExtinguished;

    [SerializeField, Min(0.1f)] private float extinguishRadius = 1.8f;
    [SerializeField, Min(0f)] private float extinguishDelay = 0.15f;
    private bool extinguished;
    private AudioSource fireAudio;

    public bool IsBurning => !extinguished;
    public float ContactRadius => extinguishRadius;

    public void Initialize(AudioClip loopClip)
    {
        var trigger = gameObject.GetComponent<SphereCollider>();
        if (trigger == null) trigger = gameObject.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = extinguishRadius;
        if (loopClip == null) return;
        fireAudio = gameObject.AddComponent<AudioSource>();
        fireAudio.clip = loopClip;
        fireAudio.loop = true;
        fireAudio.playOnAwake = false;
        fireAudio.spatialBlend = 1f;
        fireAudio.minDistance = 5f;
        fireAudio.maxDistance = 35f;
        fireAudio.rolloffMode = AudioRolloffMode.Linear;
        fireAudio.volume = 0.65f;
        fireAudio.Play();
    }

    public void Extinguish()
    {
        if (extinguished) return;
        extinguished = true;
        FireExtinguished?.Invoke(this);
        foreach (var particles in GetComponentsInChildren<ParticleSystem>(true))
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (fireAudio != null) fireAudio.Stop();
        Destroy(gameObject, Mathf.Max(extinguishDelay, 0.1f));
    }

    public static int ExtinguishNearby(Vector3 center, float radius)
    {
        var fires = FindObjectsByType<DemoFirePatch>(FindObjectsSortMode.None);
        var extinguishedCount = 0;
        foreach (var fire in fires)
        {
            if (fire == null || !fire.IsBurning) continue;
            if ((fire.transform.position - center).sqrMagnitude > radius * radius) continue;
            fire.Extinguish();
            extinguishedCount++;
        }
        return extinguishedCount;
    }

    private void OnTriggerEnter(Collider other)
    {
        var projectile = other.GetComponentInParent<ThrowableProjectile>();
        if (projectile != null && projectile.ProjectileType == ThrowableProjectileType.FireExtinguisher)
            projectile.DetonateOnFire();

        if (IsPlayerCollider(other)) DemoFireHud.NotifyPlayerEnteredFire();
    }

    private void OnCollisionEnter(Collision collision)
    {
        var projectile = collision.collider.GetComponentInParent<ThrowableProjectile>();
        if (projectile != null && projectile.ProjectileType == ThrowableProjectileType.FireExtinguisher)
            projectile.DetonateOnFire();

        if (IsPlayerCollider(collision.collider)) DemoFireHud.NotifyPlayerEnteredFire();
    }

    private static bool IsPlayerCollider(Collider collider)
    {
        if (collider == null) return false;
        if (collider.CompareTag("Player")) return true;
        var root = collider.transform.root;
        return root != null && (root.CompareTag("Player") || root.name == "FirefighterPlayer");
    }
}
