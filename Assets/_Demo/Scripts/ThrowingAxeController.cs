using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Unity.Cinemachine;

/// <summary>Select, charge, and throw the firefighter's held equipment.</summary>
public sealed class ThrowingAxeController : MonoBehaviour
{
    [SerializeField] private Transform[] heldItems = new Transform[2];
    [SerializeField] private Transform shoulderBone;
    [SerializeField, Min(0.1f)] private float fullChargeSeconds = 3f;
    [SerializeField, Min(0.1f), Tooltip("Time for the aim angle to move from -60 to the configured maximum.")] private float aimChargeSeconds = 1.5f;
    [SerializeField, Range(-60f, 10f), Tooltip("Vertical aiming angle at full charge. Charging interpolates from -60 degrees to this value.")] private float aimUpAngleDegrees = 10f;
    [SerializeField, Min(0f)] private float minimumSpeed = 9f;
    [SerializeField, Min(0f)] private float maximumSpeed = 24f;
    [SerializeField, Min(0f)] private float spinRadiansPerSecond = 14f;
    [SerializeField, Min(0.1f), Tooltip("Blast radius in meters.")] private float extinguisherBlastRadius = 3.5f;
    [SerializeField, Min(0f), Tooltip("Impulse applied to nearby rigidbodies.")] private float extinguisherBlastImpulse = 8f;
    [SerializeField, Min(0f), Tooltip("Delay before an extinguisher hit by the blast explodes.")] private float chainExplosionDelay = 0.35f;
    [SerializeField, Tooltip("Short pressure whistle followed by the extinguisher blast.")] private AudioClip extinguisherBlastSound;
    [SerializeField, Range(8, 80)] private int trajectorySegments = 36;
    [SerializeField, Min(0.1f)] private float trajectoryDuration = 2.5f;

    private static readonly string[] ItemNames = { "Сокира", "Вогнегасник" };
    private const float SpeedChargeRateMultiplier = 2f;
    private static GUIStyle headerStyle;
    private static Material projectileTrailMaterial;
    private LineRenderer trajectoryLine;
    private Material lineMaterial;
    private bool charging;
    private float chargeStartedAt;
    private int selectedIndex;
    private Renderer[] characterRenderers;
    private Material[][] originalMaterials;
    private Material[][] translucentMaterials;
    private ShadowCastingMode[] originalShadowModes;
    private CinemachineThirdPersonFollow cameraFollow;
    private Transform cameraTarget;
    private Vector3 originalCameraTargetPosition;
    private Vector3 originalShoulderOffset;
    private float originalCameraDistance;
    private float originalVerticalArmLength;
    private CinemachineRotationComposer cameraComposer;
    private Vector3 originalLookTargetOffset;
    private bool[] originalRendererEnabled;
    private StarterAssets.ThirdPersonController playerCameraController;
    private float originalCameraTopClamp;
    private float originalCameraBottomClamp;
    private bool originalStrafeMode;
    private bool firstPersonCameraActive;

    private void Awake()
    {
        if (heldItems == null || heldItems.Length < 2)
            System.Array.Resize(ref heldItems, 2);

        var hand = FindChild(transform, "hand.R");
        if (shoulderBone == null) shoulderBone = FindChild(transform, "shoulder.R");
        if (heldItems[0] == null) heldItems[0] = FindChild(hand != null ? hand : transform, "HeldAxe");
        if (heldItems[1] == null) heldItems[1] = FindChild(hand != null ? hand : transform, "HeldFireExtinguisher");
        for (var i = 0; i < heldItems.Length; i++)
        {
            if (heldItems[i] == null) continue;
            heldItems[i].gameObject.SetActive(i == selectedIndex);
            foreach (var collider in heldItems[i].GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
        }

        CacheCharacterMaterials();
        CreateTrajectoryLine();
        var cinemachineCamera = FindFirstObjectByType<CinemachineCamera>();
        if (cinemachineCamera != null)
        {
            cameraFollow = cinemachineCamera.GetComponent<CinemachineThirdPersonFollow>();
            if (cameraFollow != null)
            {
                originalShoulderOffset = cameraFollow.ShoulderOffset;
                originalCameraDistance = cameraFollow.CameraDistance;
                originalVerticalArmLength = cameraFollow.VerticalArmLength;
            }
            cameraComposer = cinemachineCamera.GetComponent<CinemachineRotationComposer>();
            if (cameraComposer != null) originalLookTargetOffset = cameraComposer.TargetOffset;
        }
        cameraTarget = FindChild(transform, "PlayerCameraRoot");
        if (cameraTarget != null) originalCameraTargetPosition = cameraTarget.localPosition;
        playerCameraController = GetComponent<StarterAssets.ThirdPersonController>();
        if (playerCameraController != null)
        {
            originalCameraTopClamp = playerCameraController.TopClamp;
            originalCameraBottomClamp = playerCameraController.BottomClamp;
            originalStrafeMode = playerCameraController.StrafeMode;
        }
    }

    private void Start()
    {
        SelectItem(1);
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        var mouse = Mouse.current;
        SetFirstPersonCamera(mouse != null && mouse.rightButton.isPressed);
        if (firstPersonCameraActive && !charging && GetSelectedItem() != null)
            DrawTrajectory(GetZoomThrowVelocity());
        else if (trajectoryLine != null && !charging)
            trajectoryLine.enabled = false;

        if (keyboard != null && (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame))
            SelectItem(0);
        else if (keyboard != null && (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame))
            SelectItem(1);

        var chargePressed = (keyboard != null && keyboard.gKey.wasPressedThisFrame) ||
                            (mouse != null && mouse.leftButton.wasPressedThisFrame);
        if (firstPersonCameraActive && mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            ThrowSelected(GetZoomThrowVelocity());
            trajectoryLine.enabled = false;
            return;
        }
        if (chargePressed && GetSelectedItem() != null)
        {
            charging = true;
            chargeStartedAt = Time.time;
            SetCharacterTranslucent(true);
        }

        if (!charging) return;

        if (GetSelectedItem() == null)
        {
            charging = false;
            trajectoryLine.enabled = false;
            SetCharacterTranslucent(false);
            return;
        }

        var elapsed = Time.time - chargeStartedAt;
        var charge = Mathf.Clamp01(elapsed / fullChargeSeconds);
        var aimCharge = Mathf.Clamp01(elapsed / aimChargeSeconds);
        DrawTrajectory(GetLaunchVelocity(charge, aimCharge));
        var chargeReleased = (keyboard != null && keyboard.gKey.wasReleasedThisFrame) ||
                             (mouse != null && mouse.leftButton.wasReleasedThisFrame);
        if (chargeReleased)
        {
            ThrowSelected(GetLaunchVelocity(charge, aimCharge));
            charging = false;
            trajectoryLine.enabled = false;
            SetCharacterTranslucent(false);
        }
    }

    private void SetFirstPersonCamera(bool active)
    {
        if (firstPersonCameraActive == active) return;
        firstPersonCameraActive = active;
        if (playerCameraController != null)
        {
            playerCameraController.TopClamp = originalCameraTopClamp;
            playerCameraController.BottomClamp = active ? -89f : originalCameraBottomClamp;
            playerCameraController.StrafeMode = active || originalStrafeMode;
        }
        if (cameraFollow != null)
        {
            cameraFollow.CameraDistance = active ? 0.05f : originalCameraDistance;
            cameraFollow.ShoulderOffset = active ? Vector3.zero : originalShoulderOffset;
            cameraFollow.VerticalArmLength = active ? 0f : originalVerticalArmLength;
        }
        if (cameraComposer != null)
            cameraComposer.TargetOffset = active ? Vector3.zero : originalLookTargetOffset;
        if (cameraTarget != null)
        {
            var position = originalCameraTargetPosition;
            if (active) position.y = 1.62f;
            cameraTarget.localPosition = position;
        }
        SetCharacterTranslucent(charging);
    }

    private void SelectItem(int index)
    {
        if (index < 0 || index >= heldItems.Length || index == selectedIndex) return;
        charging = false;
        if (trajectoryLine != null) trajectoryLine.enabled = false;
        SetCharacterTranslucent(false);
        if (heldItems[selectedIndex] != null) heldItems[selectedIndex].gameObject.SetActive(false);
        selectedIndex = index;
        if (heldItems[selectedIndex] != null) heldItems[selectedIndex].gameObject.SetActive(true);
    }

    private Transform GetSelectedItem()
    {
        return heldItems != null && selectedIndex < heldItems.Length ? heldItems[selectedIndex] : null;
    }

    private Vector3 GetLaunchVelocity(float charge, float aimCharge)
    {
        var direction = firstPersonCameraActive ? GetCenterScreenAimDirection() : GetLaunchDirection(aimCharge);
        var speedCharge = Mathf.Clamp01(charge * SpeedChargeRateMultiplier);
        return direction * Mathf.Lerp(minimumSpeed, maximumSpeed, speedCharge);
    }

    private Vector3 GetZoomThrowVelocity()
    {
        return GetCenterScreenAimDirection() * minimumSpeed;
    }

    private Vector3 GetCenterScreenAimDirection()
    {
        var aimCamera = Camera.main;
        if (aimCamera == null) return transform.forward;
        var ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        return ray.direction.normalized;
    }

    private Vector3 GetLaunchDirection(float charge)
    {
        var horizontalForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (horizontalForward.sqrMagnitude < 0.0001f) horizontalForward = transform.forward;
        var elevation = Mathf.Lerp(-60f, aimUpAngleDegrees, charge) * Mathf.Deg2Rad;
        return (horizontalForward * Mathf.Cos(elevation) + Vector3.up * Mathf.Sin(elevation)).normalized;
    }

    private Vector3 GetLaunchOrigin()
    {
        var shoulder = shoulderBone != null ? shoulderBone.position : transform.position + Vector3.up * 1.45f;
        return shoulder + transform.forward * 0.25f + transform.right * 0.15f;
    }

    private void Throw(Transform item, Vector3 velocity)
    {
        var previousPosition = item.position;
        item.SetParent(null, true);
        item.position = GetLaunchOrigin();
        item.rotation = Quaternion.FromToRotation(item.up, velocity.normalized) * item.rotation;
        item.gameObject.SetActive(true);

        var meshCollider = item.GetComponent<MeshCollider>();
        if (meshCollider != null) meshCollider.convex = true;
        if (selectedIndex == 0 && item.GetComponent<Collider>() == null)
        {
            var axeCollider = item.gameObject.AddComponent<BoxCollider>();
            axeCollider.center = new Vector3(0f, 0f, 0.35f);
            axeCollider.size = new Vector3(0.18f, 0.18f, 0.9f);
        }
        else if (item.GetComponent<Collider>() == null)
        {
            item.gameObject.AddComponent<BoxCollider>();
        }

        foreach (var collider in item.GetComponentsInChildren<Collider>(true))
        {
            if (collider is MeshCollider mesh) mesh.convex = true;
            collider.enabled = true;
        }

        var playerColliders = GetComponentsInChildren<Collider>(true);
        var itemColliders = item.GetComponentsInChildren<Collider>(true);
        foreach (var playerCollider in playerColliders)
        foreach (var itemCollider in itemColliders)
            if (playerCollider != itemCollider) Physics.IgnoreCollision(playerCollider, itemCollider, true);

        var castCollider = itemColliders.Length > 0 ? itemColliders[0] : null;
        if (castCollider != null)
        {
            var launchOffset = item.position - previousPosition;
            if (launchOffset.sqrMagnitude > 0.0001f &&
                castCollider is BoxCollider box &&
                Physics.BoxCast(previousPosition + box.center, box.size * 0.5f, launchOffset.normalized,
                    out var launchHit, item.rotation, launchOffset.magnitude, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore))
                item.position = launchHit.point + launchHit.normal * (box.size.magnitude * 0.5f + 0.03f);
        }

        var body = item.gameObject.AddComponent<Rigidbody>();
        body.mass = selectedIndex == 0 ? 0.8f : 1.2f;
        body.collisionDetectionMode = selectedIndex == 0 ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.linearVelocity = velocity;
        body.angularVelocity = velocity.normalized * spinRadiansPerSecond;
        AddProjectileTrail(item);

        var projectile = item.gameObject.AddComponent<ThrowableProjectile>();
        var projectileType = selectedIndex == 0 ? ThrowableProjectileType.Axe : ThrowableProjectileType.FireExtinguisher;
        projectile.Initialize(projectileType, transform, extinguisherBlastRadius, extinguisherBlastImpulse, chainExplosionDelay, extinguisherBlastSound);
    }

    private void AddProjectileTrail(Transform item)
    {
        var trail = item.GetComponent<TrailRenderer>();
        if (trail == null) trail = item.gameObject.AddComponent<TrailRenderer>();
        trail.time = 0.375f;
        trail.minVertexDistance = 0.08f;
        trail.numCornerVertices = 3;
        trail.numCapVertices = 3;
        trail.widthMultiplier = selectedIndex == 0 ? 0.09f : 0.12f;
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.2f, 1f), new Keyframe(1f, 0f));
        var start = selectedIndex == 0 ? new Color(1f, 0.78f, 0.25f, 0.95f) : new Color(0.82f, 0.93f, 1f, 0.9f);
        var end = selectedIndex == 0 ? new Color(1f, 0.2f, 0.03f, 0f) : new Color(0.45f, 0.75f, 1f, 0f);
        trail.colorGradient = new Gradient();
        trail.colorGradient.SetKeys(
            new[] { new GradientColorKey(start, 0f), new GradientColorKey(end, 1f) },
            new[] { new GradientAlphaKey(start.a, 0f), new GradientAlphaKey(0f, 1f) });
        if (projectileTrailMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader != null) projectileTrailMaterial = new Material(shader) { name = "Throwable trail material" };
        }
        if (projectileTrailMaterial != null) trail.sharedMaterial = projectileTrailMaterial;
        trail.emitting = true;
    }

    private void ThrowSelected(Vector3 velocity)
    {
        var item = GetSelectedItem();
        if (item == null) return;
        var projectile = Instantiate(item.gameObject, item.position, item.rotation);
        projectile.name = item.name + " Projectile";
        Throw(projectile.transform, velocity);
    }

    private void CreateTrajectoryLine()
    {
        var lineObject = new GameObject("Projectile trajectory preview");
        lineObject.transform.SetParent(transform, false);
        trajectoryLine = lineObject.AddComponent<LineRenderer>();
        trajectoryLine.useWorldSpace = true;
        trajectoryLine.positionCount = trajectorySegments + 1;
        trajectoryLine.startWidth = 0.035f;
        trajectoryLine.endWidth = 0.012f;
        trajectoryLine.numCapVertices = 2;
        trajectoryLine.enabled = false;

        var shader = Shader.Find("Sprites/Default");
        if (shader != null)
        {
            lineMaterial = new Material(shader) { name = "Projectile trajectory preview material" };
            trajectoryLine.sharedMaterial = lineMaterial;
        }

        trajectoryLine.startColor = new Color(1f, 0.72f, 0.15f, 0.9f);
        trajectoryLine.endColor = new Color(1f, 0.25f, 0.05f, 0.45f);
    }

    private void DrawTrajectory(Vector3 velocity)
    {
        var origin = GetLaunchOrigin();
        var gravity = Physics.gravity;
        trajectoryLine.positionCount = trajectorySegments + 1;
        for (var i = 0; i <= trajectorySegments; i++)
        {
            var time = trajectoryDuration * i / trajectorySegments;
            trajectoryLine.SetPosition(i, origin + velocity * time + 0.5f * gravity * time * time);
        }

        trajectoryLine.enabled = true;
    }

    private void CacheCharacterMaterials()
    {
        var renderers = GetComponentsInChildren<Renderer>(true);
        var filtered = new System.Collections.Generic.List<Renderer>();
        foreach (var renderer in renderers)
        {
            var isHeldItem = false;
            if (heldItems != null)
                foreach (var item in heldItems)
                    if (item != null && renderer.transform.IsChildOf(item)) isHeldItem = true;
            if (!isHeldItem) filtered.Add(renderer);
        }

        characterRenderers = filtered.ToArray();
        originalMaterials = new Material[characterRenderers.Length][];
        translucentMaterials = new Material[characterRenderers.Length][];
        originalShadowModes = new ShadowCastingMode[characterRenderers.Length];
        originalRendererEnabled = new bool[characterRenderers.Length];
        for (var i = 0; i < characterRenderers.Length; i++)
        {
            var renderer = characterRenderers[i];
            originalMaterials[i] = renderer.sharedMaterials;
            originalRendererEnabled[i] = renderer.enabled;
            translucentMaterials[i] = new Material[originalMaterials[i].Length];
            originalShadowModes[i] = renderer.shadowCastingMode;
            for (var j = 0; j < originalMaterials[i].Length; j++)
            {
                var original = originalMaterials[i][j];
                if (original == null || !original.HasProperty("_Surface")) continue;
                var faded = new Material(original) { name = original.name + " (Aim Fade)" };
                faded.SetFloat("_Surface", 1f);
                faded.SetFloat("_Blend", 0f);
                faded.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                faded.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                faded.SetInt("_ZWrite", 0);
                faded.SetOverrideTag("RenderType", "Transparent");
                faded.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                faded.DisableKeyword("_SURFACE_TYPE_OPAQUE");
                faded.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                faded.renderQueue = (int)RenderQueue.Transparent;
                if (faded.HasProperty("_BaseColor"))
                {
                    var color = faded.GetColor("_BaseColor");
                    color.a = 0.35f;
                    faded.SetColor("_BaseColor", color);
                }
                if (faded.HasProperty("_Color"))
                {
                    var color = faded.GetColor("_Color");
                    color.a = 0.35f;
                    faded.SetColor("_Color", color);
                }
                translucentMaterials[i][j] = faded;
            }
        }
    }

    private void SetCharacterTranslucent(bool translucent)
    {
        if (characterRenderers == null) return;
        for (var i = 0; i < characterRenderers.Length; i++)
        {
            if (characterRenderers[i] == null) continue;
            characterRenderers[i].shadowCastingMode = translucent ? ShadowCastingMode.Off : originalShadowModes[i];
            characterRenderers[i].sharedMaterials = translucent ? translucentMaterials[i] : originalMaterials[i];
            characterRenderers[i].enabled = firstPersonCameraActive ? false : originalRendererEnabled[i];
        }
    }

    private void OnGUI()
    {
        if (!Application.isPlaying) return;

        var oldColor = GUI.color;
        GUI.color = new Color(0.04f, 0.06f, 0.08f, 0.88f);
        GUI.Box(new Rect(16f, 16f, 250f, 146f), GUIContent.none);
        GUI.color = Color.white;
        GUILayout.BeginArea(new Rect(28f, 24f, 226f, 132f));
        GUILayout.Label("СПОРЯДЖЕННЯ", BoldStyle());
        for (var i = 0; i < ItemNames.Length; i++)
        {
            var status = heldItems[i] == null ? " — кинуто" : i == selectedIndex ? " — обрано" : string.Empty;
            GUILayout.Label((i + 1) + "  " + ItemNames[i] + status);
        }

        GUILayout.Label(charging ? "G  Приціл: " + Mathf.RoundToInt(Mathf.Clamp01((Time.time - chargeStartedAt) / aimChargeSeconds) * 100f) + "%" : "G  Утримуй для кидка");
        GUILayout.Label("Комбо: сокира в польоті + вогнегасник");
        GUILayout.EndArea();
        GUI.color = oldColor;
    }

    private static GUIStyle BoldStyle()
    {
        if (headerStyle == null)
            headerStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold };
        return headerStyle;
    }

    private static Transform FindChild(Transform root, string name)
    {
        if (root == null) return null;
        foreach (var child in root.GetComponentsInChildren<Transform>(true))
            if (child.name == name) return child;
        return null;
    }

    private void OnDestroy()
    {
        if (lineMaterial != null)
        {
            if (Application.isPlaying) Destroy(lineMaterial);
            else DestroyImmediate(lineMaterial);
        }

        if (translucentMaterials == null) return;
        foreach (var group in translucentMaterials)
        foreach (var material in group)
        {
            if (material == null) continue;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
    }
}
