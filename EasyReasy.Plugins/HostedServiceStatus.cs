namespace EasyReasy.Plugins
{
    /// <summary>
    /// How one hosted service of a plugin's fares: what its guard finds, and the host reads. A failure is final. That it is late
    /// holds only while a step of its start is still to end.
    /// </summary>
    /// <param name="pluginId">The plugin it is of.</param>
    internal sealed class HostedServiceStatus(string pluginId)
    {
        private readonly Lock _lock = new Lock();
        private int _startStepsLeft;
        private HostedServiceProblem? _late;
        private HostedServiceProblem? _failure;

        public string PluginId { get; } = pluginId;

        /// <summary>Why it does not run, null when nothing is wrong.</summary>
        public HostedServiceProblem? Problem
        {
            get
            {
                lock (_lock)
                {
                    return _failure ?? _late;
                }
            }
        }

        public bool HasFailed
        {
            get
            {
                lock (_lock)
                {
                    return _failure != null;
                }
            }
        }

        /// <summary>The host has asked for a step of its start.</summary>
        public void StartStepAsked()
        {
            lock (_lock)
            {
                _startStepsLeft++;
            }
        }

        /// <summary>A step of its start that was asked for has ended, however it did.</summary>
        public void StartStepEnded()
        {
            lock (_lock)
            {
                _startStepsLeft--;
                if (_startStepsLeft == 0)
                {
                    _late = null;
                }
            }
        }

        /// <summary>The host waits for its start no longer. Answers whether that is news: not when the start has just ended.</summary>
        public bool TryBeLate(HostedServiceProblem late)
        {
            lock (_lock)
            {
                if (_startStepsLeft == 0 || _late != null)
                {
                    return false;
                }

                _late = late;
                return true;
            }
        }

        public void Fail(HostedServiceProblem failure)
        {
            lock (_lock)
            {
                _failure ??= failure;
            }
        }
    }
}
