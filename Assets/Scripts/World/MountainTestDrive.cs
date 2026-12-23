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
        [Tooltip("Have the storm come down behind you, as in a run. Each stage's clock starts when you drive out of the camp above it.")]
        public bool storm;

        int stormStage = -1;
        float setOff;

        void OnEnable() => mountain.StageReady += OnStageReady;
        void OnDisable() => mountain.StageReady -= OnStageReady;

        /// <summary>Stands in for the run, which keeps the clock online.</summary>
        void Update()
        {
            var weather = MountainStorm.Current;
            if (weather == null || mountain.Layout == null) return;
            int on = -1;
            double z = mountain.transform.InverseTransformPoint(car.transform.position).z;
            var camps = mountain.Layout.Camps;
            if (storm && car.gameObject.activeSelf)
                for (int i = 0; i + 1 < camps.Length; i++)
                    if (z > camps[i].EndZ && z < camps[i + 1].StartZ) on = i;
            if (on < 0) { weather.Clear(); return; }
            if (on != stormStage) setOff = Time.time;
            stormStage = on;
            weather.Follow(on, Time.time - setOff, (float)mountain.Layout.Stages[on].DriveSeconds * Prices.stormPerDriveSecond);
        }

        static readonly Rules.Economy.EconomyConfig Prices = new Rules.Economy.EconomyConfig();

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
            string warning = MountainStorm.Current != null ? MountainStorm.Current.Warning : null;
            if (warning != null) GUI.Box(new Rect(Screen.width / 2f - 150f, 38f, 300f, 24f), warning);
            int total = Rules.Mountain.MountainGenerator.StageCount;
            if (mountain.StagesReady < total)
                GUI.Label(new Rect(Screen.width / 2f - 100f, 10f, 200f, 24f), $"Building stage {mountain.StagesReady + 1} of {total}...");
        }
    }
}
