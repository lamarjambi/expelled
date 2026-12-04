using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using StarterAssets;
using Expelled.Camera;
using Expelled.Player;

namespace Expelled.Combat
{
    /// <summary>
    /// Player melee combat: light combos (Space), heavy attacks (F / left mouse), hit detection,
    /// knockback and durability use. Replaces the old AttackState.
    /// </summary>
    public enum AimMode
    {
        /// <summary>Face where you walk; turn to the cursor when swinging or standing still (Hades-style).</summary>
        FaceMovement,
        /// <summary>Always face the cursor; WASD moves relative to the camera (standard twin-stick).</summary>
        TwinStickCameraMove,
        /// <summary>Always face the cursor; W walks towards it, S away, A/D circle around it.</summary>
        TwinStickFacingMove,
        /// <summary>Always face the cursor; only W moves (towards the cursor), A/S/D are ignored.</summary>
        CursorForwardOnly,
        /// <summary>WASD is relative to the cursor (W = towards it, A/D = circle around it) but the character faces where they walk.</summary>
        FaceMovementCursorRelative,
    }

    public class PlayerCombat : MonoBehaviour
    {
        [SerializeField] int combatLayer = 1;
        [Tooltip("Seconds after a step ends during which a press still continues the combo")]
        [SerializeField] float chainGrace = 0.35f;
        [SerializeField] float crossFadeTime = 0.1f;
        [SerializeField] string enemyLayerName = "Enemy";
        [Tooltip("Turn towards the mouse cursor when an attack starts (isometric ARPG style)")]
        [SerializeField] bool aimAtMouse = true;
        [Tooltip("Holding the attack button keeps chaining the light combo")]
        [SerializeField] bool holdToChain = true;
        [Tooltip("How facing and WASD relate to the mouse cursor")]
        [SerializeField] AimMode aimMode = AimMode.FaceMovementCursorRelative;
        [Tooltip("Keep turning towards the cursor for the whole swing (not just at the start)")]
        [SerializeField] bool trackMouseDuringSwing = true;
        [Tooltip("Face the cursor while standing still, so you can see where the next hit goes")]
        [SerializeField] bool faceMouseWhenIdle = true;
        [Tooltip("Degrees per second the player turns towards the cursor")]
        [SerializeField] float aimTurnSpeed = 1080f;
        [Tooltip("Cursor closer than this (metres) to the player does not change the heading, so walking towards the cursor never jitters")]
        [SerializeField] float cursorDeadZone = 0.9f;
        [Tooltip("Fraction of walk speed kept while a swing plays (0 = rooted in place while swinging)")]
        [SerializeField, Range(0f, 1f)] float attackMoveSpeed = 0f;

        /// <summary>Raised when a swing starts; true = heavy.</summary>
        public event Action<bool> AttackStarted;

        Animator _animator;
        StarterAssetsInputs _input;
        EquipmentSystem _equipment;
        ThirdPersonController _controller;
        CharacterController _characterController;
        AudioSource _audio;

        // combo state
        bool _inAttack;
        bool _isHeavy;
        int _stepIndex = -1;
        ComboStep _step;
        int _stateHash;
        float _stepElapsed;
        float _graceTimer;
        bool _lightBuffered;
        bool _heavyBuffered;
        float _lungeRemaining;
        bool _hitSoundPlayed;
        readonly List<GameObject> _hitThisSwing = new List<GameObject>();

        static readonly int BlendTreeHash = Animator.StringToHash("Combat Layer.Combat Blend Tree");
        static readonly int AttackSpeedParam = Animator.StringToHash("AttackSpeed");
        static readonly int SpeedParam = Animator.StringToHash("Speed");

        public bool IsAttacking => _inAttack;
        public int ComboStepIndex => _stepIndex;

        void Awake()
        {
            // :desc: cache components and create a private audio source for swings and hits
            _animator = GetComponent<Animator>();
            _input = GetComponent<StarterAssetsInputs>();
            _equipment = GetComponent<EquipmentSystem>();
            _controller = GetComponent<ThirdPersonController>();
            _characterController = GetComponent<CharacterController>();
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
        }

        void Update()
        {
            ReadInput();

            // twin-stick facing (falls back to movement facing when there is no mouse, e.g. gamepad)
            bool faceMovement = aimMode == AimMode.FaceMovement || aimMode == AimMode.FaceMovementCursorRelative;
            bool twinStick = !faceMovement && aimAtMouse && Mouse.current != null;
            if (twinStick && aimMode == AimMode.CursorForwardOnly)
            {
                // only W moves: drop sideways and backward input before anything reads it
                _input.move = new Vector2(0f, Mathf.Max(0f, _input.move.y));
            }
            if (_controller != null)
            {
                _controller.FaceCursor = twinStick;
                _controller.MoveRelativeToFacing = aimMode == AimMode.TwinStickFacingMove || aimMode == AimMode.CursorForwardOnly;
                _controller.ForwardOnly = aimMode == AimMode.CursorForwardOnly;
                _controller.MoveYawOverride = (aimMode == AimMode.FaceMovementCursorRelative && aimAtMouse) ? CursorYaw() : (float?)null;
            }
            if (twinStick && !_inAttack && CanStartAttack()) FaceAimPoint(false, aimTurnSpeed);

            if (_inAttack)
            {
                UpdateAttack();
                return;
            }

            if (!twinStick && faceMouseWhenIdle && _input.move == Vector2.zero && CanStartAttack())
                FaceAimPoint(false, aimTurnSpeed * 0.5f);

            if (_graceTimer > 0f)
            {
                // :desc: short window after a step where a press still continues the combo
                _graceTimer -= Time.deltaTime;
                if (_heavyBuffered) { StartHeavy(); return; }
                if (_lightBuffered) { StartStep(_stepIndex + 1); return; }
                if (_graceTimer <= 0f) ResetCombo();
                return;
            }

            if (_heavyBuffered) StartHeavy();
            else if (_lightBuffered) StartStep(0);
        }

        void ReadInput()
        {
            // :desc: turn the raw input flags into buffered presses (one press = one step)
            if (_input.attack)
            {
                _input.attack = false;
                if (CanStartAttack()) _lightBuffered = true;
            }
            if (_input.heavyAttack)
            {
                _input.heavyAttack = false;
                if (CanStartAttack()) _heavyBuffered = true;
            }
        }

        bool CanStartAttack()
        {
            // :desc: only attack once the weapon-draw intro has reached the combat blend tree
            if (_equipment == null || _equipment.CurrentWeapon == null) return false;
            if (_inAttack || _graceTimer > 0f) return true;
            var info = _animator.GetCurrentAnimatorStateInfo(combatLayer);
            return info.fullPathHash == BlendTreeHash || info.IsTag("Attack");
        }

        void StartStep(int index)
        {
            // :desc: begin light combo step `index`; wraps back to the first step after the last one
            var weapon = _equipment.CurrentWeapon;
            if (weapon.lightCombo == null || weapon.lightCombo.Length == 0) { ResetCombo(); return; }
            if (index >= weapon.lightCombo.Length) index = 0;
            _stepIndex = index;
            _isHeavy = false;
            Begin(weapon.lightCombo[index]);
        }

        void StartHeavy()
        {
            // :desc: play the weapon's heavy finisher; the chain ends afterwards
            var weapon = _equipment.CurrentWeapon;
            if (weapon.heavyAttack == null || string.IsNullOrEmpty(weapon.heavyAttack.stateName))
            {
                _heavyBuffered = false;
                StartStep(_stepIndex + 1);
                return;
            }
            _isHeavy = true;
            Begin(weapon.heavyAttack);
        }

        void Begin(ComboStep step)
        {
            var weapon = _equipment.CurrentWeapon;
            _step = step;
            _inAttack = true;
            _graceTimer = 0f;
            _lightBuffered = false;
            _heavyBuffered = false;
            _stepElapsed = 0f;
            _hitSoundPlayed = false;
            _hitThisSwing.Clear();
            _lungeRemaining = Mathf.Max(0f, step.lungeDistance);

            FaceAimPoint(true, aimTurnSpeed);
            _stateHash = Animator.StringToHash("Combat Layer." + step.stateName);
            _animator.SetFloat(AttackSpeedParam, Mathf.Max(0.1f, weapon.attackSpeed * step.speed));
            _animator.SetFloat(SpeedParam, 0f);
            _animator.CrossFadeInFixedTime(_stateHash, crossFadeTime, combatLayer, 0f);

            if (_controller != null)
            {
                _controller.MovementLocked = true;
                _controller.LockedMoveMultiplier = attackMoveSpeed;
            }
            if (weapon.swingClip != null) _audio.PlayOneShot(weapon.swingClip, 0.9f);
            AttackStarted?.Invoke(_isHeavy);
        }

        float? _lastCursorYaw;

        float? CursorYaw()
        {
            // :desc: world yaw (degrees) from the player to the cursor's point on the ground; keeps the last value inside the dead zone
            if (Mouse.current == null) return _lastCursorYaw;
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam == null) return _lastCursorYaw;

            Ray ray = cam.ScreenPointToRay(Mouse.current.position.ReadValue());
            Plane ground = new Plane(Vector3.up, transform.position);
            if (!ground.Raycast(ray, out float enter)) return _lastCursorYaw;

            Vector3 dir = ray.GetPoint(enter) - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < cursorDeadZone * cursorDeadZone) return _lastCursorYaw;
            _lastCursorYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            return _lastCursorYaw;
        }

        void FaceAimPoint(bool instant, float turnSpeed)
        {
            // :desc: turn the player towards the mouse cursor's point on the ground plane
            // :param instant: snap instead of rotating over time
            // :param turnSpeed: degrees per second when not instant
            if (!aimAtMouse || Mouse.current == null) return;
            UnityEngine.Camera cam = UnityEngine.Camera.main;
            if (cam == null) return;

            Vector2 mouse = Mouse.current.position.ReadValue();
            Ray ray = cam.ScreenPointToRay(mouse);
            Plane ground = new Plane(Vector3.up, transform.position);
            if (!ground.Raycast(ray, out float enter)) return;

            Vector3 dir = ray.GetPoint(enter) - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < cursorDeadZone * cursorDeadZone) return; // keep the current heading
            Quaternion target = Quaternion.LookRotation(dir.normalized, Vector3.up);
            transform.rotation = instant ? target : Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
        }

        void UpdateAttack()
        {
            _stepElapsed += Time.deltaTime;

            if (!TryGetAttackState(out var info))
            {
                // the crossfade may not have registered yet on the first frame; give up after a short wait
                if (_stepElapsed > 0.3f) EndStep();
                return;
            }

            float t = info.normalizedTime;

            // keep the swing pointed at the cursor
            if (trackMouseDuringSwing) FaceAimPoint(false, aimTurnSpeed);

            // lunge forward at the start of the swing
            if (_lungeRemaining > 0f && _characterController != null && _step.lungeDuration > 0f)
            {
                float d = Mathf.Min(_lungeRemaining, _step.lungeDistance * (Time.deltaTime / _step.lungeDuration));
                _characterController.Move(transform.forward * d);
                _lungeRemaining -= d;
            }

            if (t >= _step.hitStart && t <= _step.hitEnd) HitTest();

            if (t >= _step.chainStart && !_isHeavy)
            {
                if (_heavyBuffered) { StartHeavy(); return; }
                bool wantsLight = _lightBuffered || (holdToChain && _input.attackHeld);
                if (wantsLight && HasNextStep) { StartStep(_stepIndex + 1); return; }
            }

            if (t >= _step.exitTime) EndStep();
        }

        bool HasNextStep =>
            _equipment.CurrentWeapon != null &&
            _equipment.CurrentWeapon.lightCombo != null &&
            _stepIndex + 1 < _equipment.CurrentWeapon.lightCombo.Length;

        bool TryGetAttackState(out AnimatorStateInfo info)
        {
            // :desc: find our attack state, preferring the incoming state during a crossfade
            if (_animator.IsInTransition(combatLayer))
            {
                info = _animator.GetNextAnimatorStateInfo(combatLayer);
                if (info.fullPathHash == _stateHash) return true;
            }
            info = _animator.GetCurrentAnimatorStateInfo(combatLayer);
            return info.fullPathHash == _stateHash;
        }

        void EndStep()
        {
            _inAttack = false;
            if (_controller != null) _controller.MovementLocked = false;

            if (_isHeavy || !HasNextStep) ResetCombo();
            else _graceTimer = chainGrace;
        }

        void ResetCombo()
        {
            _stepIndex = -1;
            _isHeavy = false;
            _graceTimer = 0f;
            _lightBuffered = false;
            _heavyBuffered = false;
        }

        void HitTest()
        {
            // :desc: box in front of the player; each enemy is hit once per swing
            var weapon = _equipment.CurrentWeapon;
            if (weapon == null) return;
            float reach = Mathf.Max(0.5f, weapon.reach);
            Vector3 center = transform.position + transform.forward * (reach * 0.5f) + Vector3.up * 1f;
            Vector3 halfExtents = new Vector3(Mathf.Max(0.6f, reach * 0.6f), 1f, reach * 0.6f);
            int mask = LayerMask.GetMask(enemyLayerName);

            Collider[] hits = Physics.OverlapBox(center, halfExtents, transform.rotation, mask);
            foreach (Collider col in hits)
            {
                GameObject root = col.transform.root.gameObject;
                if (_hitThisSwing.Contains(root)) continue;
                _hitThisSwing.Add(root);

                if (!root.TryGetComponent(out Enemy enemy)) continue;

                Vector3 dir = root.transform.position - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude < 0.001f) dir = transform.forward;

                enemy.ApplyKnockback(dir.normalized, weapon.knockback * _step.knockbackMultiplier, _step.stunDuration);
                enemy.HitVFX(col.ClosestPoint(center));
                enemy.TakeDamage(weapon.damage * _step.damageMultiplier);

                if (!_hitSoundPlayed && weapon.hitClip != null)
                {
                    _audio.PlayOneShot(weapon.hitClip);
                    _hitSoundPlayed = true;
                }
                if (CameraShake.Instance != null) CameraShake.Instance.ShakeCamera(_step.cameraShake, 0.25f);

                _equipment.ConsumeDurability(weapon.durabilityPerHit);
                if (_equipment.CurrentWeapon != weapon) break; // weapon broke mid-swing
            }
        }

        void OnDrawGizmosSelected()
        {
            if (_equipment == null || _equipment.CurrentWeapon == null) return;
            float reach = Mathf.Max(0.5f, _equipment.CurrentWeapon.reach);
            Vector3 center = transform.position + transform.forward * (reach * 0.5f) + Vector3.up * 1f;
            Vector3 size = new Vector3(Mathf.Max(0.6f, reach * 0.6f), 1f, reach * 0.6f) * 2f;
            Matrix4x4 old = Gizmos.matrix;
            Gizmos.color = _inAttack ? Color.red : Color.yellow;
            Gizmos.matrix = Matrix4x4.TRS(center, transform.rotation, size);
            Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
            Gizmos.matrix = old;
        }
    }
}
