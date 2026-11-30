using ProtoBuf;

namespace xmas402.Shared.Models
{
    // Explicit tags keep the wire format stable: the previous implicit contract numbered the members alphabetically.
    [ProtoContract]
    public class Gift
    {
        [ProtoMember(3)]
        public string? From { get; set; }

        [ProtoMember(7)]
        public string? To { get; set; }

        [ProtoMember(8)]
        public string? Transaction { get; set; }

        [ProtoMember(5)]
        public string? Network { get; set; }

        [ProtoMember(1)]
        public string? Asset { get; set; }

        [ProtoMember(9)]
        public string? Value { get; set; }

        [ProtoMember(6)]
        public string NextValue { get; set; } = "1000000";

        [ProtoMember(4)]
        public string? GiftType { get; set; }

        [ProtoMember(2)]
        public required DateTime CreatedDateTime { get; set; }

        [ProtoMember(10)]
        public string? Referral { get; set; }
    }
}
