using UnityEngine;
using UnityEngine.AI;

public sealed class ArenaEnemyTactics : MonoBehaviour
{
    const float ChargeCooldown = 6f;
    const float WindupDuration = .45f;
    const float ChargeSpeed = 14f;
    const float ChargeRange = 8f;
    const float MissRecovery = 1f;
    const float RageDuration = 3f;
    const float RageSpeedMultiplier = 1.6f;

    enum ChargePhase { Idle, Windup, Dash, Recovery }

    NavMeshAgent agent;
    Health health;
    MireWardenVisual visual;
    ArenaGroundscape ground;
    EnemyController enemy;
    ChargePhase phase;
    Vector3 chargeDirection;
    float nextCharge, phaseUntil, remaining, rageUntil, baseSpeed;
    bool runner, usedRage, raging;
    bool rageArmed = true;
    GameObject rageMarker;
    Material markerMaterial;

    public bool IsCharging => phase != ChargePhase.Idle;

    public void Initialize(EnemyController owner, NavMeshAgent movement, Health hitPoints,
                           ArenaGroundscape groundscape)
    {
        enemy = owner;
        agent = movement;
        health = hitPoints;
        ground = groundscape;
        runner = owner.voiceKind == EnemyController.VoiceKind.Runner;
        visual = GetComponent<MireWardenVisual>();
        nextCharge = Time.time + ChargeCooldown;
    }

    public bool UpdatePursuit(Transform target, bool canStartCharge, float damage)
    {
        UpdateRage();
        if (!runner) return false;
        if (!target || !agent.isOnNavMesh)
        {
            ResetCharge();
            return false;
        }

        switch (phase)
        {
            case ChargePhase.Windup:
                if (Time.time < phaseUntil)
                    visual?.SetChargeWindup(Mathf.SmoothStep(0f, 1f, 1f - (phaseUntil - Time.time) / WindupDuration));
                else
                {
                    visual?.SetChargeWindup(0f);
                    phase = ChargePhase.Dash;
                    agent.isStopped = false;
                    ArenaSound.Play(ArenaCue.Swing, transform.position, .34f, .14f, 2);
                }
                return true;
            case ChargePhase.Dash:
                AdvanceCharge(target, damage);
                return true;
            case ChargePhase.Recovery:
                if (Time.time < phaseUntil) return true;
                ResetCharge();
                return false;
        }

        if (!canStartCharge || Time.time < nextCharge) return false;
        Vector3 offset = Vector3.ProjectOnPlane(target.position - transform.position, Vector3.up);
        if (offset.sqrMagnitude < 16f || offset.sqrMagnitude > 64f) return false;

        chargeDirection = offset.normalized;
        transform.rotation = Quaternion.LookRotation(chargeDirection);
        nextCharge = Time.time + ChargeCooldown;
        phase = ChargePhase.Windup;
        phaseUntil = Time.time + WindupDuration;
        remaining = ChargeRange;
        agent.ResetPath();
        agent.isStopped = true;
        ArenaSound.Vocal(enemy, ArenaCue.Warn, .53f, .23f, 2);
        return true;
    }

    void AdvanceCharge(Transform target, float damage)
    {
        Vector3 start = agent.nextPosition;
        float distance = Mathf.Min(remaining, ChargeSpeed * Time.deltaTime);
        if (distance <= 0f) return;
        float radius = Mathf.Max(.35f, agent.radius);
        Vector3 sweep = start + Vector3.up * .8f;
        Vector3 destination = start + chargeDirection * distance;
        bool blocked = agent.Raycast(destination, out var edge);
        if (blocked) distance = Mathf.Clamp(Vector3.Dot(edge.position - start, chargeDirection) - .08f, 0f, distance);
        int blockers = LayerMask.GetMask("Default", "Obstacle", "big", "small", "SupplyCrate");
        Vector3 bottom = start + Vector3.up * (radius + .12f);
        Vector3 top = start + Vector3.up * 1.35f;
        if (Physics.CheckCapsule(bottom, top, radius, blockers, QueryTriggerInteraction.Ignore))
        {
            distance = 0f;
            blocked = true;
        }
        else if (Physics.CapsuleCast(bottom, top, radius, chargeDirection, out var obstacle, distance,
                                blockers, QueryTriggerInteraction.Ignore))
        {
            blocked = true;
            distance = Mathf.Max(0f, obstacle.distance - .08f);
        }
        Vector3 travel = chargeDirection * distance;
        if (ground && ground.OverlapsLake(new Bounds(start + travel * .5f,
            new Vector3(Mathf.Abs(travel.x) + 2f * radius, 0f, Mathf.Abs(travel.z) + 2f * radius))))
        {
            travel = Vector3.zero;
            distance = 0f;
            blocked = true;
        }

        int playerLayer = LayerMask.GetMask("Player");
        bool contact = Physics.CheckSphere(sweep, radius, playerLayer, QueryTriggerInteraction.Ignore);
        if (!contact && distance > 0f &&
            Physics.SphereCast(sweep, radius, chargeDirection, out var hit, distance,
                               playerLayer, QueryTriggerInteraction.Ignore))
        {
            contact = hit.collider.transform.IsChildOf(target);
            if (contact) travel = chargeDirection * Mathf.Max(0f, hit.distance - .04f);
        }

        agent.Move(travel);
        if (contact && target.TryGetComponent(out PlayerHealth victim))
        {
            float previous = victim.currentHealth;
            victim.TakeDamage(damage);
            if (victim.currentHealth < previous)
            {
                ResetCharge();
                return;
            }
        }
        remaining -= distance;
        if (contact || blocked || remaining <= .001f)
        {
            phase = ChargePhase.Recovery;
            phaseUntil = Time.time + MissRecovery;
            agent.isStopped = true;
        }
    }

    void UpdateRage()
    {
        if (raging && Time.time >= rageUntil) EndRage();
        if (health.currentHealth >= health.maxHealth * .3f)
        {
            rageArmed = true;
            return;
        }
        if (!rageArmed || usedRage || health.currentHealth <= 0f) return;
        baseSpeed = agent.speed;
        usedRage = raging = true;
        rageUntil = Time.time + RageDuration;
        agent.speed = baseSpeed * RageSpeedMultiplier;
        ShowRageMarker();
    }

    void ShowRageMarker()
    {
        if (!rageMarker)
        {
            Transform head = transform;
            foreach (var bone in GetComponentsInChildren<Transform>())
                if (bone.name == "Head") { head = bone; break; }

            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader) return;
            markerMaterial = new Material(shader);
            markerMaterial.SetColor("_BaseColor", new Color(1f, .05f, .045f));
            rageMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rageMarker.name = "Rage marker";
            var shape = rageMarker.GetComponent<Collider>();
            shape.enabled = false;
            Destroy(shape);
            rageMarker.GetComponent<MeshRenderer>().sharedMaterial = markerMaterial;
            rageMarker.transform.position = head.position + Vector3.up * (head == transform ? 2f : .45f);
            rageMarker.transform.localScale = Vector3.one * .23f;
            rageMarker.transform.SetParent(head, true);
        }
        rageMarker.SetActive(true);
    }

    void EndRage()
    {
        if (raging && agent) agent.speed = baseSpeed;
        raging = false;
        if (rageMarker) rageMarker.SetActive(false);
    }

    void ResetCharge()
    {
        if (phase != ChargePhase.Idle && agent && agent.isOnNavMesh) agent.isStopped = false;
        phase = ChargePhase.Idle;
        visual?.SetChargeWindup(0f);
    }

    void OnDisable()
    {
        ResetCharge();
        EndRage();
        usedRage = false;
        rageArmed = false;
        nextCharge = Time.time + ChargeCooldown;
    }

    void OnEnable()
    {
        if (health) rageArmed = health.currentHealth >= health.maxHealth * .3f;
    }

    void OnDestroy()
    {
        if (rageMarker) Destroy(rageMarker);
        if (markerMaterial) Destroy(markerMaterial);
    }
}
