namespace EasyReasy.Commands
{
    /// <summary>
    /// A positional argument, given by its place on a command line and by its name in a tool call. Always required.
    /// </summary>
    public abstract class PositionalDefinition : CommandArgument
    {
        private protected PositionalDefinition(string name, ArgumentKind kind)
            : base(name, valueName: name, kind, isRequired: true)
        {
        }
    }
}
