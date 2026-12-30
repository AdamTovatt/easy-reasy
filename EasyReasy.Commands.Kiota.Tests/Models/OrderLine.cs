using Microsoft.Kiota.Abstractions.Serialization;

namespace EasyReasy.Commands.Kiota.Tests.Models
{
    /// <summary>
    /// A nested model as Kiota generates one.
    /// </summary>
    public class OrderLine : IParsable
    {
        public string? Description { get; set; }

        public double? UnitPrice { get; set; }

        public static OrderLine CreateFromDiscriminatorValue(IParseNode parseNode)
        {
            return new OrderLine();
        }

        public IDictionary<string, Action<IParseNode>> GetFieldDeserializers()
        {
            return new Dictionary<string, Action<IParseNode>>
            {
                { "description", n => { Description = n.GetStringValue(); } },
                { "unitPrice", n => { UnitPrice = n.GetDoubleValue(); } },
            };
        }

        public void Serialize(ISerializationWriter writer)
        {
            writer.WriteStringValue("description", Description);
            writer.WriteDoubleValue("unitPrice", UnitPrice);
        }
    }
}
