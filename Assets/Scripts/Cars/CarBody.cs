using System;
using System.Collections.Generic;
using Downhill.Rules.Garage;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// Which body the car has: its player's own, or a loaner. All of them are on the prefab and all but one are
    /// switched off. CarFitter picks. Anything that needs a part of the model by name must find it with
    /// <see cref="Parts{T}"/> and again on every <see cref="Changed"/>, because most of the names are on every body.
    /// </summary>
    public class CarBody : MonoBehaviour
    {
        [Tooltip("The model and colliders of the player's own car.")]
        public GameObject[] own = new GameObject[0];
        [Tooltip("The same for each loaner, in LoanerBody order.")]
        public GameObject[] loaners = new GameObject[0];

        public LoanerBody? Loaner { get; private set; }
        public BodyShape Shape => Loaner is LoanerBody body ? BodyShape.Of(body) : BodyShape.Own;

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

        /// <summary>Everything on the car apart from the bodies it doesn't have now, switched on or not.</summary>
        public static List<T> Parts<T>(Component car) where T : Component
        {
            var parts = new List<T>(car.GetComponentsInChildren<T>(true));
            if (car.TryGetComponent(out CarBody body)) parts.RemoveAll(p => body.IsUnused(p.transform));
            return parts;
        }

        /// <summary>The measurements of a car's body.</summary>
        public static BodyShape ShapeOf(Component car) => car.TryGetComponent(out CarBody body) ? body.Shape : BodyShape.Own;

        bool IsUnused(Transform part)
        {
            if (Loaner != null)
                foreach (var its in own) if (its != null && part.IsChildOf(its.transform)) return true;
            for (int i = 0; i < loaners.Length; i++)
                if (loaners[i] != null && Loaner != (LoanerBody)i && part.IsChildOf(loaners[i].transform)) return true;
            return false;
        }
    }
}
