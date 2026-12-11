using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class AmirEnemyController : MonoBehaviour
{
    [Header("Spawn Points (12)")]
    [SerializeField] private Transform[] spawnPoints; // drag your 12 points here

    [Header("Enemy Prefab")]
    [SerializeField] private GameObject enemyPrefab;

    [SerializeField] private GameObject heavyPrefab;
    [SerializeField] private GameObject runnerPrefab;
    [SerializeField] private GameObject openingEnemy;
    [SerializeField] private ArenaGroundscape groundscape;

    [Header("Waves")]
    [Tooltip("Enemies per wave. Example: 2,4,5,6. If empty, uses auto growth.")]
    [SerializeField] private int[] enemiesPerWave = new int[] { 2, 3, 4, 5 };

    [Tooltip("If enemiesPerWave is empty or wave index exceeds it, use auto growth.")]
    [SerializeField] private int startingEnemies = 2;
    [SerializeField] private int enemiesIncreasePerWave = 1;
    [Min(1), SerializeField] private int maxWaveSize = 16;

    [Header("Timing")]
    [SerializeField] private float timeBetweenWaves = 2f;

    private readonly List<GameObject> aliveEnemies = new List<GameObject>();
    private int currentWaveIndex = 0;
    private bool spawningWave = false;

    private void Start()
    {
        SpawnWave(currentWaveIndex);
    }

    private void Update()
    {
        // Clean up destroyed enemies (destroyed objects become "null" in Unity)
        for (int i = aliveEnemies.Count - 1; i >= 0; i--)
        {
            if (aliveEnemies[i] == null)
                aliveEnemies.RemoveAt(i);
        }

        // If wave finished, spawn next wave
        if (!spawningWave && aliveEnemies.Count == 0)
        {
            spawningWave = true;
            StartCoroutine(SpawnNextWaveAfterDelay());
        }
    }

    private IEnumerator SpawnNextWaveAfterDelay()
    {
        yield return new WaitForSeconds(timeBetweenWaves);

        currentWaveIndex++;
        SpawnWave(currentWaveIndex);

        spawningWave = false;
    }

    private void SpawnWave(int waveIndex)
    {
        if (enemyPrefab == null)
        {
            Debug.LogError("[EnemyController] Enemy prefab is not assigned.");
            return;
        }

        if (spawnPoints == null || spawnPoints.Length == 0)
        {
            Debug.LogError("[EnemyController] No spawn points assigned.");
            return;
        }

        int count = GetEnemyCountForWave(waveIndex);

        int firstSlot = 0;
        if (waveIndex == 0 && openingEnemy != null && openingEnemy.activeInHierarchy && count > 0)
        {
            if (groundscape) openingEnemy.transform.position = groundscape.DrySpawnPosition(openingEnemy.transform.position, 1f);
            aliveEnemies.Add(openingEnemy);
            firstSlot = 1;
        }

        int heavyRemaining = heavyPrefab ? HeavyCount(waveIndex, count) : 0;
        int runnerRemaining = runnerPrefab && waveIndex >= 1
            ? Mathf.Clamp(1 + waveIndex / 4, 0, count - firstSlot - heavyRemaining)
            : 0;
        for (int i = firstSlot; i < count; i++)
        {
            Pose spawn = PickSpawnPose();

            // Draw without replacement so the mix is stable but the slots vary.
            int draw = Random.Range(0, count - i);
            GameObject prefab = enemyPrefab;
            if (draw < heavyRemaining)
            {
                prefab = heavyPrefab;
                heavyRemaining--;
            }
            else if (draw < heavyRemaining + runnerRemaining)
            {
                prefab = runnerPrefab;
                runnerRemaining--;
            }
            GameObject enemy = Instantiate(prefab, spawn.position, spawn.rotation);
            aliveEnemies.Add(enemy);
        }

        Debug.Log($"[EnemyController] Spawned wave {waveIndex + 1} with {count} enemies.");
    }

    private Pose PickSpawnPose()
    {
        int first = Random.Range(0, spawnPoints.Length);
        Transform original = spawnPoints[first];
        if (!groundscape) return new Pose(original.position, original.rotation);

        for (int i = 0; i < spawnPoints.Length; i++)
        {
            Transform point = spawnPoints[(first + i) % spawnPoints.Length];
            if (!groundscape.OverlapsLake(new Bounds(point.position, new Vector3(2f, 0f, 2f))))
                return new Pose(point.position, point.rotation);
        }
        return new Pose(groundscape.DrySpawnPosition(original.position, 1f), original.rotation);
    }

    private static int HeavyCount(int waveIndex, int total)
    {
        if (total < 2) return 0;
        // Introduce one brute immediately, then keep regular zombies in the majority.
        return Mathf.Min(Mathf.Max(1, total / 3), 1 + waveIndex / 3);
    }

    private int GetEnemyCountForWave(int waveIndex)
    {
        int configured = enemiesPerWave?.Length ?? 0;
        if (waveIndex < configured)
            return Mathf.Max(0, enemiesPerWave[waveIndex]);

        int baseline = configured > 0 ? enemiesPerWave[configured - 1] : startingEnemies;
        int increments = configured > 0 ? waveIndex - configured + 1 : waveIndex;
        return Mathf.Clamp(baseline + increments * enemiesIncreasePerWave, 1, Mathf.Max(1, maxWaveSize));
    }
}
