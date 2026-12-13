using UnityEngine;

public sealed class ArenaFootsteps : MonoBehaviour
{
    Vector3 previous;
    float travelled, nextGroan, nextStep;
    PlayerMovement player;
    EnemyController enemy;
    ArenaCue step;
    System.Random random;

    void Awake()
    {
        player = GetComponent<PlayerMovement>();
        enemy = GetComponent<EnemyController>();
        step = name.Contains("Runner") ? ArenaCue.Runner : name.Contains("Brute") ? ArenaCue.Brute : ArenaCue.MireStep;
        random = new System.Random(GetHashCode());
        nextGroan = Time.time + 1.5f + (float)random.NextDouble()*4f;
        previous = transform.position;
    }

    void LateUpdate()
    {
        var audio = ArenaSound.Current;
        Vector3 delta = transform.position-previous;
        previous = transform.position;
        if (!audio || !audio.NearPlayer(previous)) return;
        if (!player) audio.HearEnemy(previous);
        if (!player && Time.time >= nextGroan)
        {
            ArenaSound.Vocal(enemy, ArenaCue.Groan, .45f, 1.4f, 1);
            nextGroan = Time.time + 6f + (float)random.NextDouble()*7f;
        }
        delta.y = 0;
        float distance = delta.magnitude;
        if (distance > 4f || (player && player.IsRolling)) { travelled = 0; return; }
        travelled += distance;
        float stride = player ? 1.28f : step == ArenaCue.Brute ? 1.3f : .91f;
        if (distance < .001f || travelled < stride || Time.time < nextStep) return;
        travelled = 0;
        nextStep = Time.time + (player ? .25f : step == ArenaCue.Runner ? .23f : .33f);
        ArenaSound.Play(player ? audio.Surface : step, previous,player ? .27f : .32f,player ? .12f : .16f,1,!player);
    }
}
