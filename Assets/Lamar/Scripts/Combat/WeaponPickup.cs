using UnityEngine;
using Expelled.Player;

namespace Expelled.Combat
{
    /// <summary>
    /// A weapon lying in the world. Walk into it unarmed to take it, or press E to swap weapons.
    /// Needs a trigger collider on the same object.
    /// </summary>
    public class WeaponPickup : MonoBehaviour
    {
        [SerializeField] WeaponData weapon;
        [Tooltip("Remaining durability. Negative = full durability.")]
        [SerializeField] float durability = -1f;
        [SerializeField] float hoverHeight = 0.15f;
        [SerializeField] float bobHeight = 0.08f;
        [SerializeField] float spinSpeed = 45f;
        [SerializeField] LayerMask groundLayers = 1;

        GameObject _model;
        float _phase;
        EquipmentSystem _playerInRange;

        public WeaponData Weapon => weapon;
        public float Durability => weapon == null ? 0f : (durability < 0f ? weapon.maxDurability : durability);

        void Start()
        {
            // :desc: drop onto the floor below and show the weapon model
            SnapToGround();
            _phase = Random.value * Mathf.PI * 2f;
            RebuildModel();
        }

        void Update()
        {
            if (_model == null) return;
            _phase += Time.deltaTime;
            _model.transform.localPosition = Vector3.up * (hoverHeight + Mathf.Sin(_phase * 2f) * bobHeight);
            _model.transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }

        public void SetContents(WeaponData data, float remainingDurability)
        {
            // :desc: reuse this pickup for a different weapon (used when the player swaps)
            weapon = data;
            durability = remainingDurability;
            RebuildModel();
        }

        public void Consume()
        {
            // :desc: the player took the weapon; remove the pickup
            if (_playerInRange != null) _playerInRange.SetNearbyPickup(this, false);
            _playerInRange = null;
            Destroy(gameObject);
        }

        void RebuildModel()
        {
            if (_model != null) Destroy(_model);
            _model = null;
            if (weapon == null || weapon.modelPrefab == null) return;
            _model = Instantiate(weapon.modelPrefab, transform);
            _model.transform.localPosition = Vector3.up * hoverHeight;
            _model.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            foreach (var col in _model.GetComponentsInChildren<Collider>()) col.enabled = false;
        }

        void SnapToGround()
        {
            if (Physics.Raycast(transform.position + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 8f, groundLayers, QueryTriggerInteraction.Ignore))
                transform.position = hit.point;
        }

        void OnTriggerEnter(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            var eq = other.GetComponent<EquipmentSystem>();
            if (eq == null) return;
            _playerInRange = eq;
            eq.SetNearbyPickup(this, true);
        }

        void OnTriggerExit(Collider other)
        {
            if (!other.CompareTag("Player")) return;
            var eq = other.GetComponent<EquipmentSystem>();
            if (eq == null) return;
            eq.SetNearbyPickup(this, false);
            if (_playerInRange == eq) _playerInRange = null;
        }

        void OnDestroy()
        {
            if (_playerInRange != null) _playerInRange.SetNearbyPickup(this, false);
        }
    }
}
