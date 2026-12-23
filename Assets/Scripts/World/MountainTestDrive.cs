using Downhill.CameraRig;
using UnityEngine;

namespace Downhill.World
{
    /// <summary>For the MountainTest scene: keeps the car switched off until there is ground under the start camp, then sets it down there.</summary>
    public class MountainTestDrive : MonoBehaviour
    {
        public MountainBuilder mountain;
        [Tooltip("Switched off in the scene, so it doesn't fall while the mountain is being built.")]
        public Rigidbody car;
        public FollowCamera follow;

        void OnEnable() => mountain.StageReady += OnStageReady;
        void OnDisable() => mountain.StageReady -= OnStageReady;

        void OnStageReady(int stage)
        {
            if (stage != 0) return;
            var camp = mountain.Layout.Camps[0];
            double z = camp.StartZ + 20;
            var start = new Vector3((float)camp.X, (float)mountain.Layout.HeightAt(camp.X, z) + 1.2f, (float)z);
            car.transform.SetPositionAndRotation(mountain.transform.TransformPoint(start), mountain.transform.rotation); // the trail starts out along +z
            car.gameObject.SetActive(true);
            follow.SetTarget(car);
            bool dark = (mountain.Modifiers & Rules.Mountain.MountainModifiers.Night) != 0;
            if (dark && car.TryGetComponent(out Cars.CarLights lights)) lights.On = true;
        }

        void OnGUI()
        {
            int total = Rules.Mountain.MountainGenerator.StageCount;
            if (mountain.StagesReady < total)
                GUI.Label(new Rect(Screen.width / 2f - 100f, 10f, 200f, 24f), $"Building stage {mountain.StagesReady + 1} of {total}...");
        }
    }
}
