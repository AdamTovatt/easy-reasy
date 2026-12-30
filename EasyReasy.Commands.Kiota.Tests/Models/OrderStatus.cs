using System.Runtime.Serialization;

namespace EasyReasy.Commands.Kiota.Tests.Models
{
    /// <summary>
    /// An enum as Kiota generates one.
    /// </summary>
    public enum OrderStatus
    {
        [EnumMember(Value = "draft")]
        Draft,

        [EnumMember(Value = "sent")]
        Sent,
    }
}
