namespace xmas402.Server.Extensions
{
    /// <summary>
    /// Maps database entities to the models shared with the Blazor client and the public JSON API.
    /// </summary>
    public static class GiftExtensions
    {
        /// <summary>
        /// Copies a stored gift into the shared model. The stored IP address is deliberately left out.
        /// </summary>
        public static Shared.Models.Gift ToGift(this Database.Models.Gift gift)
        {
            return new Shared.Models.Gift
            {
                CreatedDateTime = gift.CreatedDateTime.UtcDateTime,
                From = gift.From,
                To = gift.To,
                GiftType = gift.GiftType,
                Asset = gift.Asset,
                Network = gift.Network,
                Transaction = gift.Transaction,
                Value = gift.Value,
                NextValue = gift.NextValue,
                Referral = gift.Referral,
            };
        }
    }
}
