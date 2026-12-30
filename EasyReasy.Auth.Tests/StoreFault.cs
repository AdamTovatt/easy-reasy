namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// One way a hand-written refresh token store gets the contract wrong while ordinary sign-ins and refreshes still
    /// work.
    /// </summary>
    public enum StoreFault
    {
        /// <summary>
        /// The consume excludes the presented token's successors with a plain <c>&lt;&gt;</c>, which is never true of a null
        /// link, so a family's first token is skipped.
        /// </summary>
        PlainInequality,

        /// <summary>
        /// The row mapping leaves the link out, so every token reads as a family's first.
        /// </summary>
        DropsLink,

        /// <summary>
        /// The consume does not exclude the presented token's successors.
        /// </summary>
        ConsumesSuccessors,

        /// <summary>
        /// The consume does not exclude the presented token itself.
        /// </summary>
        ConsumesPresented,

        /// <summary>
        /// The consume reaches only the replaced token and its direct successors.
        /// </summary>
        ConsumesOneStepOnly,

        /// <summary>
        /// The consume is not limited to the family.
        /// </summary>
        ConsumesOtherFamilies,

        /// <summary>
        /// The consume overwrites the time of a token already consumed.
        /// </summary>
        OverwritesConsumedAt,

        /// <summary>
        /// The consume stores the time an hour off, as a conversion to local time does.
        /// </summary>
        ShiftsConsumedAt,

        /// <summary>
        /// The consume invalidates the whole family.
        /// </summary>
        ConsumeInvalidates,

        /// <summary>
        /// The family invalidation skips consumed tokens.
        /// </summary>
        InvalidationSkipsConsumed,

        /// <summary>
        /// The family invalidation reaches every family.
        /// </summary>
        InvalidatesOtherFamilies,
    }
}
