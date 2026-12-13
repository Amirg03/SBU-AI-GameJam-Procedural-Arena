using System.Collections;
using UnityEngine;
using UnityEngine.AI;

public sealed class MirecapWall : MonoBehaviour
{
    const float WarningSeconds = .8f;
    const float GrowthSeconds = .2f;
    const float LifetimeSeconds = 4f;
    const float CooldownSeconds = 10f;
    const float Radius = .65f;
    const float Height = 1.4f;
    static readonly string[] PartNames = { "Crown", "Inner_L", "Inner_R", "Wing_L", "Wing_R" };

    ArenaGroundscape ground;
    GameObject prefab;
    GameObject activeWall;
    Material warningMaterial;
    Vector3[] offsets;
    Vector3 wingDirection;
    float nextProbe, nextCast;

    public void Initialize(ArenaGroundscape groundscape)
    {
        ground = groundscape;
        prefab = Resources.Load<GameObject>("Sporewall/MirecapWall");
        if (!prefab) return;
        var parts = FindParts(prefab);
        offsets = new Vector3[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!parts[i]) { offsets = null; return; }
            offsets[i] = prefab.transform.InverseTransformPoint(parts[i].position);
        }
        wingDirection = Vector3.ProjectOnPlane((offsets[3] + offsets[4]) * .5f - offsets[0], Vector3.up).normalized;
    }

    public void TryCast(EnemyController caster, Transform target)
    {
        if (!ground || offsets == null || activeWall || Time.time < nextCast || Time.time < nextProbe) return;
        if (!target.TryGetComponent(out PlayerMovement player) ||
            !player.TryGetStraightMovement(.55f, out Vector3 velocity)) return;
        nextProbe = Time.time + .25f;

        Vector3 heading = velocity.normalized;
        Quaternion rotation = Quaternion.AngleAxis(Vector3.SignedAngle(wingDirection, -heading, Vector3.up), Vector3.up);
        Vector3 center = target.position + heading * (.8f * velocity.magnitude + 2f);
        center.y = ground.GroundHeight;
        Vector3 origin = center - rotation * offsets[0];
        var positions = new Vector3[offsets.Length];
        for (int i = 0; i < positions.Length; i++) positions[i] = origin + rotation * offsets[i];

        if (!HasClearance(positions, heading, target)) return;
        nextCast = Time.time + CooldownSeconds;
        StartCoroutine(GrowWall(caster, target, origin, rotation, positions, heading));
    }

    bool HasClearance(Vector3[] positions, Vector3 heading, Transform target)
    {
        Physics.SyncTransforms();
        int scenery = LayerMask.GetMask("Default", "Obstacle", "big", "small", "SupplyCrate");
        int occupied = scenery | LayerMask.GetMask("Player", "Enemy");
        float playerRadius = .5f;
        if (target.TryGetComponent(out CharacterController body))
            playerRadius = body.radius * Mathf.Max(Mathf.Abs(target.lossyScale.x), Mathf.Abs(target.lossyScale.z));
        float footprint = Radius + .25f;
        foreach (var point in positions)
        {
            var delta = Vector3.ProjectOnPlane(target.position - point, Vector3.up);
            if (delta.sqrMagnitude < Mathf.Pow(playerRadius + footprint, 2f) ||
                ground.OverlapsLake(new Bounds(point, new Vector3(2f * footprint, 0f, 2f * footprint))) ||
                Blocked(point, footprint, occupied) ||
                !NavMesh.SamplePosition(point, out _, .6f, NavMesh.AllAreas))
                return false;
        }

        // Check a corridor past each open wing, including enough width for the player.
        float corridor = Mathf.Max(.55f, playerRadius + .15f);
        for (int i = 3; i <= 4; i++)
        {
            Vector3 outward = Vector3.ProjectOnPlane(positions[i] - positions[0], Vector3.up);
            outward = Vector3.ProjectOnPlane(outward, heading).normalized;
            Vector3 end = positions[i] + outward * (Radius + corridor + .35f);
            Vector3 before = end - heading * 1.45f;
            Vector3 after = end + heading * 1.45f;
            if (!NavMesh.SamplePosition(before, out var from, .55f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(after, out var to, .55f, NavMesh.AllAreas) ||
                NavMesh.Raycast(from.position, to.position, out _, NavMesh.AllAreas))
                return false;
            for (int step = -2; step <= 2; step++)
            {
                Vector3 point = end + heading * (.725f * step);
                if (ground.OverlapsLake(new Bounds(point, new Vector3(2f * corridor, 0f, 2f * corridor))) ||
                    Blocked(point, corridor, scenery))
                    return false;
            }
        }
        return true;
    }

    static bool Blocked(Vector3 point, float radius, int mask) =>
        Physics.CheckCapsule(point + Vector3.up * (radius + .12f), point + Vector3.up * (radius + 1.1f),
            radius, mask, QueryTriggerInteraction.Ignore);

    IEnumerator GrowWall(EnemyController caster, Transform target, Vector3 origin, Quaternion rotation,
                         Vector3[] positions, Vector3 heading)
    {
        activeWall = new GameObject("Mirecap Sporewall");
        activeWall.transform.SetParent(transform, true);
        activeWall.transform.SetPositionAndRotation(origin, rotation);
        var warning = new GameObject("Sporewall warning");
        warning.transform.SetParent(activeWall.transform, false);
        if (!warningMaterial)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            warningMaterial = new Material(shader);
            warningMaterial.SetColor("_BaseColor", new Color(1f, .34f, .05f));
        }
        foreach (var point in positions)
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "Growth warning";
            var shape = marker.GetComponent<Collider>();
            shape.enabled = false;
            Destroy(shape);
            marker.transform.SetParent(warning.transform, true);
            marker.transform.position = point + Vector3.up * .035f;
            marker.transform.localScale = new Vector3(2f * Radius, .022f, 2f * Radius);
            marker.GetComponent<MeshRenderer>().sharedMaterial = warningMaterial;
        }
        yield return new WaitForSeconds(WarningSeconds);
        Destroy(warning);
        if (!caster || !caster.isActiveAndEnabled || !target || !HasClearance(positions, heading, target))
        {
            Destroy(activeWall);
            yield break;
        }

        var model = Instantiate(prefab, activeWall.transform, false);
        var parts = FindParts(model);
        var scale = new Vector3[parts.Length];
        int player = LayerMask.GetMask("Player");
        for (int i = 0; i < parts.Length; i++)
        {
            scale[i] = parts[i].localScale;
            parts[i].localScale = Vector3.zero;
            var baseObject = new GameObject(PartNames[i] + " blocker");
            baseObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            baseObject.transform.SetParent(activeWall.transform, true);
            baseObject.transform.position = positions[i];
            var capsule = baseObject.AddComponent<CapsuleCollider>();
            capsule.center = Vector3.up * Height * .5f;
            capsule.radius = Radius;
            capsule.height = Height;
            capsule.includeLayers = player;
            capsule.excludeLayers = ~player;
            capsule.layerOverridePriority = 10;
        }

        for (float time = 0f; time < GrowthSeconds; time += Time.deltaTime)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                float delay = ((i + 1) / 2) * .045f;
                float size = Mathf.SmoothStep(0f, 1f, (time - delay) / (GrowthSeconds - delay));
                parts[i].localScale = scale[i] * size;
            }
            yield return null;
        }

        for (int i = 0; i < parts.Length; i++)
        {
            parts[i].localScale = scale[i];
        }
        yield return new WaitForSeconds(LifetimeSeconds);
        Destroy(activeWall);
    }

    static Transform[] FindParts(GameObject model)
    {
        var result = new Transform[PartNames.Length];
        foreach (var part in model.GetComponentsInChildren<Transform>(true))
        {
            int index = System.Array.IndexOf(PartNames, part.name);
            if (index >= 0) result[index] = part;
        }
        return result;
    }

    void OnDisable()
    {
        StopAllCoroutines();
        if (activeWall) Destroy(activeWall);
    }

    void OnDestroy()
    {
        if (warningMaterial) Destroy(warningMaterial);
    }
}
