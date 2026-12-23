namespace Downhill.Networking
{
    // Celebrating the money.
    public partial class NetworkRun
    {
        /// <summary>On the host, after the quota check: everyone who was paid and is on foot celebrates.</summary>
        void CelebratePayday()
        {
            var settlement = Run.lastSettlement;
            if (settlement == null || !settlement.quotaMet) return;
            foreach (var pay in settlement.pay)
                if (pay.paid > 0 && cars.TryGetValue(pay.playerId, out var its) && its.boarding != null && its.boarding.Walker != null)
                    its.boarding.Walker.Emotes.Celebrate();
        }
    }
}
