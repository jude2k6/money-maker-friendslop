namespace Downhill.CameraRig
{
    /// <summary>
    /// The player's choices that the driving camera and the dashboard follow. The settings menu will hold these, so for
    /// now they are fixed here, in one place: each should become the GameSettings value of the same name.
    /// </summary>
    public static class ViewSettings
    {
        /// <summary>Times the usual speed of looking round.</summary>
        public static float MouseSensitivity => 1f;
        public static float StickSensitivity => 1f;
        /// <summary>Pushing away looks down.</summary>
        public static bool InvertMouseY => false;
        public static bool InvertStickY => false;
        /// <summary>Degrees from top to bottom, before speed widens it.</summary>
        public static float ThirdPersonFov => 65f;
        /// <summary>Seconds without looking round before a moving driver looks ahead again. 0 is never.</summary>
        public static float RecentreDelay => 3f;
        /// <summary>Off, as it has always been, until it is decided how the camera should look.</summary>
        public static bool FovWidensWithSpeed => false;
        public static bool SpeedInMph => false;
    }
}
