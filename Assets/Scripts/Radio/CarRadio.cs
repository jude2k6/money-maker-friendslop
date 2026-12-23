using System;
using Downhill.Animation;
using Downhill.Cars;
using Downhill.OnFoot;
using UnityEngine;

namespace Downhill.Radio
{
    /// <summary>
    /// A car's CB radio, and its driver's voice wherever they are. In the car the talk button keys the CB, which
    /// reaches every other car, and you can't hear anyone outside your car while you hold it. On foot there is no CB: people
    /// nearby hear you. <see cref="VoiceRules"/> says who hears what. This part handles the button, microphone,
    /// lamp and hand mic. NetworkCar carries the packets. A player keeps their own car's radio when they borrow another
    /// car, and the set in that car shows it: see <see cref="AtWheel"/>.
    /// </summary>
    public class CarRadio : MonoBehaviour
    {
        const float TalkingTimeout = 0.3f, MicrophoneRetry = 2f;

        /// <summary>
        /// Set by NetworkCar on the car this machine drives: sequence, whether the CB is keyed, and the sound.
        /// Null in the solo test scenes, where there is nobody to hear.
        /// </summary>
        public Action<ushort, bool, byte[]> Transmit;

        /// <summary>Someone is talking on this car's radio, here or on another machine.</summary>
        public bool IsTalking => keyed || Time.unscaledTime - lastCb < TalkingTimeout;
        /// <summary>This car's player can be heard speaking, on the radio or not, in the car or out of it.</summary>
        public bool IsSpeaking => IsTalking || Time.unscaledTime - lastVoice < TalkingTimeout;
        public bool NoMicrophone { get; private set; }

        /// <summary>The radio of whoever is driving this car, which is another car's if they borrowed this one. Null while it is empty.</summary>
        public CarRadio AtWheel
        {
            get
            {
                if (boarding == null) return this;
                return boarding.Driver != null && boarding.Driver.TryGetComponent(out CarRadio theirs) ? theirs : null;
            }
        }

        /// <summary>Whoever sits beside the driver is on the CB, with this car's set but their own car's radio.</summary>
        bool PassengerIsTalking => boarding != null && boarding.Passenger != null && boarding.Passenger.Rider != null && boarding.Passenger.Rider.Car != null
            && boarding.Passenger.Rider.Car.TryGetComponent(out CarRadio theirs) && theirs.IsTalking;

        readonly MicrophoneInput microphone = new MicrophoneInput();
        ModelJoint handMic;
        Renderer lamp;
        CarBoarding boarding;
        ushort sequence;
        bool keyed, buttonDown;
        float lastCb = -10f, lastVoice = -10f, nextTry, lift;

        void Awake()
        {
            boarding = GetComponent<CarBoarding>();
            if (TryGetComponent(out CarBody body)) body.Changed += FindParts;
            FindParts();
        }

        void FindParts()
        {
            lamp = null;
            handMic = null;
            lift = 0f;
            foreach (var t in CarBody.Parts<Transform>(this))
            {
                if (t.name == "CBLamp") lamp = t.GetComponent<Renderer>();
                if (t.name == "CBMic") handMic = t.GetComponent<ModelJoint>();
            }
        }

        /// <summary>Call every frame on the car this machine drives.</summary>
        public void Control(bool talkDown, bool onFoot)
        {
            bool open = VoiceSettings.OpenMic;
            bool live = (talkDown || open) && (Transmit != null || RadioSpeaker.HearMyself);
            // Before the CB changes, so the last of a message goes the same way as the rest.
            if (!live && microphone.Running) microphone.End();
            Key(talkDown && !onFoot);

            if (talkDown && !buttonDown)
            {
                nextTry = 0f;
                NoMicrophone = !microphone.Available;
            }
            buttonDown = talkDown;
            if (!live) return;
            if (!microphone.Running && Time.unscaledTime >= nextTry)
            {
                nextTry = Time.unscaledTime + MicrophoneRetry;
                microphone.Begin(Send);
            }
            microphone.Threshold = open && !talkDown ? VoiceSettings.Threshold : 0f;
        }

        void Key(bool down)
        {
            if (down == keyed) return;
            keyed = down;
            bool deaf = down && !RadioSpeaker.HearMyself;
            var speaker = RadioSpeaker.Instance.receiver;
            speaker.muted = deaf;
            ProximitySpeaker.Instance.mixer.muted = deaf;
            speaker.Click();
        }

        void Send(byte[] packet)
        {
            lastVoice = Time.unscaledTime;
            Transmit?.Invoke(sequence, keyed, packet);
            if (RadioSpeaker.HearMyself)
            {
                if (keyed) RadioSpeaker.Instance.receiver.Push(ulong.MaxValue, sequence, packet);
                else
                {
                    var mixer = ProximitySpeaker.Instance.mixer;
                    mixer.Place(ulong.MaxValue, 1f, 1f);
                    mixer.Push(ulong.MaxValue, sequence, packet);
                }
            }
            sequence++;
        }

        /// <summary>A CB packet from the player driving this car, on another machine.</summary>
        public void Receive(ulong sender, ushort packetSequence, byte[] packet, float gain = 1f)
        {
            lastCb = Time.unscaledTime;
            RadioSpeaker.Instance.receiver.Push(sender, packetSequence, packet, gain);
        }

        /// <summary>This car's player was heard nearby, not through our radio. If they're on the CB it still shows.</summary>
        public void Overhear(bool onCb)
        {
            lastVoice = Time.unscaledTime;
            if (onCb) lastCb = Time.unscaledTime;
        }

        void Update()
        {
            microphone.Update();
            var driver = AtWheel;
            bool talking = driver != null && driver.IsTalking || PassengerIsTalking;
            Glow.Set(lamp, talking ? new Color(1f, 0.1f, 0.05f) : Color.black);

            float target = talking ? 1f : 0f;
            if (handMic == null || lift == target) return;
            lift = Mathf.MoveTowards(lift, target, Time.deltaTime * 6f);
            for (int i = 0; i < handMic.axes.Length; i++) handMic.SetAmount(lift, i);
        }

        void OnDisable()
        {
            if (microphone.Running) microphone.End();
            Key(false); // otherwise everyone stays muted
            buttonDown = false;
            microphone.Close();
        }
    }
}
