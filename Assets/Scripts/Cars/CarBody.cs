using System;
using System.Collections.Generic;
using Downhill.Rules.Garage;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Which body the car has: its player's own, or a loaner. All of them are on the prefab and all but one are
    /// switched off. CarFitter picks. Anything that needs a certain part of the model must ask <see cref="CarParts"/>, and
    /// again on every <see cref="Changed"/>, because most of the names are on every body.
    /// </summary>
    public class CarBody : MonoBehaviour
    {
        [Tooltip("The model and colliders of the player's own car.")]
        public GameObject[] own = new GameObject[0];
        [Tooltip("The same for each loaner, in LoanerBody order.")]
        public GameObject[] loaners = new GameObject[0];
        [Tooltip("The measurements of the player's own car.")]
        public CarBodyData ownData;
        [Tooltip("The same for each loaner, in LoanerBody order.")]
        public CarBodyData[] loanerData = new CarBodyData[0];

        public LoanerBody? Loaner { get; private set; }
        public BodyShape Shape => ShapeWith(Loaner);

        /// <summary>The asset with one body's measurements, or null if there is none.</summary>
        public CarBodyData DataOf(LoanerBody? body) => body == null ? ownData : loanerData != null && (int)body < loanerData.Length ? loanerData[(int)body] : null;

        /// <summary>The measurements it has with this body on. Null is its own. Works on a prefab, and before anything has woken.</summary>
        public BodyShape ShapeWith(LoanerBody? body)
        {
            var data = DataOf(body);
            return data != null ? data.Shape(BodyShape.Of(body)) : BodyShape.Of(body);
        }

        /// <summary>The car has just been given another body. Raised on every machine.</summary>
        public event Action Changed;

        /// <summary>True if that changed anything.</summary>
        public bool Show(LoanerBody? body)
        {
            if (body == Loaner) return false;
            Loaner = body;
            foreach (var part in own) if (part != null) part.SetActive(body == null);
            for (int i = 0; i < loaners.Length; i++)
                if (loaners[i] != null) loaners[i].SetActive(body == (LoanerBody)i);
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// Gives every body the colliders its measurements ask for, whatever the prefab was built with. CarFitter calls it
        /// once, before it measures the car for other wheelbases.
        /// </summary>
        /// <returns>True if that changed any of the player's own body, which is the one that shows now.</returns>
        internal bool FitColliders()
        {
            var parts = new List<GameObject>(own);
            bool changed = Fit(ShapeWith(null).boxes, parts, transform);
            own = parts.ToArray();
            for (int i = 0; i < loaners.Length; i++)
            {
                if (loaners[i] == null) continue;
                var its = new List<GameObject>();
                foreach (Transform child in loaners[i].transform) its.Add(child.gameObject);
                Fit(ShapeWith((LoanerBody)i).boxes, its, loaners[i].transform);
            }
            return changed;
        }

        /// <param name="parts">What the body is made of. Boxes that have to be added go in front.</param>
        static bool Fit(BodyShape.Box[] boxes, List<GameObject> parts, Transform holder)
        {
            bool changed = false;
            var there = new List<BoxCollider>();
            foreach (var part in parts) if (part != null && part.TryGetComponent(out BoxCollider box)) there.Add(box);
            if (there.Count == 0) return false; // a car made by hand, without the usual shapes
            for (int i = 0; i < boxes.Length || i < there.Count; i++)
            {
                if (i >= boxes.Length) { there[i].enabled = false; changed = true; continue; }
                if (i >= there.Count)
                {
                    there.Add(Instantiate(there[0], holder));
                    parts.Insert(0, there[i].gameObject);
                }
                var b = boxes[i];
                Vector3 at = new Vector3(0f, b.y, b.z), size = new Vector3(b.width, b.height, b.length); // the collider itself is 1 by 1 by 1
                Transform t = there[i].transform;
                t.name = b.name;
                if (t.localPosition.Equals(at) && t.localScale.Equals(size)) continue;
                (t.localPosition, t.localScale) = (at, size);
                changed = true;
            }
            return changed;
        }

        /// <summary>Everything on the car apart from the bodies it doesn't have now, switched on or not.</summary>
        public static List<T> Parts<T>(Component car) where T : Component => Parts<T>(car, car.TryGetComponent(out CarBody body) ? body.Loaner : null);

        /// <summary>The same as if it had this body. Null is its own.</summary>
        public static List<T> Parts<T>(Component car, LoanerBody? with) where T : Component
        {
            var parts = new List<T>(car.GetComponentsInChildren<T>(true));
            if (car.TryGetComponent(out CarBody body)) parts.RemoveAll(p => body.IsUnused(p.transform, with));
            return parts;
        }

        /// <summary>The measurements of a car's body.</summary>
        public static BodyShape ShapeOf(Component car) => car.TryGetComponent(out CarBody body) ? body.Shape : BodyShape.Own;
        /// <summary>The same as if it had this body. Null is its own.</summary>
        public static BodyShape ShapeOf(Component car, LoanerBody? with) => car.TryGetComponent(out CarBody body) ? body.ShapeWith(with) : BodyShape.Of(with);

        bool IsUnused(Transform part, LoanerBody? with)
        {
            if (with != null)
                foreach (var its in own) if (its != null && part.IsChildOf(its.transform)) return true;
            for (int i = 0; i < loaners.Length; i++)
                if (loaners[i] != null && with != (LoanerBody)i && part.IsChildOf(loaners[i].transform)) return true;
            return false;
        }
    }
}
