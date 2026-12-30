using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace EasyReasy.Commands
{
    /// <summary>
    /// The common ways an argument's text is converted. All read the invariant culture, so an argument means the same on every
    /// machine.
    /// </summary>
    public static class ArgumentTypes
    {
        // Every one carries an offset: zzz an explicit one (+02:00), 'Z' UTC, read as such because the parse assumes universal
        // time, which affects only those. Not K, which also takes no offset.
        private static readonly string[] TimestampFormats =
        {
            "yyyy-MM-dd'T'HH:mm:sszzz",
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz",
            "yyyy-MM-dd'T'HH:mm:ss'Z'",
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'",
        };

        /// <summary>
        /// The text as given.
        /// </summary>
        public static ArgumentType<string> Text { get; } = new ArgumentType<string>(
            "text", (string text, [MaybeNullWhen(false)] out string value) =>
            {
                value = text;
                return true;
            });

        /// <summary>
        /// An id: a <see cref="System.Guid"/>.
        /// </summary>
        public static ArgumentType<Guid> Id { get; } = new ArgumentType<Guid>("an id (a GUID)", Guid.TryParse);

        /// <summary>
        /// A whole number, which may have a sign.
        /// </summary>
        public static ArgumentType<int> WholeNumber { get; } = new ArgumentType<int>(
            "a whole number", (string text, out int value) =>
                int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value));

        /// <summary>
        /// A whole number written in digits alone, for a year or a count, where a sign can only be a mistake.
        /// </summary>
        public static ArgumentType<int> Digits { get; } = new ArgumentType<int>(
            "a whole number", (string text, out int value) =>
                int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value));

        /// <summary>
        /// A number written with a point. <c>1,5</c> is refused rather than read as fifteen, and so is an exponent.
        /// </summary>
        public static ArgumentType<decimal> Number { get; } = new ArgumentType<decimal>(
            "a number like 123.45", (string text, out decimal value) =>
                decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value));

        /// <summary>
        /// <c>true</c> or <c>false</c>, for a flag that is three-way since leaving it out means "either"; one that is only
        /// present or absent is a <see cref="Flag.Switch"/>.
        /// </summary>
        public static ArgumentType<bool> TrueOrFalse { get; } = new ArgumentType<bool>(
            "'true' or 'false'", (string text, out bool value) =>
            {
                value = text == "true";
                return text is "true" or "false";
            });

        /// <summary>
        /// A calendar date, <c>yyyy-MM-dd</c>.
        /// </summary>
        public static ArgumentType<DateOnly> Date { get; } = new ArgumentType<DateOnly>(
            "a date as yyyy-MM-dd", (string text, out DateOnly value) =>
                DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out value));

        /// <summary>
        /// A point in time in ISO 8601 with its offset. A time without one is refused rather than given one, since which zone
        /// was meant is the caller's to say.
        /// </summary>
        public static ArgumentType<DateTimeOffset> Timestamp { get; } = new ArgumentType<DateTimeOffset>(
            "a time with its offset, as yyyy-MM-ddTHH:mm:ss+02:00 (or Z for UTC)", (string text, out DateTimeOffset value) =>
                DateTimeOffset.TryParseExact(text, TimestampFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out value));

        /// <summary>
        /// One of an enum's values, spelled as <see cref="EnumNames"/> spells them, and exactly so.
        /// </summary>
        /// <typeparam name="TEnum">The enum.</typeparam>
        /// <returns>The conversion, whose refusal lists the values.</returns>
        public static ArgumentType<TEnum> OneOf<TEnum>()
            where TEnum : struct, Enum
        {
            IReadOnlyDictionary<string, TEnum> byName = EnumNames.ByName<TEnum>();

            return new ArgumentType<TEnum>($"one of {string.Join(", ", byName.Keys)}", byName.TryGetValue);
        }
    }
}
