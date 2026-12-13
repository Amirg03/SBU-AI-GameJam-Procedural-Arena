using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;
using TMPro; // 1. اضافه شدن کتابخانه UI

[RequireComponent(typeof(EnemyBrain))]
[RequireComponent(typeof(NavMeshAgent))]
[RequireComponent(typeof(Health))]
public class EnemyController : MonoBehaviour
{
    // تنظیمات نوع دشمن
    public enum EnemyType { Melee, Ranged }
    public enum VoiceKind { Regular, Brute, Runner, Mirecap }
    public VoiceKind voiceKind;
    public EnemyType type = EnemyType.Melee;
    [SerializeField] private bool alwaysPursuePlayer;
    [SerializeField] private Animator meleeAnimator;
    [SerializeField, Min(0f)] private float animatedSwipeContactTime = 0.53f;
    private static readonly int MoveSpeed = Animator.StringToHash("Speed");
    private static readonly int Swipe = Animator.StringToHash("Attack");
    private static readonly int Hit = Animator.StringToHash("Hit");

    [Header("Combat Settings")]
    public GameObject bulletPrefab;
    public Transform firePoint;
    [SerializeField, Min(0f)] private float meleeDamage = 10f;
    public float meleeAttackRange = 2f;
    public float rangeAttackRange = 2f;
    public float attackCooldown = 1.5f;

    // متغیرهای داخلی
    private EnemyBrain brain;
    private NavMeshAgent agent;
    private Health myHealth; // 3. دسترسی به جان خود دشمن

    private Transform currentTarget;
    private Transform playerTransform; // ذخیره موقعیت پلیر برای فرار

    private EnemyBrain.State currentState;
    private EnemyBrain.Action currentAction;

    private float lastAttackTime = 0;
    private float thinkTimer = 0;

    private static readonly List<EnemyController> pursuingZombies = new();
    private static Transform formationTarget;
    private static bool formationNeedsUpdate = true;
    private static bool useWideSurround;
    private const float SurroundRepathInterval = 0.3f;
    private const float WideSurroundChance = 1f / 3f;
    private const float WideSurroundRadius = 10f;
    private NavMeshPath surroundPath;
    private float surroundAngle;
    private float nextSurroundRepath;
    private bool finishedWideFlank;
    private ArenaEnemyTactics arenaTactics;
    private MirecapWall mirecapWall;

    private bool UsesSurroundMovement => alwaysPursuePlayer && type == EnemyType.Melee;

    private void OnEnable()
    {
        if (arenaTactics) arenaTactics.enabled = true;
        if (!UsesSurroundMovement) return;
        pursuingZombies.Add(this);
        formationNeedsUpdate = true;
    }

    private void OnDisable()
    {
        if (arenaTactics) arenaTactics.enabled = false;
        if (!pursuingZombies.Remove(this)) return;
        if (pursuingZombies.Count == 0) formationTarget = null;
        formationNeedsUpdate = true;
    }

    void Start()
    {
        if (voiceKind == VoiceKind.Mirecap && meleeAnimator && meleeAnimator.gameObject != gameObject)
            meleeAnimator = MirecapPresentation.Replace(meleeAnimator);
        if (ArenaSound.Current && !GetComponent<ArenaFootsteps>()) gameObject.AddComponent<ArenaFootsteps>();
        brain = GetComponent<EnemyBrain>();
        agent = GetComponent<NavMeshAgent>();
        myHealth = GetComponent<Health>(); // گرفتن کامپوننت Health

        if (UsesSurroundMovement)
        {
            surroundPath = new NavMeshPath();
            DecideTarget();
            nextSurroundRepath = Time.time + Random.Range(0f, SurroundRepathInterval);
            var arena = FindAnyObjectByType<AmirEnemyController>();
            if (arena)
            {
                arenaTactics = gameObject.AddComponent<ArenaEnemyTactics>();
                arenaTactics.Initialize(this, agent, myHealth, arena.Groundscape);
                if (voiceKind == VoiceKind.Mirecap) mirecapWall = arena.GetComponent<MirecapWall>();
            }
        }

        if (type == EnemyType.Ranged)
        {
            agent.stoppingDistance = rangeAttackRange;
        }
        else
        {
            agent.stoppingDistance = meleeAttackRange;
        }
    }

    void Update()
    {
        if (meleeAnimator)
            meleeAnimator.SetFloat(MoveSpeed, agent.isOnNavMesh ? agent.velocity.magnitude : 0f);

        // تصمیم‌گیری هر 0.5 ثانیه
        thinkTimer += Time.deltaTime;
        if (thinkTimer > 0.5f)
        {
            DecideTarget();
            thinkTimer = 0;
        }

        if (UsesSurroundMovement)
        {
            UpdateSurroundMovement();
            return;
        }

        // اجرای رفتارها (Action Execution)

        // حالت اول: فرار
        if (currentAction == EnemyBrain.Action.Flee)
        {
            if (playerTransform != null)
            {
                // محاسبه جهت مخالف پلیر
                Vector3 dirToPlayer = transform.position - playerTransform.position;
                Vector3 fleePos = transform.position + dirToPlayer.normalized * 5f; // 5 متر دور شو
                agent.SetDestination(fleePos);
            }
        }
        // حالت دوم: حمله (کد قبلی)
        else if (currentTarget != null)
        {
            float radius = (type == EnemyType.Ranged) ? rangeAttackRange : meleeAttackRange;

            // Sphere: center = currentTarget.position, radius = attack range
            // Destination = closest point on that sphere to the agent
            Vector3 direction = transform.position - currentTarget.position;
            direction.Normalize();
            Vector3 destination = new Vector3(currentTarget.position.x + direction.x * radius, currentTarget.position.y, currentTarget.position.z + direction.z * radius);

            float distance = Vector3.Distance(transform.position, destination);

            if (distance > 1)
            {
                // Use a small stopping distance so the agent actually reaches the blue sphere (attack position).
                // Otherwise with stoppingDistance = 2, the agent stops 2m short and never gets there.
                agent.stoppingDistance = 0.2f;
                agent.SetDestination(destination);
            }
            else
            {
                // Back at attack range; restore stopping distance for next approach if target moves
                if (type == EnemyType.Ranged)
                    agent.stoppingDistance = rangeAttackRange;
                else
                    agent.stoppingDistance = meleeAttackRange;

                // چرخش به سمت هدف
                Vector3 lookPos = currentTarget.position;
                lookPos.y = transform.position.y;
                transform.LookAt(lookPos);

                if (Time.time > lastAttackTime + attackCooldown)
                {
                    PerformAttack();
                    lastAttackTime = Time.time;
                }
            }
        }
    }

    private void UpdateSurroundMovement()
    {
        if (arenaTactics)
        {
            bool wasCharging = arenaTactics.IsCharging;
            if (arenaTactics.UpdatePursuit(currentTarget, Time.time - lastAttackTime >= attackCooldown, meleeDamage))
            {
                if (!wasCharging) lastAttackTime = Time.time;
                nextSurroundRepath = 0f;
                return;
            }
        }
        if (!agent.isOnNavMesh) return;
        if (!currentTarget)
        {
            if (agent.hasPath) agent.ResetPath();
            return;
        }
        if (mirecapWall) mirecapWall.TryCast(this, currentTarget);

        if (formationNeedsUpdate || formationTarget != currentTarget)
            AssignSurroundAngles(currentTarget);

        Vector3 offset = transform.position - currentTarget.position;
        if (Time.time >= nextSurroundRepath)
        {
            nextSurroundRepath = Time.time + SurroundRepathInterval;
            agent.stoppingDistance = 0.15f;
            float bearing = Bearing(offset);
            float attackRadius = meleeAttackRange * 0.85f;
            bool useFormation = pursuingZombies.Count > 1;
            float turn = Mathf.DeltaAngle(bearing, surroundAngle);
            if (Mathf.Abs(turn) <= 25f) finishedWideFlank = true;

            // Advance in short arcs before closing to melee range. Try smaller arcs
            // near walls and NavMesh edges before giving up the flank.
            float arcAngle = bearing + Mathf.Clamp(turn, -45f, 45f);
            float tightRadius = Mathf.Max(attackRadius + 1f, 2.8f);
            bool wideFlank = useFormation && useWideSurround && !finishedWideFlank;
            bool foundPath = wideFlank &&
                (TrySetSurroundPath(AtBearing(arcAngle, WideSurroundRadius)) ||
                 TrySetSurroundPath(AtBearing(arcAngle, WideSurroundRadius * 0.6f)));

            if (!foundPath)
            {
                bool circleAround = wideFlank || (useFormation && Mathf.Abs(turn) > 55f);
                float angle = circleAround ? arcAngle : useFormation ? surroundAngle : bearing;
                foundPath = TrySetSurroundPath(AtBearing(angle, circleAround ? tightRadius : attackRadius));
            }

            if (!foundPath &&
                !TrySetSurroundPath(AtBearing(bearing, attackRadius)) &&
                !TrySetSurroundPath(currentTarget.position))
            {
                agent.ResetPath();
            }
        }

        // A zombie passing close enough can still take a swipe while the group is spreading out.
        if (offset.sqrMagnitude <= meleeAttackRange * meleeAttackRange &&
            Time.time > lastAttackTime + attackCooldown)
        {
            Vector3 look = -offset;
            look.y = 0f;
            if (look.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(look);
            PerformAttack();
            lastAttackTime = Time.time;
        }
    }

    private static void AssignSurroundAngles(Transform target)
    {
        // The group keeps its radius when casualties cause the angles to be reassigned.
        bool newGroup = formationTarget != target;
        if (newGroup) useWideSurround = Random.value < WideSurroundChance;
        formationTarget = target;
        formationNeedsUpdate = false;
        Vector3 center = target.position;
        EnemyController lead = pursuingZombies[0];
        foreach (EnemyController zombie in pursuingZombies)
        {
            if ((zombie.transform.position - center).sqrMagnitude <
                (lead.transform.position - center).sqrMagnitude)
                lead = zombie;
        }

        // Keep the closest zombie pressing from its current side. Give the rest separate
        // bearings around the player in their current circular order.
        float anchor = Bearing(lead.transform.position - center);
        pursuingZombies.Sort((left, right) =>
            Mathf.Repeat(Bearing(left.transform.position - center) - anchor, 360f).CompareTo(
                Mathf.Repeat(Bearing(right.transform.position - center) - anchor, 360f)));
        float spacing = 360f / pursuingZombies.Count;
        for (int i = 0; i < pursuingZombies.Count; i++)
        {
            pursuingZombies[i].surroundAngle = anchor + i * spacing;
            if (newGroup) pursuingZombies[i].finishedWideFlank = false;
        }
    }

    private static float Bearing(Vector3 offset) =>
        Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;

    private Vector3 AtBearing(float angle, float radius) =>
        currentTarget.position + Quaternion.Euler(0f, angle, 0f) * Vector3.forward * radius;

    private bool TrySetSurroundPath(Vector3 destination)
    {
        var filter = new NavMeshQueryFilter { agentTypeID = agent.agentTypeID, areaMask = agent.areaMask };
        return NavMesh.SamplePosition(destination, out NavMeshHit hit, 0.85f, filter) &&
            agent.CalculatePath(hit.position, surroundPath) &&
            surroundPath.status == NavMeshPathStatus.PathComplete &&
            agent.SetPath(surroundPath);
    }

    void DecideTarget()
    {
        GameObject p = GameObject.FindGameObjectWithTag("Player");
        if (alwaysPursuePlayer)
        {
            playerTransform = p ? p.transform : null;
            currentTarget = playerTransform;
            currentAction = EnemyBrain.Action.AttackPlayer;
            currentState = EnemyBrain.State.NearPlayer;
            return;
        }

        GameObject a = GameObject.FindGameObjectWithTag("Ally");

        if (p) playerTransform = p.transform; // ذخیره پلیر برای محاسبات فرار

        float distP = p ? Vector3.Distance(transform.position, p.transform.position) : 999;
        float distA = a ? Vector3.Distance(transform.position, a.transform.position) : 999;

        // 4. منطق تشخیص وضعیت جدید (شامل چک کردن جان)
        currentState = EnemyBrain.State.Confused;

        if (myHealth != null && myHealth.currentHealth < 30f) // اگر جان زیر 30 بود
        {
            currentState = EnemyBrain.State.LowHealth;
        }
        else if (distP < distA)
        {
            currentState = EnemyBrain.State.NearPlayer;
        }
        else
        {
            currentState = EnemyBrain.State.NearAlly;
        }

        // تصمیم‌گیری مغز
        currentAction = brain.ChooseAction(currentState);

        // ست کردن هدف بر اساس تصمیم
        if (currentAction == EnemyBrain.Action.AttackPlayer) currentTarget = p ? p.transform : null;
        else if (currentAction == EnemyBrain.Action.AttackAlly) currentTarget = a ? a.transform : null;
        else currentTarget = null; // در حالت فرار هدف خاصی برای حمله نداریم
    }

    public void PlayHitAnimation()
    {
        if (meleeAnimator)
        {
            meleeAnimator.ResetTrigger(Swipe);
            meleeAnimator.SetTrigger(Hit);
        }
    }

    private System.Collections.IEnumerator ResolveSwipe(Transform target, float contactTime)
    {
        yield return new WaitForSeconds(Mathf.Max(0f, contactTime - .09f));
        ArenaSound.Play(ArenaCue.Swing, transform.position, .34f, .14f, 2);
        yield return new WaitForSeconds(Mathf.Min(contactTime, .09f));
        if (!target || Vector3.Distance(transform.position, target.position) > meleeAttackRange + 1f)
            yield break;
        PlayerHealth health = target.GetComponent<PlayerHealth>();
        if (health) health.TakeDamage(meleeDamage);
    }

    void PerformAttack()
    {
        float reward = 0;

        // اگر قرار بود حمله کنیم ولی داریم فرار میکنیم، نباید حمله انجام بشه
        if (currentAction == EnemyBrain.Action.Flee) return;

        if (type == EnemyType.Melee)
        {
            Debug.Log(gameObject.name + " Punched " + currentTarget.name);
            // وارد کردن دمیج واقعی
            ArenaSound.Vocal(this, ArenaCue.Warn, .53f, .23f, 2);
            PlayerHealth targetHealth = currentTarget.GetComponent<PlayerHealth>();
            if (meleeAnimator)
            {
                meleeAnimator.SetTrigger(Swipe);
                StartCoroutine(ResolveSwipe(currentTarget, animatedSwipeContactTime));
            }
            else if (TryGetComponent(out MireWardenVisual zombie))
            {
                zombie.BeginSwipe();
                StartCoroutine(ResolveSwipe(currentTarget, MireWardenVisual.ContactTime));
            }
            else if (targetHealth) targetHealth.TakeDamage(meleeDamage);

            reward = (currentTarget.CompareTag("Player")) ? 10f : 2f;
        }
        else // Ranged
        {
            if (bulletPrefab != null)
            {
                Vector3 spawnPos = transform.position + transform.forward * 1.0f + Vector3.up * 0.5f;
                Instantiate(bulletPrefab, spawnPos, transform.rotation);
            }
            reward = (currentTarget.CompareTag("Player")) ? 10f : 2f;
        }

        brain.Learn(currentState, currentAction, reward);
    }

    void OnDrawGizmos()
    {
        if (currentTarget != null)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(currentTarget.position, meleeAttackRange);
            Gizmos.color = Color.blue;
            Vector3 direction = transform.position - currentTarget.position;
            direction.Normalize();
            Vector3 destination = new(currentTarget.position.x + direction.x * agent.stoppingDistance, currentTarget.position.y, currentTarget.position.z + direction.z * agent.stoppingDistance);
            Gizmos.DrawWireSphere(destination, 0.1f);

            Gizmos.color = Color.beige;
            Gizmos.DrawLine(transform.position, destination);
        }
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, meleeAttackRange);
    }
}
