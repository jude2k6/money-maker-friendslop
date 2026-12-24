using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>One act in the model gallery: a player or animal doing its thing on the spot. Press Play to watch.</summary>
    public class ModelShow : MonoBehaviour
    {
        public float speed;
        public bool carry, fall, talk, panic, tumble;
        [Tooltip("Of what they carry, kg.")]
        public float kg;
        [Tooltip("Walking this way instead of forwards: x is to the right and z ahead.")]
        public Vector3 way = Vector3.forward;
        [Tooltip("Jumping again and again, this high, metres. Something heavy to carry makes it lower.")]
        public float jump;
        [Tooltip("Turning on the spot, degrees a second.")]
        public float turn;
        [Tooltip("Thrown about as if it were on a car, to show its loose parts.")]
        public bool shake;

        PlayerRagdoll ragdoll;
        Vector3 home;
        Quaternion homeRotation;

        void Start()
        {
            home = transform.position;
            homeRotation = transform.rotation;
            if (TryGetComponent(out PlayerAnimator player))
            {
                player.fixedSpeed = speed;
                player.fixedStep = way;
                player.Carrying = carry;
                player.HeldKg = kg;
                player.Falling = fall;
                player.Talking = talk;
            }
            if (TryGetComponent(out AnimalAnimator animal))
            {
                animal.fixedSpeed = speed;
                animal.Panicking = panic;
            }
            ragdoll = GetComponent<PlayerRagdoll>();
            if (tumble && ragdoll != null) InvokeRepeating(nameof(Tumble), 1.5f, 4f);
        }

        void Update()
        {
            if (jump > 0f && TryGetComponent(out PlayerAnimator jumper))
            {
                float up = Mathf.Sqrt(2f * 9.81f * jump) * OnFoot.CarryMath.Handling(kg).jump, since = Mathf.Repeat(Time.time, 2f) - 0.5f;
                float height = Mathf.Max(0f, up * since - 0.5f * 9.81f * since * since);
                transform.position = home + Vector3.up * (since > 0f ? height : 0f);
                jumper.Gap = since > 0f ? height : 0f;
            }
            if (turn != 0f) transform.Rotate(0f, turn * Time.deltaTime, 0f);
            if (!shake) return;
            float t = Time.time;
            transform.position = home + new Vector3(Mathf.Sin(t * 2.1f) * 0.25f, Mathf.Abs(Mathf.Sin(t * 5f)) * 0.06f, Mathf.Sin(t * 1.3f) * 0.3f);
            transform.rotation = homeRotation * Quaternion.Euler(Mathf.Sin(t * 1.7f) * 6f, 0f, Mathf.Sin(t * 2.3f) * 6f);
        }

        void Tumble()
        {
            if (!ragdoll.Limp) { ragdoll.Go(new Vector3(Random.Range(-2f, 2f), 5f, 1f)); return; }
            ragdoll.GetUp();
            transform.SetPositionAndRotation(home, homeRotation);
        }
    }
}
