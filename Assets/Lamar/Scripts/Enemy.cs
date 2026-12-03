using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Expelled.Player;

namespace Expelled.Combat
{
    public class Enemy : MonoBehaviour
    {
        [SerializeField] float health = 3;
        [SerializeField] GameObject hitVFX;
        [SerializeField] GameObject ragdoll;

        [Header("Combat")]
        [SerializeField] float attackCD = 0.5f; // cooldown 0.5s between attacks
        [SerializeField] float attackRange = 1f;
        [SerializeField] float aggroRange = 4f;

        GameObject player;
        NavMeshAgent agent;
        Animator animator;
        AudioSource hitSound;
        float timePassed;
        float newDestinationCD = 0.5f;
        bool stunned;
        Coroutine knockbackRoutine;

        public bool IsStunned => stunned;

        void Start()
        {
            agent = GetComponent<NavMeshAgent>();
            animator = GetComponent<Animator>();
            hitSound = GetComponent<AudioSource>();
            player = GameObject.FindGameObjectWithTag("Player");
            CharacterFX.Ensure(gameObject);
        }

        void Update()
        {
            animator.SetFloat("Speed", agent.velocity.magnitude / agent.speed);

		    if (player == null)
		    {
                return;
		    }

            // :desc: while knocked back or stunned the enemy neither chases nor attacks
            if (stunned)
            {
                timePassed += Time.deltaTime;
                return;
            }

            if (timePassed >= attackCD)
            {
                if (Vector3.Distance(player.transform.position, transform.position) <= attackRange)
                {
                    animator.SetTrigger("Attack");
                    timePassed = 0;
                    StartCoroutine(DamageWindow(0.2f, 0.8f));
                }
            }
            timePassed += Time.deltaTime;

            if (newDestinationCD <= 0 && Vector3.Distance(player.transform.position, transform.position) <= aggroRange)
            {
                newDestinationCD = 0.5f;
                if (agent.isOnNavMesh)
                    agent.SetDestination(player.transform.position);
            }
            newDestinationCD -= Time.deltaTime;
            transform.LookAt(player.transform);
        }

	    private void OnCollisionEnter(Collision collision)
	    {
            if (collision.gameObject.CompareTag("Player"))
            {
                print(true);
                player = collision.gameObject;
            }
        }

	    void Die()
        {
            GameObject r = Instantiate(ragdoll, transform.position, transform.rotation);
            DontDestroyOnLoad(r);
            PlayerState.PersistentRagdolls.Add(r);
            
            string scene = SceneManager.GetActiveScene().name;
            if (scene == "GameScene" || scene == "GameScene2")
            {
                EnemyManager.Instance.OnEnemyDied();
            }
            Destroy(this.gameObject);
        }

        public void TakeDamage(float damageAmount)
        {
            health -= damageAmount;
            if (hitSound != null) hitSound.Play();
            animator.SetTrigger("Damage");
            CharacterFX.Flash(gameObject);
            // CameraShake.Instance.ShakeCamera(2f, 0.2f);

            if (health <= 0)
            {
                Die();
            }
        }

        public void ApplyKnockback(Vector3 direction, float distance, float stunDuration)
        {
            // :desc: shove the enemy along the navmesh and stun it briefly (used by player combos)
            // :param direction: horizontal push direction
            // :param distance: how far to push in world units
            // :param stunDuration: seconds the enemy stays idle after the push
            if (distance <= 0f && stunDuration <= 0f) return;
            if (knockbackRoutine != null) StopCoroutine(knockbackRoutine);
            knockbackRoutine = StartCoroutine(Knockback(direction, distance, stunDuration));
        }

        IEnumerator Knockback(Vector3 direction, float distance, float stunDuration)
        {
            stunned = true;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) direction = -transform.forward;
            direction.Normalize();

            bool useAgent = agent != null && agent.enabled && agent.isOnNavMesh;
            if (useAgent)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }

            const float pushTime = 0.15f;
            float elapsed = 0f;
            while (elapsed < pushTime && distance > 0f)
            {
                float step = distance * (Time.deltaTime / pushTime);
                if (useAgent) agent.Move(direction * step);
                else transform.position += direction * step;
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (stunDuration > 0f) yield return new WaitForSeconds(stunDuration);

            if (useAgent && agent != null && agent.enabled && agent.isOnNavMesh) agent.isStopped = false;
            stunned = false;
            knockbackRoutine = null;
        }

        IEnumerator DamageWindow(float delay, float duration)
        {
            yield return new WaitForSeconds(delay);
            StartDealDamage();
            yield return new WaitForSeconds(duration);
            EndDealDamage();
        }

        public void StartDealDamage()
        {
            GetComponentInChildren<EnemyDamageDealer>().StartDealDamage();
        }

        public void EndDealDamage()
        {
            GetComponentInChildren<EnemyDamageDealer>().EndDealDamage();
        }

        public void HitVFX(Vector3 hitPosition)
        {
            GameObject hit = Instantiate(hitVFX, hitPosition, Quaternion.identity);
            Destroy(hit, 3f);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, attackRange);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, aggroRange);
        }
    }
}
