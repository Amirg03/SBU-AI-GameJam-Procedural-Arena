using UnityEngine;

[RequireComponent(typeof(InputHandler))]
[RequireComponent(typeof(PlayerMovement))]
[RequireComponent(typeof(StatsComponent))]
public class PlayerShooting : MonoBehaviour
{
    private InputHandler _inputHandler;
    private PlayerMovement _playerMovement;
    [SerializeField] private StatsComponent _statsComponent;
    [SerializeField] private Weapon _weapon;

    private void Start()
    {
        _inputHandler = GetComponent<InputHandler>();
        _playerMovement = GetComponent<PlayerMovement>();
        _statsComponent = GetComponent<StatsComponent>();

        if (_weapon != null && _statsComponent != null)
            _weapon.SetOwnerStats(_statsComponent.Stats);
    }

    private void LateUpdate()
    {
        HandleShooting();
    }

    public bool CollectEmberProjector(EmberProjector reward)
    {
        if (_weapon == null || reward == null) return false;
        _weapon.EquipEmberProjector(reward);
        return true;
    }

    private void HandleShooting()
    {
        if (_weapon == null) return;
        if (_inputHandler.shoot && !_playerMovement.IsRolling && Time.deltaTime > 0f)
            _weapon.Shoot();
        else
            _weapon.ReleaseTrigger();
    }

    private void OnDisable()
    {
        if (_weapon != null) _weapon.ReleaseTrigger();
    }
}
