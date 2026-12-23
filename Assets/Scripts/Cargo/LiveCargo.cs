using Downhill.Animation;
using Downhill.Rules.Economy;
using Downhill.Sound;
using Downhill.World;
using UnityEngine;

namespace Downhill.Cargo
{
    /// <summary>
    /// The animal in a crate of live cargo. It squeals louder the more its crate has been through, and once it has been
    /// caught it is carried without one. Only looks and sound, worked out alike on every machine from the item.
    /// </summary>
    [RequireComponent(typeof(WorldCargo))]
    public class LiveCargo : MonoBehaviour
    {
        [Tooltip("The crate's model, put away once it has broken.")]
        public GameObject crate;
        [Tooltip("The animal's model.")]
        public GameObject animal;

        const float Carries = 70f, Upset = 0.5f; // metres, and how loud it is before it panics too
        static readonly EconomyConfig Rules = new EconomyConfig();
        static AudioClip squeal;

        WorldCargo cargo;
        AnimalAnimator animator;
        AudioSource voice;
        float loudness; // before making way for voices

        /// <summary>One for the whole game, for runaways too.</summary>
        public static AudioClip Squeal
        {
            get
            {
                if (squeal != null) return squeal;
                var samples = LifeSounds.Squeal();
                squeal = AudioClip.Create("Squeal", samples.Length, 1, LifeSounds.SampleRate, false);
                squeal.SetData(samples, 0);
                return squeal;
            }
        }

        void Awake()
        {
            cargo = GetComponent<WorldCargo>();
            if (animal != null)
            {
                animator = animal.AddComponent<AnimalAnimator>();
                animator.fixedSpeed = 0f; // it stands still, however fast the car goes
                animator.Hungry = false;
            }
            voice = gameObject.AddComponent<AudioSource>();
            voice.clip = Squeal;
            voice.loop = true;
            voice.playOnAwake = false;
            voice.volume = 0f;
            voice.spatialBlend = 1f;
            voice.dopplerLevel = 0f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 6f;
            voice.maxDistance = Carries;
        }

        void Start() => voice.Play();

        void Update()
        {
            float volume = cargo.item.uncrated ? 0.35f : LifeSounds.SquealVolume(cargo.item.condition, Rules.crateBreaksAt); // resigned to it, once caught
            loudness = Mathf.MoveTowards(loudness, volume, Time.deltaTime * 2f);
            voice.volume = loudness * SoundStage.Others;
            voice.pitch = 0.85f + 0.3f * volume;
            if (animator != null) animator.Panicking = volume > Upset;
            if (crate != null && crate.activeSelf == cargo.item.uncrated) crate.SetActive(!cargo.item.uncrated);
        }
    }
}
