using System.Collections.Generic;
using Downhill.Animation;
using Downhill.Cars;
using UnityEngine;

namespace Downhill.OnFoot
{
    /// <summary>
    /// Shows people getting in and out of this car, and opens its doors for them. Only for looks: by the time it starts, the
    /// host has given them the seat or stood them beside the car, and nothing waits for it. Every machine works it out
    /// from what it sees change, so nothing is sent, and whatever happened before this machine was looking isn't shown.
    /// CarBoarding adds it. The timing is BoardingMoves', and the moves PlayerAnimator's.
    /// </summary>
    [DefaultExecutionOrder(10)] // after CarAnimator, which leaves a door that isn't broken alone
    public class CarEntrance : MonoBehaviour
    {
        class Door
        {
            public ModelJoint joint;
            public CarPanels flag;
            public float time = float.PositiveInfinity;
        }

        CarBoarding boarding;
        CarAnimator panels;
        readonly Door leftDoor = new Door { flag = CarPanels.LeftDoor }, rightDoor = new Door { flag = CarPanels.RightDoor };
        readonly List<PlayerAnimator> moving = new List<PlayerAnimator>();
        PlayerWalker leaving; // the passenger who has just got out, until it shows through which door
        float leftAt;
        Vector3 lastPlace;
        float madeAt;

        void Awake()
        {
            boarding = GetComponent<CarBoarding>();
            panels = GetComponent<CarAnimator>();
            madeAt = Time.time;
            lastPlace = transform.position;
            if (TryGetComponent(out CarBody body)) body.Changed += OnBodyChanged;
            FindDoors();
        }

        void OnDestroy()
        {
            if (TryGetComponent(out CarBody body)) body.Changed -= OnBodyChanged;
        }

        void OnBodyChanged()
        {
            Stop();
            FindDoors();
        }

        void FindDoors()
        {
            ModelJoint Hinge(ModelJoint door) => door != null && door.axes.Length > 0 ? door : null;
            var parts = CarParts.Of(this);
            (leftDoor.joint, rightDoor.joint) = (Hinge(parts.leftDoor), Hinge(parts.rightDoor));
        }

        /// <summary>The car has been here long enough for what happens to it to be news.</summary>
        bool Known => Time.time - madeAt > BoardingMoves.News;

        // ---------- Getting in ----------

        /// <summary>Somebody has just taken the wheel. Shown if they were seen beside the car a moment ago.</summary>
        internal void ShowDriver(CarBoarding who)
        {
            if (!Known || boarding.Wrecked || !who.WasOnFoot(out var seen) || !TryGetComponent(out CarDriver seat) || seat.Hips == null) return;
            In(seat.driver, seat.Hips, seen.aboard == boarding ? BoardingWay.Slide : BoardingWay.Door, seen.at, seen.facing, seen.inside);
        }

        /// <summary>A passenger, or someone climbing on the roof.</summary>
        internal void ShowRider(PlayerWalker walker, CarSeat seat, Vector3 from, Quaternion facing)
        {
            if (Known && !boarding.Wrecked && walker.model != null) In(walker.model, seat.Saddle, seat.OnRoof ? BoardingWay.Roof : BoardingWay.Door, from, facing, walker.model.SeenFromInside);
        }

        void In(PlayerAnimator model, Transform seat, BoardingWay way, Vector3 from, Quaternion facing, bool inside)
        {
            Vector3 at = transform.InverseTransformPoint(from), to = transform.InverseTransformPoint(seat.position);
            if (at.sqrMagnitude > TooFar * TooFar) return; // one of them has been put somewhere else
            // Already in the seat, for someone who has only now joined and is told so.
            if (way != BoardingWay.Slide && (at - (to + Vector3.down * HipHeight)).sqrMagnitude < 0.35f * 0.35f) return;
            float side = at.x < 0f ? -1f : 1f, wide = HalfWidth;
            if (way == BoardingWay.Door || way == BoardingWay.Roof && at.y < to.y - 1f)
            {
                // From anywhere else round the car they would go through it.
                Vector3 beside = new Vector3(side * (wide + Clear), at.y, to.z);
                if ((at - beside).sqrMagnitude > BoardingMoves.NearDoor * BoardingMoves.NearDoor || Mathf.Abs(at.x) < wide) at = beside;
            }
            if (!inside) // or their own body would come at them, as they look out from the seat already
            {
                Go(model);
                model.StepIn(transform, way, at, Quaternion.Inverse(transform.rotation) * facing, new Vector3(side * wide, at.y + HandleHeight, to.z));
            }
            if (way == BoardingWay.Door) Open(side < 0f);
        }

        // ---------- Getting out ----------

        /// <summary>Whoever drove this car is on foot now. Not for someone who bailed out of it, or was put out as it was wrecked.</summary>
        internal void ShowDriverOut(PlayerWalker walker)
        {
            if (!Calm(walker) || !TryGetComponent(out CarDriver seat) || seat.driver == null || seat.driver.Seat == null) return;
            // Only through a door. Where they have to be put behind the car or on top of it, they are just there.
            Vector3 at = transform.InverseTransformPoint(walker.transform.position), from = transform.InverseTransformPoint(seat.driver.Seat.position);
            int side = BoardingMoves.DoorSide(at.x, at.y, at.z - from.z, HalfWidth, transform.up.y, out _);
            if (side == 0) return;
            Go(walker.model);
            walker.model.StepOut(transform, BoardingWay.Door, seat.driver.Seat, seat.driver);
            Open(left: side < 0);
        }

        /// <summary>A passenger has got out, or someone has let go of the roof. Clients don't know yet where that takes them, so the model just follows, and the door waits until it shows.</summary>
        internal void ShowRiderOut(PlayerWalker walker, CarSeat seat)
        {
            if (!Calm(walker)) return;
            Go(walker.model);
            walker.model.StepOut(transform, seat.OnRoof ? BoardingWay.Roof : BoardingWay.Door, seat.Saddle, walker.model);
            if (seat.OnRoof) return;
            (leaving, leftAt) = (walker, Time.time);
            OpenForLeaving();
        }

        /// <summary>Opens the door the passenger went out by, at once on the host. A client sees them move a moment after it hears that they got out.</summary>
        void OpenForLeaving()
        {
            if (leaving == null) return;
            if (leaving.Riding || leaving.Limp || Time.time - leftAt > BoardingMoves.News) { leaving = null; return; }
            Vector3 at = transform.InverseTransformPoint(leaving.transform.position);
            int side = BoardingMoves.DoorSide(at.x, at.y, at.z - boarding.Passenger.Saddle.localPosition.z, HalfWidth, transform.up.y, out bool elsewhere);
            if (side == 0 && !elsewhere) return;
            leaving = null;
            if (side != 0 && Mathf.Abs(at.x) < TooFar) Open(left: side < 0); // or they have been put somewhere else
        }

        // A client can hear of the fall a moment after it sees them outside, and goes by the car's speed until then.
        bool Calm(PlayerWalker walker) => Known && !boarding.Wrecked && walker.model != null && !walker.Limp && boarding.Car.Velocity.magnitude < boarding.tumbleSpeed * 0.9f;

        // ---------- While it lasts ----------

        const float HipHeight = 0.66f, HandleHeight = 0.86f, Clear = 0.45f, TooFar = 6f;

        float HalfWidth => CarBody.ShapeOf(this).boxes[0].width * 0.5f;

        void Go(PlayerAnimator model)
        {
            if (!moving.Contains(model)) moving.Add(model);
        }

        void Open(bool left)
        {
            var door = left ? leftDoor : rightDoor;
            if (door.joint != null && IsWhole(door)) door.time = 0f;
        }

        /// <summary>A door that a crash has knocked loose or off is CarAnimator's, and one that a mod holds shut stays shut.</summary>
        bool IsWhole(Door door)
        {
            var damage = boarding.Car.damage;
            return ((damage.loosePanels | damage.tornPanels | (panels != null ? panels.HeldShut : CarPanels.None)) & door.flag) == 0;
        }

        /// <summary>Everyone is where they are going at once, and the doors are shut.</summary>
        void Stop()
        {
            foreach (var model in moving) if (model != null) model.EndBoarding();
            moving.Clear();
            leaving = null;
            Shut(leftDoor);
            Shut(rightDoor);
        }

        void Shut(Door door)
        {
            if (door.time >= BoardingMoves.DoorSeconds) return;
            door.time = float.PositiveInfinity;
            if (door.joint != null) door.joint.Set(0f);
        }

        void LateUpdate()
        {
            Vector3 place = transform.position;
            bool jumped = (place - lastPlace).magnitude > 3f + boarding.Car.Velocity.magnitude * Time.deltaTime * 2f;
            lastPlace = place;
            if ((moving.Count > 0 || leaving != null) && (jumped || boarding.Wrecked)) Stop();
            moving.RemoveAll(m => m == null || !m.IsBoarding);
            OpenForLeaving();
            Swing(leftDoor);
            Swing(rightDoor);
        }

        void Swing(Door door)
        {
            if (door.time >= BoardingMoves.DoorSeconds) return;
            if (door.joint == null || !IsWhole(door)) // knocked loose meanwhile, which CarAnimator shows from here, or held shut
            {
                door.time = float.PositiveInfinity;
                if (door.joint != null) door.joint.Set(0f);
                return;
            }
            door.time += Time.deltaTime;
            if (door.time >= BoardingMoves.DoorSeconds) { door.joint.Set(0f); return; }
            var axis = door.joint.axes[0];
            door.joint.Set((Mathf.Abs(axis.low) > Mathf.Abs(axis.high) ? axis.low : axis.high) * BoardingMoves.DoorOpens * BoardingMoves.Door(door.time));
        }
    }
}
