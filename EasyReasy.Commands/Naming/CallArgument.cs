namespace EasyReasy.Commands
{
    /// <summary>
    /// One argument of a call a message tells the reader to make (<see cref="ICommandNaming.Call"/>). A repeated argument is
    /// given once for each value.
    /// </summary>
    /// <param name="Name">The argument's name as declared, e.g. <c>roomId</c> or <c>--name</c>.</param>
    /// <param name="Value">Its value; null for a switch.</param>
    public sealed record CallArgument(string Name, string? Value = null);
}
