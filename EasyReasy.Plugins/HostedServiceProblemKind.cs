namespace EasyReasy.Plugins
{
    /// <summary>How a hosted service of a plugin's is not as it should be.</summary>
    public enum HostedServiceProblemKind
    {
        /// <summary>It has not started within the time the host waits, and may still.</summary>
        Late,

        /// <summary>It threw as it was made or started. It is not started again.</summary>
        FailedToStart,

        /// <summary>It started, and its work threw later. It is not started again.</summary>
        Stopped,
    }
}
