using UnityEngine;

namespace Downhill.Animation
{
    /// <summary>One act in the model gallery: a player or animal doing its thing on the spot. Press Play to watch.</summary>
    public class ModelShow : MonoBehaviour
    {
        public float speed;
        public bool carry, fall, talk, panic, tumble;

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
                player.Carrying = carry;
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

        void Tumble()
        {
            if (!ragdoll.Limp) { ragdoll.Go(new Vector3(Random.Range(-2f, 2f), 5f, 1f)); return; }
            ragdoll.GetUp();
            transform.SetPositionAndRotation(home, homeRotation);
        }
    }
}
