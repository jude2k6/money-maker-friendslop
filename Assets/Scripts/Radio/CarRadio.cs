using System;
using Downhill.Animation;
using Downhill.Cars;
using UnityEngine;

namespace Downhill.Radio
{
    /// <summary>
    /// A car's CB radio. Hold the talk button to transmit to every other car; you can't hear anyone while you do.
    /// This part handles the button, microphone, lamp and hand mic. NetworkCar carries the packets.
    /// </summary>
    public class CarRadio : MonoBehaviour
    {
        const float TalkingTimeout = 0.3f;

        /// <summary>Set by NetworkCar on the car this machine drives. Null in the solo test scenes, where there is nobody to hear.</summary>
        public Action<ushort, byte[]> Transmit;

        /// <summary>Someone is talking on this car's radio, here or on another machine.</summary>
        public bool IsTalking => held || Time.unscaledTime - lastHeard < TalkingTimeout;
        public bool NoMicrophone { get; private set; }

        readonly MicrophoneInput microphone = new MicrophoneInput();
        ModelJoint handMic;
        Renderer lamp;
        ushort sequence;
        bool held;
        float lastHeard = -10f, lift;

        void Awake()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "CBLamp") lamp = t.GetComponent<Renderer>();
                if (t.name == "CBMic") handMic = t.GetComponent<ModelJoint>();
            }
        }

        /// <summary>Call every frame on the car this machine drives.</summary>
        public void SetTalkButton(bool down)
        {
            if (down == held) return;
            held = down;
            var speaker = RadioSpeaker.Instance.receiver;
            speaker.muted = down && !RadioSpeaker.HearMyself;
            speaker.Click();
            if (!down) { microphone.End(); return; }
            NoMicrophone = !microphone.Available;
            if (Transmit != null || RadioSpeaker.HearMyself) microphone.Begin(Send);
        }

        void Send(byte[] packet)
        {
            Transmit?.Invoke(sequence, packet);
            if (RadioSpeaker.HearMyself) RadioSpeaker.Instance.receiver.Push(ulong.MaxValue, sequence, packet);
            sequence++;
        }

        /// <summary>A packet from the player driving this car, on another machine.</summary>
        public void Receive(ulong sender, ushort packetSequence, byte[] packet)
        {
            lastHeard = Time.unscaledTime;
            RadioSpeaker.Instance.receiver.Push(sender, packetSequence, packet);
        }

        void Update()
        {
            microphone.Update();
            Glow.Set(lamp, IsTalking ? new Color(1f, 0.1f, 0.05f) : Color.black);

            float target = IsTalking ? 1f : 0f;
            if (handMic == null || lift == target) return;
            lift = Mathf.MoveTowards(lift, target, Time.deltaTime * 6f);
            for (int i = 0; i < handMic.axes.Length; i++) handMic.SetAmount(lift, i);
        }

        void OnDisable()
        {
            if (held) SetTalkButton(false); // otherwise everyone stays muted
            microphone.Close();
        }
    }
}
