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

    internal ArenaGroundLayout(int seed, float cellSize, Bounds lakeBounds)
    {
        this.seed = unchecked((uint)seed);
        this.cellSize = cellSize;
        this.lakeBounds = lakeBounds;
        var edge = new Vector2(Mathf.Abs(lakeBounds.center.x) + lakeBounds.extents.x,
                               Mathf.Abs(lakeBounds.center.z) + lakeBounds.extents.z);
        lakeReach = edge.magnitude * cellSize / 15f * 1.03f + 0.35f;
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
        return new Patch(kind, cell, Hash(cell.x, cell.y, seed ^ 0x36a98f1bu), cellSize);
    }

    internal bool OverlapsLake(Bounds prop)
    {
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
                var pose = Matrix4x4.TRS(patch.Center, patch.Rotation, Vector3.one * patch.Scale);
                var lake = TransformBounds(lakeBounds, pose);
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
        for (int z = -1; z <= 1; z++)
            for (int x = -1; x <= 1; x++)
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
