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
    [SerializeField] private GameObject largeLakeModel;
    [SerializeField, Range(0f, 1f)] private float largeLakeChance = .04f;

    private readonly Dictionary<Vector2Int, MeshFilter> active = new();
    private readonly Dictionary<Mesh, Stack<MeshFilter>> spare = new();
    private readonly List<Vector2Int> departing = new();
    private readonly Dictionary<Vector2Int, GameObject> activeLargeLakes = new();
    private readonly Stack<GameObject> spareLargeLakes = new();
    private Bounds largeLakeBounds;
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

    // Sampled from the outer Water_Edge ring of LargeLake.obj, in Unity model coordinates.
    private static readonly Vector2[] shoreline = {
        new Vector2(-17.26f,-0.28f), new Vector2(-12.70f,-2.78f), new Vector2(-10.47f,-4.42f), new Vector2(-9.01f,-7.09f), new Vector2(-7.89f,-8.22f), new Vector2(-4.49f,-10.51f), new Vector2(-2.89f,-11.31f), new Vector2(-1.97f,-11.54f), new Vector2(0.00f,-11.43f), new Vector2(2.69f,-10.10f), new Vector2(5.09f,-8.93f), new Vector2(8.11f,-8.60f), new Vector2(10.95f,-7.70f), new Vector2(11.50f,-7.11f), new Vector2(12.31f,-2.68f), new Vector2(14.04f,-0.50f), new Vector2(14.85f,2.27f), new Vector2(15.62f,5.82f), new Vector2(15.20f,7.67f), new Vector2(12.38f,9.32f), new Vector2(8.30f,9.35f), new Vector2(5.99f,9.25f), new Vector2(3.13f,9.80f), new Vector2(1.10f,10.24f), new Vector2(0.00f,10.29f), new Vector2(-2.20f,9.94f), new Vector2(-5.17f,8.83f), new Vector2(-8.04f,8.04f), new Vector2(-10.87f,7.32f), new Vector2(-13.35f,5.59f), new Vector2(-15.97f,3.84f), new Vector2(-18.16f,1.29f)
    };

    public ArenaCue AudioSurface(Vector3 point, out Vector3 pond, out Vector3 shore, out Vector3 falls,
                                 out float pondDistance, out float shoreDistance, out float fallsDistance)
    {
        pond = shore = falls = point;
        pondDistance = shoreDistance = fallsDistance = float.PositiveInfinity;
        if (layout == null) return ArenaCue.Grass;
        var patch = layout.At(layout.CellAt(point));
        Vector3 local = Quaternion.Inverse(patch.Rotation) * (point - patch.Center);
        bool clayGround = patch.Kind == ArenaGroundLayout.Habitat.Clay &&
            new Vector2(local.x, local.z * 1.32f).magnitude < cellSize * .4f;
        bool wet = false;
        foreach (var filter in active.Values)
        {
            if (filter.sharedMesh != lake.sharedMesh) continue;
            Vector3 center = filter.transform.position;
            float distance = Vector2.Distance(new Vector2(point.x,point.z), new Vector2(center.x,center.z));
            if (distance < pondDistance) { pondDistance = distance; pond = center; }
            Vector3 p = filter.transform.InverseTransformPoint(point);
            wet |= p.x*p.x / 12.25f + p.z*p.z / 6.25f < 1f;
        }
        foreach (var item in activeLargeLakes.Values)
        {
            Vector3 p = item.transform.InverseTransformPoint(point);
            Vector2 here = new(p.x, p.z);
            bool inside = false;
            for (int i = 0, j = shoreline.Length - 1; i < shoreline.Length; j = i++)
            {
                var a = shoreline[j];
                var b = shoreline[i];
                var edge = b-a;
                var closest = a + edge * Mathf.Clamp01(Vector2.Dot(here-a,edge)/edge.sqrMagnitude);
                float distance = (closest-here).magnitude;
                if (distance < shoreDistance)
                {
                    shoreDistance = distance;
                    shore = item.transform.TransformPoint(new Vector3(closest.x,0,closest.y));
                }
                if ((a.y > here.y) != (b.y > here.y) && here.x < edge.x*(here.y-a.y)/edge.y+a.x)
                    inside = !inside;
            }
            wet |= inside;
            var cascade = item.transform.TransformPoint(new Vector3(-8.2f,1f,8f));
            float toCascade = Vector3.Distance(point,cascade);
            if (toCascade < fallsDistance) { fallsDistance = toCascade; falls = cascade; }
        }
        return wet ? ArenaCue.Splash : clayGround ? ArenaCue.Dirt : ArenaCue.Grass;
    }

    public void Initialize(float size)
    {
        if (layout != null) return;
        cellSize = size;
        if (largeLakeModel)
        {
            foreach (var renderer in largeLakeModel.GetComponentsInChildren<Renderer>(true))
            {
                var toRoot = largeLakeModel.transform.worldToLocalMatrix * renderer.localToWorldMatrix;
                var bounds = ArenaGroundLayout.TransformBounds(renderer.localBounds, toRoot);
                if (largeLakeBounds.size == Vector3.zero) largeLakeBounds = bounds;
                else largeLakeBounds.Encapsulate(bounds);
            }
            largeLakeModel.SetActive(false);
        }
        Bounds footprint = largeLakeBounds;
        footprint.Expand(new Vector3(1f, 0f, 1f));
        float chance = largeLakeModel && largeLakeBounds.size != Vector3.zero ? largeLakeChance : 0f;
        layout = new ArenaGroundLayout(seed, size, lake.sharedMesh.bounds, footprint, chance);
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
        RefreshLargeLakes(next);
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
                if (layout.OverlapsLargeLake(ArenaGroundLayout.PatchBounds(template.sharedMesh.bounds, patch)))
                    continue;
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

    private void RefreshLargeLakes(RectInt cells)
    {
        if (!largeLakeModel) return;
        var visible = new Bounds(
            new Vector3(cells.center.x * cellSize, 0, cells.center.y * cellSize),
            new Vector3(cells.width * cellSize, 0, cells.height * cellSize));
        departing.Clear();
        foreach (var pair in activeLargeLakes)
        {
            layout.TryGetLargeLake(pair.Key, out Bounds footprint);
            if (!ArenaGroundLayout.OverlapsXZ(visible, footprint)) departing.Add(pair.Key);
        }
        foreach (var region in departing)
        {
            GameObject item = activeLargeLakes[region];
            item.SetActive(false);
            spareLargeLakes.Push(item);
            activeLargeLakes.Remove(region);
        }

        Vector2Int first = layout.LargeRegionAt(visible.min);
        Vector2Int last = layout.LargeRegionAt(visible.max);
        for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
            {
                var region = new Vector2Int(x, z);
                if (activeLargeLakes.ContainsKey(region) ||
                    !layout.TryGetLargeLake(region, out Bounds footprint) ||
                    !ArenaGroundLayout.OverlapsXZ(visible, footprint)) continue;
                GameObject item = spareLargeLakes.Count > 0 ? spareLargeLakes.Pop() : Instantiate(largeLakeModel, transform);
                item.transform.SetPositionAndRotation(
                    new Vector3(footprint.center.x - largeLakeBounds.center.x,
                                GroundHeight + .013f - largeLakeBounds.min.y,
                                footprint.center.z - largeLakeBounds.center.z), Quaternion.identity);
                item.transform.localScale = Vector3.one;
                item.SetActive(true);
                activeLargeLakes.Add(region, item);
            }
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
