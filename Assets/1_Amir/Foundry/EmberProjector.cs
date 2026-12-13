using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[RequireComponent(typeof(MeshRenderer))]
public sealed class EmberProjector : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float fuelSecondsPerCrate = 30f;
    [SerializeField, Min(0f)] private float damagePerSecond = 84f;
    [SerializeField, Min(1f)] private float reach = 9f;
    [SerializeField, Min(0.01f)] private float streamRadius = 0.22f;
    [SerializeField] private LayerMask coverLayers;
    [SerializeField] private Material flameMaterial;
    [Tooltip("Optional sound that loops for as long as the flame is flowing.")]
    [SerializeField] private AudioClip flameLoop;

    private const float FlowSpeed = 32f;
    private const float DamageInterval = 0.15f;
    [SerializeField] private TextAsset flameGeometry;
    private MeshRenderer jet;
    private MeshFilter jetMesh;
    private Mesh[] frames;
    private int loopStart;
    private float clipLength, animationTime;
    private AudioSource burner;
    private MaterialPropertyBlock jetProperties;
    private static readonly int LengthFraction = Shader.PropertyToID("_LengthFraction");
    private float front;
    private Collider[] hits = new Collider[16];
    private readonly HashSet<IDamageable> seen = new HashSet<IDamageable>();
    private struct Burn
    {
        public float amount;
        public Collider collider;
        public Vector3 point, normal;
    }
    private readonly Dictionary<IDamageable, Burn> burns = new Dictionary<IDamageable, Burn>();
    private float tickTime;
    private int crateMask;

    private void Awake() => crateMask = LayerMask.GetMask("SupplyCrate");
    public float FuelSecondsPerCrate => fuelSecondsPerCrate;

    public void ShowModel(bool visible)
    {
        GetComponent<MeshRenderer>().enabled = visible;
        if (!visible) StopFlow();
    }

    public void Flow(Ray aim, LayerMask targetLayers, float ownerMultiplier, float seconds)
    {
        if (seconds <= 0f) return;
        if (!jet) CreateJet();
        if (!jet.enabled)
        {
            jet.enabled = true;
            ArenaSound.Play(ArenaCue.Ignite, transform.position,.38f,.2f,2,false);
            if (burner) burner.Play();
        }

        if (burner && ArenaSound.Current) burner.volume = .29f * ArenaSound.Current.EffectsVolume;
        // The modeled origin is the opening at the front of the held weapon.
        var ray = new Ray(transform.position, aim.direction);
        float previousFront = front;
        front = Mathf.Min(reach, front + FlowSpeed * seconds);
        int blockers = coverLayers.value | (targetLayers.value & crateMask);
        float length = front;
        Collider stopper = null;
        if (Physics.CheckSphere(ray.origin, streamRadius, blockers, QueryTriggerInteraction.Ignore))
            length = 0f;
        else if (Physics.SphereCast(ray, streamRadius, out var wall, front, blockers, QueryTriggerInteraction.Ignore))
        {
            length = wall.distance;
            stopper = wall.collider;
        }
        Vector3 end = ray.GetPoint(length);
        jet.transform.SetPositionAndRotation(ray.origin, Quaternion.LookRotation(ray.direction));
        animationTime += seconds;
        float ignition = reach / FlowSpeed;
        int frame = animationTime < ignition
            ? (int)(loopStart * animationTime / ignition)
            : loopStart + (int)((animationTime - ignition) * 18f) % (frames.Length - loopStart);
        jetMesh.sharedMesh = frames[frame];
        jetProperties.SetFloat(LengthFraction, length / clipLength);
        jet.SetPropertyBlock(jetProperties);
        int count;
        while ((count = Physics.OverlapCapsuleNonAlloc(ray.origin, end, streamRadius, hits,
                   targetLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
            System.Array.Resize(ref hits, hits.Length * 2);

        seen.Clear();
        for (int i = 0; i < count; i++)
            RecordHit(hits[i], ray, previousFront, seconds, ownerMultiplier);
        // Capsule queries can miss an exactly tangent breakable at the end of the stream.
        if (stopper && (targetLayers.value & (1 << stopper.gameObject.layer)) != 0)
            RecordHit(stopper, ray, previousFront, seconds, ownerMultiplier);

        tickTime += seconds;
        if (tickTime >= DamageInterval) FlushDamage();
    }

    private void RecordHit(Collider hit, Ray ray, float previousFront, float seconds, float multiplier)
    {
        var target = hit.GetComponentInParent<IDamageable>();
        if (target == null || !seen.Add(target)) return;
        Vector3 point = hit.ClosestPoint(ray.origin);
        float distance = Mathf.Max(0f, Vector3.Dot(point - ray.origin, ray.direction) - streamRadius);
        float exposure = Mathf.Max(0f, seconds - Mathf.Max(0f, distance - previousFront) / FlowSpeed);
        burns.TryGetValue(target, out var burn);
        burn.amount += damagePerSecond * multiplier * exposure;
        burn.collider = hit;
        burn.point = point;
        burn.normal = -ray.direction;
        burns[target] = burn;
    }

    private void FlushDamage()
    {
        foreach (var pair in burns)
        {
            var burn = pair.Value;
            if (burn.amount > 0f && burn.collider && burn.collider.enabled && burn.collider.gameObject.activeInHierarchy)
                pair.Key.TakeDamage(burn.amount, burn.point, burn.normal, false);
        }
        burns.Clear();
        tickTime = 0f;
    }

    public void StopFlow()
    {
        FlushDamage();
        animationTime = 0f;
        front = 0f;
        if (jet && jet.enabled) ArenaSound.Play(ArenaCue.Extinguish, transform.position,.25f,.2f,2,false);
        if (jet) jet.enabled = false;
        if (burner && burner.isPlaying) burner.Stop();
    }

    private void OnDisable() => StopFlow();

    private void CreateJet()
    {
        var nozzle = new GameObject("Continuous flame");
        // World space keeps the imported shape independent of the character rig's scale.
        LoadGeometry();
        nozzle.transform.localScale = Vector3.one * clipLength;
        jetMesh = nozzle.AddComponent<MeshFilter>();
        jet = nozzle.AddComponent<MeshRenderer>();
        jet.enabled = false;
        jet.sharedMaterial = flameMaterial;
        jetProperties = new MaterialPropertyBlock();
        jet.shadowCastingMode = ShadowCastingMode.Off;
        jet.receiveShadows = false;
        if (ArenaSound.Current) flameLoop = ArenaSound.Current.FlameLoop;
        if (flameLoop)
        {
            burner = nozzle.AddComponent<AudioSource>();
            burner.playOnAwake = false;
            burner.loop = true;
            burner.spatialBlend = ArenaSound.Current ? 0f : 1f;
            burner.dopplerLevel = 0f;
            burner.clip = flameLoop;
        }
    }

    private void LoadGeometry()
    {
        using var reader = new System.IO.BinaryReader(new System.IO.MemoryStream(flameGeometry.bytes));
        frames = new Mesh[reader.ReadInt32()];
        loopStart = reader.ReadInt32();
        clipLength = reach / reader.ReadSingle();
        for (int frame = 0; frame < frames.Length; frame++)
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var indices = new List<int>();
            for (int shell = 0; shell < 2; shell++)
            {
                int count = reader.ReadInt32();
                int indexCount = reader.ReadInt32();
                int offset = vertices.Count;
                var color = new Color32((byte)(shell * 255), 0, 0, 255);
                for (int i = 0; i < count; i++)
                {
                    vertices.Add(new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle()));
                    colors.Add(color);
                }
                for (int i = 0; i < indexCount; i++) indices.Add(offset + reader.ReadUInt16());
            }
            var mesh = new Mesh { name = "Flame sample " + frame };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.UploadMeshData(true);
            frames[frame] = mesh;
        }
    }

    private void OnDestroy()
    {
        if (jet) Destroy(jet.gameObject);
        if (frames == null) return;
        foreach (var mesh in frames)
            if (mesh) Destroy(mesh);
    }
}
