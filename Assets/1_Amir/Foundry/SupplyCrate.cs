using System.Collections;
using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class SupplyCrate : MonoBehaviour, IDamageable
{
    [SerializeField, Min(1f)] private float hitPoints = 25f;
    [SerializeField] private Transform casework;
    [SerializeField] private EmberProjector reward;
    private bool broken;
    private Coroutine recoil;
    private bool pooled;
    private float remainingHealth;
    private Pose[] restPose;

    public bool IsBreaking => broken;

    private void Awake()
    {
        remainingHealth = hitPoints;
        restPose = new Pose[casework.childCount];
        for (int i = 0; i < restPose.Length; i++)
        {
            var panel = casework.GetChild(i);
            restPose[i] = new Pose(panel.localPosition, panel.localRotation);
        }
    }

    public void OnPoolPlacement()
    {
        pooled = true;
        StopAllCoroutines();
        recoil = null;
        remainingHealth = hitPoints;
        casework.localRotation = Quaternion.identity;
        for (int i = 0; i < restPose.Length; i++)
        {
            var panel = casework.GetChild(i);
            panel.SetLocalPositionAndRotation(restPose[i].position, restPose[i].rotation);
            panel.localScale = Vector3.one;
        }
        GetComponent<BoxCollider>().enabled = true;
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, bool isCritical)
    {
        if (broken || amount <= 0f) return;
        if (recoil != null) StopCoroutine(recoil);
        casework.localRotation = Quaternion.identity;
        Vector3 inward = Vector3.ProjectOnPlane(transform.InverseTransformDirection(-hitNormal), Vector3.up);
        if (inward.sqrMagnitude < 0.001f)
            inward = Vector3.forward;
        inward.Normalize();
        remainingHealth -= amount;
        if (remainingHealth > 0f)
        {
            ArenaSound.Play(ArenaCue.Crate,hitPoint,.4f);
            recoil = StartCoroutine(Rock(inward));
            return;
        }

        broken = true;
        ArenaSound.Play(ArenaCue.Break,transform.position,.52f,.16f,2);
        GetComponent<BoxCollider>().enabled = false;
        EmberPickup.Drop(reward, transform.position, transform.rotation);
        StartCoroutine(BreakApart(inward));
    }

    private IEnumerator Rock(Vector3 inward)
    {
        Vector3 axis = Vector3.Cross(Vector3.up, inward);
        for (float t = 0f; t < 1f; t += Time.deltaTime / 0.19f)
        {
            casework.localRotation = Quaternion.AngleAxis(5f * Mathf.Sin(t * 7f) * (1f - t), axis);
            yield return null;
        }
        casework.localRotation = Quaternion.identity;
        recoil = null;
    }

    private IEnumerator BreakApart(Vector3 inward)
    {
        // Pivots sit at the center of each wooden panel. The paired lids fly
        // higher than the four walls, which tip outward and land on their faces.
        for (int i = 0; i < casework.childCount; i++)
            StartCoroutine(ScatterPanel(casework.GetChild(i), inward, i));
        yield return new WaitForSeconds(1.35f);
        if (pooled)
        {
            broken = false;
            gameObject.SetActive(false);
        }
        else Destroy(gameObject);
    }

    private static IEnumerator ScatterPanel(Transform part, Vector3 inward, int index)
    {
        Vector3 start = part.localPosition;
        Vector3 lateral = new Vector3(start.x, 0f, start.z);
        Vector3 direction = (lateral.normalized + inward * 0.22f).normalized;
        bool lid = start.y > 1.3f;
        bool basePanel = lateral.sqrMagnitude < 0.01f;
        float distance = basePanel ? 0.10f : lid ? 1.65f : 0.90f;
        Vector3 end = start + direction * distance;
        end.y = basePanel ? start.y : lid ? 0.12f : 0.14f;
        float flight = lid ? 0.64f : 0.46f + index * 0.012f;
        float rise = basePanel ? 0.12f : lid ? 1.05f : 0.43f;
        Vector3 axis = Vector3.Cross(Vector3.up, direction);
        float spin = basePanel ? 0f : lid ? 178f : 87f;
        Quaternion rest = part.localRotation;
        float age = 0f;
        while (age < 1.30f)
        {
            float t = Mathf.Clamp01(age / flight);
            float ease = 1f - (1f - t) * (1f - t);
            Vector3 position = Vector3.Lerp(start, end, ease);
            position.y = Mathf.Lerp(start.y, end.y, t) + 4f * rise * t * (1f - t);
            float bounce = Mathf.Clamp01((age - flight) / 0.19f);
            position.y += Mathf.Sin(bounce * Mathf.PI) * rise * 0.12f;
            part.localPosition = position;
            part.localRotation = Quaternion.AngleAxis(spin * ease, axis) * rest;
            float fade = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.94f, 1.28f, age));
            part.localScale = Vector3.one * fade;
            age += Time.deltaTime;
            yield return null;
        }
    }
}
