using UnityEngine;

public sealed class EmberPickup : MonoBehaviour
{
    private EmberProjector reward;
    private Transform pivot;
    private float age;
    private bool collected;

    public static void Drop(EmberProjector prefab, Vector3 ground, Quaternion rotation)
    {
        var item = new GameObject("Cinderwake pickup");
        item.layer = LayerMask.NameToLayer("Ignore Raycast");
        item.transform.SetPositionAndRotation(ground, rotation);
        var pickup = item.AddComponent<EmberPickup>();
        pickup.reward = prefab;
        ArenaSound.Play(ArenaCue.Drop,ground,.3f,.15f,2);
        pickup.pivot = new GameObject("Hover").transform;
        pickup.pivot.SetParent(item.transform, false);
        pickup.pivot.localPosition = Vector3.up * 1.15f;
        var model = Instantiate(prefab, pickup.pivot);
        // The modeled origin is the muzzle. Center its silhouette over the drop.
        model.transform.localPosition = Vector3.forward * 0.72f;
        var trigger = item.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.center = Vector3.up * 0.65f;
        trigger.radius = 1.3f;
        var body = item.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
    }

    private void Update()
    {
        age += Time.deltaTime;
        float t = Mathf.Clamp01(age / 0.6f);
        float height = Mathf.Lerp(1.15f, 0.85f, t) + 2.8f * t * (1f - t);
        height += 0.10f * Mathf.Sin(Mathf.Max(0f, age - 0.6f) * 2.7f);
        pivot.localPosition = Vector3.up * height;
        pivot.localRotation = Quaternion.Euler(0f, 28f + age * 47f, 10f);
    }

    private void OnTriggerStay(Collider other)
    {
        if (collected || age < 0.35f) return;
        var player = other.GetComponentInParent<PlayerShooting>();
        if (player == null || !player.CollectEmberProjector(reward)) return;
        collected = true;
        ArenaSound.Signal(ArenaCue.Collect,.35f);
        Destroy(gameObject);
    }
}
