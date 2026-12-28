namespace EasyReasy.Plugins
{
    /// <summary>Why a hosted service of a loaded plugin does not run.</summary>
    public sealed record HostedServiceProblem
    {
        /// <summary>The name of its class.</summary>
        public required string Service { get; init; }

        /// <summary>What is wrong.</summary>
        public required HostedServiceProblemKind Kind { get; init; }

        /// <summary>Why, as a sentence: for one that threw, the exception's message.</summary>
        public required string Reason { get; init; }

        /// <summary>All of it as one line, for people to read.</summary>
        public override string ToString()
        {
            return $"{Service} {What(Kind)}: {Reason}";
        }

        /// <summary>What <paramref name="kind"/> says of a service, to follow its name.</summary>
        internal static string What(HostedServiceProblemKind kind)
        {
            return kind switch
            {
                HostedServiceProblemKind.Late => "has not started yet",
                HostedServiceProblemKind.FailedToStart => "could not be started",
                HostedServiceProblemKind.Stopped => "stopped",
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
            };
        }
    }
}
