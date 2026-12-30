using Microsoft.Kiota.Abstractions.Serialization;

namespace EasyReasy.Commands.Kiota.Tests.Models
{
    /// <summary>
    /// A free-form object as Kiota generates one: no fields of its own, everything in <see cref="AdditionalData"/>.
    /// </summary>
    public class OrderLabels : IAdditionalDataHolder, IParsable
    {
        public IDictionary<string, object> AdditionalData { get; set; } = new Dictionary<string, object>();

        public static OrderLabels CreateFromDiscriminatorValue(IParseNode parseNode)
        {
            return new OrderLabels();
        }

        public IDictionary<string, Action<IParseNode>> GetFieldDeserializers()
        {
            return new Dictionary<string, Action<IParseNode>>();
        }

        public void Serialize(ISerializationWriter writer)
        {
            writer.WriteAdditionalData(AdditionalData);
        }
    }
}
