using Microsoft.Kiota.Abstractions;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// <see cref="ArgumentTypes"/> read as the types a generated client takes.
    /// </summary>
    public static class KiotaArgumentTypes
    {
        /// <summary>
        /// A calendar date, <c>yyyy-MM-dd</c>, as Kiota's own type.
        /// </summary>
        public static ArgumentType<Date> Date { get; } = ArgumentTypes.Date.Select(date => new Date(date.Year, date.Month, date.Day));

        /// <summary>
        /// A number written with a point, as the <see cref="double"/> a client has for a <c>number</c>. Read as a decimal first,
        /// so an exponent or an infinity is refused; an amount of up to 15 digits is sent as it was written.
        /// </summary>
        public static ArgumentType<double> Number { get; } = ArgumentTypes.Number.Select(number => (double)number);
    }
}
