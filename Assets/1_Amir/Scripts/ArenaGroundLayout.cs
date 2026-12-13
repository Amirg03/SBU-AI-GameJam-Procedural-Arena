using UnityEngine;

// A region spans nine of the existing PCG cells. Its seed shuffles one lake,
// three clay pans and five meadows. Revisiting a cell never consumes Unity's RNG.
internal sealed class ArenaGroundLayout
{
    internal enum Habitat { Meadow, Clay, Lake }

    internal readonly struct Patch
    {
        public readonly Habitat Kind;
        public readonly Vector3 Center;
        public readonly Quaternion Rotation;
        public readonly float Scale;
        public readonly Color32 MapPixel;

        public Patch(Habitat kind, Vector2Int cell, uint bits, float size)
        {
            Kind = kind;
            byte x = (byte)(99 + (bits & 255) * 57 / 256);
            byte z = (byte)(99 + ((bits >> 8) & 255) * 57 / 256);
            byte heading = (byte)((bits >> 16) & 255);
            Center = new Vector3((cell.x + x / 255f) * size, 0, (cell.y + z / 255f) * size);
            Rotation = Quaternion.Euler(0, heading * (360f / 256f), 0);
            Scale = size / 15f * (.92f + (bits >> 24) / 255f * .11f);
            MapPixel = new Color32(x, z, (byte)((int)kind * 127), heading);
        }
    }

    private readonly uint seed;
    private readonly float cellSize;
    private readonly Bounds lakeBounds;
    private readonly float lakeReach;
    private readonly Bounds largeLakeFootprint;
    private readonly float largeLakeChance;
    private readonly float largeRegionSize;

    internal ArenaGroundLayout(int seed, float cellSize, Bounds lakeBounds,
                               Bounds largeLakeFootprint, float largeLakeChance)
    {
        this.seed = unchecked((uint)seed);
        this.cellSize = cellSize;
        this.lakeBounds = lakeBounds;
        var edge = new Vector2(Mathf.Abs(lakeBounds.center.x) + lakeBounds.extents.x,
                               Mathf.Abs(lakeBounds.center.z) + lakeBounds.extents.z);
        lakeReach = edge.magnitude * cellSize / 15f * 1.03f + 0.35f;
        this.largeLakeFootprint = largeLakeFootprint;
        this.largeLakeChance = Mathf.Clamp01(largeLakeChance);
        largeRegionSize = Mathf.Max(cellSize * 3f, Mathf.Max(largeLakeFootprint.size.x, largeLakeFootprint.size.z) + 2f);
    }

    internal Vector2Int CellAt(Vector3 p) =>
        new Vector2Int(Mathf.FloorToInt(p.x / cellSize), Mathf.FloorToInt(p.z / cellSize));

    internal Patch At(Vector2Int cell)
    {
        int gx = Mathf.FloorToInt((cell.x + 1) / 3f);
        int gz = Mathf.FloorToInt((cell.y + 1) / 3f);
        int local = cell.x + 1 - 3 * gx + 3 * (cell.y + 1 - 3 * gz);
        int slot = (4 * local + (int)(Hash(gx, gz, seed) % 9)) % 9;
        var kind = slot == 0 ? Habitat.Lake :
            slot == 1 || slot == 5 || slot == 8 ? Habitat.Clay : Habitat.Meadow;
        uint bits = Hash(cell.x, cell.y, seed ^ 0x36a98f1bu);
        var patch = new Patch(kind, cell, bits, cellSize);
        if (kind == Habitat.Lake && OverlapsLargeLake(PatchBounds(lakeBounds, patch)))
            return new Patch(Habitat.Meadow, cell, bits, cellSize);
        return patch;
    }

    internal Vector2Int LargeRegionAt(Vector3 point) =>
        new(Mathf.FloorToInt(point.x / largeRegionSize), Mathf.FloorToInt(point.z / largeRegionSize));

    internal bool TryGetLargeLake(Vector2Int region, out Bounds footprint)
    {
        footprint = largeLakeFootprint;
        // The four regions touching the player spawn stay clear of large lakes.
        if (largeLakeChance <= 0f || (region.x >= -1 && region.x <= 0 && region.y >= -1 && region.y <= 0))
            return false;
        uint roll = Hash(region.x, region.y, seed ^ 0xcda7307fu);
        if ((roll >> 8) / 16777216f >= largeLakeChance) return false;
        footprint.center = new Vector3((region.x + .5f) * largeRegionSize,
                                       largeLakeFootprint.center.y,
                                       (region.y + .5f) * largeRegionSize);
        return true;
    }

    internal bool OverlapsLargeLake(Bounds footprint)
    {
        if (largeLakeChance <= 0f) return false;
        Vector2Int first = LargeRegionAt(footprint.min);
        Vector2Int last = LargeRegionAt(footprint.max);
        for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
                if (TryGetLargeLake(new Vector2Int(x, z), out Bounds lake) && OverlapsXZ(footprint, lake))
                    return true;
        return false;
    }

    internal static bool OverlapsXZ(Bounds a, Bounds b) =>
        a.min.x <= b.max.x && a.max.x >= b.min.x &&
        a.min.z <= b.max.z && a.max.z >= b.min.z;

    internal static Bounds PatchBounds(Bounds bounds, Patch patch) =>
        TransformBounds(bounds, Matrix4x4.TRS(patch.Center, patch.Rotation, Vector3.one * patch.Scale));

    internal bool OverlapsLake(Bounds prop)
    {
        if (OverlapsLargeLake(prop)) return true;
        // Check the whole footprint against neighboring cells, including ponds that
        // have not streamed in yet. The lake mesh bounds include the bank and reeds.
        var margin = new Vector3(lakeReach, 0, lakeReach);
        var first = CellAt(prop.min - margin);
        var last = CellAt(prop.max + margin);
        for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
            {
                Patch patch = At(new Vector2Int(x, z));
                if (patch.Kind != Habitat.Lake) continue;
                var lake = PatchBounds(lakeBounds, patch);
                if (prop.min.x <= lake.max.x + .35f && prop.max.x >= lake.min.x - .35f &&
                    prop.min.z <= lake.max.z + .35f && prop.max.z >= lake.min.z - .35f) return true;
            }
        return false;
    }

    internal Vector3 DrySpawnPosition(Vector3 position, float radius)
    {
        var size = new Vector3(radius * 2f, 0, radius * 2f);
        if (!OverlapsLake(new Bounds(position, size))) return position;

        // A wave marker may land on the moving grid's water. Pick the nearest dry
        // habitat center around the marker, retaining its original height.
        Vector2Int origin = CellAt(position);
        Vector3 closest = position;
        float distance = float.PositiveInfinity;
        int searchRadius = OverlapsLargeLake(new Bounds(position, size))
            ? Mathf.CeilToInt(largeRegionSize / cellSize) : 1;
        for (int z = -searchRadius; z <= searchRadius; z++)
            for (int x = -searchRadius; x <= searchRadius; x++)
            {
                Patch patch = At(origin + new Vector2Int(x, z));
                if (patch.Kind == Habitat.Lake) continue;
                var candidate = new Vector3(patch.Center.x, position.y, patch.Center.z);
                float d = (candidate - position).sqrMagnitude;
                if (d >= distance || OverlapsLake(new Bounds(candidate, size))) continue;
                distance = d;
                closest = candidate;
            }
        return closest;
    }

    internal static Bounds TransformBounds(Bounds bounds, Matrix4x4 matrix)
    {
        Vector3 e = bounds.extents;
        Vector3 x = matrix.MultiplyVector(new Vector3(e.x, 0, 0));
        Vector3 y = matrix.MultiplyVector(new Vector3(0, e.y, 0));
        Vector3 z = matrix.MultiplyVector(new Vector3(0, 0, e.z));
        Vector3 extents = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                                      Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                                      Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
        return new Bounds(matrix.MultiplyPoint3x4(bounds.center), extents * 2f);
    }

    private static uint Hash(int x, int z, uint seed)
    {
        unchecked
        {
            uint h = (uint)x * 0x1f1f1f1fu ^ (uint)z * 0x6c8e9cf5u ^ seed;
            h = (h ^ (h >> 16)) * 0x7feb352du;
            h = (h ^ (h >> 15)) * 0x846ca68bu;
            return h ^ (h >> 16);
        }
    }
}
