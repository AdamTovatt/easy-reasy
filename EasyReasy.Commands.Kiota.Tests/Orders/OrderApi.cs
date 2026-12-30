using EasyReasy.Commands.Kiota.Tests.Models;
using Microsoft.Kiota.Abstractions;

namespace EasyReasy.Commands.Kiota.Tests
{
    /// <summary>
    /// What a generated client offers, noting each call. Every read finds the order a year on.
    /// </summary>
    internal sealed class OrderApi
    {
        private readonly List<string> _steps;
        private readonly Action<OrderApi, int>? _onCall;
        private int _calls;
        private int _reads;

        public OrderApi(List<string> steps, Action<OrderApi, int>? onCall)
        {
            _steps = steps;
            _onCall = onCall;
        }

        /// <summary>
        /// Whether calls that return something return null instead.
        /// </summary>
        public bool AnswersNothing { get; set; }

        public Task<Order?> ReadAsync(CancellationToken cancellationToken)
        {
            Note("read", cancellationToken);
            return Answer(new Order { Year = ++_reads });
        }

        public Task<List<Order>?> ListAsync(CancellationToken cancellationToken)
        {
            Note("list", cancellationToken);
            return Answer(new List<Order> { new Order { Year = 1 }, new Order { Year = 2 } });
        }

        public Task<List<string>?> NamesAsync(CancellationToken cancellationToken)
        {
            Note("names", cancellationToken);
            return Answer(new List<string> { "Kök", "Hall" });
        }

        public async Task<Stream?> WriteAsync(string what, CancellationToken cancellationToken)
        {
            await Task.Yield();
            Note(what, cancellationToken);
            return new NotingStream(_steps);
        }

        public RequestInformation Request(Order body)
        {
            Note($"request for {body.Year}", CancellationToken.None);
            return ScriptedApi.Request(Method.POST);
        }

        private Task<T?> Answer<T>(T answer)
            where T : class
        {
            return Task.FromResult(AnswersNothing ? null : answer);
        }

        private void Note(string call, CancellationToken cancellationToken)
        {
            _steps.Add(call);
            _onCall?.Invoke(this, ++_calls);
            cancellationToken.ThrowIfCancellationRequested();
        }

        /// <summary>
        /// A write's answer, noting that it is disposed of.
        /// </summary>
        private sealed class NotingStream : MemoryStream
        {
            private readonly List<string> _steps;

            public NotingStream(List<string> steps)
            {
                _steps = steps;
            }

            protected override void Dispose(bool disposing)
            {
                _steps.Add("answer released");
                base.Dispose(disposing);
            }
        }
    }
}
