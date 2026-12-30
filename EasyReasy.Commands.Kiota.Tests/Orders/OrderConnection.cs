using Microsoft.Kiota.Abstractions;

namespace EasyReasy.Commands.Kiota.Tests
{
    internal sealed class OrderConnection : IApiConnection<OrderApi>
    {
        private readonly List<string> _steps;

        public OrderConnection(OrderApi api, IRequestAdapter adapter, List<string> steps)
        {
            Api = api;
            Adapter = adapter;
            _steps = steps;
        }

        public OrderApi Api { get; }

        public IRequestAdapter Adapter { get; }

        public string Server => "api.test";

        public void Dispose()
        {
            _steps.Add("dispose");
        }
    }
}
