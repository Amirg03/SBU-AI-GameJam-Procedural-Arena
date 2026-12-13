using System.Collections.Generic;
using UnityEngine;

public sealed class MireWardenVisual : MonoBehaviour
{
    // At ContactTime the reaching hand passes in front of the chest.
    public const float ContactTime = 0.32f;
    private const float RecoveryTime = 0.72f;
    private readonly Dictionary<string, Transform> joints = new();
    private readonly Dictionary<string, Quaternion> rest = new();
    [SerializeField] private string modelResource = "MireWarden";
    [SerializeField, Min(.01f)] private float modelScale = 2.4f;
    [SerializeField, Min(.1f)] private float strideLength = 1.8f;

    private ArenaMireMotion motion;
    private float chargeLean;
    private Vector3 previousPosition;
    private float phase;
    private float stride;
    private float filteredSpeed;
    private float speedDerivative;
    private Vector3 hipRest;
    // One cycle: left heel contact, weight acceptance, long support, right toe drag, recovery.
    // Eight poses per joint; periodic cubic interpolation keeps velocity continuous at the loop.
    private static readonly float[] LeftHip = { -25, -19, -9, 2, 13, 19, 5, -17 };
    private static readonly float[] RightHip = { 12, 16, 16, 12, 1, -12, -9, 2 };
    private static readonly float[] LeftKnee = { 7, 16, 10, 5, 6, 24, 37, 21 };
    private static readonly float[] RightKnee = { 15, 18, 19, 20, 23, 16, 12, 13 };
    private static readonly float[] LeftFoot = { -9, 1, 4, 1, 10, 15, -7, -13 };
    private static readonly float[] RightFoot = { 4, 8, 13, 15, 13, 4, 1, 3 };
    private static readonly float[] Weight = { -.1f, -.7f, -1, -.92f, -.6f, .35f, .6f, .25f };
    private static readonly float[] Drop = { 0, -.55f, .15f, .38f, 0, -.85f, -1, -.53f };

    private static float Sample(float[] keys, float cycle)
    {
        float frame = Mathf.Repeat(cycle, 1f) * keys.Length;
        int i = Mathf.FloorToInt(frame);
        float t = frame - i;
        float a = keys[(i + 7) % 8], b = keys[i % 8];
        float c = keys[(i + 1) % 8], d = keys[(i + 2) % 8];
        return b + .5f * t * (c - a + t * (2*a - 5*b + 4*c - d + t * (3*b - a - 3*c + d)));
    }

    private float attackStart = float.NegativeInfinity;

    private Vector3 recoilAngles;
    private Vector3 recoilVelocity;

    public void ReactToShot(Vector3 point, Vector3 normal, bool critical)
    {
        motion?.React();
        Vector3 inward = transform.InverseTransformDirection(-normal.normalized);
        float side = Mathf.Clamp(transform.InverseTransformPoint(point).x, -1f, 1f);
        Vector3 impulse = new Vector3(inward.z * 80f, side * 35f, -inward.x * 55f);
        recoilVelocity = Vector3.ClampMagnitude(impulse * (critical ? 1.1f : 1f), 85f);
    }

    private void UpdateRecoil(float dt)
    {
        // Exact critically damped spring step. Each hit replaces the previous impulse and the angle is capped.
        const float damping = 24f;
        Vector3 slope = recoilVelocity + damping * recoilAngles;
        float decay = Mathf.Exp(-damping * dt);
        recoilAngles = Vector3.ClampMagnitude((recoilAngles + slope * dt) * decay, .3f);
        recoilVelocity = (recoilVelocity - damping * slope * dt) * decay;
    }

    private void Awake()
    {
        motion = ArenaMireMotion.TryCreate(transform, modelResource, modelScale);
        if (motion != null) return;
        var model = Resources.Load<GameObject>(modelResource);
        var visual = Instantiate(model, transform, false);
        visual.transform.localScale *= modelScale;
        foreach (var player in visual.GetComponentsInChildren<Animation>())
        {
            player.Stop();
            player.enabled = false;
        }
        foreach (Transform joint in visual.GetComponentsInChildren<Transform>())
        {
            joints[joint.name] = joint;
            rest[joint.name] = joint.localRotation;
            if (joint.name == "Hips") hipRest = joint.localPosition;
        }
    }

    private void OnEnable()
    {
        previousPosition = transform.position;
        filteredSpeed = speedDerivative = phase = 0f;
        recoilAngles = recoilVelocity = Vector3.zero;
        chargeLean = 0f;
        attackStart = float.NegativeInfinity;
        motion?.Reset();
    }

    private void OnDestroy() => motion?.Dispose();
    public void BeginDeath()
    {
        if (motion == null) return;
        motion.DetachForDeath();
        motion = null;
        enabled = false;
    }
    public void BeginSwipe()
    {
        attackStart = Time.time;
        motion?.Swipe();
    }

    public void SetChargeWindup(float amount) => chargeLean = 24f * Mathf.Clamp01(amount);

    private void Pose(string name, float pitch, float yaw = 0f, float roll = 0f)
    {
        Transform joint = joints[name];
        joint.localRotation = rest[name] * Quaternion.Euler(pitch, yaw, roll);
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;
        Vector3 travel = Vector3.ProjectOnPlane(transform.position - previousPosition, Vector3.up);
        previousPosition = transform.position;
        float speed = Mathf.Min(travel.magnitude / dt, 6f);
        filteredSpeed = Mathf.SmoothDamp(filteredSpeed, speed, ref speedDerivative, 0.14f, Mathf.Infinity, dt);
        if (motion != null)
        {
            UpdateRecoil(dt);
            motion.Sample(filteredSpeed, dt, recoilAngles + Vector3.right * chargeLean);
            return;
        }
        stride = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(filteredSpeed / 1.8f));
        phase = Mathf.Repeat(phase + filteredSpeed * dt / strideLength, 1f);
        float elapsed = Time.time - attackStart;
        float wind = 0f, strike = 0f;
        if (elapsed < RecoveryTime)
        {
            float reach = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.19f, ContactTime, elapsed));
            wind = Mathf.SmoothStep(0f, 1f, elapsed / 0.19f) * (1f - reach);
            strike = reach * (1f - Mathf.SmoothStep(0f, 1f,
                Mathf.InverseLerp(ContactTime, RecoveryTime, elapsed)));
        }

        UpdateRecoil(dt);
        float brace = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .19f, elapsed))
            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ContactTime, RecoveryTime, elapsed)));
        float followThrough = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(ContactTime, .43f, elapsed))
            * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.43f, RecoveryTime, elapsed)));
        float load = Sample(Weight, phase) * stride;
        float settle = Sample(Drop, phase) * stride;
        float trailingLoad = Sample(Weight, phase - .09f) * stride;
        float armSwing = Sample(LeftHip, phase - .06f) * stride;
        joints["Hips"].localPosition = hipRest + new Vector3(.016f * load, .015f * settle - .023f * wind, .045f * strike);
        Pose("Hips", 3f + 6f * wind, load * 4f + 12f * wind - 17f * strike, -3f * load + 6f * brace);
        Pose("ThighL", Sample(LeftHip, phase) * stride);
        Pose("ThighR", Sample(RightHip, phase) * stride, 4f * stride, -2f * stride);
        Pose("ShinL", Sample(LeftKnee, phase) * stride + 11f * brace);
        Pose("ShinR", 5f + Sample(RightKnee, phase) * stride);
        Pose("AnkleL", Sample(LeftFoot, phase) * stride);
        Pose("AnkleR", Sample(RightFoot, phase) * stride);
        Pose("Spine", 8f - 3f * settle + 17f * strike + recoilAngles.x + chargeLean, -5f * load + 24f * wind - 30f * strike - 12f * followThrough + recoilAngles.y, 3f + 5f * trailingLoad + recoilAngles.z);
        Pose("Head", -6f + 1.2f * Mathf.Sin(Time.time * 2f) - 6f * strike + .48f * recoilAngles.x, 3f * trailingLoad + .5f * recoilAngles.y, -3f * trailingLoad + .45f * recoilAngles.z);
        Pose("ArmL", -.64f * armSwing - 12f * strike + .35f * recoilAngles.x, 0f, -3f * load - 15f * wind);
        Pose("ElbowL", -8f - 4f * trailingLoad);
        Pose("ArmR", 12f + .27f * armSwing + 18f * wind - 62f * strike, -20f * strike - 29f * followThrough, 5f + 49f * wind - 14f * followThrough);
        Pose("ElbowR", -9f + 3f * trailingLoad - 34f * wind + 17f * strike);
        Pose("WristR", 7f + 3f * trailingLoad - 21f * wind + 23f * followThrough);
        Pose("BrokenJaw", 3f + 13f * strike);
    }
}
