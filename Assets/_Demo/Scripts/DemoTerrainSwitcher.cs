using UnityEngine;
using UnityEngine.InputSystem;

public sealed class DemoTerrainSwitcher : MonoBehaviour
{
    [SerializeField] private Transform player;
    [SerializeField] private GameObject[] terrainPrefabs;
    private GameObject activeTerrain;
    private int index;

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
        if (player != null) player.SetPositionAndRotation(new Vector3(0f, 8f, 0f), Quaternion.identity);
    }
}
