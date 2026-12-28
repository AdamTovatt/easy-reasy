using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EasyReasy.Plugins
{
    /// <summary>
    /// Stands in for a hosted service of a plugin's, which the server would not start without, and would stop for if it threw later.
    /// It makes the service as it is started, and runs what the host asks of it in one sequence, each step once the one before has
    /// ended: the host waits for the start no longer than a limit, so it may ask for the next step, or to stop, while one still runs.
    /// </summary>
    internal sealed class HostedServiceGuard : IHostedLifecycleService
    {
        /// <summary>
        /// How much longer than the server's time to stop a service may take: one that is well would otherwise be disposed of in the
        /// middle of its stop when others have used up the time.
        /// </summary>
        private static readonly TimeSpan StopGrace = TimeSpan.FromSeconds(2);

        private readonly IServiceProvider _provider;
        private readonly HostedServiceStatus _status;
        private readonly TimeSpan _startLimit;
        private readonly ILogger _logger;
        private readonly Lock _lock = new Lock();

        // Nothing of the plugin's is told by it, so cancelling it runs none of its code. Never disposed: a step that outlives the server may still look at it.
        private readonly CancellationTokenSource _stopping;

        private string _name;
        private IHostedService? _service;
        private Task _steps = Task.CompletedTask;
        private TimeSpan _waited;
        private volatile bool _abandoned;

        /// <param name="provider">The host's services, with the plugin's own under <paramref name="status"/> as the key.</param>
        /// <param name="status">Told how it fares.</param>
        /// <param name="declared">What the plugin registered it as, to name it by until it is made.</param>
        /// <param name="startLimit">How long the host waits for all of its start.</param>
        public HostedServiceGuard(IServiceProvider provider, HostedServiceStatus status, Type declared, TimeSpan startLimit)
        {
            _provider = provider;
            _status = status;
            _name = declared.Name;
            _startLimit = startLimit;
            _logger = provider.GetRequiredService<ILogger<HostedServiceGuard>>();
            _stopping = CancellationTokenSource.CreateLinkedTokenSource(provider.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
        }

        public Task StartingAsync(CancellationToken cancellationToken)
        {
            return QueueStartStepAsync((service, token) => (service as IHostedLifecycleService)?.StartingAsync(token), cancellationToken);
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            return QueueStartStepAsync(
                async (service, token) =>
                {
                    await service.StartAsync(token);
                    if (service is BackgroundService { ExecuteTask: { } running })
                    {
                        _ = WatchAsync(running);
                    }
                },
                cancellationToken);
        }

        public Task StartedAsync(CancellationToken cancellationToken)
        {
            return QueueStartStepAsync((service, token) => (service as IHostedLifecycleService)?.StartedAsync(token), cancellationToken);
        }

        public Task StoppingAsync(CancellationToken cancellationToken)
        {
            return QueueStopStepAsync((service, token) => (service as IHostedLifecycleService)?.StoppingAsync(token), cancellationToken);
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            return QueueStopStepAsync((service, token) => service.StopAsync(token), cancellationToken);
        }

        public Task StoppedAsync(CancellationToken cancellationToken)
        {
            return QueueStopStepAsync((service, token) => (service as IHostedLifecycleService)?.StoppedAsync(token), cancellationToken);
        }

        private async Task QueueStartStepAsync(Func<IHostedService, CancellationToken, Task?> step, CancellationToken cancellationToken)
        {
            _status.StartStepAsked();
            Task ended = Queue(before => RunStartStepAsync(before, step, cancellationToken));
            TimeSpan left = LeftOfTheLimit();
            if (left == TimeSpan.Zero)
            {
                // Used up by the steps before. The server does not wait, but this step is late only once it has had a limit's time.
                _ = WaitForStartAsync(ended, _startLimit, CancellationToken.None);
                return;
            }

            long asked = Stopwatch.GetTimestamp();
            bool inTime = await WaitForStartAsync(ended, left, cancellationToken);

            // Not as measured when the time is up: a timer may end a little early, which would leave a moment for the next step.
            _waited = inTime ? _waited + Stopwatch.GetElapsedTime(asked) : _startLimit;
        }

        /// <summary>Answers whether <paramref name="ended"/> has within <paramref name="limit"/>, and tells the host when it has not.</summary>
        private async Task<bool> WaitForStartAsync(Task ended, TimeSpan limit, CancellationToken cancellationToken)
        {
            try
            {
                await ended.WaitAsync(limit, cancellationToken);
                return true;
            }
            catch (TimeoutException)
            {
                string reason = string.Create(CultureInfo.InvariantCulture, $"{_name} has not started within {_startLimit.TotalSeconds:0.#} seconds.");
                if (!_stopping.IsCancellationRequested && _status.TryBeLate(reason))
                {
                    _logger.LogError("The hosted service {Service} of the plugin {Id} has not started within {Limit}. The server goes on without waiting for it.", _name, _status.PluginId, _startLimit);
                }

                return false;
            }
        }

        private async Task RunStartStepAsync(Task before, Func<IHostedService, CancellationToken, Task?> step, CancellationToken cancellationToken)
        {
            await before;
            try
            {
                if (!_status.HasFailed && !IsEnding())
                {
                    using StepCancellation cancellation = new StepCancellation(LogCancellation, cancellationToken, _stopping.Token);
                    await OnAnotherThread(() => step(_service ??= Make(), cancellation.Token));
                }
            }
            catch (OperationCanceledException) when (IsEnding())
            {
                // The server's own doing.
            }
            catch (Exception exception)
            {
                Fail("could not be started", exception);
            }
            finally
            {
                _status.StartStepEnded();
            }

            bool IsEnding()
            {
                return cancellationToken.IsCancellationRequested || _stopping.IsCancellationRequested;
            }
        }

        private async Task QueueStopStepAsync(Func<IHostedService, CancellationToken, Task?> step, CancellationToken cancellationToken)
        {
            await _stopping.CancelAsync();
            if (_abandoned)
            {
                return;
            }

            Task ended = Queue(before => RunStopStepAsync(before, step, cancellationToken));
            try
            {
                await ended.WaitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // The time may have been used up by others.
                await Task.WhenAny(ended, Task.Delay(StopGrace, CancellationToken.None));
                if (!ended.IsCompleted)
                {
                    _abandoned = true;
                    _logger.LogWarning("The hosted service {Service} of the plugin {Id} was still starting or stopping when the server's time to stop was up.", _name, _status.PluginId);
                }
            }
        }

        private async Task RunStopStepAsync(Task before, Func<IHostedService, CancellationToken, Task?> step, CancellationToken cancellationToken)
        {
            await before;
            if (_service is not { } service || _abandoned)
            {
                return;
            }

            try
            {
                using StepCancellation cancellation = new StepCancellation(LogCancellation, cancellationToken);
                await OnAnotherThread(() => step(service, cancellation.Token));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "The hosted service {Service} of the plugin {Id} could not be stopped.", _name, _status.PluginId);
            }
        }

        /// <summary>Looks at what the host would, had it been given the service itself.</summary>
        private async Task WatchAsync(Task running)
        {
            try
            {
                await running;
            }
            catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
            {
                // It was told to stop.
            }
            catch (Exception exception)
            {
                Fail("stopped", exception);
            }
        }

        private void LogCancellation(Exception exception)
        {
            _logger.LogError(exception, "The hosted service {Service} of the plugin {Id} threw as its start or stop was cancelled.", _name, _status.PluginId);
        }

        private Task Queue(Func<Task, Task> step)
        {
            lock (_lock)
            {
                return _steps = step(_steps);
            }
        }

        private IHostedService Make()
        {
            IHostedService service = _provider.GetRequiredKeyedService<IHostedService>(_status);
            _name = service.GetType().Name;
            return service;
        }

        private TimeSpan LeftOfTheLimit()
        {
            if (_startLimit == Timeout.InfiniteTimeSpan)
            {
                return _startLimit;
            }

            return _startLimit > _waited ? _startLimit - _waited : TimeSpan.Zero;
        }

        private void Fail(string what, Exception exception)
        {
            _status.Fail($"{_name} {what}: {PluginFailure.CauseOf(exception).Message}");
            _logger.LogError(exception, "The hosted service {Service} of the plugin {Id} {What}. The server goes on without it.", _name, _status.PluginId, what);
        }

        /// <summary>Runs a step where one that blocks its thread, or takes long before it first waits, holds nobody else.</summary>
        private static Task OnAnotherThread(Func<Task?> step)
        {
            return Task.Run(() => step() ?? Task.CompletedTask);
        }
    }
}
