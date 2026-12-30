namespace EasyReasy.Commands
{
    /// <summary>
    /// Hosts a catalog's commands as tools for an agent, whatever protocol the agent speaks: what to list each tool as, and how
    /// to run a call of it.
    /// </summary>
    /// <typeparam name="TContext">What the commands are built from.</typeparam>
    public sealed class ToolHost<TContext>
    {
        /// <summary>
        /// Initializes a host of the commands <paramref name="catalog"/> offers as tools.
        /// </summary>
        /// <param name="catalog">The commands.</param>
        public ToolHost(CommandCatalog<TContext> catalog)
        {
            ToolNaming naming = new ToolNaming(catalog.Tools);
            Tools = catalog.Tools.Select(command => new CommandTool<TContext>(command, naming)).ToArray();
        }

        /// <summary>
        /// The tools, in the catalog's order.
        /// </summary>
        public IReadOnlyList<CommandTool<TContext>> Tools { get; }
    }
}
