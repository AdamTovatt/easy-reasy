using System.Diagnostics.CodeAnalysis;

namespace EasyReasy.Commands
{
    /// <summary>
    /// How one argument's text is converted, and what a refusal says it should have been. <see cref="ArgumentTypes"/> holds the
    /// common ones; make one of your own for any other form.
    /// </summary>
    /// <typeparam name="T">What the text is converted to.</typeparam>
    public sealed class ArgumentType<T>
    {
        private readonly TryConvertArgument<T> _tryConvert;

        /// <summary>
        /// Initializes a conversion.
        /// </summary>
        /// <param name="expected">What the argument takes, as it reads in "roomId takes …, not 'x'", e.g. <c>a whole number</c>.</param>
        /// <param name="tryConvert">Converts the text, or answers false for text that does not fit.</param>
        public ArgumentType(string expected, TryConvertArgument<T> tryConvert)
        {
            Expected = expected;
            _tryConvert = tryConvert;
        }

        /// <summary>
        /// What the argument takes, as a refusal names it.
        /// </summary>
        public string Expected { get; }

        /// <summary>
        /// Converts <paramref name="text"/>.
        /// </summary>
        /// <param name="text">The argument as given.</param>
        /// <param name="value">What it was converted to.</param>
        /// <returns>False if the text does not fit.</returns>
        public bool TryConvert(string text, [MaybeNullWhen(false)] out T value)
        {
            return _tryConvert(text, out value);
        }

        /// <summary>
        /// The same argument carried on to another type, e.g. from a <see cref="DateOnly"/> to an API client's own date.
        /// </summary>
        /// <typeparam name="TOther">The other type.</typeparam>
        /// <param name="convert">Converts a value that fits.</param>
        /// <returns>The conversion, taking and refusing what this one does.</returns>
        public ArgumentType<TOther> Select<TOther>(Func<T, TOther> convert)
        {
            return new ArgumentType<TOther>(Expected, (string text, [MaybeNullWhen(false)] out TOther value) =>
            {
                if (_tryConvert(text, out T? converted))
                {
                    value = convert(converted);
                    return true;
                }

                value = default;
                return false;
            });
        }
    }
}
