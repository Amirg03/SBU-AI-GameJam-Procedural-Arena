using System.Collections.Generic;
using UnityEngine;

// The ground has its own slots: exhausting the tree/prop pools cannot hide a cell's habitat.
[DisallowMultipleComponent]
public sealed class ArenaGroundscape : MonoBehaviour
{
    [SerializeField] private int seed = 53;
    [SerializeField] private MeshRenderer floor;
    [SerializeField] private MeshFilter meadow;
    [SerializeField] private MeshFilter clay;
    [SerializeField] private MeshFilter lake;

    private readonly Dictionary<Vector2Int, MeshFilter> active = new();
    private readonly Dictionary<Mesh, Stack<MeshFilter>> spare = new();
    private readonly List<Vector2Int> departing = new();
    private RectInt window;
    private float cellSize;
    private ArenaGroundLayout layout;
    private Texture2D map;
    private Color32[] pixels;
    private MaterialPropertyBlock floorProperties;
    private static readonly int HabitatMap = Shader.PropertyToID("_HabitatMap");
    private static readonly int MapWindow = Shader.PropertyToID("_MapWindow");
    private static readonly int TileSize = Shader.PropertyToID("_CellSize");

    public float GroundHeight => transform.position.y;

    public void Initialize(float size)
    {
        if (layout != null) return;
        cellSize = size;
        layout = new ArenaGroundLayout(seed, size, lake.sharedMesh.bounds);
        floorProperties = new MaterialPropertyBlock();
        foreach (var template in new[] { meadow, clay, lake })
            spare.Add(template.sharedMesh, new Stack<MeshFilter>());

        // The three authored opening instances are visible in Edit Mode. Adopt them
        // into the same pool on Play; revisiting the opening uses the normal cell rule.
        foreach (Transform child in transform)
            if (child.TryGetComponent<MeshFilter>(out var preview) &&
                spare.TryGetValue(preview.sharedMesh, out var pool))
            {
                preview.gameObject.SetActive(false);
                pool.Push(preview);
            }
        AlignWithFloor();
    }

    public void Refresh(Vector2Int center, int width, int height)
    {
        // Keep a one-cell margin beyond the prop window, including when a camera faces diagonally.
        var next = new RectInt(center.x - width / 2 - 1, center.y - height / 2 - 1, width + 2, height + 2);
        if (next == window) return;
        window = next;
        departing.Clear();
        foreach (var cell in active.Keys)
            if (!next.Contains(cell)) departing.Add(cell);
        foreach (var cell in departing)
        {
            MeshFilter item = active[cell];
            item.gameObject.SetActive(false);
            spare[item.sharedMesh].Push(item);
            active.Remove(cell);
        }

        if (!map || map.width != next.width || map.height != next.height)
        {
            if (map) Destroy(map);
            map = new Texture2D(next.width, next.height, TextureFormat.RGBA32, false, true)
            {
                name = "Arena habitat map", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp
            };
            pixels = new Color32[next.width * next.height];
        }
        int index = 0;
        for (int z = next.yMin; z < next.yMax; z++)
            for (int x = next.xMin; x < next.xMax; x++)
            {
                var cell = new Vector2Int(x, z);
                var patch = layout.At(cell);
                pixels[index++] = patch.MapPixel;
                if (active.ContainsKey(cell)) continue;
                MeshFilter template = patch.Kind == ArenaGroundLayout.Habitat.Lake ? lake :
                    patch.Kind == ArenaGroundLayout.Habitat.Clay ? clay : meadow;
                var pool = spare[template.sharedMesh];
                MeshFilter item = pool.Count > 0 ? pool.Pop() : Instantiate(template, transform);
                item.transform.SetPositionAndRotation(patch.Center + Vector3.up * GroundHeight, patch.Rotation);
                item.transform.localScale = Vector3.one * patch.Scale;
                item.gameObject.SetActive(true);
                active.Add(cell, item);
            }

        map.SetPixels32(pixels);
        map.Apply(false, false);
        floor.GetPropertyBlock(floorProperties);
        floorProperties.SetTexture(HabitatMap, map);
        floorProperties.SetVector(MapWindow, new Vector4(next.xMin, next.yMin, 1f / next.width, 1f / next.height));
        floorProperties.SetFloat(TileSize, cellSize);
        floor.SetPropertyBlock(floorProperties);
    }

    public bool OverlapsLake(Bounds footprint) => layout != null && layout.OverlapsLake(footprint);

    public Vector3 DrySpawnPosition(Vector3 position, float radius) => layout == null
        ? position : layout.DrySpawnPosition(position, radius);

    public float MoistureAt(Vector3 position)
    {
        var habitat = layout.At(layout.CellAt(position)).Kind;
        return habitat == ArenaGroundLayout.Habitat.Lake ? .84f :
            habitat == ArenaGroundLayout.Habitat.Clay ? .28f : .52f;
    }

    private void LateUpdate()
    {
        if (layout != null) AlignWithFloor();
    }

    private void AlignWithFloor()
    {
        // The legacy floor follows the player; the habitat map stays anchored in world XZ.
        float y = floor.transform.position.y + .012f;
        Vector3 position = transform.position;
        if (!Mathf.Approximately(position.y, y))
            transform.position = new Vector3(position.x, y, position.z);
    }

    private void OnDestroy()
    {
        if (map) Destroy(map);
    }
}
