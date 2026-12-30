namespace EasyReasy.Commands
{
    /// <summary>
    /// A flag: <c>--name &lt;value&gt;</c> on a command line, the property <c>name</c> in a tool call.
    /// </summary>
    public abstract class FlagDefinition : CommandArgument
    {
        private protected FlagDefinition(string name, string valueName, ArgumentKind kind, bool isRequired)
            : base(name, valueName, kind, isRequired)
        {
        }
    }
}
