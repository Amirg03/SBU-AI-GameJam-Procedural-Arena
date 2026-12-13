using UnityEngine;
using BigRookGames.Weapons;

[RequireComponent(typeof(GunfireController))]
[RequireComponent(typeof(StatsComponent))]
public class Weapon : MonoBehaviour
{
    private GunfireController _gunfireController;

    [SerializeField] private Animator _animator;
    [SerializeField] private AnimationClip _attackAnimationClip;
    [Header("Stats (Weapon)")]
    [SerializeField] private StatsComponent _statsComponent;
    [SerializeField] private StatDefinition _damageStat;
    [SerializeField] private StatDefinition _critChanceStat;
    [SerializeField] private StatDefinition _critMultiplierStat;
    [Tooltip("Interpretation: attacks per second. Cooldown = 1 / APS.")]
    [SerializeField] private StatDefinition _attacksPerSecondStat;
    [SerializeField] private StatDefinition _rangeStat;
    [SerializeField] private StatDefinition _bulletSpeedStat;
    [SerializeField] private StatDefinition _bulletLifeTimeStat;

    [Header("Optional Stats (Owner)")]
    [Tooltip("If assigned and an owner StatsContainer is set, final damage is multiplied by this value (base should usually be 1).")]
    [SerializeField] private StatDefinition _ownerDamageMultiplierStat;

    [Header("Hitscan")]
    [Tooltip("If set, raycast will start from here. Otherwise Camera.main is used (fallback: muzzlePosition if available).")]
    [SerializeField] private Transform _frontGun;
    [SerializeField] private bool _useBulletPrefab = false;
    [SerializeField] private GameObject _bulletPrefab;

    [Tooltip("Raycast direction comes from Camera.main forward by default; disable to use origin forward.")]
    [SerializeField] private LayerMask _hitMask = ~0;

    [Header("Debug")]
    [SerializeField] private bool _drawRayGizmos = true;
    [SerializeField] private Color _weaponForwardColor = Color.green;
    [SerializeField] private float _gizmoRayLength = 25f;

    [Header("Fire weapon pickup")]
    [SerializeField] private TMPro.TMP_Text _emberReadout;
    private float _nextTimeCanShoot;
    private Camera _mainCamera;
    private StatsContainer _ownerStats;
    private EmberProjector _ember;
    private Renderer[] _rifleRenderers;
    private float _emberFuel;
    private int _shownFuelTenths = -1;

    private void Start()
    {
        _gunfireController = GetComponent<GunfireController>();
        _statsComponent = GetComponent<StatsComponent>();
        _mainCamera = Camera.main;
    }

    public void SetOwnerStats(StatsContainer ownerStats)
    {
        _ownerStats = ownerStats;
    }

    public void EquipEmberProjector(EmberProjector prefab)
    {
        if (_ember == null)
        {
            _rifleRenderers = System.Array.FindAll(GetComponentsInChildren<MeshRenderer>(true), r => !r.forceRenderingOff);
            _ember = Instantiate(prefab, transform);
            Vector3 muzzle = _frontGun != null ? transform.InverseTransformPoint(_frontGun.position) : Vector3.forward;
            Vector3 barrel = Vector3.ProjectOnPlane(muzzle, Vector3.up);
            _ember.transform.localPosition = muzzle;
            _ember.transform.localRotation = barrel.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(barrel, Vector3.up) : Quaternion.identity;
            // Model origin = muzzle, grip center = 0.9 units behind it.
            _ember.transform.localScale = Vector3.one * Mathf.Max(0.1f, barrel.magnitude / 0.9f);
        }
        _emberFuel += prefab.FuelSecondsPerCrate;
        foreach (var renderer in _rifleRenderers) renderer.forceRenderingOff = true;
        _ember.ShowModel(true);
        RefreshEmberReadout();
    }

    private void RefreshEmberReadout()
    {
        if (_emberReadout == null) return;
        int tenths = Mathf.CeilToInt(_emberFuel * 10f);
        if (tenths == _shownFuelTenths) return;
        _shownFuelTenths = tenths;
        _emberReadout.gameObject.SetActive(tenths > 0);
        if (tenths > 0) _emberReadout.SetText("FUEL   {0:0.0} s", tenths * 0.1f);
    }

    internal void ReleaseTrigger()
    {
        if (_ember != null) _ember.StopFlow();
    }

    private void OnDisable() => ReleaseTrigger();

    internal void Shoot()
    {
        if (_emberFuel > 0f)
        {
            float used = Mathf.Min(Time.deltaTime, _emberFuel);
            _ember.Flow(GetAimRay(), _hitMask, OwnerDamageMultiplier(), used);
            _emberFuel -= used;
            if (_emberFuel <= 0f)
            {
                _ember.ShowModel(false);
                foreach (var renderer in _rifleRenderers) renderer.forceRenderingOff = false;
                _nextTimeCanShoot = Time.time + 1f / Mathf.Max(0.1f, GetWeaponStat(_attacksPerSecondStat, 2f));
            }
            RefreshEmberReadout();
            return;
        }
        if (!CanShootNow())
            return;

        // Update animation speed to match cooldown
        float attacksPerSecond = GetWeaponStat(_attacksPerSecondStat, fallback: 2f);
        if (attacksPerSecond > 0f && _attackAnimationClip != null && _animator != null)
        {
            float cooldown = 1f / attacksPerSecond;
            float animationSpeedMultiplier = _attackAnimationClip.length / cooldown;
            _animator.SetFloat("AttackSpeed", animationSpeedMultiplier);
        }

        _gunfireController.FireWeapon(!ArenaSound.Current);
        ArenaSound.Play(ArenaCue.Shot, transform.position, .50f, .045f, 2, false);

        if (_useBulletPrefab)
        {
            FireBulletPrefab();
            return;
        }

        TryApplyHitscanDamage();
    }

    /// <summary>
    /// Returns the current aim ray used by this weapon (same as the debug gizmo ray).
    /// Useful for rotating the player/character so their forward matches the weapon aim direction.
    /// </summary>
    public Ray GetAimRay()
    {
        GetRay(out var ray);
        return ray;
    }

    private void FireBulletPrefab()
    {
        if (_bulletPrefab == null)
            return;

        GetRay(out var ray);
        float finalDamage = ComputeDamage(out bool isCritical);

        Quaternion rot = ray.direction.sqrMagnitude > 0.0001f
            ? Quaternion.LookRotation(ray.direction, Vector3.up)
            : (_frontGun != null ? _frontGun.rotation : transform.rotation);

        GameObject bullet = Instantiate(_bulletPrefab, ray.origin, rot);

        var bulletComponent = bullet.GetComponent<Bullet>();
        if (bulletComponent == null)
            bulletComponent = bullet.AddComponent<Bullet>();

        bulletComponent.Initialize(finalDamage, isCritical, ownerRoot: transform.root, hitMask: _hitMask);

        // If the prefab has no Rigidbody, add one so it can move forward.
        Rigidbody rb = bullet.GetComponent<Rigidbody>();
        if (rb == null)
        {
            rb = bullet.AddComponent<Rigidbody>();
            rb.useGravity = false;
        }

        rb.linearVelocity = ray.direction.normalized * Mathf.Max(0f, GetWeaponStat(_bulletSpeedStat, fallback: 100f));

        float life = Mathf.Max(0.01f, GetWeaponStat(_bulletLifeTimeStat, fallback: 1f));
        Destroy(bullet, life);
    }

    private bool CanShootNow()
    {
        float attacksPerSecond = GetWeaponStat(_attacksPerSecondStat, fallback: 2f);
        if (attacksPerSecond <= 0f)
            return true;

        float cooldown = 1f / attacksPerSecond;

        if (Time.time < _nextTimeCanShoot)
            return false;

        _nextTimeCanShoot = Time.time + cooldown;
        return true;
    }

    private void TryApplyHitscanDamage()
    {
        GetRay(out var ray);
        float range = Mathf.Max(0.01f, GetWeaponStat(_rangeStat, fallback: 50f));

        if (!Physics.Raycast(ray, out var hit, range, _hitMask))
            return;

        float finalDamage = ComputeDamage(out bool isCritical);

        if (hit.collider.TryGetComponent<IDamageable>(out var damageable))
        {
            damageable.TakeDamage(finalDamage, hit.point, hit.normal, isCritical);
            return;
        }
        ArenaSound.Impact(hit.collider, hit.point);
    }

    private float ComputeDamage(out bool isCritical)
    {
        isCritical = false;
        float dmg = Mathf.Max(0f, GetWeaponStat(_damageStat, fallback: 10f));

        dmg *= OwnerDamageMultiplier();

        float critChance = Mathf.Clamp01(GetWeaponStat(_critChanceStat, fallback: 0.1f));
        float critMultiplier = Mathf.Max(1f, GetWeaponStat(_critMultiplierStat, fallback: 2f));

        if (critChance <= 0f)
            return dmg;

        isCritical = UnityEngine.Random.Range(0, 100f) < critChance;

        return isCritical ? dmg * critMultiplier : dmg;
    }

    private float GetWeaponStat(StatDefinition def, float fallback)
    {
        if (_statsComponent == null)
            return fallback;

        return _statsComponent.Stats.GetValue(def, fallback);
    }

    private float OwnerDamageMultiplier()
    {
        return _ownerStats != null && _ownerDamageMultiplierStat != null
            ? Mathf.Max(0f, _ownerStats.GetValue(_ownerDamageMultiplierStat, 1f)) : 1f;
    }

    private void GetRay(out Ray ray)
    {
        // Choose ray origin (gun height reference)
        Vector3 origin;
        if (_frontGun != null)
        {
            origin = _frontGun.position;
        }
        else if (_gunfireController != null && _gunfireController.muzzlePosition != null)
        {
            origin = _gunfireController.muzzlePosition.transform.position;
        }
        else
        {
            origin = transform.position;
        }

        if (_mainCamera == null)
            _mainCamera = Camera.main;

        // If we have a camera, aim toward mouse world position (but keep gun height).
        if (_mainCamera != null)
        {
            Ray mouseRay = _mainCamera.ScreenPointToRay(Input.mousePosition);

            Vector3 aimPoint;
            float aimHeight = origin.y;
            if (Physics.Raycast(mouseRay, out var aimHit, 5000f, _hitMask))
            {
                aimPoint = aimHit.point;
                if (aimHit.collider.TryGetComponent<SupplyCrate>(out _))
                {
                    var bounds = aimHit.collider.bounds;
                    aimHeight = Mathf.Clamp(origin.y, bounds.min.y + 0.05f, bounds.max.y - 0.05f);
                }
            }
            else
            {
                // Fallback: intersect with a horizontal plane at gun height.
                var plane = new Plane(Vector3.up, new Vector3(0f, origin.y, 0f));
                if (plane.Raycast(mouseRay, out float enter))
                    aimPoint = mouseRay.GetPoint(enter);
                else
                    aimPoint = origin + transform.forward;
            }

            aimPoint.y = aimHeight;
            Vector3 dir = aimPoint - origin;
            if (dir.sqrMagnitude < 0.0001f)
                dir = transform.forward;

            ray = new Ray(origin, dir.normalized);
            return;
        }

        // No camera available: fallback to gun/weapon forward.
        Vector3 forward = _frontGun != null ? _frontGun.forward : transform.forward;
        ray = new Ray(origin, forward);
    }

    private void OnDrawGizmos()
    {
        if (!_drawRayGizmos)
            return;

        float length = Mathf.Max(0.01f, _gizmoRayLength);
        GetRay(out var ray);

        // Always show weapon forward (what the weapon uses for hitscan).
        Gizmos.color = _weaponForwardColor;
        Gizmos.DrawRay(ray.origin, ray.direction * length);
    }
}

