using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Serialization;

namespace EasyReasy.Commands.Kiota.Tests.Models
{
    /// <summary>
    /// A model as Kiota generates one, with a field of each kind a body is checked by. It holds additional data, as a
    /// specification that does not forbid other fields makes it do.
    /// </summary>
    public class Order : IAdditionalDataHolder, IParsable
    {
        public IDictionary<string, object> AdditionalData { get; set; } = new Dictionary<string, object>();

        public Guid? CustomerId { get; set; }

        public Date? Due { get; set; }

        public OrderStatus? Status { get; set; }

        public int? Year { get; set; }

        public string? Notes { get; set; }

        /// <summary>
        /// The field <c>is_paid</c>, whose name the generator does not keep.
        /// </summary>
        public bool? IsPaid { get; set; }

        public List<OrderLine>? Lines { get; set; }

        public List<string>? Tags { get; set; }

        public OrderLabels? Labels { get; set; }

        public UntypedNode? Extra { get; set; }

        public TimeSpan? Reminder { get; set; }

        public byte[]? Signature { get; set; }

        public static Order CreateFromDiscriminatorValue(IParseNode parseNode)
        {
            return new Order();
        }

        public IDictionary<string, Action<IParseNode>> GetFieldDeserializers()
        {
            return new Dictionary<string, Action<IParseNode>>
            {
                { "customerId", n => { CustomerId = n.GetGuidValue(); } },
                { "due", n => { Due = n.GetDateValue(); } },
                { "status", n => { Status = n.GetEnumValue<OrderStatus>(); } },
                { "year", n => { Year = n.GetIntValue(); } },
                { "notes", n => { Notes = n.GetStringValue(); } },
                { "is_paid", n => { IsPaid = n.GetBoolValue(); } },
                { "lines", n => { Lines = n.GetCollectionOfObjectValues<OrderLine>(OrderLine.CreateFromDiscriminatorValue)?.ToList(); } },
                { "tags", n => { Tags = n.GetCollectionOfPrimitiveValues<string>()?.ToList(); } },
                { "labels", n => { Labels = n.GetObjectValue<OrderLabels>(OrderLabels.CreateFromDiscriminatorValue); } },
                { "extra", n => { Extra = n.GetObjectValue<UntypedNode>(UntypedNode.CreateFromDiscriminatorValue); } },
                { "reminder", n => { Reminder = n.GetTimeSpanValue(); } },
                { "signature", n => { Signature = n.GetByteArrayValue(); } },
            };
        }

        public void Serialize(ISerializationWriter writer)
        {
            writer.WriteGuidValue("customerId", CustomerId);
            writer.WriteDateValue("due", Due);
            writer.WriteEnumValue<OrderStatus>("status", Status);
            writer.WriteIntValue("year", Year);
            writer.WriteStringValue("notes", Notes);
            writer.WriteBoolValue("is_paid", IsPaid);
            writer.WriteCollectionOfObjectValues<OrderLine>("lines", Lines);
            writer.WriteCollectionOfPrimitiveValues<string>("tags", Tags);
            writer.WriteObjectValue<OrderLabels>("labels", Labels);
            writer.WriteObjectValue<UntypedNode>("extra", Extra);
            writer.WriteTimeSpanValue("reminder", Reminder);
            writer.WriteByteArrayValue("signature", Signature);
            writer.WriteAdditionalData(AdditionalData);
        }
    }
}
