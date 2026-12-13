using UnityEngine;

public sealed class ArenaMireDeath : MonoBehaviour
{
    private ArenaMireMotion motion;
    private float elapsed;
    private float duration;

    internal void Initialize(ArenaMireMotion playback, float clipLength)
    {
        motion = playback;
        duration = clipLength;
        motion.SampleDeath(0f);
    }

    private void LateUpdate()
    {
        elapsed += Time.deltaTime;
        motion.SampleDeath(elapsed);
        if (elapsed >= duration) Destroy(gameObject);
    }

    private void OnDestroy() => motion?.Dispose();
}
