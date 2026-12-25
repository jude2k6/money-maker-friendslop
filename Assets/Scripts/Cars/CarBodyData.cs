using System;
using System.Collections.Generic;
using UnityEngine;

namespace Downhill.Cars
{
    /// <summary>
    /// The model and measurements of one body, in Assets/CarBodies, for changing them in the Inspector. CarBody on the car
    /// prefabs points at one for each body, which is also what gets them into a build. Downhill > Update Car Bodies makes
    /// those that are missing and never touches the rest.
    /// </summary>
    public class CarBodyData : ScriptableObject
    {
        [Tooltip("From Assets/Art/Models/Vehicles, where models get the import settings the game needs.")]
        public GameObject model;
        public BodyShape shape = new BodyShape();

        // Not kept with the asset, and thrown away whenever it changes, so it works without a domain reload too.
        [NonSerialized] BodyShape safe, checkedFor;

        /// <summary>The measurements to use: these, with whatever is missing or makes no sense taken from the usual ones.</summary>
        public BodyShape Shape(BodyShape usual)
        {
            if (safe != null && checkedFor == usual) return safe;
            var wrong = new List<string>();
            safe = Check(usual, wrong);
            checkedFor = usual;
            if (wrong.Count > 0) Debug.LogWarning($"{name}: {string.Join("; ", wrong)}. See Downhill > Check Everything.", this);
            return safe;
        }

        /// <summary>The same, saying what is wrong with them.</summary>
        public BodyShape Check(BodyShape usual, List<string> wrong)
        {
            var its = (shape ?? new BodyShape()).Checked(usual, wrong);
            its.model = model != null ? model.name : usual.model;
            return its;
        }

        void OnEnable() => safe = null;
        void OnValidate() => safe = null;
    }
}
