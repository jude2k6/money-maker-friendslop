using Downhill.Cargo;
using Downhill.World;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Makes loose doors and a loose bonnet felt while driving (see PanelEffects). Only on the machine simulating the
    /// car. It goes by which panels the damage says are loose, not by how far each one has swung, as every machine
    /// works that out for itself.
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public class LoosePanels : MonoBehaviour
    {
        static readonly Collider[] near = new Collider[32];
        static readonly CarPanels[] Doors = { CarPanels.LeftDoor, CarPanels.RightDoor };

        CarController car;
        CarDamage damage;
        CarFitter fitter;
        CarAnimator animator;
        float nextSnag;

        void Awake()
        {
            car = GetComponent<CarController>();
            damage = GetComponent<CarDamage>();
            fitter = GetComponent<CarFitter>();
            animator = GetComponent<CarAnimator>();
        }

        void FixedUpdate()
        {
            if (!car.Simulate || car.damage.loosePanels == CarPanels.None) return;
            var open = PanelEffects.Swinging(car.damage.loosePanels, car.damage.tornPanels, animator != null ? animator.HeldShut : CarPanels.None)
                       & CarBody.ShapeOf(this).panels;
            if ((open & (CarPanels.Doors | CarPanels.Bonnet)) == 0) return;

            var c = PanelEffects.Config;
            Vector3 velocity = car.Velocity;
            float forward = Vector3.Dot(velocity, transform.forward);
            if ((open & CarPanels.Bonnet) != 0) Pull(PanelEffects.Drag(forward, c.bonnetDrag, c), car.Body.worldCenterOfMass);
            float door = PanelEffects.Drag(forward, c.doorDrag, c);
            foreach (var side in Doors)
                if ((open & side) != 0) Pull(door, DoorAt(side));
            if (Time.time >= nextSnag) CatchOnTrees(open, velocity);
        }

        void Pull(float newtons, Vector3 at)
        {
            if (newtons > 0f) car.Body.AddForceAtPosition(-transform.forward * newtons, at);
        }

        Vector3 DoorAt(CarPanels side)
        {
            var c = PanelEffects.Config;
            float z = fitter != null ? fitter.Body.Map(c.doorForward) : c.doorForward;
            return transform.TransformPoint(new Vector3(side == CarPanels.LeftDoor ? -c.doorOut : c.doorOut, c.doorUp, z));
        }

        void CatchOnTrees(CarPanels open, Vector3 velocity)
        {
            float speed = velocity.magnitude;
            if ((open & CarPanels.Doors) == 0 || speed < CargoSnag.SafeSpeed) return;
            var c = PanelEffects.Config;
            int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up, 4f, near, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!near[i].TryGetComponent(out Branches tree)) continue;
                foreach (var side in Doors)
                {
                    if ((open & side) == 0) continue;
                    Vector3 at = DoorAt(side), to = tree.transform.position - at;
                    // The trunk and the low twigs round it catch a door, which is below the branches.
                    if (at.y > tree.transform.position.y + tree.to) continue;
                    if (!CargoSnag.Passes(to.x, to.z, velocity.x, velocity.z, Time.fixedDeltaTime, c.doorHalfWidth, out float gap)) continue;
                    float bite = CargoSnag.Bite(speed, gap, c.doorReach);
                    if (bite <= 0f) continue;

                    nextSnag = Time.time + 0.3f; // as for cargo: not every tree in a dense wood
                    car.Body.AddForceAtPosition(velocity / speed * -PanelEffects.Tug(bite, c), at, ForceMode.Impulse);
                    if (bite > c.tearsDoor && damage != null) damage.TearOff(side);
                    return;
                }
            }
        }
    }
}
