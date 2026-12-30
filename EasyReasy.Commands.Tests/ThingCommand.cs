namespace EasyReasy.Commands.Tests
{
    /// <summary>
    /// A command with one argument of each kind a tool can take, whose result says what each was read as.
    /// </summary>
    internal static class ThingCommand
    {
        public static readonly PositionalDefinition<Guid> ThingId = Positional.Required("thingId", ArgumentTypes.Id);
        public static readonly PositionalDefinition<IReadOnlyList<string>> OtherIds = Positional.Repeatable("otherId", ArgumentTypes.Text);
        public static readonly FlagDefinition<string?> Name = Flag.Optional("--name", "text");
        public static readonly FlagDefinition<string> Kind = Flag.Required("--kind", "kind");
        public static readonly FlagDefinition<int?> Count = Flag.Optional("--count", "number", ArgumentTypes.WholeNumber);
        public static readonly FlagDefinition<IReadOnlyList<string>> Tags = Flag.Repeatable("--tag", "tagId");
        public static readonly FlagDefinition<bool> Archived = Flag.Switch("--archived");
        public static readonly FlagDefinition<RequestBody> Body = Flag.Body();

        public static readonly CommandDefinition<string> Definition = new CommandDefinition<string>
        {
            Command = "things change",
            Summary = "A command with one argument of each kind.",
            Offer = CommandOffer.CommandLineAndTool,
            Effect = CommandEffect.Changes,
            Positionals = new PositionalDefinition[] { ThingId, OtherIds },
            Flags = new FlagDefinition[] { Name, Kind, Count, Tags, Archived, Body },
            Create = (arguments, _) => new BuiltCommand(arguments),
        };
    }
}
