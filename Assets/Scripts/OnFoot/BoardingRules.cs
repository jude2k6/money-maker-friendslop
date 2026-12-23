namespace Downhill.OnFoot
{
    /// <summary>Who may take the wheel. Plain C#, so it is tested.</summary>
    public static class BoardingRules
    {
        /// <summary>
        /// An empty seat is anyone's, whoever owns the car. A taken one is only given up to the car's owner, and not
        /// at a speed where being put out would hurt.
        /// </summary>
        public static bool CanTakeSeat(bool wrecked, bool empty, bool isOwner, float speed, float tumbleSpeed) =>
            !wrecked && (empty || isOwner && speed < tumbleSpeed);
    }
}
