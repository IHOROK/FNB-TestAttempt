using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
[DefaultExecutionOrder(100)]
public sealed class DemoPlayerExplosionKnockback : MonoBehaviour
{
    [SerializeField, Min(0f)] private float outwardImpulseMultiplier = 0.55f;
    [SerializeField, Min(0f)] private float upwardImpulseMultiplier = 0.75f;
    [SerializeField, Min(0f)] private float horizontalDamping = 3f;

    private CharacterController characterController;
    private Vector3 knockbackVelocity;

    private void Awake()
    {
        characterController = GetComponent<CharacterController>();
    }

    public void ApplyExplosion(Vector3 blastCenter, float blastRadius, float blastImpulse)
    {
        if (characterController == null) characterController = GetComponent<CharacterController>();
        if (characterController == null || blastRadius <= 0f) return;

        var distance = Vector3.Distance(characterController.bounds.center, blastCenter);
        var falloff = Mathf.Clamp01(1f - distance / blastRadius);
        if (falloff <= 0f) return;

        var outward = characterController.bounds.center - blastCenter;
        outward.y = 0f;
        if (outward.sqrMagnitude < 0.001f)
        {
            outward = transform.forward;
            outward.y = 0f;
        }

        outward.Normalize();
        var strength = blastImpulse * falloff;
        knockbackVelocity += outward * strength * outwardImpulseMultiplier;
        knockbackVelocity.y = Mathf.Max(0f, knockbackVelocity.y) + strength * upwardImpulseMultiplier;
    }

    private void Update()
    {
        if (characterController == null || !characterController.enabled || knockbackVelocity.sqrMagnitude < 0.0001f)
            return;

        var deltaTime = Time.deltaTime;
        if (characterController.isGrounded && knockbackVelocity.y < 0f)
            knockbackVelocity.y = 0f;

        knockbackVelocity.y += Physics.gravity.y * deltaTime;
        characterController.Move(knockbackVelocity * deltaTime);

        var horizontal = new Vector3(knockbackVelocity.x, 0f, knockbackVelocity.z);
        horizontal = Vector3.MoveTowards(horizontal, Vector3.zero, horizontalDamping * deltaTime);
        knockbackVelocity.x = horizontal.x;
        knockbackVelocity.z = horizontal.z;
        if (characterController.isGrounded && knockbackVelocity.y < 0f)
            knockbackVelocity.y = 0f;
    }
}
