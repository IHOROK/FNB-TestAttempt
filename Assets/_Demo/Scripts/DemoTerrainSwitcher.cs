using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Generic;
using System.Collections;

public sealed class DemoTerrainSwitcher : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField] private GameObject[] terrainPrefabs;
    [SerializeField] private GameObject[] firePrefabs;
    [SerializeField] private AudioClip fireLoopClip;
    [SerializeField, Min(0)] private int firesPerTerrain = 10;
    [SerializeField, Min(0f)] private float minimumFireSpacing = 7f;
    private GameObject activeTerrain;
    private Bounds activeTerrainBounds;
    private int index;
    private readonly List<GameObject> activeFires = new List<GameObject>();
    private bool restartScheduled;
    private float nextStageCheck;

    public void Configure(Transform playerTransform, GameObject[] prefabs)
    {
        player = playerTransform;
        terrainPrefabs = prefabs;
    }

    private void Start()
    {
        if (terrainPrefabs != null && terrainPrefabs.Length > 0) Activate(0);
    }

    private void Update()
    {
        if (!restartScheduled && Time.unscaledTime >= nextStageCheck)
        {
            nextStageCheck = Time.unscaledTime + 0.25f;
            if (activeFires.Count > 0)
            {
                var allExtinguished = true;
                foreach (var fireObject in activeFires)
                {
                    if (fireObject == null) continue;
                    var fire = fireObject.GetComponent<DemoFirePatch>();
                    if (fire != null && fire.IsBurning) { allExtinguished = false; break; }
                }
                if (allExtinguished) RestartStage(true);
            }
        }
        if (restartScheduled) return;
        var keyboard = Keyboard.current;
        if (keyboard == null || !(keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)) return;
        if (keyboard.equalsKey.wasPressedThisFrame || keyboard.numpadPlusKey.wasPressedThisFrame) Change(1);
        else if (keyboard.minusKey.wasPressedThisFrame || keyboard.numpadMinusKey.wasPressedThisFrame) Change(-1);
    }

    private void Change(int direction)
    {
        if (terrainPrefabs == null || terrainPrefabs.Length == 0) return;
        index = (index + direction + terrainPrefabs.Length) % terrainPrefabs.Length;
        Activate(index);
    }

    private void Activate(int next)
    {
        if (activeTerrain != null)
        {
            activeTerrain.SetActive(false);
            Destroy(activeTerrain);
        }
        activeTerrain = Instantiate(terrainPrefabs[next], Vector3.zero, Quaternion.identity);
        activeTerrain.name = terrainPrefabs[next].name;
        SpawnTerrainFires(activeTerrain.transform);
        if (player != null) player.SetPositionAndRotation(new Vector3(0f, 8f, 0f), Quaternion.identity);
    }

    private void SpawnTerrainFires(Transform terrainRoot)
    {
        activeFires.Clear();
        if (terrainRoot == null || firePrefabs == null || firePrefabs.Length == 0 || firesPerTerrain <= 0) return;

        var renderers = terrainRoot.GetComponentsInChildren<Renderer>(true);
        var terrainBounds = new Bounds(terrainRoot.position, Vector3.zero);
        var hasBounds = false;
        var props = new List<Bounds>();
        foreach (var renderer in renderers)
        {
            if (renderer == null) continue;
            if (!hasBounds) { terrainBounds = renderer.bounds; hasBounds = true; }
            else terrainBounds.Encapsulate(renderer.bounds);
            var b = renderer.bounds;
            if (b.size.x >= 0.35f && b.size.z >= 0.35f && b.size.x <= 7f && b.size.z <= 7f && b.size.y <= 10f)
                props.Add(b);
        }
        if (!hasBounds) return;
        activeTerrainBounds = terrainBounds;

        var placed = new List<Vector3>();
        var attempts = Mathf.Max(firesPerTerrain * 35, 100);
        for (var attempt = 0; attempt < attempts && activeFires.Count < firesPerTerrain; attempt++)
        {
            Vector3 candidate;
            if (props.Count > 0)
            {
                var prop = props[Random.Range(0, props.Count)];
                var angle = Random.value * Mathf.PI * 2f;
                var distance = Mathf.Max(prop.extents.x, prop.extents.z) + Random.Range(0.35f, 1.4f);
                candidate = prop.center + new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);
            }
            else
            {
                candidate = new Vector3(Random.Range(terrainBounds.min.x, terrainBounds.max.x), 0f, Random.Range(terrainBounds.min.z, terrainBounds.max.z));
            }

            if (!terrainBounds.Contains(new Vector3(candidate.x, terrainBounds.center.y, candidate.z))) continue;
            var origin = new Vector3(candidate.x, terrainBounds.max.y + 30f, candidate.z);
            if (!Physics.Raycast(origin, Vector3.down, out var hit, terrainBounds.size.y + 60f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                continue;
            if (!hit.transform.IsChildOf(terrainRoot)) continue;
            var point = hit.point + Vector3.up * 0.04f;
            var tooClose = false;
            foreach (var existing in placed)
                if ((existing - point).sqrMagnitude < minimumFireSpacing * minimumFireSpacing) { tooClose = true; break; }
            if (tooClose) continue;

            var firePrefab = firePrefabs[Random.Range(0, firePrefabs.Length)];
            var fireObject = Instantiate(firePrefab, point, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), terrainRoot);
            fireObject.name = "Fire " + (activeFires.Count + 1).ToString("00");
            var firePatch = fireObject.GetComponent<DemoFirePatch>();
            if (firePatch == null) firePatch = fireObject.AddComponent<DemoFirePatch>();
            firePatch.Initialize(fireLoopClip);
            activeFires.Add(fireObject);
            placed.Add(point);
        }
        if (activeFires.Count < firesPerTerrain)
            Debug.LogWarning("Only placed " + activeFires.Count + " of " + firesPerTerrain + " fires on terrain " + terrainRoot.name + ".");
    }

    public bool IsPlayerInDanger(Vector3 position)
    {
        if (activeTerrain == null) return false;
        const float edgeMargin = 1.5f;
        const float dropMargin = 3f;
        const float highLaunchMargin = 20f;
        return position.x < activeTerrainBounds.min.x - edgeMargin ||
               position.x > activeTerrainBounds.max.x + edgeMargin ||
               position.z < activeTerrainBounds.min.z - edgeMargin ||
               position.z > activeTerrainBounds.max.z + edgeMargin ||
               position.y < activeTerrainBounds.min.y - dropMargin ||
               position.y > activeTerrainBounds.min.y + highLaunchMargin;
    }

    public void RestartStageAfterFall()
    {
        RestartStage(false);
    }

    private void RestartStage(bool completed)
    {
        if (restartScheduled) return;
        restartScheduled = true;
        DemoFireHud.NotifyStageEnding(completed);
        StartCoroutine(RestartAfterDelay());
    }

    private IEnumerator RestartAfterDelay()
    {
        yield return new WaitForSecondsRealtime(4f);
        Activate(index);
        restartScheduled = false;
    }
}
