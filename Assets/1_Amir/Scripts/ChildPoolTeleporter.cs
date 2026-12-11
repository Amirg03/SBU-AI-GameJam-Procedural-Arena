using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public class ChildPoolTeleporter : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform player; // drag Player here

    [Header("Rules")]
    [SerializeField] private float minDistanceFromPlayer = 17f;

    [Header("Selection")]
    [SerializeField] private int maxAttempts = 50; // avoid infinite loops

    [System.Serializable]
    private class GroundEntry
    {
        public GameObject prefab;
        [Min(1)] public int copies = 4;
        [Range(0, 1)] public float minMoisture;
        [Range(0, 1)] public float maxMoisture = 1f;
        [Min(0)] public float footprint = 1f;
    }

    [Header("Ground scenery")]
    [SerializeField] private GroundEntry[] groundEntries;
    [SerializeField, Range(0, 1)] private float groundChance = 0.3f;
    [SerializeField] private ChildPoolTeleporter companionPool;
    [SerializeField] private float groundHeight;
    private readonly Dictionary<Transform, GroundEntry> ground = new();
    private readonly List<Transform> groundChildren = new();
    private readonly List<Transform> pooledChildren = new List<Transform>();

    private ArenaGroundscape terrain;
    private readonly Dictionary<Transform, Bounds> propBounds = new();

    public void BindGround(ArenaGroundscape groundscape)
    {
        terrain = groundscape;
        // A scene can contain props that are already active before the first grid refresh.
        // Return any intersecting the seeded shoreline to their original staging area.
        foreach (var prop in pooledChildren)
        {
            if (!prop || !prop.gameObject.activeSelf || !HitsLake(prop, prop.position, prop.rotation)) continue;
            prop.gameObject.SetActive(false);
            prop.position = new Vector3(transform.position.x, prop.position.y, transform.position.z);
        }
    }

    private bool HitsLake(Transform item, Vector3 destination, Quaternion rotation)
    {
        if (!terrain) return false;
        if (!propBounds.TryGetValue(item, out var local))
        {
            // Renderer.localBounds remains valid when a prefab is parked inactive.
            // Include every child (canopies, roofs and overhanging meshes) and the pivot.
            local = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var renderer in item.GetComponentsInChildren<Renderer>(true))
            {
                var toRoot = item.worldToLocalMatrix * renderer.localToWorldMatrix;
                local.Encapsulate(ArenaGroundLayout.TransformBounds(renderer.localBounds, toRoot));
            }
            propBounds.Add(item, local);
        }
        var pose = Matrix4x4.TRS(destination, rotation, item.lossyScale);
        return terrain.OverlapsLake(ArenaGroundLayout.TransformBounds(local, pose));
    }

    private void Awake()
    {
        if (groundEntries != null)
        {
            foreach (var entry in groundEntries)
            {
                if (entry == null || !entry.prefab) continue;
                for (int i = 0; i < entry.copies; i++)
                {
                    var child = Instantiate(entry.prefab, transform).transform;
                    child.gameObject.SetActive(false);
                    ground.Add(child, entry);
                    groundChildren.Add(child);
                }
            }
        }
        CacheChildren();
    }

    private void OnTransformChildrenChanged()
    {
        CacheChildren();
    }

    private void CacheChildren()
    {
        pooledChildren.Clear();
        for (int i = 0; i < transform.childCount; i++)
        {
            var child = transform.GetChild(i);
            if (!ground.ContainsKey(child)) pooledChildren.Add(child);
        }
    }

    /// <summary>
    /// Promise-like version (Task). Returns true if teleported, false otherwise.
    /// </summary>
    public Task<bool> TeleportRandomToAsync(float x, float z)
    {
        bool result = TeleportRandomTo(x, z);
        return Task.FromResult(result);
    }

    /// <summary>
    /// Chooses a random eligible child (distance to player > minDistanceFromPlayer),
    /// enables it if disabled, and teleports it to (x, z) WITHOUT changing its Y.
    /// </summary>
    public bool TeleportRandomTo(float x, float z)
    {
        if (player == null)
        {
            Debug.LogError("[ChildPoolTeleporter] Player reference is not assigned.");
            return false;
        }

        if ((pooledChildren.Count == 0 && groundChildren.Count == 0))
        {
            Debug.LogWarning("[ChildPoolTeleporter] No children under pool parent.");
            return false;
        }

        return TryTeleportRandomTo(x, z, out _);
    }

    public bool TryTeleportRandomTo(float x, float z, out Transform teleported)
    {
        teleported = null;

        if (player == null || (pooledChildren.Count == 0 && groundChildren.Count == 0))
            return false;

        if (terrain && terrain.OverlapsLake(new Bounds(new Vector3(x, 0, z), Vector3.zero))) return false;

        if (groundChildren.Count > 0 && (pooledChildren.Count == 0 || Random.value < groundChance))
        {
            // World coordinates make neighboring cells share a habitat, even after recycling.
            float moisture = terrain ? terrain.MoistureAt(new Vector3(x, 0, z)) : Mathf.PerlinNoise(31.73f + x / 43f, 18.17f + z / 43f);
            int start = Random.Range(0, groundChildren.Count);
            for (int i = 0; i < groundChildren.Count; i++)
            {
                var child = groundChildren[(start + i) % groundChildren.Count];
                var rule = ground[child];
                if (moisture >= rule.minMoisture && moisture <= rule.maxMoisture &&
                    TryPlace(child, x, z, out teleported)) return true;
            }
        }
        for (int attempt = 0; pooledChildren.Count > 0 && attempt < maxAttempts; attempt++)
        {
            var candidate = pooledChildren[Random.Range(0, pooledChildren.Count)];
            if (TryPlace(candidate, x, z, out teleported)) return true;
        }

        foreach (var candidate in pooledChildren)
            if (TryPlace(candidate, x, z, out teleported)) return true;

        return false;
    }

    private bool TryPlace(Transform candidate, float x, float z, out Transform moved)
    {
        moved = null;
        if (!candidate) return false;
        bool isGround = ground.TryGetValue(candidate, out var rule);
        if ((!isGround || candidate.gameObject.activeSelf) && Vector3.Distance(candidate.position, player.position) <= minDistanceFromPlayer)
            return false;

        float surfaceY = terrain ? terrain.GroundHeight : groundHeight;
        var destination = new Vector3(x, isGround ? surfaceY : candidate.position.y, z);
        var rotation = isGround ? Quaternion.Euler(0, Random.Range(0f, 360f), 0) : candidate.rotation;
        if (HitsLake(candidate, destination, rotation)) return false;
        float radius = isGround ? rule.footprint : 0f;
        if (ConflictsWithScenery(candidate, destination, radius) ||
            (companionPool && companionPool.ConflictsWithScenery(candidate, destination, radius)))
            return false;
        if (candidate.TryGetComponent<SupplyCrate>(out var crate))
        {
            if (crate.IsBreaking || (destination - player.position).sqrMagnitude < 9f)
                return false;

            // Some scenery has no collider. Reserve a clear patch among the other big props as well.
            foreach (var prop in pooledChildren)
            {
                if (prop == null || prop == candidate || !prop.gameObject.activeSelf) continue;
                var offset = prop.position - destination;
                if (offset.x * offset.x + offset.z * offset.z < 12.25f) return false;
            }
        }

        candidate.SetPositionAndRotation(destination, rotation);
        if (!candidate.gameObject.activeSelf) candidate.gameObject.SetActive(true);
        if (crate != null) crate.OnPoolPlacement();
        moved = candidate;
        return true;
    }

    private bool ConflictsWithScenery(Transform candidate, Vector3 position, float radius)
    {
        // Original pool props keep their original spacing rules relative to each other.
        foreach (var item in groundChildren)
            if (item != candidate && TooClose(item, position, ground[item].footprint + (radius > 0f ? radius + 0.6f : 1.35f)))
                return true;
        if (radius > 0f)
            foreach (var item in pooledChildren)
                if (TooClose(item, position, radius + 1.35f)) return true;
        return false;
    }

    private static bool TooClose(Transform item, Vector3 position, float radius)
    {
        if (!item || !item.gameObject.activeSelf) return false;
        float dx = item.position.x - position.x;
        float dz = item.position.z - position.z;
        return dx * dx + dz * dz < radius * radius;
    }
}