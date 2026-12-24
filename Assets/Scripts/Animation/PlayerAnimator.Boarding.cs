using UnityEngine;

namespace Downhill.Animation
{
    // Getting in and out of a car. CarEntrance starts it, on every machine for itself. The walker or the seat is where it is
    // from the first moment, and only this model is somewhere in between.
    public partial class PlayerAnimator
    {
        sealed class CarStep
        {
            public Transform car;
            public bool entering;
            public BoardingWay way;
            public float time;
            /// <summary>In the car's space. Getting in, where their feet were. Getting out, where their hips were.</summary>
            public Vector3 at;
            public Quaternion turn;
            /// <summary>Getting in: the door's handle, in the car's space, and which side it is on.</summary>
            public Vector3 handle;
            public bool leftSide;
            /// <summary>Getting out: how they sat.</summary>
            public PlayerPose seated;
        }

        static readonly Vector3 HangingPalm = new Vector3(0.26f, 0.58f, 0.06f);

        CarStep step;
        /// <summary>On their way into or out of a car, as far as anyone can see.</summary>
        public bool IsBoarding => step != null;

        /// <summary>
        /// Moves into the seat from beside the car. Call it once Seat is set.
        /// </summary>
        /// <param name="feet">Where they stand, in the car's space, and <paramref name="facing"/> which way they face.</param>
        internal void StepIn(Transform car, BoardingWay way, Vector3 feet, Quaternion facing, Vector3 handle)
        {
            if (SeenFromInside) return;
            step = new CarStep { car = car, entering = true, way = way, at = feet, turn = facing, handle = handle, leftSide = feet.x < 0f };
        }

        /// <summary>Moves out to where they stand now, from a seat they, or the figure in the driver's seat, have just left.</summary>
        internal void StepOut(Transform car, BoardingWay way, Transform seat, PlayerAnimator figure)
        {
            if (SeenFromInside || figure.SeenFromInside) return;
            var seated = new PlayerPose();
            seated.CopyFrom(figure.pose);
            step = new CarStep { car = car, way = way, at = car.InverseTransformPoint(seat.position), turn = Quaternion.Inverse(car.rotation) * seat.rotation, seated = seated };
        }

        /// <summary>They are where they are going, at once.</summary>
        public void EndBoarding() => step = null;

        /// <summary>
        /// A moment further. False once it is over. Someone who looks out through these eyes is in the seat, or on their feet,
        /// straight away, and mustn't see their own body come through the door.
        /// </summary>
        bool Stepping(bool entering, float dt)
        {
            if (step == null) return false;
            step.time += dt;
            if (step.entering != entering || step.car == null || SeenFromInside || step.time >= BoardingMoves.Seconds) step = null;
            return step != null;
        }

        /// <summary>Where they are between two places, in the car's space. 1 is the seat.</summary>
        static Vector3 Between(CarStep s, Vector3 beside, Vector3 seat, float t)
        {
            float over = BoardingMoves.Over(s.way, t), up = BoardingMoves.Up(s.way, t);
            return new Vector3(Mathf.Lerp(beside.x, seat.x, over), Mathf.Lerp(beside.y, seat.y, up), Mathf.Lerp(beside.z, seat.z, over));
        }

        /// <summary>Getting in: moves the model back from the seat it has just been put in, with its hands and feet. Gives how far to duck.</summary>
        float MoveIn(ref Vector3 handL, ref Vector3 handR, ref Vector3 footL, ref Vector3 footR)
        {
            var s = step;
            float t = s.time / BoardingMoves.Seconds;
            Vector3 seat = s.car.InverseTransformPoint(transform.position);
            if ((seat - s.at).sqrMagnitude > BoardingMoves.Farthest * BoardingMoves.Farthest) { step = null; return 0f; }
            transform.SetPositionAndRotation(s.car.TransformPoint(Between(s, s.at, seat, t)),
                Quaternion.Slerp(s.car.rotation * s.turn, transform.rotation, BoardingMoves.Turn(t)));

            void Foot(bool left, ref Vector3 to)
            {
                if (s.way == BoardingWay.Slide) return;
                bool first = left != s.leftSide; // the one nearer the car
                Vector3 ankle = new Vector3((left ? -1f : 1f) * PlayerBody.Ankle.X, PlayerBody.Ankle.Y, 0f);
                to = Vector3.Lerp(s.car.TransformPoint(s.at + s.turn * ankle), to, BoardingMoves.Foot(first, t)) + s.car.up * BoardingMoves.Lift(first, t);
            }
            Foot(true, ref footL);
            Foot(false, ref footR);

            void Hand(bool left, ref Vector3 to)
            {
                if (s.way == BoardingWay.Slide) return;
                Vector3 from = transform.TransformPoint(new Vector3((left ? -1f : 1f) * HangingPalm.x, HangingPalm.y, HangingPalm.z));
                if (s.way == BoardingWay.Door && left == s.leftSide) from = Vector3.Lerp(from, s.car.TransformPoint(s.handle), BoardingMoves.Touch(t));
                to = Vector3.Lerp(from, to, BoardingMoves.Hands(s.way, t));
            }
            Hand(true, ref handL);
            Hand(false, ref handR);
            return BoardingMoves.Duck(s.way, t);
        }

        /// <summary>Getting out: shows the pose on its way from sitting to whatever they do on foot. Everything hangs from the hips.</summary>
        void ApplyMovingOut()
        {
            var s = step;
            float back = 1f - s.time / BoardingMoves.Seconds, duck = BoardingMoves.Duck(s.way, back);
            pose.MoveTowards(s.seated, BoardingMoves.Settle(back));
            pose[PlayerJoint.ChestPitch] += BoardingMoves.DuckChest * duck;
            pose[PlayerJoint.HeadPitch] += BoardingMoves.DuckHead * duck;
            pose.Limit();
            Apply();
            Vector3 stand = s.car.InverseTransformPoint(hips.position);
            if ((stand - s.at).sqrMagnitude > BoardingMoves.Farthest * BoardingMoves.Farthest) { step = null; return; }
            hips.SetPositionAndRotation(s.car.TransformPoint(Between(s, stand, s.at, back)),
                Quaternion.Slerp(hips.rotation, s.car.rotation * s.turn, BoardingMoves.Turn(back)));
        }
    }
}
