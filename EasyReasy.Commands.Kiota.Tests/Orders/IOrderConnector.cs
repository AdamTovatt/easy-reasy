namespace EasyReasy.Commands.Kiota.Tests
{
    /// <summary>
    /// The connector as an application declares it.
    /// </summary>
    internal interface IOrderConnector : IApiConnector<OrderConnection, OrderApi>
    {
    }
}
