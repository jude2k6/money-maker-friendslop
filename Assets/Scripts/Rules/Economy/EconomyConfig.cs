using System;

namespace Downhill.Rules.Economy
{
    /// <summary>
    /// Every economy number the design spec leaves open.
    /// ALL DEFAULTS ARE PLACEHOLDERS picked to make the rules runnable. None have been playtested.
    /// </summary>
    [Serializable]
    public class EconomyConfig
    {
        /// <summary>Fixed by the spec, so not tunable: two camps, then the base.</summary>
        public const int StagesPerMountain = 3;

        // Run
        public int maxPlayers = 4;
        public int startingMoney = 300;
        /// <summary>
        /// For a new player who joins on the mountain, and for anyone new once a full crew has had startingMoney.
        /// Otherwise leaving and coming back as someone else would be a way to make money.
        /// </summary>
        public int lateJoinerMoney = 0;
        public int seasonMountains = 5;

        // Quota: a fixed rise per mountain. The spec leaves open whether player count matters too.
        public int firstQuota = 800;
        public int quotaRisePerMountain = 300;

        // Team bonuses
        public int stageTimeBonus = 100;
        public int fullCrewPercent = 125;

        // Style bonuses, paid to the player who earned them
        public int bigAirBonus = 10;
        public int nearMissBonus = 5;
        public int rescueBonus = 25;

        // Cargo
        public int boardSize = 6;
        /// <summary>Added to long-haul value for each stage travelled after the first.</summary>
        public int longHaulPercentPerExtraStage = 25;

        // Escort pay: extra for cargo whose carrier had a teammate close by for most of the way
        public int escortPercent = 10;
        /// <summary>How close the teammate has to be, metres.</summary>
        public float escortMetres = 60f;
        /// <summary>Share of the drive they have to be that close for.</summary>
        public int escortSharePercent = 60;

        // Live cargo
        /// <summary>A crate this battered breaks, and what was in it runs off.</summary>
        public float crateBreaksAt = 0.5f;
        /// <summary>What a runaway still pays once it has been caught, on top of the condition it is in.</summary>
        public int caughtPercent = 70;

        // Clocks from the team setting off, as multiples of the time each stage takes at an average speed
        public float parPerDriveSecond = 1f;
        public float stormPerDriveSecond = 1.375f;

        // How long after sweeping the stage the storm reaches the camp
        public float seasonCampSeconds = 90f;
        public float endlessCampSeconds = 75f;
        public float endlessCampSecondsLostPerMountain = 5f;
        public float endlessMinCampSeconds = 30f;

        /// <param name="mountain">0 for the first mountain.</param>
        public int Quota(int mountain) =>
            (int)Math.Min(int.MaxValue, firstQuota + (long)quotaRisePerMountain * mountain);

        public float CampSeconds(RunMode mode, int mountain) => mode != RunMode.Endless
            ? seasonCampSeconds
            : Math.Max(endlessMinCampSeconds, endlessCampSeconds - endlessCampSecondsLostPerMountain * mountain);

        public int StyleBonus(StyleMove move)
        {
            switch (move)
            {
                case StyleMove.BigAir: return bigAirBonus;
                case StyleMove.NearMiss: return nearMissBonus;
                case StyleMove.Rescue: return rescueBonus;
                default: throw new ArgumentOutOfRangeException(nameof(move));
            }
        }
    }

    public enum StyleMove { BigAir, NearMiss, Rescue }
}
