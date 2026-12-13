using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Unity.VisualScripting;

[RequireComponent(typeof(EnemyBrain))]
[RequireComponent(typeof(HitEffect))]
public class Health : MonoBehaviour, IDamageable
{
    public float maxHealth = 100f;
    public float currentHealth;

    // اگر این تیک خورده باشد، یعنی این آبجکت دشمن است و باید یاد بگیرد
    public bool isAI = false;



    private EnemyBrain brain; // برای یادگیری (اگر دشمن بود)
    private HitEffect _hitEffect;

    void Start()
    {
        currentHealth = maxHealth;
        _hitEffect = GetComponent<HitEffect>();
        if (isAI)
        {
            brain = GetComponent<EnemyBrain>();
        }
    }



    public void TakeDamage(float amount)
    {
        currentHealth -= amount;

        // اگر دشمن ضربه خورد، کمی تنبیه شود (پاداش منفی کوچک)
        // تا یاد بگیرد از ضربه خوردن اجتناب کند (در آینده)
        if (isAI && brain != null)
        {
            // فعلا فقط لاگ می‌گیریم، بعدا در سیستم Flee استفاده می‌شود
            // brain.Learn(..., -1f); 
        }

        if (currentHealth <= 0)
        {
            Die();
        }
    }
    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, bool isCritical)
    {
        if (amount > 0f && currentHealth > 0f)
        {
            ArenaSound.Play(ArenaCue.Flesh, hitPoint, .36f);
            if (isCritical) ArenaSound.Signal(ArenaCue.Crit, .23f);
            if (amount < currentHealth && TryGetComponent(out EnemyController wounded))
                ArenaSound.Vocal(wounded, ArenaCue.Flinch, .52f, .18f, 2);
        }
        TakeDamage(amount);
        if (amount > 0f && currentHealth > 0f)
        {
            if (TryGetComponent(out MireWardenVisual zombie))
                zombie.ReactToShot(hitPoint, hitNormal, isCritical);
            else if (TryGetComponent(out EnemyController enemy))
                enemy.PlayHitAnimation();
        }
        _hitEffect.PlayHitEffect(amount, isCritical);
    }

    void Die()
    {
        if (isAI && brain != null)
        {
            // مرگ = تنبیه بزرگ!
            // این باعث می‌شود دشمن بفهمد کاری که منجر به مرگش شد اشتباه بوده
            // اما چون الان مرده و آبجکتش حذف می‌شود، این یادگیری باید در متغیرهای استاتیک brain ذخیره شود
            Debug.Log(gameObject.name + " Died and learned a hard lesson!");
        }

        ExperienceManager.Instance.AddExperience(10);

        // اگر پلیر یا یار مرد هم لاگ بده
        Debug.Log(gameObject.name + " was destroyed.");

        if (TryGetComponent(out EnemyController fallen))
            ArenaSound.Vocal(fallen, ArenaCue.Death, .48f, .22f, 2);
        if (TryGetComponent(out MireWardenVisual visual))
            visual.BeginDeath();
        if (TryGetComponent(out EnemyController mirecap) && mirecap.voiceKind == EnemyController.VoiceKind.Mirecap)
        {
            var presentation = GetComponentInChildren<MirecapPresentation>();
            if (presentation) presentation.PlayDeath();
        }
        Destroy(gameObject);
    }

}
