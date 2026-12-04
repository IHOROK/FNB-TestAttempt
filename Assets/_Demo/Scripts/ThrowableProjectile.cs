using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum ThrowableProjectileType
{
    Axe,
    FireExtinguisher
}

/// <summary>Collision and chain-explosion behavior for a thrown demo item.</summary>
public sealed class ThrowableProjectile : MonoBehaviour
{
    private const float ActiveMotionSpeed = 0.35f;
    private const float RocketDuration = 2f;
    private const float AcrobaticsDuration = 2f;
    private const float NormalExplosionDelay = 2f;
    private const float RocketChance = 0.25f;//0.1f;
    private const float AcrobaticsChance = 0.25f;//0.2f;
    private const float RocketSpeed = 16f;
    private const float AcrobaticsSpinSpeed = 22f;
    private const float AcrobaticsBounceImpulse = 4.5f;
    private const float ExplosionEffectLifetime = 4.2f;
    private const string ExplosionEffectResourcePath = "FireExtinguisherBlast";
    private const string ExplosionSoundResourcePath = "Explosion1";
    private const string CollisionSoundResourcePath = "Impact";
    private const float MetalCollisionPitch = 1.15f;
    private const float AxeCollisionPitch = 0.82f;
    private const float CollisionSoundVolume = 0.75f;
    private static AudioClip collisionSoundClip;
    private static GameObject explosionEffectPrefab;
    private static AudioClip explosionSoundClip;
    private ThrowableProjectileType type;
    private Transform ownerRoot;
    private float blastRadius;
    private float blastImpulse;
    private float chainDelay;
    private AudioClip blastSound;
    private Rigidbody body;
    private bool explosionScheduled;
    private float nextFireContactCheck;
    private float specialMotionEndTime;
    private bool rocketFlight;
    private bool acrobatics;
    private bool fireReactionStarted;

    public ThrowableProjectileType ProjectileType => type;
    public bool IsExplosionScheduled => explosionScheduled;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    private void FixedUpdate()
    {
        if (type != ThrowableProjectileType.FireExtinguisher || explosionScheduled) return;
        if (rocketFlight && body != null)
        {
            body.linearVelocity = transform.up * RocketSpeed;
            body.angularVelocity = transform.forward * 8f;
            if (Time.time >= specialMotionEndTime) ScheduleExplosion(0f);
            return;
        }
        if (acrobatics && body != null)
        {
            body.angularVelocity = transform.up * AcrobaticsSpinSpeed;
            if (Time.time >= specialMotionEndTime)
            {
                ScheduleExplosion(0f);
                return;
            }
            if (body.IsSleeping() || body.linearVelocity.y < 0.15f)
                body.AddForce(Vector3.up * AcrobaticsBounceImpulse, ForceMode.Impulse);
            return;
        }
        if (Time.fixedTime < nextFireContactCheck) return;
        nextFireContactCheck = Time.fixedTime + 0.1f;
        var fires = FindObjectsByType<DemoFirePatch>(FindObjectsSortMode.None);
        var projectileColliders = GetComponentsInChildren<Collider>();
        foreach (var fire in fires)
        {
            if (fire == null || !fire.IsBurning) continue;
            var radiusSquared = fire.ContactRadius * fire.ContactRadius;
            if (projectileColliders.Length == 0)
            {
                if ((transform.position - fire.transform.position).sqrMagnitude <= radiusSquared)
                {
                    StartFireReaction();
                    return;
                }
                continue;
            }

            foreach (var projectileCollider in projectileColliders)
            {
                if (projectileCollider == null || !projectileCollider.enabled) continue;
                var closest = projectileCollider.bounds.ClosestPoint(fire.transform.position);
                if ((closest - fire.transform.position).sqrMagnitude > radiusSquared) continue;
                StartFireReaction();
                return;
            }
        }
    }

    public void Initialize(ThrowableProjectileType projectileType, Transform owner, float radius, float impulse, float delay, AudioClip sound)
    {
        type = projectileType;
        ownerRoot = owner;
        blastRadius = radius;
        blastImpulse = impulse;
        chainDelay = delay;
        blastSound = sound;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision == null) return;
        if (type == ThrowableProjectileType.FireExtinguisher || IsActivelyMoving())
            PlayCollisionSound(collision.GetContact(0).point);
        HandleFireContact(collision.collider);
        if (type != ThrowableProjectileType.Axe || !IsActivelyMoving() || collision == null) return;
        var target = collision.collider.GetComponentInParent<ThrowableProjectile>();
        if (target != null && target.type == ThrowableProjectileType.FireExtinguisher)
            target.DetonateImmediately();
    }

    private void PlayCollisionSound(Vector3 position)
    {
        if (collisionSoundClip == null)
            collisionSoundClip = Resources.Load<AudioClip>(CollisionSoundResourcePath);
        if (collisionSoundClip == null) return;

        var soundObject = new GameObject("Projectile Collision Sound");
        soundObject.transform.position = position;
        var source = soundObject.AddComponent<AudioSource>();
        source.clip = collisionSoundClip;
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 3f;
        source.maxDistance = 45f;
        source.volume = CollisionSoundVolume;
        source.pitch = type == ThrowableProjectileType.FireExtinguisher ? MetalCollisionPitch : AxeCollisionPitch;
        source.Play();
        Destroy(soundObject, collisionSoundClip.length / Mathf.Abs(source.pitch) + 0.1f);
    }

    private void OnTriggerEnter(Collider other)
    {
        HandleFireContact(other);
    }

    private void HandleFireContact(Collider other)
    {
        if (other == null) return;
        var fire = other.GetComponentInParent<DemoFirePatch>();
        if (fire == null) return;
        if (type == ThrowableProjectileType.FireExtinguisher)
        {
            StartFireReaction();
            return;
        }
        if (type == ThrowableProjectileType.Axe && IsActivelyMoving())
        {
            var nearby = FindObjectsByType<ThrowableProjectile>(FindObjectsSortMode.None);
            foreach (var projectile in nearby)
                if (projectile != this && projectile.type == ThrowableProjectileType.FireExtinguisher &&
                    (projectile.transform.position - fire.transform.position).sqrMagnitude <= blastRadius * blastRadius)
                    projectile.StartFireReaction();
        }
    }

    public void DetonateOnFire()
    {
        if (type == ThrowableProjectileType.FireExtinguisher) StartFireReaction();
    }

    private void DetonateImmediately()
    {
        if (type != ThrowableProjectileType.FireExtinguisher || explosionScheduled) return;
        fireReactionStarted = true;
        rocketFlight = false;
        acrobatics = false;
        ScheduleExplosion(0f);
    }

    private void StartFireReaction()
    {
        if (type != ThrowableProjectileType.FireExtinguisher || fireReactionStarted || explosionScheduled) return;
        fireReactionStarted = true;

        var roll = Random.value;
        if (roll < RocketChance)
        {
            rocketFlight = true;
            specialMotionEndTime = Time.time + RocketDuration;
            if (body != null)
            {
                body.isKinematic = false;
                body.WakeUp();
                body.linearVelocity = transform.up * RocketSpeed;
                body.angularVelocity = transform.forward * 8f;
            }
            PlayWhistle(transform.position);
            DemoFireHud.NotifyExtinguisherRocket();
            return;
        }

        if (roll < RocketChance + AcrobaticsChance)
        {
            acrobatics = true;
            specialMotionEndTime = Time.time + AcrobaticsDuration;
            if (body != null)
            {
                body.isKinematic = false;
                body.WakeUp();
                body.AddForce(Vector3.up * AcrobaticsBounceImpulse, ForceMode.Impulse);
                body.angularVelocity = transform.up * AcrobaticsSpinSpeed;
            }
            PlayWhistle(transform.position);
            DemoFireHud.NotifyExtinguisherSpinning();
            return;
        }

        PlayWhistle(transform.position);
        DemoFireHud.NotifyExtinguisherTimer();
        ScheduleExplosion(NormalExplosionDelay);
    }

    private bool IsActivelyMoving()
    {
        return body != null && !body.IsSleeping() && body.linearVelocity.sqrMagnitude > ActiveMotionSpeed * ActiveMotionSpeed;
    }

    private void ScheduleExplosion(float delay)
    {
        if (type != ThrowableProjectileType.FireExtinguisher || explosionScheduled) return;
        explosionScheduled = true;
        if (body != null)
        {
            if (!rocketFlight && !acrobatics)
            {
                body.isKinematic = false;
                body.WakeUp();
            }
        }
        StartCoroutine(ExplodeAfter(delay));
    }

    private IEnumerator ExplodeAfter(float delay)
    {
        if (delay > 0f) yield return new WaitForSeconds(delay);
        Explode();
    }

    private void PlayWhistle(Vector3 position)
    {
        if (blastSound == null) return;
        var audioObject = new GameObject("Fire Extinguisher Whistle");
        audioObject.transform.position = position;
        var source = audioObject.AddComponent<AudioSource>();
        source.clip = blastSound;
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 4f;
        source.maxDistance = 65f;
        source.volume = 0.9f;
        source.Play();
        Destroy(audioObject, blastSound.length + 0.1f);
    }

    private void Explode()
    {
        var center = transform.position;
        DemoFirePatch.ExtinguishNearby(center, blastRadius);
        var cameraShake = FindFirstObjectByType<DemoCameraShake>();
        if (cameraShake != null) cameraShake.ShakeForExplosion();
        CreateExplosionEffect(center, blastRadius);
        var affected = Physics.OverlapSphere(center, blastRadius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        var affectedBodies = new HashSet<Rigidbody>();
        var affectedPlayers = new HashSet<DemoPlayerExplosionKnockback>();
        foreach (var hit in affected)
        {
            if (hit == null) continue;
            var playerKnockback = hit.GetComponentInParent<DemoPlayerExplosionKnockback>();
            if (playerKnockback != null)
            {
                if (affectedPlayers.Add(playerKnockback))
                    playerKnockback.ApplyExplosion(center, blastRadius, blastImpulse);
                continue;
            }
            if (IsOwnerCollider(hit.transform)) continue;
            var affectedBody = hit.attachedRigidbody;
            if (affectedBody == null || affectedBody == body || !affectedBodies.Add(affectedBody)) continue;

            affectedBody.AddExplosionForce(blastImpulse, center, blastRadius, 0.35f, ForceMode.Impulse);
            var otherProjectile = affectedBody.GetComponent<ThrowableProjectile>();
            if (otherProjectile != null && otherProjectile.type == ThrowableProjectileType.FireExtinguisher)
                otherProjectile.StartFireReaction();
        }

        if (body != null) body.detectCollisions = false;
        foreach (var collider in GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        Destroy(gameObject);
    }

    private bool IsOwnerCollider(Transform candidate)
    {
        return ownerRoot != null && (candidate == ownerRoot || candidate.IsChildOf(ownerRoot));
    }

    private static void CreateExplosionEffect(Vector3 position, float radius)
    {
        if (explosionEffectPrefab == null)
            explosionEffectPrefab = Resources.Load<GameObject>(ExplosionEffectResourcePath);

        if (explosionEffectPrefab == null)
        {
            Debug.LogError($"Missing explosion effect prefab at Resources/{ExplosionEffectResourcePath}.prefab");
            return;
        }

        var effectObject = Instantiate(explosionEffectPrefab, position, Quaternion.identity);
        effectObject.name = "Fire Extinguisher Blast";
        if (explosionSoundClip == null)
            explosionSoundClip = Resources.Load<AudioClip>(ExplosionSoundResourcePath);
        if (explosionSoundClip != null)
            AudioSource.PlayClipAtPoint(explosionSoundClip, position, 0.85f);
        else
            Debug.LogWarning($"Missing explosion sound at Resources/{ExplosionSoundResourcePath}.wav");

        var particles = effectObject.GetComponent<ParticleSystem>();
        var shape = particles.shape;
        shape.radius = Mathf.Clamp(radius * 0.12f, 0.3f, 0.75f);

        var lightObject = new GameObject("Blast Flash");
        lightObject.transform.position = position;
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.48f, 0.12f);
        light.intensity = 4f;
        light.range = radius * 1.2f;
        Destroy(lightObject, 0.22f);

        particles.Play(true);
        Destroy(effectObject, ExplosionEffectLifetime);
    }
}
