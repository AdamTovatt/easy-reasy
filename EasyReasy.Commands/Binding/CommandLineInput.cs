namespace EasyReasy.Commands
{
    /// <summary>
    /// The command-line front end: splits the arguments after a command's words into what was given for each declared argument.
    /// What it refuses is what only a command line can get wrong.
    /// </summary>
    internal static class CommandLineInput
    {
        public static CommandInput Read(CommandDefinition command, IReadOnlyList<string> args, ICommandNaming naming)
        {
            CommandInput input = new CommandInput();
            int position = 0;

            for (int index = 0; index < args.Count; index++)
            {
                string argument = args[index];

                if (!argument.StartsWith("--", StringComparison.Ordinal))
                {
                    AddPositional(command, input, position++, argument);
                    continue;
                }

                FlagDefinition flag = command.Flags.FirstOrDefault(candidate => candidate.Name == argument)
                    ?? throw ArgumentRefusal.For(command, naming, $"Unknown argument '{argument}'.");

                if (flag.Kind == ArgumentKind.Switch)
                {
                    input.SetSwitch(flag);
                    continue;
                }

                // The flag is matched before its value is looked for, so a known flag left without one is reported as missing a
                // value rather than as unknown.
                if (index + 1 >= args.Count)
                {
                    throw ArgumentRefusal.For(command, naming, $"Missing value for {argument}.");
                }

                string value = args[++index];

                if (input.IsGiven(flag) && flag.Kind != ArgumentKind.Repeatable)
                {
                    throw ArgumentRefusal.For(command, naming, $"{argument} was given more than once.");
                }

                if (flag.Kind == ArgumentKind.Body)
                {
                    input.SetBody(flag, new FileRequestBody(new LocalPath(value)));
                }
                else
                {
                    input.AddValue(flag, value);
                }
            }

            return input;
        }

        /// <summary>
        /// Gives <paramref name="value"/> to the positional at <paramref name="position"/>, every one past the last going to the
        /// last when it repeats.
        /// </summary>
        private static void AddPositional(CommandDefinition command, CommandInput input, int position, string value)
        {
            int last = command.Positionals.Count - 1;

            if (position <= last)
            {
                input.AddValue(command.Positionals[position], value);
            }
            else if (last >= 0 && command.Positionals[last].Kind == ArgumentKind.Repeatable)
            {
                input.AddValue(command.Positionals[last], value);
            }
            else
            {
                input.HasExcessPositional = true;
            }
        }
    }
}
